namespace Lakmus.App.Data.Entities;

/// <summary>Запись клиента к мастеру на услугу (таблица Appointment).</summary>
public class Appointment
{
    public int AppointmentId { get; set; }

    public int ClientId { get; set; }

    public int MasterId { get; set; }

    public int ServiceId { get; set; }

    public int StatusId { get; set; }

    public DateTime StartTime { get; set; }

    public DateTime CreatedAt { get; set; }

    public int WorkShiftId { get; set; }

    public User Client { get; set; } = null!;

    public Master Master { get; set; } = null!;

    public Service Service { get; set; } = null!;

    public AppointmentStatus Status { get; set; } = null!;

    public WorkShift WorkShift { get; set; } = null!;
}
