using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.App.Services;

public class UserAdminService : IUserAdminService
{
    private readonly IDbContextFactory<LakmusDbContext> _factory;
    private readonly TimeProvider _time;

    public UserAdminService(IDbContextFactory<LakmusDbContext> factory, TimeProvider time)
    {
        _factory = factory;
        _time = time;
    }

    public async Task<IReadOnlyList<ClientSummaryDto>> GetClientsAsync(string? search = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var q = db.Users.AsNoTracking().Where(u => u.Role.Name == RoleNames.Client);

        var text = search?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            var digits = new string(text.Where(c => char.IsDigit(c) || c == '+').ToArray());
            q = digits.Length > 0
                ? q.Where(u => u.FullName.Contains(text) || u.Phone.Contains(digits))
                : q.Where(u => u.FullName.Contains(text));
        }

        return await q.OrderBy(u => u.FullName)
            .Select(u => new ClientSummaryDto(u.UserId, u.FullName, u.Phone, u.IsActive,
                u.ClientAppointments.Count(a => a.Status.Name == StatusNames.Completed),
                u.ClientAppointments.Where(a => a.Status.Name == StatusNames.Completed)
                    .Max(a => (DateTime?)a.StartTime)))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<AppointmentDto>> GetClientHistoryAsync(int clientId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var list = await db.Appointments.AsNoTracking().WithAll()
            .Where(a => a.ClientId == clientId)
            .OrderByDescending(a => a.StartTime)
            .ToListAsync();
        return list.Select(Mapping.ToDto).ToList();
    }

