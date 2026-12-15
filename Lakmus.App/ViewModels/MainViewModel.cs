using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Admin;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Master;
using Lakmus.App.ViewModels.Public;

namespace Lakmus.App.ViewModels;

/// <summary>Пункт меню навигации.</summary>
public sealed partial class NavItem : ObservableObject
{
    public NavItem(string title, string icon, Type target)
    {
        Title = title;
        Icon = icon;
        Target = target;
    }

    public string Title { get; }
    public string Icon { get; }
    public Type Target { get; }

    [ObservableProperty]
    private bool _isActive;
}

/// <summary>Оболочка: меню по роли, текущий экран, диалоги, уведомления.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly INavigationService _navigation;
    private readonly ISession _session;

    public MainViewModel(INavigationService navigation, ISession session, IDialogService dialogs)
    {
        _navigation = navigation;
        _session = session;
        Dialogs = dialogs;

        _navigation.Navigated += OnNavigated;
        _session.Changed += OnSessionChanged;
        dialogs.ToastChanged += () => OnPropertyChanged(nameof(Toast));
        BuildMenu();
    }

    public IDialogService Dialogs { get; }
    public ToastViewModel? Toast => Dialogs.CurrentToast;

    public ObservableCollection<NavItem> TopItems { get; } = new();
    public ObservableCollection<NavItem> SideItems { get; } = new();

    [ObservableProperty]
    private ViewModelBase? _currentPage;

    /// <summary>Мастер или администратор — боковое меню; гость/клиент — верхнее.</summary>
    [ObservableProperty]
    private bool _isSideLayout;

    public bool IsGuest => !_session.IsAuthenticated;
    public bool IsClient => _session.IsInRole(RoleNames.Client);
    public string UserName => _session.CurrentUser?.FullName ?? string.Empty;
    public string UserRole => _session.CurrentUser?.Role ?? string.Empty;
    public string UserFirstName => Shared.InputValidation.FirstName(UserName);

    public void Start() => _navigation.NavigateHome();

    private void OnSessionChanged()
    {
        BuildMenu();
        OnPropertyChanged(nameof(IsGuest));
        OnPropertyChanged(nameof(IsClient));
        OnPropertyChanged(nameof(UserName));
        OnPropertyChanged(nameof(UserRole));
        OnPropertyChanged(nameof(UserFirstName));
    }

    private void BuildMenu()
    {
        TopItems.Clear();
        SideItems.Clear();
        var role = _session.CurrentUser?.Role;
        _menuBuiltFor = $"{_session.CurrentUser?.UserId}|{role}";

        IsSideLayout = role is RoleNames.Admin or RoleNames.Master;

        if (role == RoleNames.Admin)
        {
            SideItems.Add(new NavItem("Обзор", "\uE80F", typeof(AdminDashboardViewModel)));
            SideItems.Add(new NavItem("Календарь", "\uE787", typeof(AdminCalendarViewModel)));
            SideItems.Add(new NavItem("Клиенты", "\uE716", typeof(ClientsViewModel)));
            SideItems.Add(new NavItem("Сотрудники", "\uE77B", typeof(StaffViewModel)));
            SideItems.Add(new NavItem("Смены", "\uE823", typeof(ShiftsViewModel)));
            SideItems.Add(new NavItem("Услуги", "\uE8C6", typeof(AdminServicesViewModel)));
        }
        else if (role == RoleNames.Master)
        {
            SideItems.Add(new NavItem("Мой график", "\uE787", typeof(MasterScheduleViewModel)));
            SideItems.Add(new NavItem("Записи", "\uE8FD", typeof(MasterAppointmentsViewModel)));
        }
        else
        {
            TopItems.Add(new NavItem("Главная", "\uE80F", typeof(HomeViewModel)));
            TopItems.Add(new NavItem("Услуги", "\uE8C6", typeof(ServicesViewModel)));
            TopItems.Add(new NavItem("Мастера", "\uE77B", typeof(MastersViewModel)));
            TopItems.Add(new NavItem("Контакты", "\uE707", typeof(ContactsViewModel)));
            if (role == RoleNames.Client)
                TopItems.Add(new NavItem("Мои записи", "\uE787", typeof(MyAppointmentsViewModel)));
        }

        // недоступные пункты в меню не попадают
        foreach (var item in TopItems.Where(i => !_navigation.CanAccess(i.Target)).ToList()) TopItems.Remove(item);
        foreach (var item in SideItems.Where(i => !_navigation.CanAccess(i.Target)).ToList()) SideItems.Remove(item);

        UpdateActive();
    }

    private string? _menuBuiltFor = "\0";

    private void OnNavigated()
    {
        // страховка: если сессия сменилась без события Changed — перестроить меню
        var key = $"{_session.CurrentUser?.UserId}|{_session.CurrentUser?.Role}";
        if (key != _menuBuiltFor) OnSessionChanged();
        CurrentPage = _navigation.Current;
        UpdateActive();
    }

    private void UpdateActive()
    {
        var type = _navigation.Current?.GetType();
        foreach (var item in TopItems.Concat(SideItems))
            item.IsActive = item.Target == type;
        OnPropertyChanged(nameof(IsProfileActive));
    }

    public bool IsProfileActive => _navigation.Current is ProfileViewModel;

    [RelayCommand]
    private void Navigate(NavItem? item)
    {
        if (item is not null) _navigation.NavigateTo(item.Target);
    }

    [RelayCommand]
    private void GoHome() => _navigation.NavigateHome();

    [RelayCommand]
    private void Login() => _navigation.NavigateTo<LoginViewModel>();

    [RelayCommand]
    private void Register() => _navigation.NavigateTo<RegisterViewModel>();

    [RelayCommand]
    private void Book() => _navigation.NavigateTo<BookingViewModel>();

    [RelayCommand]
    private void OpenProfile() => _navigation.NavigateTo<ProfileViewModel>();

    [RelayCommand]
    private async Task Logout()
    {
        if (!await Dialogs.ConfirmAsync("Выход", "Выйти из учётной записи?", "Выйти")) return;
        _session.SignOut();
        _navigation.NavigateHome();
    }
}
