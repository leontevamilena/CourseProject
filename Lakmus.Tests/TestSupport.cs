using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lakmus.Tests;

/// <summary>Фиксированное «сейчас» (локальное время = UTC).</summary>
public sealed class FakeTime : TimeProvider
{
    private readonly DateTimeOffset _now;
    public FakeTime(DateTime localNow) => _now = new DateTimeOffset(localNow, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

public sealed class TestDbFactory : IDbContextFactory<LakmusDbContext>
{
    private readonly DbContextOptions<LakmusDbContext> _options;

    public TestDbFactory()
    {
        _options = new DbContextOptionsBuilder<LakmusDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    public LakmusDbContext CreateDbContext() => new TestDbContext(_options);
}

/// <summary>
/// Phone — альтернативный ключ, и EF не даёт менять его у отслеживаемой сущности. Боевой код на SQL Server
/// обходит это через ExecuteUpdate (InMemory его не поддерживает), поэтому в тестовой модели ключ заменён на обычное свойство.
/// </summary>
public sealed class TestDbContext : LakmusDbContext
{
    public TestDbContext(DbContextOptions<LakmusDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var user = modelBuilder.Entity<User>().Metadata;
        var key = user.GetKeys().First(k => k.Properties.Count == 1 && k.Properties[0].Name == nameof(User.Phone));
        user.RemoveKey(key);
    }
}

/// <summary>
/// Данные: «сейчас» 2026-11-20 08:00; у мастера смена 2026-11-21 10:00–13:00;
/// услуга «Стрижка» 60 минут (Id 1), активная, мастер её оказывает.
/// </summary>
public sealed class Fixture
{
    public static readonly DateTime Now = new(2026, 11, 20, 8, 0, 0);
    public static readonly DateOnly Day = new(2026, 11, 21);

    public TestDbFactory Factory { get; } = new();
    public FakeTime Time { get; } = new(Now);

    public const int ClientId = 1, OtherClientId = 2, MasterUserId = 3, AdminId = 4, MasterId = 1, ServiceId = 1, ShiftId = 1;

    public Fixture()
    {
        using var db = Factory.CreateDbContext();
        db.Roles.AddRange(new Role { RoleId = 1, Name = "Клиент" }, new Role { RoleId = 2, Name = "Мастер" },
            new Role { RoleId = 3, Name = "Администратор" });
        db.AppointmentStatuses.AddRange(new AppointmentStatus { StatusId = 1, Name = "Подтверждена" },
            new AppointmentStatus { StatusId = 2, Name = "Завершена" }, new AppointmentStatus { StatusId = 3, Name = "Отменена" });
        db.Users.AddRange(
            new User { UserId = ClientId, RoleId = 1, FullName = "Клиент Первый", Phone = "+79990000011", PasswordHash = "x" },
            new User { UserId = OtherClientId, RoleId = 1, FullName = "Клиент Второй", Phone = "+79990000012", PasswordHash = "x" },
            new User { UserId = MasterUserId, RoleId = 2, FullName = "Мастер", Phone = "+79990000001", PasswordHash = "x" },
            new User { UserId = AdminId, RoleId = 3, FullName = "Админ", Phone = "+79990000000", PasswordHash = "x" });
        db.ServiceCategories.Add(new ServiceCategory { CategoryId = 1, Name = "Волосы" });
        db.Services.Add(new Service { ServiceId = ServiceId, CategoryId = 1, Name = "Стрижка", Price = 1500, DurationMinutes = 60, IsActive = true });
        db.Masters.Add(new Master { MasterId = MasterId, UserId = MasterUserId, Specialization = "Стилист" });
        db.MasterServices.Add(new MasterService { MasterId = MasterId, ServiceId = ServiceId });
        db.WorkShifts.Add(new WorkShift { WorkShiftId = ShiftId, MasterId = MasterId, WorkDate = Day,
            StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(13, 0) });
        db.SaveChanges();
    }

    /// <summary>Добавляет запись на услугу (60 мин) в смену дня; statusId: 1 — подтверждена, 3 — отменена.</summary>
    public int AddAppointment(DateTime start, int statusId = 1, int clientId = ClientId)
    {
        using var db = Factory.CreateDbContext();
        var a = new Appointment { ClientId = clientId, MasterId = MasterId, ServiceId = ServiceId, StatusId = statusId,
            StartTime = start, CreatedAt = Now, WorkShiftId = ShiftId };
        db.Appointments.Add(a);
        db.SaveChanges();
        return a.AppointmentId;
    }
}
