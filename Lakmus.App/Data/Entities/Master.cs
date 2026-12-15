namespace Lakmus.App.Data.Entities;

/// <summary>Мастер салона (таблица Master). Связан с пользователем 1:1.</summary>
public class Master
{
    public int MasterId { get; set; }

    public int UserId { get; set; }

    public string Specialization { get; set; } = string.Empty;

    public User User { get; set; } = null!;

    public ICollection<MasterService> MasterServices { get; set; } = new List<MasterService>();

    public ICollection<WorkShift> WorkShifts { get; set; } = new List<WorkShift>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
