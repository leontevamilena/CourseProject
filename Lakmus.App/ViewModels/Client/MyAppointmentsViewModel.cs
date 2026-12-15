using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Public;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Client;

/// <summary>Запись в списке клиента/мастера с вычисляемыми подписями.</summary>
public sealed class AppointmentItem
{
    public AppointmentItem(AppointmentDto dto) => Dto = dto;

    public AppointmentDto Dto { get; }
    public string DayText => Dto.StartTime.ToString("d MMMM");
    public string DateText => Dto.StartTime.ToString("d MMMM yyyy");
    public string TimeText => Dto.StartTime.ToString("HH:mm");
    public string RangeText => $"{Dto.StartTime:HH:mm}–{Dto.EndTime:HH:mm}";
    public string WeekdayText => Formatters.Capitalize(Dto.StartTime.ToString("dddd")) + " · " + Dto.StartTime.Year;
    public string MasterLine => $"{Dto.MasterName} · {Formatters.DurationText(Dto.DurationMinutes)}";
    public bool IsUpcoming => Dto.Status == StatusNames.Confirmed && Dto.StartTime > DateTime.Now;
    public bool CanComplete => Dto.Status == StatusNames.Confirmed && Dto.StartTime <= DateTime.Now;
    public bool CanCancel => IsUpcoming;
}

public sealed partial class MyAppointmentsViewModel : ViewModelBase
{
    private readonly IBookingService _booking;
    private readonly IScheduleService _schedule;
    private readonly ISession _session;
    private readonly INavigationService _navigation;

    public MyAppointmentsViewModel(IBookingService booking, IScheduleService schedule, ISession session,
                                   INavigationService navigation, IDialogService dialogs) : base(dialogs)
    {
        _booking = booking;
        _schedule = schedule;
        _session = session;
        _navigation = navigation;
    }

    public override string Title => "Мои записи";

    public string Greeting => $"Здравствуйте, {InputValidation.FirstName(_session.CurrentUser?.FullName)}!";
    public string TodayText => DateTime.Today.ToString("d MMMM yyyy") + " г.";

    public ObservableCollection<AppointmentItem> Upcoming { get; } = new();
    public ObservableCollection<AppointmentItem> Past { get; } = new();

    [ObservableProperty] private AppointmentItem? _nearest;
    [ObservableProperty] private bool _hasNearest;
    [ObservableProperty] private bool _hasPast;
    [ObservableProperty] private bool _hasMoreUpcoming;

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        var user = _session.CurrentUser;
        if (user is null) return;
        var all = await _booking.GetForClientAsync(user.UserId);
        var items = all.Select(a => new AppointmentItem(a)).ToList();

        var upcoming = items.Where(i => i.IsUpcoming).OrderBy(i => i.Dto.StartTime).ToList();
        Nearest = upcoming.FirstOrDefault();
        HasNearest = Nearest is not null;

        Upcoming.Clear();
        foreach (var i in upcoming.Skip(1)) Upcoming.Add(i);
        HasMoreUpcoming = Upcoming.Count > 0;

        Past.Clear();
        foreach (var i in items.Where(i => !i.IsUpcoming).OrderByDescending(i => i.Dto.StartTime)) Past.Add(i);
        HasPast = Past.Count > 0;
    });

    [RelayCommand]
    private async Task Reschedule(AppointmentItem? item)
    {
        if (item is null) return;
        var dialog = new RescheduleDialogViewModel(Dialogs, _schedule, _booking, _session, item.Dto);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task Cancel(AppointmentItem? item)
    {
        var user = _session.CurrentUser;
        if (item is null || user is null) return;
        var ok = await Dialogs.ConfirmAsync("Отменить запись?",
            $"{item.Dto.ServiceName}, {item.DateText} в {item.TimeText}.\nМастер: {item.Dto.MasterName}.\n\nОтменённую запись нельзя восстановить.",
            "Отменить запись", danger: true);
        if (!ok) return;

        Result? result = null;
        if (!await RunAsync(async () => result = await _booking.CancelAsync(item.Dto.AppointmentId, user.UserId))) return;
        if (result is not null && Report(result, "Запись отменена.")) await LoadAsync();
    }

    [RelayCommand]
    private void Book() => _navigation.NavigateTo<BookingViewModel>();

    [RelayCommand]
    private void Repeat(AppointmentItem? item)
    {
        if (item is null) return;
        _navigation.NavigateTo<BookingViewModel>(new BookingDraft(item.Dto.ServiceId, item.Dto.MasterId));
    }
}
