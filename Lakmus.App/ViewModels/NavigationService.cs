using CommunityToolkit.Mvvm.ComponentModel;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Admin;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Master;
using Lakmus.App.ViewModels.Public;
using Microsoft.Extensions.DependencyInjection;

namespace Lakmus.App.ViewModels;

/// <summary>Кому доступен экран.</summary>
public enum PageAccess
{
    /// <summary>Гость и клиент (публичная часть сайта салона).</summary>
    Public,
    /// <summary>Только гость (вход, регистрация).</summary>
    GuestOnly,
    Client,
    Master,
    Admin,
    /// <summary>Любой вошедший пользователь.</summary>
    Authenticated
}

public interface INavigationService
{
    ViewModelBase? Current { get; }
    event Action? Navigated;

    /// <summary>Перейти на экран. Если экран недоступен для текущей роли — переход не выполняется
    /// (гость отправляется на вход с возвратом), возвращается false.</summary>
    bool NavigateTo<TViewModel>(object? parameter = null) where TViewModel : ViewModelBase;
    bool NavigateTo(Type viewModelType, object? parameter = null);

    bool CanAccess(Type viewModelType);

    /// <summary>Запомнить, куда вернуться после входа.</summary>
    void SetReturnTarget(Type viewModelType, object? parameter);

    /// <summary>После входа/регистрации: на сохранённый экран или домашний экран роли.</summary>
    void NavigateAfterSignIn();

    /// <summary>Домашний экран текущей роли.</summary>
    void NavigateHome();
}

public sealed partial class NavigationService : ObservableObject, INavigationService
{
    private static readonly Dictionary<Type, PageAccess> AccessMap = new()
    {
        [typeof(HomeViewModel)] = PageAccess.Public,
        [typeof(ServicesViewModel)] = PageAccess.Public,
        [typeof(MastersViewModel)] = PageAccess.Public,
        [typeof(ContactsViewModel)] = PageAccess.Public,
        [typeof(BookingViewModel)] = PageAccess.Public,
        [typeof(LoginViewModel)] = PageAccess.GuestOnly,
        [typeof(RegisterViewModel)] = PageAccess.GuestOnly,

        [typeof(MyAppointmentsViewModel)] = PageAccess.Client,
        [typeof(ProfileViewModel)] = PageAccess.Authenticated,

        [typeof(MasterScheduleViewModel)] = PageAccess.Master,
        [typeof(MasterAppointmentsViewModel)] = PageAccess.Master,

        [typeof(AdminDashboardViewModel)] = PageAccess.Admin,
        [typeof(AdminCalendarViewModel)] = PageAccess.Admin,
        [typeof(ClientsViewModel)] = PageAccess.Admin,
        [typeof(StaffViewModel)] = PageAccess.Admin,
        [typeof(ShiftsViewModel)] = PageAccess.Admin,
        [typeof(AdminServicesViewModel)] = PageAccess.Admin,
    };

    private readonly IServiceProvider _provider;
    private readonly ISession _session;
    private (Type Type, object? Parameter)? _returnTarget;

    public NavigationService(IServiceProvider provider, ISession session)
    {
        _provider = provider;
        _session = session;
    }

    [ObservableProperty]
    private ViewModelBase? _current;

    public event Action? Navigated;

    public bool NavigateTo<TViewModel>(object? parameter = null) where TViewModel : ViewModelBase
        => NavigateTo(typeof(TViewModel), parameter);

    public bool NavigateTo(Type viewModelType, object? parameter = null)
    {
        if (!CanAccess(viewModelType))
        {
            var access = AccessMap.GetValueOrDefault(viewModelType, PageAccess.Admin);
            if (!_session.IsAuthenticated && access is PageAccess.Client or PageAccess.Authenticated)
            {
                // гость пытается открыть личный кабинет — на вход с возвратом
                SetReturnTarget(viewModelType, parameter);
                Show(typeof(LoginViewModel), null);
            }
            return false;
        }

        Show(viewModelType, parameter);
        return true;
    }

    private void Show(Type viewModelType, object? parameter)
    {
        var vm = (ViewModelBase)_provider.GetRequiredService(viewModelType);
        Current = vm;
        Navigated?.Invoke();
        _ = vm.InitializeAsync(parameter);
    }

    public bool CanAccess(Type viewModelType)
    {
        if (!AccessMap.TryGetValue(viewModelType, out var access)) return false;
        var user = _session.CurrentUser;
        var role = user?.Role;

        return access switch
        {
            PageAccess.Public => user is null || role == RoleNames.Client,
            PageAccess.GuestOnly => user is null,
            PageAccess.Client => role == RoleNames.Client,
            PageAccess.Master => role == RoleNames.Master && user!.MasterId is not null,
            PageAccess.Admin => role == RoleNames.Admin,
            PageAccess.Authenticated => user is not null,
            _ => false
        };
    }

    public void SetReturnTarget(Type viewModelType, object? parameter) => _returnTarget = (viewModelType, parameter);

    public void NavigateAfterSignIn()
    {
        if (_returnTarget is { } target && CanAccess(target.Type))
        {
            _returnTarget = null;
            Show(target.Type, target.Parameter);
            return;
        }
        _returnTarget = null;
        NavigateHome();
    }

    public void NavigateHome()
    {
        var role = _session.CurrentUser?.Role;
        var home = role switch
        {
            RoleNames.Admin => typeof(AdminDashboardViewModel),
            RoleNames.Master when _session.CurrentUser!.MasterId is not null => typeof(MasterScheduleViewModel),
            RoleNames.Master => typeof(ProfileViewModel),
            _ => typeof(HomeViewModel)
        };
        Show(home, null);
    }
}
