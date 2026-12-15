using Lakmus.App.Data.Entities;
using Lakmus.App.Services;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.Tests;

public class ScheduleTests
{
    private static DateTime At(int h, int m = 0) => Fixture.Day.ToDateTime(new TimeOnly(h, m));

    [Fact]
    public async Task FreeSlots_GridStopsWhereServiceWouldExceedShiftEnd()
    {
        var f = new Fixture();
        var svc = new ScheduleService(f.Factory, f.Time);

        var slots = await svc.GetFreeSlotsAsync(Fixture.MasterId, Fixture.ServiceId, Fixture.Day);

        // Смена 10:00–13:00, услуга 60 мин: последний старт 12:00 (12:30 вышло бы за 13:00).
        Assert.Equal(new[] { At(10), At(10, 30), At(11), At(11, 30), At(12) }, slots);
    }

    [Fact]
    public async Task FreeSlots_ExcludeOverlapWithExistingAppointment()
    {
        var f = new Fixture();
        f.AddAppointment(At(11));   // занято [11:00, 12:00)
        var svc = new ScheduleService(f.Factory, f.Time);

        var slots = await svc.GetFreeSlotsAsync(Fixture.MasterId, Fixture.ServiceId, Fixture.Day);

        // 10:30 пересекается ([10:30,11:30)), 11:30 пересекается; 10:00 и 12:00 касаются границ и свободны.
        Assert.Equal(new[] { At(10), At(12) }, slots);
    }

    [Fact]
    public async Task FreeSlots_CancelledAppointmentFreesSlot()
    {
        var f = new Fixture();
        f.AddAppointment(At(11), statusId: 3);
        var svc = new ScheduleService(f.Factory, f.Time);

        var slots = await svc.GetFreeSlotsAsync(Fixture.MasterId, Fixture.ServiceId, Fixture.Day);

        Assert.Contains(At(11), slots);
        Assert.Equal(5, slots.Count);
    }
}

public class BookingTests
{
    private static DateTime At(int h, int m = 0) => Fixture.Day.ToDateTime(new TimeOnly(h, m));

    [Fact]
    public async Task Create_OnTakenSlot_Fails_OnFreeSlot_SucceedsWithEndTime()
    {
        var f = new Fixture();
        var booking = new BookingService(f.Factory, f.Time);

        var first = await booking.CreateAsync(Fixture.ClientId, Fixture.MasterId, Fixture.ServiceId, At(11));
        Assert.True(first.Ok, first.Error);
        Assert.Equal(At(12), first.Value!.EndTime);
        Assert.Equal("Подтверждена", first.Value.Status);

        // Тот же слот и пересекающийся слот другим клиентом — отказ, двойной записи нет.
        var same = await booking.CreateAsync(Fixture.OtherClientId, Fixture.MasterId, Fixture.ServiceId, At(11));
        var overlap = await booking.CreateAsync(Fixture.OtherClientId, Fixture.MasterId, Fixture.ServiceId, At(11, 30));
        Assert.False(same.Ok);
        Assert.False(overlap.Ok);

        await using var db = f.Factory.CreateDbContext();
        Assert.Equal(1, await db.Appointments.CountAsync());
    }

    [Fact]
    public async Task Reschedule_ExcludesOwnAppointment_AndRespectsOwnership()
    {
        var f = new Fixture();
        var id = f.AddAppointment(At(11));
        var booking = new BookingService(f.Factory, f.Time);

        // Сдвиг на 11:30 пересекается только с самой записью — это допустимо (excludeAppointmentId).
        var moved = await booking.RescheduleAsync(id, Fixture.ClientId, At(11, 30));
        Assert.True(moved.Ok, moved.Error);
        Assert.Equal(At(11, 30), moved.Value!.StartTime);

        // Чужой клиент переносить не может, админ — может.
        Assert.False((await booking.RescheduleAsync(id, Fixture.OtherClientId, At(10))).Ok);
        Assert.True((await booking.RescheduleAsync(id, Fixture.AdminId, At(10))).Ok);
    }
}

public class PasswordHasherTests
{
    [Fact]
    public void Hash_RoundTrip_AndWrongPasswordRejected()
    {
        var hash = PasswordHasher.Hash("Secret123");

        Assert.StartsWith("v1.100000.", hash);
        Assert.True(PasswordHasher.Verify("Secret123", hash));
        Assert.False(PasswordHasher.Verify("secret123", hash));
        Assert.NotEqual(hash, PasswordHasher.Hash("Secret123")); // соль случайна
    }

    [Fact]
    public void Verify_AcceptsHashStoredInSeedDatabase()
    {
        const string adminHash = "v1.100000.i5AaoTvZOr3mjZE6rYRbcQ==.hGqVZIRb+twM+eNwU/OtAEUjedcjx206Bk881cNgSiY=";

        Assert.True(PasswordHasher.Verify("Lakmus2026!", adminHash));
        Assert.False(PasswordHasher.Verify("wrong", adminHash));
        Assert.False(PasswordHasher.Verify("Lakmus2026!", "garbage"));
    }
}

public class AuthTests
{
    [Fact]
    public async Task Register_DuplicatePhone_FailsEvenWithDifferentFormatting()
    {
        var f = new Fixture();
        var auth = new AuthService(f.Factory, f.Time);

        // +79990000011 уже есть у «Клиент Первый»; 8 (999) 000-00-11 нормализуется в тот же номер.
        var dup = await auth.RegisterAsync("Новая Клиентка", "8 (999) 000-00-11", "secret1");
        Assert.False(dup.Ok);

        var ok = await auth.RegisterAsync("Новая Клиентка", "8 (999) 111-22-33", "secret1");
        Assert.True(ok.Ok, ok.Error);
        Assert.Equal("+79991112233", ok.Value!.Phone);
        Assert.Equal("Клиент", ok.Value.Role);
    }
}

