using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Admin;

/// <summary>Календарь записей на дату по мастерам: создание, перенос, отмена, отметка «оказана».</summary>
public sealed partial class AdminCalendarViewModel : ViewModelBase
{
    private readonly IBookingService _booking;
    private readonly IScheduleService _schedule;
    private readonly ICatalogService _catalog;
    private readonly IUserAdminService _users;
    private readonly ISession _session;

    public AdminCalendarViewModel(IBookingService booking, IScheduleService schedule, ICatalogService catalog,
                                  IUserAdminService users, ISession session, IDialogService dialogs) : base(dialogs)
    {
        _booking = booking;
        _schedule = schedule;
        _catalog = catalog;
        _users = users;
        _session = session;
        Board.SelectionChanged = a => Selected = new AppointmentItem(a);
    }

    public override string Title => "Календарь";

    public ScheduleBoardViewModel Board { get; } = new();
    public ObservableCollection<AppointmentItem> DayAppointments { get; } = new();

    [ObservableProperty] private DateTime? _selectedDate = DateTime.Today;
    [ObservableProperty] private AppointmentItem? _selected;
    [ObservableProperty] private bool _isListMode;
    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private bool _isEmpty;

    public string DateTitle => SelectedDate is { } d ? Formatters.Capitalize(d.ToString("dddd, d MMMM yyyy")) : string.Empty;
    public bool HasSelected => Selected is not null;
    public bool IsGridMode => !IsListMode;

    partial void OnSelectedDateChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(DateTitle));
        Selected = null;
        _ = LoadAsync();
    }

    partial void OnSelectedChanged(AppointmentItem? value) => OnPropertyChanged(nameof(HasSelected));
    partial void OnIsListModeChanged(bool value) => OnPropertyChanged(nameof(IsGridMode));

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        if (SelectedDate is not { } date) return;
        var day = DateOnly.FromDateTime(date);
        var masters = await _catalog.GetMastersAsync();
        var shifts = await _schedule.GetShiftsAsync(day, day);
        var apps = await _booking.GetAllAsync(day, day);

        var ids = shifts.Select(s => s.MasterId).Concat(apps.Where(a => a.Status != StatusNames.Cancelled).Select(a => a.MasterId)).ToHashSet();
        var columns = masters.Where(m => ids.Contains(m.MasterId))
                             .Select(m => new ScheduleBoardViewModel.MasterInfo(m.MasterId, m.FullName,
                                 shifts.FirstOrDefault(s => s.MasterId == m.MasterId) is { } s
                                     ? $"{s.StartTime:HH\\:mm}–{s.EndTime:HH\\:mm}" : "без смены"));
        Board.Build(day, columns, shifts, apps);

        DayAppointments.Clear();
        foreach (var a in apps.OrderBy(a => a.StartTime).ThenBy(a => a.MasterName)) DayAppointments.Add(new AppointmentItem(a));
        IsEmpty = DayAppointments.Count == 0;

        var active = apps.Where(a => a.Status != StatusNames.Cancelled).ToList();
        Summary = $"Записей: {active.Count} · отменено: {apps.Count - active.Count} · мастеров на смене: {shifts.Count} · сумма {active.Sum(a => a.Price):N0} ₽";

        if (Selected is not null)
            Selected = apps.FirstOrDefault(a => a.AppointmentId == Selected.Dto.AppointmentId) is { } fresh ? new AppointmentItem(fresh) : null;
    });

    [RelayCommand] private void PrevDay() => SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(-1);
    [RelayCommand] private void NextDay() => SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(1);
    [RelayCommand] private void Today() => SelectedDate = DateTime.Today;
    [RelayCommand] private void ShowGrid() => IsListMode = false;
    [RelayCommand] private void ShowList() => IsListMode = true;
    [RelayCommand] private void CloseDetails() => Selected = null;

    [RelayCommand]
    private void Select(AppointmentItem? item) => Selected = item;

    [RelayCommand]
    private async Task NewAppointment()
    {
        var dialog = new AdminBookingDialogViewModel(Dialogs, _catalog, _schedule, _booking, _users, date: SelectedDate);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task Reschedule(AppointmentItem? item)
    {
        item ??= Selected;
        if (item is null) return;
        if (item.Dto.Status != StatusNames.Confirmed)
        {
            Dialogs.Toast("Перенести можно только подтверждённую запись.", ToastKind.Info);
            return;
        }
        var dialog = new RescheduleDialogViewModel(Dialogs, _schedule, _booking, _session, item.Dto);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    [RelayCommand]
    private async Task Cancel(AppointmentItem? item)
    {
        item ??= Selected;
        var user = _session.CurrentUser;
        if (item is null || user is null) return;
        if (!await Dialogs.ConfirmAsync("Отменить запись?",
                $"{item.Dto.ClientName} — {item.Dto.ServiceName}\n{item.DateText}, {item.RangeText}, мастер {item.Dto.MasterName}.",
                "Отменить запись", danger: true))
            return;
        Result? result = null;
        if (!await RunAsync(async () => result = await _booking.CancelAsync(item.Dto.AppointmentId, user.UserId))) return;
        if (result is not null && Report(result, "Запись отменена.")) await LoadAsync();
    }

    [RelayCommand]
    private async Task Complete(AppointmentItem? item)
    {
        item ??= Selected;
        var user = _session.CurrentUser;
        if (item is null || user is null) return;
        if (item.Dto.StartTime > DateTime.Now)
        {
            Dialogs.Toast("Отметить услугу оказанной можно не раньше начала записи.", ToastKind.Info);
            return;
        }
        Result? result = null;
        if (!await RunAsync(async () => result = await _booking.CompleteAsync(item.Dto.AppointmentId, user.UserId))) return;
        if (result is not null && Report(result, "Отмечено: услуга оказана.")) await LoadAsync();
    }
}
