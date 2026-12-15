namespace Lakmus.App.Data.Entities;

/// <summary>Статус записи (таблица AppointmentStatus): Подтверждена, Завершена, Отменена.</summary>
public class AppointmentStatus
{
    public int StatusId { get; set; }

    public string Name { get; set; } = string.Empty;

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
