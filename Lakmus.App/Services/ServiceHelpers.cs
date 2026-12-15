using System.Data;
using System.Text.RegularExpressions;
using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Lakmus.App.Services;

/// <summary>Преобразование ошибок БД в понятный пользователю текст.</summary>
internal static class DbErrors
{
    public static bool IsDb(Exception ex) => ex is DbUpdateException or SqlException;

    public static string Describe(Exception ex)
    {
        SqlException? sql = null;
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is SqlException s) { sql = s; break; }
        }

        return sql?.Number switch
        {
            1205 => "Данные одновременно изменил другой пользователь. Повторите действие.",
            2601 or 2627 => "Такая запись уже существует.",
            547 => "Операция невозможна: с этими данными связаны другие записи.",
            -1 or 2 or 53 or 233 or 4060 or 18456 => "Не удалось связаться с базой данных.",
            _ => "Ошибка базы данных. Повторите попытку позже."
        };
    }
}

internal static class PhoneNormalizer
{
    private static readonly Regex Valid = new(@"^\+7\d{10}$", RegexOptions.Compiled);

    /// <summary>Убирает пробелы, скобки, дефисы; 8XXXXXXXXXX и 7XXXXXXXXXX → +7XXXXXXXXXX. Результат может быть невалидным — см. IsValid.</summary>
    public static string Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var p = new string(phone.Where(c => !char.IsWhiteSpace(c) && c is not ('(' or ')' or '-')).ToArray());
        if (Regex.IsMatch(p, @"^8\d{10}$")) return "+7" + p[1..];
        if (Regex.IsMatch(p, @"^7\d{10}$")) return "+" + p;
        return p;
    }

    public static bool IsValid(string normalized) => Valid.IsMatch(normalized);
}

internal static class Mapping
{
    public static IQueryable<Appointment> WithAll(this IQueryable<Appointment> q) =>
        q.Include(a => a.Client).Include(a => a.Master).ThenInclude(m => m.User)
         .Include(a => a.Service).Include(a => a.Status);

    public static AppointmentDto ToDto(Appointment a) => new(
        a.AppointmentId, a.ClientId, a.Client.FullName, a.Client.Phone,
        a.MasterId, a.Master.User.FullName, a.ServiceId, a.Service.Name,
        a.Service.Price, a.Service.DurationMinutes, a.Status.Name,
        a.StartTime, a.StartTime.AddMinutes(a.Service.DurationMinutes));

    /// <summary>Пользователь должен быть загружен вместе с Role и Master.</summary>
    public static UserDto ToDto(User u) =>
        new(u.UserId, u.FullName, u.Phone, u.Role.Name, u.IsActive, u.CreatedAt, u.Master?.MasterId);

    /// <summary>Мастер должен быть загружен вместе с User и MasterServices.</summary>
    public static MasterDto ToDto(Master m) =>
        new(m.MasterId, m.UserId, m.User.FullName, m.Specialization,
            m.MasterServices.Select(x => x.ServiceId).OrderBy(x => x).ToList(),
            m.User.Phone, m.User.IsActive);
}

internal static class DbExtensions
{
    /// <summary>Транзакция Serializable (для нереляционных провайдеров, например InMemory в тестах, — обычная).</summary>
    public static Task<IDbContextTransaction> BeginSerializableAsync(this LakmusDbContext db) =>
        db.Database.IsRelational()
            ? db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : db.Database.BeginTransactionAsync();

    /// <summary>Блокирует строку смены (UPDLOCK, HOLDLOCK) до конца транзакции: записи на одну смену выстраиваются в очередь.</summary>
    public static async Task LockShiftAsync(this LakmusDbContext db, int workShiftId)
    {
        if (db.Database.IsSqlServer())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT WorkShiftId FROM WorkShift WITH (UPDLOCK, HOLDLOCK) WHERE WorkShiftId = {workShiftId}");
        }
    }

    public static async Task<int> StatusIdAsync(this LakmusDbContext db, string name) =>
        await db.AppointmentStatuses.Where(s => s.Name == name).Select(s => s.StatusId).FirstOrDefaultAsync();
}

internal static class TimeExtensions
{
    /// <summary>Локальное «сейчас» без долей секунды.</summary>
    public static DateTime LocalNow(this TimeProvider tp)
    {
        var n = tp.GetLocalNow().DateTime;
        return new DateTime(n.Year, n.Month, n.Day, n.Hour, n.Minute, n.Second);
    }
}

/// <summary>Единые правила свободных слотов — используются и для показа, и для проверки при создании/переносе записи.</summary>
internal static class SlotRules
{
    public const int StepMinutes = 30;

    /// <summary>Чистый расчёт: сетка 30 минут от начала смены; слот целиком в смене, не в прошлом, не пересекается с busy.</summary>
    public static IReadOnlyList<DateTime> Compute(DateOnly date, TimeOnly shiftStart, TimeOnly shiftEnd, int durationMinutes,
        DateTime now, IReadOnlyList<(DateTime Start, DateTime End)> busy)
    {
        var result = new List<DateTime>();
        if (durationMinutes <= 0) return result;
        var shiftBegin = date.ToDateTime(shiftStart);
        var shiftFinish = date.ToDateTime(shiftEnd);
        var length = TimeSpan.FromMinutes(durationMinutes);
        for (var s = shiftBegin; s + length <= shiftFinish; s = s.AddMinutes(StepMinutes))
        {
            if (s < now) continue;
            var e = s + length;
            if (busy.Any(b => s < b.End && e > b.Start)) continue;
            result.Add(s);
        }
        return result;
    }

    /// <summary>Неотменённые записи мастера за день (кроме excludeAppointmentId) как интервалы.</summary>
    public static async Task<IReadOnlyList<(DateTime Start, DateTime End)>> LoadBusyAsync(
        LakmusDbContext db, int masterId, DateOnly date, int? excludeAppointmentId)
    {
        var from = date.ToDateTime(TimeOnly.MinValue);
        var to = from.AddDays(1);
        var ex = excludeAppointmentId ?? 0;
        var rows = await db.Appointments.AsNoTracking()
            .Where(a => a.MasterId == masterId && a.StartTime >= from && a.StartTime < to
                        && a.Status.Name != StatusNames.Cancelled && a.AppointmentId != ex)
            .Select(a => new { a.StartTime, a.Service.DurationMinutes })
            .ToListAsync();
        return rows.Select(r => (r.StartTime, r.StartTime.AddMinutes(r.DurationMinutes))).ToList();
    }

    /// <summary>Свободные слоты мастера на дату для заданной длительности (по смене из БД).</summary>
    public static async Task<IReadOnlyList<DateTime>> FreeAsync(LakmusDbContext db, WorkShift? shift, int masterId,
        int durationMinutes, DateOnly date, DateTime now, int? excludeAppointmentId)
    {
        if (shift is null) return Array.Empty<DateTime>();
        var busy = await LoadBusyAsync(db, masterId, date, excludeAppointmentId);
        return Compute(date, shift.StartTime, shift.EndTime, durationMinutes, now, busy);
    }
}
