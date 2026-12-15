namespace Lakmus.App.Data.Entities;

/// <summary>Роль пользователя (таблица Role).</summary>
public class Role
{
    public int RoleId { get; set; }

    public string Name { get; set; } = string.Empty;

    public ICollection<User> Users { get; set; } = new List<User>();
}
