using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lakmus.App.Services;

namespace Lakmus.App.ViewModels.Shared;

public sealed record HourLabel(string Text, double Height);

public sealed class ScheduleBlock
{
    public required AppointmentDto Appointment { get; init; }
    public required Thickness Margin { get; init; }
    public required double Height { get; init; }
    public string TimeText => $"{Appointment.StartTime:HH:mm}–{Appointment.EndTime:HH:mm}";
    public string Title => Appointment.ClientName;
    public string Subtitle => Appointment.ServiceName;
    public string Status => Appointment.Status;
    public bool IsCompact => Height < 56;
    public string Tooltip => $"{TimeText} · {Appointment.ClientName}\n{Appointment.ServiceName} · {Appointment.MasterName}\n{Appointment.Status}";
}

public sealed class ScheduleColumn
{
    public required int MasterId { get; init; }
    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required ObservableCollection<ScheduleBlock> Blocks { get; init; }
    public bool HasShift { get; init; }
    public Thickness ShiftMargin { get; init; }
    public double ShiftHeight { get; init; }
    public string ShiftText { get; init; } = "Выходной";
}

/// <summary>Сетка расписания «время × мастера» (обзор администратора, календарь, график мастера).</summary>
public sealed partial class ScheduleBoardViewModel : ObservableObject
{
    public const double HourHeight = 64;

    public ObservableCollection<HourLabel> Hours { get; } = new();
    public ObservableCollection<ScheduleColumn> Columns { get; } = new();

    [ObservableProperty] private double _totalHeight;
    [ObservableProperty] private bool _showNow;
    [ObservableProperty] private Thickness _nowMargin;
    [ObservableProperty] private string _nowText = string.Empty;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private AppointmentDto? _selected;

    /// <summary>Вызывается при клике по записи.</summary>
    public Action<AppointmentDto>? SelectionChanged { get; set; }

    [RelayCommand]
    private void Select(ScheduleBlock? block)
    {
        if (block is null) return;
        Selected = block.Appointment;
        SelectionChanged?.Invoke(block.Appointment);
    }

    public sealed record MasterInfo(int MasterId, string Name, string Subtitle);

    public void Build(DateOnly date, IEnumerable<MasterInfo> masters, IEnumerable<ShiftDto> shifts,
                      IEnumerable<AppointmentDto> appointments, bool includeCancelled = false)
    {
        var shiftList = shifts.Where(s => s.WorkDate == date).ToList();
        var apps = appointments
            .Where(a => DateOnly.FromDateTime(a.StartTime) == date)
            .Where(a => includeCancelled || a.Status != StatusNames.Cancelled)
            .ToList();

        var startHour = 8;
        var endHour = 21;
        foreach (var s in shiftList)
        {
            startHour = Math.Min(startHour, s.StartTime.Hour);
            endHour = Math.Max(endHour, s.EndTime.Minute > 0 ? s.EndTime.Hour + 1 : s.EndTime.Hour);
        }
        foreach (var a in apps)
        {
            startHour = Math.Min(startHour, a.StartTime.Hour);
            endHour = Math.Max(endHour, a.EndTime.Minute > 0 ? a.EndTime.Hour + 1 : a.EndTime.Hour);
        }
        endHour = Math.Min(endHour, 24);

        Hours.Clear();
        for (var h = startHour; h < endHour; h++)
            Hours.Add(new HourLabel($"{h:00}:00", HourHeight));
        TotalHeight = (endHour - startHour) * HourHeight;

        double Offset(TimeSpan t) => (t.TotalHours - startHour) * HourHeight;

        Columns.Clear();
        foreach (var m in masters)
        {
            var shift = shiftList.FirstOrDefault(s => s.MasterId == m.MasterId);
            var blocks = new ObservableCollection<ScheduleBlock>(
                apps.Where(a => a.MasterId == m.MasterId)
                    .OrderBy(a => a.StartTime)
                    .Select(a =>
                    {
                        var top = Offset(a.StartTime.TimeOfDay);
                        var height = Math.Max(26, (a.EndTime - a.StartTime).TotalHours * HourHeight - 3);
                        return new ScheduleBlock
                        {
                            Appointment = a,
                            Margin = new Thickness(4, top + 1, 4, 0),
                            Height = height
                        };
                    }));

            var column = new ScheduleColumn
            {
                MasterId = m.MasterId,
                Name = m.Name,
                Subtitle = m.Subtitle,
                Blocks = blocks,
                HasShift = shift is not null,
                ShiftMargin = shift is null ? new Thickness(0) : new Thickness(0, Offset(shift.StartTime.ToTimeSpan()), 0, 0),
                ShiftHeight = shift is null ? 0 : (shift.EndTime - shift.StartTime).TotalHours * HourHeight,
                ShiftText = shift is null ? "Выходной" : $"{shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}"
            };
            Columns.Add(column);
        }

        IsEmpty = Columns.Count == 0;

        var now = DateTime.Now;
        ShowNow = DateOnly.FromDateTime(now) == date && now.Hour >= startHour && now.Hour < endHour;
        NowMargin = new Thickness(0, Offset(now.TimeOfDay), 0, 0);
        NowText = now.ToString("HH:mm");
    }
}
