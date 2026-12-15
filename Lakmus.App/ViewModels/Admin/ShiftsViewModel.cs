using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;
using Lakmus.App.ViewModels.Shared;

namespace Lakmus.App.ViewModels.Admin;

public sealed record DayHeader(DateOnly Date, string DayName, string DayNumber, bool IsToday, bool IsWeekend);

public sealed class ShiftCell
{
    public required MasterDto Master { get; init; }
    public required DateOnly Date { get; init; }
    public ShiftDto? Shift { get; init; }
    /// <summary>Отменённые записи мастера в этот день (удаляются вместе со сменой).</summary>
    public int CancelledCount { get; init; }
    public bool HasShift => Shift is not null;
    public bool IsPast => Date < DateOnly.FromDateTime(DateTime.Today);
    public bool IsToday => Date == DateOnly.FromDateTime(DateTime.Today);
    public string StartText => Shift is null ? string.Empty : Shift.StartTime.ToString("HH:mm");
    public string EndText => Shift is null ? string.Empty : Shift.EndTime.ToString("HH:mm");
    public string Tooltip => Shift is null
        ? $"{Master.FullName}, {Date:d MMMM} — выходной. Нажмите, чтобы назначить смену."
        : $"{Master.FullName}, {Date:d MMMM}: {StartText}–{EndText}. Нажмите, чтобы изменить.";
}

public sealed class ShiftRow
{
    public required MasterDto Master { get; init; }
    public required IReadOnlyList<ShiftCell> Cells { get; init; }
    public bool IsHighlighted { get; init; }
    public string FullName => Master.FullName;
    public string Specialization => Master.Specialization;
    public string HoursText { get; init; } = string.Empty;
}

/// <summary>График смен мастеров на 2 недели.</summary>
public sealed partial class ShiftsViewModel : ViewModelBase
{
    private const int Days = 14;
    private readonly ICatalogService _catalog;
    private readonly IScheduleService _schedule;
    private readonly IBookingService _booking;
    private int? _highlightMasterId;

    public ShiftsViewModel(ICatalogService catalog, IScheduleService schedule, IBookingService booking, IDialogService dialogs) : base(dialogs)
    {
        _catalog = catalog;
        _schedule = schedule;
        _booking = booking;
        _periodStart = Monday(DateOnly.FromDateTime(DateTime.Today));
    }

    public override string Title => "Смены";

    public ObservableCollection<DayHeader> Headers { get; } = new();
    public ObservableCollection<ShiftRow> Rows { get; } = new();

    [ObservableProperty] private DateOnly _periodStart;
    [ObservableProperty] private string _periodText = string.Empty;
    [ObservableProperty] private bool _isEmpty;

    private static DateOnly Monday(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    public override Task OnNavigatedToAsync(object? parameter)
    {
        _highlightMasterId = parameter as int?;
        return LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        var end = PeriodStart.AddDays(Days - 1);
        PeriodText = $"{PeriodStart:d MMMM} — {end:d MMMM yyyy}";
        var masters = await _catalog.GetMastersAsync();
        var shifts = await _schedule.GetShiftsAsync(PeriodStart, end);
        var cancelled = (await _booking.GetAllAsync(PeriodStart, end))
            .Where(a => a.Status == StatusNames.Cancelled)
            .GroupBy(a => (a.MasterId, Date: DateOnly.FromDateTime(a.StartTime)))
            .ToDictionary(g => g.Key, g => g.Count());

        var today = DateOnly.FromDateTime(DateTime.Today);
        Headers.Clear();
        for (var i = 0; i < Days; i++)
        {
            var d = PeriodStart.AddDays(i);
            Headers.Add(new DayHeader(d, d.ToString("ddd"), d.ToString("d MMM").Replace(".", ""), d == today,
                                      d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday));
        }

        Rows.Clear();
        foreach (var m in masters.OrderBy(m => m.FullName))
        {
            var own = shifts.Where(s => s.MasterId == m.MasterId).ToList();
            var cells = Enumerable.Range(0, Days).Select(i =>
            {
                var d = PeriodStart.AddDays(i);
                return new ShiftCell
                {
                    Master = m,
                    Date = d,
                    Shift = own.FirstOrDefault(s => s.WorkDate == d),
                    CancelledCount = cancelled.GetValueOrDefault((m.MasterId, d))
                };
            }).ToList();
            var hours = own.Sum(s => (s.EndTime - s.StartTime).TotalHours);
            Rows.Add(new ShiftRow
            {
                Master = m,
                Cells = cells,
                IsHighlighted = m.MasterId == _highlightMasterId,
                HoursText = $"{own.Count} смен · {hours:0.#} ч"
            });
        }
        IsEmpty = Rows.Count == 0;
    });

    [RelayCommand]
    private Task Prev()
    {
        PeriodStart = PeriodStart.AddDays(-7);
        return LoadAsync();
    }

    [RelayCommand]
    private Task Next()
    {
        PeriodStart = PeriodStart.AddDays(7);
        return LoadAsync();
    }

    [RelayCommand]
    private Task Today()
    {
        PeriodStart = Monday(DateOnly.FromDateTime(DateTime.Today));
        return LoadAsync();
    }

    [RelayCommand]
    private async Task EditCell(ShiftCell? cell)
    {
        if (cell is null) return;
        if (cell.IsPast && cell.Shift is null)
        {
            Dialogs.Toast("Нельзя назначить смену на прошедшую дату.", ToastKind.Info);
            return;
        }
        var dialog = new ShiftEditDialogViewModel(Dialogs, _schedule, cell.Master.MasterId, cell.Master.FullName, cell.Date, cell.Shift,
                                                  cancelledCount: cell.CancelledCount);
        if (await Dialogs.ShowAsync(dialog)) await LoadAsync();
    }

    /// <summary>Скопировать смены текущей недели на следующую (по пустым дням).</summary>
    [RelayCommand]
    private async Task CopyWeek()
    {
        if (!await Dialogs.ConfirmAsync("Скопировать неделю?",
                $"Смены с {PeriodStart:d MMMM} по {PeriodStart.AddDays(6):d MMMM} будут скопированы на следующую неделю (только на свободные дни).",
                "Скопировать"))
            return;

        var errors = 0;
        var created = 0;
        await RunAsync(async () =>
        {
            var source = await _schedule.GetShiftsAsync(PeriodStart, PeriodStart.AddDays(6));
            var target = await _schedule.GetShiftsAsync(PeriodStart.AddDays(7), PeriodStart.AddDays(13));
            foreach (var s in source)
            {
                var date = s.WorkDate.AddDays(7);
                if (target.Any(t => t.MasterId == s.MasterId && t.WorkDate == date)) continue;
                var r = await _schedule.SaveShiftAsync(s with { WorkShiftId = 0, WorkDate = date });
                if (r.Ok) created++; else errors++;
            }
        });
        Dialogs.Toast(errors == 0 ? $"Создано смен: {created}." : $"Создано смен: {created}, не удалось: {errors}.",
                      errors == 0 ? ToastKind.Success : ToastKind.Error);
        await LoadAsync();
    }
}