    public async Task<Result> SetUserActiveAsync(int userId, bool isActive)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == userId);
            if (user is null) return Result.Fail("Пользователь не найден.");

            if (!isActive && user.IsActive && user.Role.Name == RoleNames.Admin
                && !await db.Users.AnyAsync(u => u.UserId != userId && u.IsActive && u.Role.Name == RoleNames.Admin))
                return Result.Fail("Нельзя отключить единственного активного администратора.");

            user.IsActive = isActive;
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> ResetPasswordAsync(int userId, string newPassword)
    {
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 6)
            return Result.Fail("Пароль должен содержать не менее 6 символов.");
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var user = await db.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user is null) return Result.Fail("Пользователь не найден.");
            user.PasswordHash = PasswordHasher.Hash(newPassword);
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    /// <summary>
    /// masterId == null — создать (пароль обязателен): User(роль «Мастер») + Master + MasterService одним SaveChanges
    /// (одна транзакция). Иначе — обновить ФИО, телефон, специализацию, услуги; пароль меняется, только если не пуст.
    /// </summary>
    public async Task<Result> SaveMasterAsync(string fullName, string phone, string password, string specialization,
        IReadOnlyList<int> serviceIds, int? masterId = null)
    {
        fullName = (fullName ?? string.Empty).Trim();
        specialization = (specialization ?? string.Empty).Trim();
        var normalized = PhoneNormalizer.Normalize(phone);
        var ids = (serviceIds ?? Array.Empty<int>()).Distinct().ToList();

        if (fullName.Length == 0) return Result.Fail("Укажите ФИО мастера.");
        if (fullName.Length > 100) return Result.Fail("ФИО не должно быть длиннее 100 символов.");
        if (!PhoneNormalizer.IsValid(normalized)) return Result.Fail("Телефон должен быть в формате +7XXXXXXXXXX (10 цифр после +7).");
        if (specialization.Length == 0) return Result.Fail("Укажите специализацию.");
        if (specialization.Length > 100) return Result.Fail("Специализация не должна быть длиннее 100 символов.");
        var passwordGiven = !string.IsNullOrEmpty(password);
        if (masterId is null && !passwordGiven) return Result.Fail("Задайте пароль для нового мастера.");
        if (passwordGiven && password.Length < 6) return Result.Fail("Пароль должен содержать не менее 6 символов.");

        try
        {
            await using var db = await _factory.CreateDbContextAsync();

            if (await db.Services.CountAsync(s => ids.Contains(s.ServiceId)) != ids.Count)
                return Result.Fail("Среди выбранных услуг есть несуществующие.");

            if (masterId is null)
            {
                if (await db.Users.AnyAsync(u => u.Phone == normalized))
                    return Result.Fail("Пользователь с таким телефоном уже существует.");
                var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Name == RoleNames.Master);
                if (role is null) return Result.Fail("В базе данных не найдена роль «Мастер».");

                var user = new User
                {
                    RoleId = role.RoleId,
                    FullName = fullName,
                    Phone = normalized,
                    PasswordHash = PasswordHasher.Hash(password),
                    IsActive = true,
                    CreatedAt = _time.LocalNow()
                };
                var master = new Master { User = user, Specialization = specialization };
                foreach (var id in ids) master.MasterServices.Add(new MasterService { ServiceId = id });
                db.Masters.Add(master);
                await db.SaveChangesAsync();
                return Result.Success();
            }
            else
            {
                var master = await db.Masters.Include(m => m.User).Include(m => m.MasterServices)
                    .FirstOrDefaultAsync(m => m.MasterId == masterId);
                if (master is null) return Result.Fail("Мастер не найден.");
                if (await db.Users.AnyAsync(u => u.Phone == normalized && u.UserId != master.UserId))
                    return Result.Fail("Пользователь с таким телефоном уже существует.");

                await using var tx = await db.BeginSerializableAsync();
                await ApplyUserAsync(db, master, fullName, normalized, passwordGiven ? PasswordHasher.Hash(password) : null);
                master.Specialization = specialization;
                ReplaceServices(db, master, ids);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Result.Success();
            }
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> SetMasterServicesAsync(int masterId, IReadOnlyList<int> serviceIds)
    {
        var ids = (serviceIds ?? Array.Empty<int>()).Distinct().ToList();
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var master = await db.Masters.Include(m => m.MasterServices).FirstOrDefaultAsync(m => m.MasterId == masterId);
            if (master is null) return Result.Fail("Мастер не найден.");
            if (await db.Services.CountAsync(s => ids.Contains(s.ServiceId)) != ids.Count)
                return Result.Fail("Среди выбранных услуг есть несуществующие.");

            ReplaceServices(db, master, ids);
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> UpdateMasterAsync(int masterId, string fullName, string phone, string specialization)
    {
        fullName = (fullName ?? string.Empty).Trim();
        specialization = (specialization ?? string.Empty).Trim();
        var normalized = PhoneNormalizer.Normalize(phone);

        if (fullName.Length == 0) return Result.Fail("Укажите ФИО мастера.");
        if (fullName.Length > 100) return Result.Fail("ФИО не должно быть длиннее 100 символов.");
        if (!PhoneNormalizer.IsValid(normalized)) return Result.Fail("Телефон должен быть в формате +7XXXXXXXXXX (10 цифр после +7).");
        if (specialization.Length == 0) return Result.Fail("Укажите специализацию.");
        if (specialization.Length > 100) return Result.Fail("Специализация не должна быть длиннее 100 символов.");

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var master = await db.Masters.Include(m => m.User).FirstOrDefaultAsync(m => m.MasterId == masterId);
            if (master is null) return Result.Fail("Мастер не найден.");
            if (await db.Users.AnyAsync(u => u.Phone == normalized && u.UserId != master.UserId))
                return Result.Fail("Этот номер уже занят.");

            await using var tx = await db.BeginSerializableAsync();
            await ApplyUserAsync(db, master, fullName, normalized, null);
            master.Specialization = specialization;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> DeleteMasterAsync(int masterId)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            await using var tx = await db.BeginSerializableAsync();

            var master = await db.Masters.Include(m => m.User).FirstOrDefaultAsync(m => m.MasterId == masterId);
            if (master is null) return Result.Fail("Мастер не найден.");

            if (await db.Appointments.AnyAsync(a => a.MasterId == masterId))
                return Result.Fail("У сотрудника есть записи, удалить его нельзя. Отключите сотрудника, чтобы он не принимал новых клиентов.");

            db.WorkShifts.RemoveRange(await db.WorkShifts.Where(w => w.MasterId == masterId).ToListAsync());
            db.MasterServices.RemoveRange(await db.MasterServices.Where(ms => ms.MasterId == masterId).ToListAsync());
            db.Masters.Remove(master);
            db.Users.Remove(master.User);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    /// <summary>
    /// Меняет ФИО/телефон/пароль пользователя-мастера. Phone — альтернативный ключ (UQ_User_Phone), а EF не позволяет
    /// менять ключ у отслеживаемой сущности, поэтому на реляционном провайдере используется ExecuteUpdate
    /// (вызывать внутри транзакции). Нереляционный провайдер (тесты) обновляет сущность обычным способом.
    /// </summary>
    private static async Task ApplyUserAsync(LakmusDbContext db, Master master, string fullName, string phone, string? passwordHash)
    {
        if (db.Database.IsRelational())
        {
            var userId = master.UserId;
            await db.Users.Where(u => u.UserId == userId).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.FullName, fullName)
                .SetProperty(u => u.Phone, phone)
                .SetProperty(u => u.PasswordHash, u => passwordHash ?? u.PasswordHash));
            return;
        }
        master.User.FullName = fullName;
        master.User.Phone = phone;
        if (passwordHash is not null) master.User.PasswordHash = passwordHash;
    }

    private static void ReplaceServices(LakmusDbContext db, Master master, List<int> ids)
    {
        var remove = master.MasterServices.Where(ms => !ids.Contains(ms.ServiceId)).ToList();
        db.MasterServices.RemoveRange(remove);
        var existing = master.MasterServices.Select(ms => ms.ServiceId).ToHashSet();
        foreach (var id in ids.Where(id => !existing.Contains(id)))
            master.MasterServices.Add(new MasterService { MasterId = master.MasterId, ServiceId = id });
    }
}