public class CatalogDeleteTests
{
    [Fact]
    public async Task DeleteService_WithAppointment_Fails_AndServiceRemains()
    {
        var f = new Fixture();
        f.AddAppointment(Fixture.Day.ToDateTime(new TimeOnly(11, 0)), statusId: 3);   // даже отменённая запись блокирует
        var catalog = new CatalogService(f.Factory);

        var r = await catalog.DeleteServiceAsync(Fixture.ServiceId);

        Assert.False(r.Ok);
        await using var db = f.Factory.CreateDbContext();
        Assert.True(await db.Services.AnyAsync(s => s.ServiceId == Fixture.ServiceId));
        Assert.True(await db.MasterServices.AnyAsync(ms => ms.ServiceId == Fixture.ServiceId));
    }

    [Fact]
    public async Task DeleteService_WithoutAppointments_RemovesServiceAndMasterLinks()
    {
        var f = new Fixture();
        var catalog = new CatalogService(f.Factory);

        var r = await catalog.DeleteServiceAsync(Fixture.ServiceId);

        Assert.True(r.Ok, r.Error);
        await using var db = f.Factory.CreateDbContext();
        Assert.False(await db.Services.AnyAsync());
        Assert.False(await db.MasterServices.AnyAsync());
    }

    [Fact]
    public async Task DeleteCategory_WithServices_Fails_EmptyCategory_Deleted()
    {
        var f = new Fixture();
        var catalog = new CatalogService(f.Factory);

        var busy = await catalog.DeleteCategoryAsync(1);
        Assert.False(busy.Ok);

        await catalog.DeleteServiceAsync(Fixture.ServiceId);
        var empty = await catalog.DeleteCategoryAsync(1);
        Assert.True(empty.Ok, empty.Error);
        await using var db = f.Factory.CreateDbContext();
        Assert.False(await db.ServiceCategories.AnyAsync());
    }
}

public class ShiftDeleteTests
{
    [Fact]
    public async Task DeleteShift_WithOnlyCancelledAppointments_RemovesShiftAndAppointments()
    {
        var f = new Fixture();
        f.AddAppointment(Fixture.Day.ToDateTime(new TimeOnly(11, 0)), statusId: 3);
        var svc = new ScheduleService(f.Factory, f.Time);

        var r = await svc.DeleteShiftAsync(Fixture.ShiftId);

        Assert.True(r.Ok, r.Error);
        await using var db = f.Factory.CreateDbContext();
        Assert.False(await db.WorkShifts.AnyAsync());
        Assert.False(await db.Appointments.AnyAsync());
    }

    [Fact]
    public async Task DeleteShift_WithConfirmedAppointment_Fails_AndNothingDeleted()
    {
        var f = new Fixture();
        f.AddAppointment(Fixture.Day.ToDateTime(new TimeOnly(10, 0)), statusId: 3);
        f.AddAppointment(Fixture.Day.ToDateTime(new TimeOnly(11, 0)), statusId: 1);
        var svc = new ScheduleService(f.Factory, f.Time);

        var r = await svc.DeleteShiftAsync(Fixture.ShiftId);

        Assert.False(r.Ok);
        await using var db = f.Factory.CreateDbContext();
        Assert.True(await db.WorkShifts.AnyAsync());
        Assert.Equal(2, await db.Appointments.CountAsync());
    }
}

public class MasterAdminTests
{
    [Fact]
    public async Task UpdateMaster_PhoneTaken_Fails_ValidData_Updates()
    {
        var f = new Fixture();
        var svc = new UserAdminService(f.Factory, f.Time);

        var taken = await svc.UpdateMasterAsync(Fixture.MasterId, "Новое Имя", "+79990000011", "Колорист");
        Assert.False(taken.Ok);
        Assert.Equal("Этот номер уже занят.", taken.Error);

        var ok = await svc.UpdateMasterAsync(Fixture.MasterId, "  Новое Имя ", "8 (999) 111-22-33", " Колорист ");
        Assert.True(ok.Ok, ok.Error);
        await using var db = f.Factory.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.UserId == Fixture.MasterUserId);
        Assert.Equal("Новое Имя", user.FullName);
        Assert.Equal("+79991112233", user.Phone);
        Assert.Equal("Колорист", (await db.Masters.SingleAsync()).Specialization);
    }

    [Fact]
    public async Task DeleteMaster_WithAppointments_Fails_WithoutThem_RemovesMasterUserAndShifts()
    {
        var f = new Fixture();
        var svc = new UserAdminService(f.Factory, f.Time);
        var apptId = f.AddAppointment(Fixture.Day.ToDateTime(new TimeOnly(11, 0)), statusId: 3);

        var busy = await svc.DeleteMasterAsync(Fixture.MasterId);
        Assert.False(busy.Ok);
        await using (var db1 = f.Factory.CreateDbContext())
            Assert.True(await db1.Masters.AnyAsync());

        await using (var db2 = f.Factory.CreateDbContext())
        {
            db2.Appointments.Remove(await db2.Appointments.SingleAsync(a => a.AppointmentId == apptId));
            await db2.SaveChangesAsync();
        }

        var r = await svc.DeleteMasterAsync(Fixture.MasterId);

        Assert.True(r.Ok, r.Error);
        await using var db = f.Factory.CreateDbContext();
        Assert.False(await db.Masters.AnyAsync());
        Assert.False(await db.Users.AnyAsync(u => u.UserId == Fixture.MasterUserId));
        Assert.False(await db.WorkShifts.AnyAsync());
        Assert.False(await db.MasterServices.AnyAsync());
    }
}
