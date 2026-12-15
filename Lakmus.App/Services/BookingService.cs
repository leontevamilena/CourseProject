using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.App.Services;

public class BookingService : IBookingService
{
    private const string SlotTaken = "Это время уже занято или недоступно. Выберите другое время.";

    private readonly IDbContextFactory<LakmusDbContext> _factory;
    private readonly TimeProvider _time;

    public BookingService(IDbContextFactory<LakmusDbContext> factory, TimeProvider time)
    {
        _factory = factory;
        _time = time;
    }

    public async Task<Result<AppointmentDto>> CreateAsync(int clientId, int masterId, int serviceId, DateTime start)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            await using var tx = await db.BeginSerializableAsync();
            var now = _time.LocalNow();

            var client = await db.Users.AsNoTracking().Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == clientId);
            if (client is null || client.Role.Name != RoleNames.Client) return Fail("Клиент не найден.");
            if (!client.IsActive) return Fail("Учётная запись клиента отключена.");

            var service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceId == serviceId);
            if (service is null) return Fail("Услуга не найдена.");
            if (!service.IsActive) return Fail("Эта услуга сейчас недоступна для записи.");

            var master = await db.Masters.AsNoTracking().Include(m => m.User).FirstOrDefaultAsync(m => m.MasterId == masterId);
            if (master is null || !master.User.IsActive) return Fail("Мастер не найден или недоступен.");
            if (!await db.MasterServices.AnyAsync(ms => ms.MasterId == masterId && ms.ServiceId == serviceId))
                return Fail("Выбранный мастер не оказывает эту услугу.");

            var statusId = await db.StatusIdAsync(StatusNames.Confirmed);
            if (statusId == 0) return Fail("В базе данных не найден статус «Подтверждена».");

            var place = await CheckPlacementAsync(db, masterId, service.DurationMinutes, start, now, null);
            if (place.Error is not null) return Fail(place.Error);

            var appointment = new Appointment
            {
                ClientId = clientId,
                MasterId = masterId,
                ServiceId = serviceId,
                StatusId = statusId,
                StartTime = start,
                CreatedAt = now,
                WorkShiftId = place.Shift!.WorkShiftId
            };
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return await LoadDtoAsync(appointment.AppointmentId);
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result<AppointmentDto>> RescheduleAsync(int appointmentId, int actingUserId, DateTime newStart)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            await using var tx = await db.BeginSerializableAsync();
            var now = _time.LocalNow();

            var (actor, actorError) = await GetActorAsync(db, actingUserId);
            if (actor is null) return Fail(actorError!);

            var appt = await db.Appointments.Include(a => a.Status).Include(a => a.Service)
                .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId);
            if (appt is null) return Fail("Запись не найдена.");
            if (!CanManage(actor, appt)) return Fail("Нет прав на изменение этой записи.");
            if (appt.Status.Name == StatusNames.Cancelled) return Fail("Отменённую запись перенести нельзя.");
            if (appt.Status.Name == StatusNames.Completed) return Fail("Завершённую запись перенести нельзя.");
            if (appt.StartTime <= now) return Fail("Нельзя перенести запись, которая уже началась или прошла.");

            var place = await CheckPlacementAsync(db, appt.MasterId, appt.Service.DurationMinutes, newStart, now, appt.AppointmentId);
            if (place.Error is not null) return Fail(place.Error);

            appt.StartTime = newStart;
            appt.WorkShiftId = place.Shift!.WorkShiftId;
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return await LoadDtoAsync(appt.AppointmentId);
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> CancelAsync(int appointmentId, int actingUserId)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var now = _time.LocalNow();

            var (actor, actorError) = await GetActorAsync(db, actingUserId);
            if (actor is null) return Result.Fail(actorError!);

            var appt = await db.Appointments.Include(a => a.Status).FirstOrDefaultAsync(a => a.AppointmentId == appointmentId);
            if (appt is null) return Result.Fail("Запись не найдена.");
            if (!CanManage(actor, appt)) return Result.Fail("Нет прав на отмену этой записи.");
            if (appt.Status.Name == StatusNames.Cancelled) return Result.Fail("Запись уже отменена.");
            if (appt.Status.Name == StatusNames.Completed) return Result.Fail("Завершённую запись отменить нельзя.");
            if (appt.StartTime <= now) return Result.Fail("Нельзя отменить запись, которая уже началась или прошла.");

            var statusId = await db.StatusIdAsync(StatusNames.Cancelled);
            if (statusId == 0) return Result.Fail("В базе данных не найден статус «Отменена».");
            appt.StatusId = statusId;
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> CompleteAsync(int appointmentId, int actingUserId)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var now = _time.LocalNow();

            var (actor, actorError) = await GetActorAsync(db, actingUserId);
            if (actor is null) return Result.Fail(actorError!);

            var appt = await db.Appointments.Include(a => a.Status).FirstOrDefaultAsync(a => a.AppointmentId == appointmentId);
            if (appt is null) return Result.Fail("Запись не найдена.");

            var isAdmin = actor.Role.Name == RoleNames.Admin;
            var isOwnerMaster = actor.Role.Name == RoleNames.Master && actor.Master?.MasterId == appt.MasterId;
            if (!isAdmin && !isOwnerMaster) return Result.Fail("Отметить услугу оказанной может только её мастер или администратор.");

            if (appt.Status.Name == StatusNames.Cancelled) return Result.Fail("Запись отменена.");
            if (appt.Status.Name == StatusNames.Completed) return Result.Fail("Запись уже завершена.");
            if (now < appt.StartTime) return Result.Fail("Нельзя отметить услугу оказанной до начала записи.");

            var statusId = await db.StatusIdAsync(StatusNames.Completed);
            if (statusId == 0) return Result.Fail("В базе данных не найден статус «Завершена».");
            appt.StatusId = statusId;
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetForClientAsync(int clientId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var list = await db.Appointments.AsNoTracking().WithAll()
            .Where(a => a.ClientId == clientId)
            .OrderByDescending(a => a.StartTime)
            .ToListAsync();
        return list.Select(Mapping.ToDto).ToList();
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetForMasterAsync(int masterId, DateOnly? date = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var q = db.Appointments.AsNoTracking().WithAll().Where(a => a.MasterId == masterId);
        if (date is { } d)
        {
            var from = d.ToDateTime(TimeOnly.MinValue);
            var to = from.AddDays(1);
            q = q.Where(a => a.StartTime >= from && a.StartTime < to);
        }
        var list = await q.OrderBy(a => a.StartTime).ToListAsync();
        return list.Select(Mapping.ToDto).ToList();
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetAllAsync(DateOnly from, DateOnly to)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.ToDateTime(TimeOnly.MinValue).AddDays(1);
        var list = await db.Appointments.AsNoTracking().WithAll()
            .Where(a => a.StartTime >= start && a.StartTime < end)
            .OrderBy(a => a.StartTime)
            .ToListAsync();
        return list.Select(Mapping.ToDto).ToList();
    }

    // ---------- общие проверки ----------

    private static Result<AppointmentDto> Fail(string error) => Result<AppointmentDto>.Fail(error);

    private static async Task<(User? Actor, string? Error)> GetActorAsync(LakmusDbContext db, int userId)
    {
        var user = await db.Users.AsNoTracking().Include(u => u.Role).Include(u => u.Master)
            .FirstOrDefaultAsync(u => u.UserId == userId);
        if (user is null) return (null, "Пользователь не найден.");
        if (!user.IsActive) return (null, "Учётная запись отключена.");
        return (user, null);
    }

    /// <summary>Управлять записью (перенос/отмена): её клиент или администратор.</summary>
    private static bool CanManage(User actor, Appointment appt) =>
        actor.Role.Name == RoleNames.Admin || (actor.Role.Name == RoleNames.Client && actor.UserId == appt.ClientId);

    /// <summary>
    /// Повторная проверка внутри транзакции: смена мастера на дату существует, строка смены заблокирована,
    /// и start входит в тот же набор свободных слотов, что показывается в GetFreeSlotsAsync.
    /// </summary>
    private static async Task<(WorkShift? Shift, string? Error)> CheckPlacementAsync(LakmusDbContext db, int masterId,
        int durationMinutes, DateTime start, DateTime now, int? excludeAppointmentId)
    {
        if (start < now) return (null, "Нельзя записаться на прошедшее время.");

        var date = DateOnly.FromDateTime(start);
        var shift = await db.WorkShifts.AsNoTracking().FirstOrDefaultAsync(w => w.MasterId == masterId && w.WorkDate == date);
        if (shift is null) return (null, "У мастера нет рабочей смены на выбранную дату.");

        await db.LockShiftAsync(shift.WorkShiftId);

        var free = await SlotRules.FreeAsync(db, shift, masterId, durationMinutes, date, now, excludeAppointmentId);
        if (!free.Contains(start)) return (null, SlotTaken);
        return (shift, null);
    }

    private async Task<Result<AppointmentDto>> LoadDtoAsync(int appointmentId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var a = await db.Appointments.AsNoTracking().WithAll().FirstAsync(x => x.AppointmentId == appointmentId);
        return Result<AppointmentDto>.Success(Mapping.ToDto(a));
    }
}
