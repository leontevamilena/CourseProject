using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Client;
using Lakmus.App.ViewModels.Public;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Master;

/// <summary>«Мой график»: смена и записи мастера на выбранный день.</summary>
public sealed partial class MasterScheduleViewModel : ViewModelBase
{
    private readonly IBookingService _booking;
    private readonly IScheduleService _schedule;
    private readonly ISession _session;

    public MasterScheduleViewModel(IBookingService booking, IScheduleService schedule, ISession session,
                                   IDialogService dialogs) : base(dialogs)
    {
        _booking = booking;
        _schedule = schedule;
        _session = session;
    }

    public override string Title => "Мой график";

    public string Greeting => $"Добрый день, {InputValidation.FirstName(_session.CurrentUser?.FullName)}!";
    public ScheduleBoardViewModel Board { get; } = new();
    public ObservableCollection<AppointmentItem> Appointments { get; } = new();

    [ObservableProperty] private DateTime? _selectedDate = DateTime.Today;
    [ObservableProperty] private string _shiftText = string.Empty;
    [ObservableProperty] private bool _hasShift;
    [ObservableProperty] private int _activeCount;
    [ObservableProperty] private int _completedCount;
    [ObservableProperty] private decimal _dayRevenue;
    [ObservableProperty] private bool _isEmpty;

    public string DateTitle => SelectedDate is { } d ? Formatters.Capitalize(d.ToString("dddd, d MMMM yyyy")) : string.Empty;

    partial void OnSelectedDateChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(DateTitle));
        _ = LoadAsync();
    }

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        var user = _session.CurrentUser;
        if (user?.MasterId is not { } masterId || SelectedDate is not { } date) return;
        var day = DateOnly.FromDateTime(date);

        var shifts = await _schedule.GetShiftsAsync(day, day, masterId);
        var apps = await _booking.GetForMasterAsync(masterId, day);

        var shift = shifts.FirstOrDefault();
        HasShift = shift is not null;
        ShiftText = shift is null ? "Выходной — смена не назначена" : $"Смена {shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}";

        Board.Build(day, new[] { new ScheduleBoardViewModel.MasterInfo(masterId, user.FullName, shift is null ? "Выходной" : ShiftText) },
                    shifts, apps);

        Appointments.Clear();
        foreach (var a in apps.OrderBy(a => a.StartTime)) Appointments.Add(new AppointmentItem(a));
        IsEmpty = Appointments.Count == 0;
        ActiveCount = apps.Count(a => a.Status != StatusNames.Cancelled);
        CompletedCount = apps.Count(a => a.Status == StatusNames.Completed);
        DayRevenue = apps.Where(a => a.Status != StatusNames.Cancelled).Sum(a => a.Price);
    });

    [RelayCommand] private void PrevDay() => SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(-1);
    [RelayCommand] private void NextDay() => SelectedDate = (SelectedDate ?? DateTime.Today).AddDays(1);
    [RelayCommand] private void Today() => SelectedDate = DateTime.Today;

    [RelayCommand]
    private async Task Complete(AppointmentItem? item)
    {
        if (item is null) return;
        if (await MasterActions.CompleteAsync(item.Dto, _booking, _session, Dialogs, RunAsync, Report)) await LoadAsync();
    }
}

/// <summary>Общие действия мастера.</summary>
internal static class MasterActions
{
    public static async Task<bool> CompleteAsync(AppointmentDto dto, IBookingService booking, ISession session,
                                                 IDialogService dialogs, Func<Func<Task>, Task<bool>> run,
                                                 Func<Result, string?, bool> report)
    {
        var user = session.CurrentUser;
        if (user is null) return false;
        if (dto.StartTime > DateTime.Now)
        {
            dialogs.Toast("Отметить услугу оказанной можно не раньше начала записи.", ToastKind.Info);
            return false;
        }
        var ok = await dialogs.ConfirmAsync("Услуга оказана?",
            $"{dto.ServiceName} для {dto.ClientName}, {dto.StartTime:d MMMM, HH:mm}.", "Да, оказана");
        if (!ok) return false;

        Result? result = null;
        if (!await run(async () => result = await booking.CompleteAsync(dto.AppointmentId, user.UserId))) return false;
        return result is not null && report(result, "Отмечено: услуга оказана.");
    }
}

public sealed record FilterOption(string Key, string Name);

/// <summary>Список записей мастера с отметкой «Услуга оказана».</summary>
public sealed partial class MasterAppointmentsViewModel : ViewModelBase
{
    private readonly IBookingService _booking;
    private readonly ISession _session;
    private IReadOnlyList<AppointmentDto> _all = Array.Empty<AppointmentDto>();

    public MasterAppointmentsViewModel(IBookingService booking, ISession session, IDialogService dialogs) : base(dialogs)
    {
        _booking = booking;
        _session = session;
        Filters.Add(new FilterOption("today", "Сегодня"));
        Filters.Add(new FilterOption("upcoming", "Предстоящие"));
        Filters.Add(new FilterOption("todo", "Ждут отметки"));
        Filters.Add(new FilterOption("done", "Завершённые"));
        Filters.Add(new FilterOption("all", "Все"));
        _selectedFilter = Filters[0];
    }

    public override string Title => "Записи";

    public ObservableCollection<FilterOption> Filters { get; } = new();
    public ObservableCollection<AppointmentItem> Items { get; } = new();

    [ObservableProperty] private FilterOption? _selectedFilter;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private int _todoCount;

    partial void OnSelectedFilterChanged(FilterOption? value) => Apply();

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    private Task LoadAsync() => RunAsync(async () =>
    {
        if (_session.CurrentUser?.MasterId is not { } masterId) return;
        _all = await _booking.GetForMasterAsync(masterId);
        TodoCount = _all.Count(a => a.Status == StatusNames.Confirmed && a.StartTime <= DateTime.Now);
        Apply();
    });

    private void Apply()
    {
        var now = DateTime.Now;
        IEnumerable<AppointmentDto> q = SelectedFilter?.Key switch
        {
            "today" => _all.Where(a => a.StartTime.Date == DateTime.Today).OrderBy(a => a.StartTime),
            "upcoming" => _all.Where(a => a.Status == StatusNames.Confirmed && a.StartTime > now).OrderBy(a => a.StartTime),
            "todo" => _all.Where(a => a.Status == StatusNames.Confirmed && a.StartTime <= now).OrderByDescending(a => a.StartTime),
            "done" => _all.Where(a => a.Status == StatusNames.Completed).OrderByDescending(a => a.StartTime),
            _ => _all.OrderByDescending(a => a.StartTime)
        };
        Items.Clear();
        foreach (var a in q) Items.Add(new AppointmentItem(a));
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private async Task Complete(AppointmentItem? item)
    {
        if (item is null) return;
        if (await MasterActions.CompleteAsync(item.Dto, _booking, _session, Dialogs, RunAsync, Report)) await LoadAsync();
    }

    [RelayCommand]
    private Task Refresh() => LoadAsync();
}
