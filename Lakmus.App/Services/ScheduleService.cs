using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.App.Services;

public class ScheduleService : IScheduleService
{
    private readonly IDbContextFactory<LakmusDbContext> _factory;
    private readonly TimeProvider _time;

    public ScheduleService(IDbContextFactory<LakmusDbContext> factory, TimeProvider time)
    {
        _factory = factory;
        _time = time;
    }

    public async Task<IReadOnlyList<DateTime>> GetFreeSlotsAsync(int masterId, int serviceId, DateOnly date, int? excludeAppointmentId = null)
    {
        await using var db = await _factory.CreateDbContextAsync();

        var service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceId == serviceId);
        if (service is null || !service.IsActive) return Array.Empty<DateTime>();

        var offers = await db.MasterServices.AnyAsync(ms => ms.MasterId == masterId && ms.ServiceId == serviceId);
        if (!offers) return Array.Empty<DateTime>();

        var masterActive = await db.Masters.AnyAsync(m => m.MasterId == masterId && m.User.IsActive);
        if (!masterActive) return Array.Empty<DateTime>();

        var shift = await db.WorkShifts.AsNoTracking()
            .FirstOrDefaultAsync(w => w.MasterId == masterId && w.WorkDate == date);
        return await SlotRules.FreeAsync(db, shift, masterId, service.DurationMinutes, date, _time.LocalNow(), excludeAppointmentId);
    }

    public async Task<IReadOnlyList<MasterDto>> GetMastersForServiceAsync(int serviceId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var masters = await db.Masters.AsNoTracking()
            .Include(m => m.User).Include(m => m.MasterServices)
            .Where(m => m.User.IsActive && m.MasterServices.Any(ms => ms.ServiceId == serviceId))
            .OrderBy(m => m.User.FullName)
            .ToListAsync();
        return masters.Select(Mapping.ToDto).ToList();
    }

    public async Task<IReadOnlyList<ShiftDto>> GetShiftsAsync(DateOnly from, DateOnly to, int? masterId = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.WorkShifts.AsNoTracking()
            .Where(w => w.WorkDate >= from && w.WorkDate <= to && (masterId == null || w.MasterId == masterId))
            .OrderBy(w => w.WorkDate).ThenBy(w => w.Master.User.FullName).ThenBy(w => w.StartTime)
            .Select(w => new ShiftDto(w.WorkShiftId, w.MasterId, w.Master.User.FullName, w.WorkDate, w.StartTime, w.EndTime))
            .ToListAsync();
    }

    public async Task<Result> SaveShiftAsync(ShiftDto shift)
    {
        if (shift.StartTime >= shift.EndTime) return Result.Fail("Время начала смены должно быть раньше времени окончания.");

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            await using var tx = await db.BeginSerializableAsync();

            if (!await db.Masters.AnyAsync(m => m.MasterId == shift.MasterId))
                return Result.Fail("Мастер не найден.");

            var duplicate = await db.WorkShifts.AnyAsync(w => w.MasterId == shift.MasterId
                && w.WorkDate == shift.WorkDate && w.WorkShiftId != shift.WorkShiftId);
            if (duplicate) return Result.Fail("У мастера уже есть смена на эту дату.");

            WorkShift entity;
            if (shift.WorkShiftId == 0)
            {
                entity = new WorkShift();
                db.WorkShifts.Add(entity);
            }
            else
            {
                var found = await db.WorkShifts.FirstOrDefaultAsync(w => w.WorkShiftId == shift.WorkShiftId);
                if (found is null) return Result.Fail("Смена не найдена.");
                entity = found;
                await db.LockShiftAsync(entity.WorkShiftId);

                var keysChanged = entity.MasterId != shift.MasterId || entity.WorkDate != shift.WorkDate;
                var appts = await db.Appointments.AsNoTracking()
                    .Where(a => a.WorkShiftId == entity.WorkShiftId)
                    .Select(a => new { a.StartTime, a.Service.DurationMinutes, Cancelled = a.Status.Name == StatusNames.Cancelled })
                    .ToListAsync();
                if (keysChanged && appts.Count > 0)
                    return Result.Fail("Нельзя изменить мастера или дату смены, с которой связаны записи.");

                var from = shift.WorkDate.ToDateTime(shift.StartTime);
                var to = shift.WorkDate.ToDateTime(shift.EndTime);
                if (appts.Any(a => !a.Cancelled && (a.StartTime < from || a.StartTime.AddMinutes(a.DurationMinutes) > to)))
                    return Result.Fail("Нельзя сузить смену: существующие записи выходят за её границы.");
            }

            entity.MasterId = shift.MasterId;
            entity.WorkDate = shift.WorkDate;
            entity.StartTime = shift.StartTime;
            entity.EndTime = shift.EndTime;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> DeleteShiftAsync(int workShiftId)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            await using var tx = await db.BeginSerializableAsync();

            var shift = await db.WorkShifts.FirstOrDefaultAsync(w => w.WorkShiftId == workShiftId);
            if (shift is null) return Result.Fail("Смена не найдена.");
            await db.LockShiftAsync(workShiftId);

            var appts = await db.Appointments.Include(a => a.Status)
                .Where(a => a.WorkShiftId == workShiftId).ToListAsync();
            if (appts.Any(a => a.Status.Name != StatusNames.Cancelled))
                return Result.Fail("На смене есть активные или завершённые записи, удалить её нельзя.");

            // Отменённые записи хранят ссылку на смену (FK) — удаляем их вместе со сменой.
            db.Appointments.RemoveRange(appts);
            db.WorkShifts.Remove(shift);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }
}
