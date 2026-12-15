using Lakmus.App.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Lakmus.App.Services;

public static class ServiceRegistration
{
    /// Регистрирует DbContext-фабрику, ISession (singleton) и все сервисы из Contracts.cs.
    public static IServiceCollection AddLakmusServices(this IServiceCollection services)
    {
        services.AddDbContextFactory<LakmusDbContext>(o => o.UseSqlServer(LakmusDbContext.DefaultConnectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISession, Session>();
        services.AddTransient<IAuthService, AuthService>();
        services.AddTransient<ICatalogService, CatalogService>();
        services.AddTransient<IScheduleService, ScheduleService>();
        services.AddTransient<IBookingService, BookingService>();
        services.AddTransient<IUserAdminService, UserAdminService>();
        return services;
    }
}
