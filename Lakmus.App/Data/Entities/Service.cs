namespace Lakmus.App.Data.Entities;

/// <summary>Услуга салона (таблица Service).</summary>
public class Service
{
    public int ServiceId { get; set; }

    public int CategoryId { get; set; }

    public string Name { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    public bool IsActive { get; set; } = true;

    public ServiceCategory Category { get; set; } = null!;

    public ICollection<MasterService> MasterServices { get; set; } = new List<MasterService>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
