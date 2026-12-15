namespace Lakmus.App.Data.Entities;

/// <summary>Пользователь системы (таблица User). Клиент, мастер или администратор.</summary>
public class User
{
    public int UserId { get; set; }

    public int RoleId { get; set; }

    public string FullName { get; set; } = string.Empty;

    /// <summary>Телефон в формате +7XXXXXXXXXX.</summary>
    public string Phone { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public Role Role { get; set; } = null!;

    /// <summary>Профиль мастера (если пользователь — мастер).</summary>
    public Master? Master { get; set; }

    /// <summary>Записи, где пользователь выступает клиентом.</summary>
    public ICollection<Appointment> ClientAppointments { get; set; } = new List<Appointment>();
}
