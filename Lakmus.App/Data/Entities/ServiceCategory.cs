namespace Lakmus.App.Data.Entities;

/// <summary>Категория услуг (таблица ServiceCategory).</summary>
public class ServiceCategory
{
    public int CategoryId { get; set; }

    public string Name { get; set; } = string.Empty;

    public ICollection<Service> Services { get; set; } = new List<Service>();
}
