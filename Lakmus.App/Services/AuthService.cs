using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.App.Services;

public class AuthService : IAuthService
{
    private const string BadCredentials = "Неверный телефон или пароль";

    private readonly IDbContextFactory<LakmusDbContext> _factory;
    private readonly TimeProvider _time;

    public AuthService(IDbContextFactory<LakmusDbContext> factory, TimeProvider time)
    {
        _factory = factory;
        _time = time;
    }

    public async Task<Result<UserDto>> LoginAsync(string phone, string password)
    {
        try
        {
            var normalized = PhoneNormalizer.Normalize(phone);
            if (!PhoneNormalizer.IsValid(normalized) || string.IsNullOrEmpty(password))
                return Result<UserDto>.Fail(BadCredentials);

            await using var db = await _factory.CreateDbContextAsync();
            var user = await db.Users.AsNoTracking()
                .Include(u => u.Role).Include(u => u.Master)
                .FirstOrDefaultAsync(u => u.Phone == normalized);

            if (user is null || !PasswordHasher.Verify(password, user.PasswordHash))
                return Result<UserDto>.Fail(BadCredentials);
            if (!user.IsActive)
                return Result<UserDto>.Fail("Учётная запись отключена. Обратитесь к администратору.");

            return Result<UserDto>.Success(Mapping.ToDto(user));
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result<UserDto>.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result<UserDto>> RegisterAsync(string fullName, string phone, string password)
    {
        fullName = (fullName ?? string.Empty).Trim();
        if (fullName.Length == 0) return Result<UserDto>.Fail("Укажите ФИО.");
        if (fullName.Length > 100) return Result<UserDto>.Fail("ФИО не должно быть длиннее 100 символов.");
        var normalized = PhoneNormalizer.Normalize(phone);
        if (!PhoneNormalizer.IsValid(normalized))
            return Result<UserDto>.Fail("Телефон должен быть в формате +7XXXXXXXXXX (10 цифр после +7).");
        if (string.IsNullOrEmpty(password) || password.Length < 6)
            return Result<UserDto>.Fail("Пароль должен содержать не менее 6 символов.");

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            if (await db.Users.AnyAsync(u => u.Phone == normalized))
                return Result<UserDto>.Fail("Пользователь с таким телефоном уже зарегистрирован.");

            var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Name == RoleNames.Client);
            if (role is null) return Result<UserDto>.Fail("В базе данных не найдена роль «Клиент».");

            var user = new User
            {
                RoleId = role.RoleId,
                FullName = fullName,
                Phone = normalized,
                PasswordHash = PasswordHasher.Hash(password),
                IsActive = true,
                CreatedAt = _time.LocalNow()
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();

            user.Role = role;
            return Result<UserDto>.Success(Mapping.ToDto(user));
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return Result<UserDto>.Fail("Пользователь с таким телефоном уже зарегистрирован.");
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result<UserDto>.Fail(DbErrors.Describe(ex));
        }
    }
}
