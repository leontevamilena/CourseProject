using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Public;

namespace Lakmus.App.ViewModels.Client;

/// <summary>Профиль вошедшего пользователя (данные учётной записи и сводка).</summary>
public sealed partial class ProfileViewModel : ViewModelBase
{
    private readonly IBookingService _booking;
    private readonly ICatalogService _catalog;
    private readonly ISession _session;
    private readonly INavigationService _navigation;

    public ProfileViewModel(IBookingService booking, ICatalogService catalog, ISession session,
                            INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _booking = booking;
        _catalog = catalog;
        _session = session;
        _navigation = navigation;
    }

    public override string Title => "Профиль";

    public string FullName => _session.CurrentUser?.FullName ?? string.Empty;
    public string Phone => _session.CurrentUser?.Phone ?? string.Empty;
    public string Role => _session.CurrentUser?.Role ?? string.Empty;
    public string SinceText => _session.CurrentUser is { } u ? $"С нами с {u.CreatedAt:d MMMM yyyy} г." : string.Empty;
    public bool IsClient => _session.IsInRole(RoleNames.Client);
    public bool IsMaster => _session.IsInRole(RoleNames.Master);

    [ObservableProperty] private int _completedCount;
    [ObservableProperty] private int _upcomingCount;
    [ObservableProperty] private decimal _totalSpent;
    [ObservableProperty] private string _specialization = string.Empty;
    [ObservableProperty] private string _favoriteService = "—";

    public override Task OnNavigatedToAsync(object? parameter) => RunAsync(async () =>
    {
        var user = _session.CurrentUser;
        if (user is null) return;

        if (IsClient)
        {
            var list = await _booking.GetForClientAsync(user.UserId);
            CompletedCount = list.Count(a => a.Status == StatusNames.Completed);
            UpcomingCount = list.Count(a => a.Status == StatusNames.Confirmed && a.StartTime > DateTime.Now);
            TotalSpent = list.Where(a => a.Status == StatusNames.Completed).Sum(a => a.Price);
            FavoriteService = list.Where(a => a.Status != StatusNames.Cancelled)
                                  .GroupBy(a => a.ServiceName).OrderByDescending(g => g.Count())
                                  .Select(g => g.Key).FirstOrDefault() ?? "—";
        }
        else if (IsMaster && user.MasterId is { } masterId)
        {
            var masters = await _catalog.GetMastersAsync();
            Specialization = masters.FirstOrDefault(m => m.MasterId == masterId)?.Specialization ?? string.Empty;
            var list = await _booking.GetForMasterAsync(masterId);
            CompletedCount = list.Count(a => a.Status == StatusNames.Completed);
            UpcomingCount = list.Count(a => a.Status == StatusNames.Confirmed && a.StartTime > DateTime.Now);
        }
    });

    [RelayCommand]
    private void OpenAppointments() => _navigation.NavigateTo<MyAppointmentsViewModel>();

    [RelayCommand]
    private void Book() => _navigation.NavigateTo<BookingViewModel>();

    [RelayCommand]
    private async Task Logout()
    {
        if (!await Dialogs.ConfirmAsync("Выход", "Выйти из учётной записи?", "Выйти")) return;
        _session.SignOut();
        _navigation.NavigateHome();
    }
}
