namespace Lakmus.App.Data.Entities;

/// <summary>Рабочая смена мастера на дату (таблица WorkShift).</summary>
public class WorkShift
{
    public int WorkShiftId { get; set; }

    public int MasterId { get; set; }

    public DateOnly WorkDate { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public Master Master { get; set; } = null!;

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
