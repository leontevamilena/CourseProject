using Lakmus.App.Data;
using Lakmus.App.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lakmus.App.Services;

public class CatalogService : ICatalogService
{
    private readonly IDbContextFactory<LakmusDbContext> _factory;

    public CatalogService(IDbContextFactory<LakmusDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.ServiceCategories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.CategoryId, c.Name))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ServiceDto>> GetServicesAsync(bool activeOnly = true)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Services.AsNoTracking()
            .Where(s => !activeOnly || s.IsActive)
            .OrderBy(s => s.Category.Name).ThenBy(s => s.Name)
            .Select(s => new ServiceDto(s.ServiceId, s.CategoryId, s.Category.Name, s.Name,
                s.Price, s.DurationMinutes, s.IsActive))
            .ToListAsync();
    }

    /// <summary>Все мастера (включая неактивные учётки — они нужны администратору).</summary>
    public async Task<IReadOnlyList<MasterDto>> GetMastersAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var masters = await db.Masters.AsNoTracking()
            .Include(m => m.User).Include(m => m.MasterServices)
            .OrderBy(m => m.User.FullName)
            .ToListAsync();
        return masters.Select(Mapping.ToDto).ToList();
    }

    public async Task<Result> SaveServiceAsync(ServiceDto service)
    {
        var name = (service.Name ?? string.Empty).Trim();
        if (name.Length == 0) return Result.Fail("Укажите название услуги.");
        if (name.Length > 100) return Result.Fail("Название услуги не должно быть длиннее 100 символов.");
        if (service.Price < 0) return Result.Fail("Цена не может быть отрицательной.");
        if (service.Price >= 100_000_000m) return Result.Fail("Цена слишком велика.");
        if (service.DurationMinutes <= 0) return Result.Fail("Длительность должна быть больше нуля.");

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            if (!await db.ServiceCategories.AnyAsync(c => c.CategoryId == service.CategoryId))
                return Result.Fail("Выберите категорию услуги.");

            var lower = name.ToLower();
            var duplicate = await db.Services.AnyAsync(s => s.CategoryId == service.CategoryId
                && s.ServiceId != service.ServiceId && s.Name.ToLower() == lower);
            if (duplicate) return Result.Fail("В этой категории уже есть услуга с таким названием.");

            Service entity;
            if (service.ServiceId == 0)
            {
                entity = new Service();
                db.Services.Add(entity);
            }
            else
            {
                var found = await db.Services.FirstOrDefaultAsync(s => s.ServiceId == service.ServiceId);
                if (found is null) return Result.Fail("Услуга не найдена.");
                entity = found;
            }

            entity.CategoryId = service.CategoryId;
            entity.Name = name;
            entity.Price = Math.Round(service.Price, 2);
            entity.DurationMinutes = service.DurationMinutes;
            entity.IsActive = service.IsActive;
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> SetServiceActiveAsync(int serviceId, bool isActive)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var service = await db.Services.FirstOrDefaultAsync(s => s.ServiceId == serviceId);
            if (service is null) return Result.Fail("Услуга не найдена.");
            service.IsActive = isActive;
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> DeleteServiceAsync(int serviceId)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var service = await db.Services.FirstOrDefaultAsync(s => s.ServiceId == serviceId);
            if (service is null) return Result.Fail("Услуга не найдена.");

            if (await db.Appointments.AnyAsync(a => a.ServiceId == serviceId))
                return Result.Fail("На эту услугу есть записи, удалить её нельзя. Скройте услугу, чтобы она не показывалась клиентам.");

            var links = await db.MasterServices.Where(ms => ms.ServiceId == serviceId).ToListAsync();
            db.MasterServices.RemoveRange(links);
            db.Services.Remove(service);
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> DeleteCategoryAsync(int categoryId)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var category = await db.ServiceCategories.FirstOrDefaultAsync(c => c.CategoryId == categoryId);
            if (category is null) return Result.Fail("Категория не найдена.");

            if (await db.Services.AnyAsync(s => s.CategoryId == categoryId))
                return Result.Fail("В категории есть услуги. Сначала удалите или перенесите их.");

            db.ServiceCategories.Remove(category);
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }

    public async Task<Result> SaveCategoryAsync(CategoryDto category)
    {
        var name = (category.Name ?? string.Empty).Trim();
        if (name.Length == 0) return Result.Fail("Укажите название категории.");
        if (name.Length > 100) return Result.Fail("Название категории не должно быть длиннее 100 символов.");

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var lower = name.ToLower();
            if (await db.ServiceCategories.AnyAsync(c => c.CategoryId != category.CategoryId && c.Name.ToLower() == lower))
                return Result.Fail("Категория с таким названием уже существует.");

            if (category.CategoryId == 0)
            {
                db.ServiceCategories.Add(new ServiceCategory { Name = name });
            }
            else
            {
                var found = await db.ServiceCategories.FirstOrDefaultAsync(c => c.CategoryId == category.CategoryId);
                if (found is null) return Result.Fail("Категория не найдена.");
                found.Name = name;
            }
            await db.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex) when (DbErrors.IsDb(ex))
        {
            return Result.Fail(DbErrors.Describe(ex));
        }
    }
}
