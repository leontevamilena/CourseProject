using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;

namespace Lakmus.App.ViewModels.Shared;

/// <summary>Диалог «Перенести запись»: календарь + свободные слоты (сама запись исключается).</summary>
public sealed partial class RescheduleDialogViewModel : DialogViewModel
{
    private readonly IScheduleService _schedule;
    private readonly IBookingService _booking;
    private readonly ISession _session;

    public RescheduleDialogViewModel(IDialogService dialogs, IScheduleService schedule, IBookingService booking,
                                     ISession session, AppointmentDto appointment) : base(dialogs)
    {
        _schedule = schedule;
        _booking = booking;
        _session = session;
        Appointment = appointment;
        var start = appointment.StartTime.Date < DateTime.Today ? DateTime.Today : appointment.StartTime.Date;
        _selectedDate = start;
        _calendarDisplayDate = start;
        _ = LoadSlotsAsync();
    }

    public override double DialogWidth => 760;

    public AppointmentDto Appointment { get; }
    public ObservableCollection<DateTime> Slots { get; } = new();

    [ObservableProperty] private DateTime? _selectedDate;
    [ObservableProperty] private DateTime? _selectedSlot;
    [ObservableProperty] private bool _slotsLoaded;
    [ObservableProperty] private DateTime _calendarDisplayDate;

    public string CurrentText => $"{Appointment.StartTime:d MMMM yyyy} · {Appointment.StartTime:HH:mm}";
    public string MasterLine => $"{Appointment.MasterName} · {Formatters.DurationText(Appointment.DurationMinutes)}";
    public string DayTitle => SelectedDate is { } d ? Capitalize(d.ToString("dddd, d MMMM")) : "Выберите дату";
    public string MasterHint => $"Свободное время у мастера {Appointment.MasterName}";
    public bool HasNoSlots => SlotsLoaded && Slots.Count == 0;
    public bool HasNewTime => SelectedSlot is not null;
    public string NewTimeText => SelectedSlot is { } s
        ? $"{s:d MMMM yyyy} · {s:HH:mm}–{s.AddMinutes(Appointment.DurationMinutes):HH:mm}"
        : string.Empty;

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];

    partial void OnSelectedDateChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(DayTitle));
        _ = LoadSlotsAsync();
    }

    partial void OnSelectedSlotChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(HasNewTime));
        OnPropertyChanged(nameof(NewTimeText));
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadSlotsAsync()
    {
        SelectedSlot = null;
        Slots.Clear();
        SlotsLoaded = false;
        OnPropertyChanged(nameof(HasNoSlots));
        if (SelectedDate is not { } date) return;

        await RunAsync(async () =>
        {
            var slots = await _schedule.GetFreeSlotsAsync(Appointment.MasterId, Appointment.ServiceId,
                                                          DateOnly.FromDateTime(date), Appointment.AppointmentId);
            if (SelectedDate != date) return; // пользователь успел выбрать другую дату
            Slots.Clear();
            foreach (var s in slots.Where(s => s != Appointment.StartTime)) Slots.Add(s);
        });
        SlotsLoaded = true;
        OnPropertyChanged(nameof(HasNoSlots));
    }

    private bool CanConfirm() => SelectedSlot is not null;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        var user = _session.CurrentUser;
        if (user is null || SelectedSlot is null) return;

        Result<AppointmentDto>? result = null;
        if (!await RunAsync(async () => result = await _booking.RescheduleAsync(Appointment.AppointmentId, user.UserId, SelectedSlot.Value)))
            return;
        if (result is null || !Report(result, "Запись перенесена.")) return;
        Close(true);
    }
}

/// <summary>Форматирование для ViewModel'ей и конвертеров.</summary>
public static class Formatters
{
    /// <summary>90 → «1 ч 30 мин».</summary>
    public static string DurationText(int minutes)
    {
        if (minutes < 60) return $"{minutes} мин";
        var h = minutes / 60;
        var m = minutes % 60;
        return m == 0 ? $"{h} ч" : $"{h} ч {m} мин";
    }

    public static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];
}
