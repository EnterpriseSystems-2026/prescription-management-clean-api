using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Services;
using PrescriptionManagement.Infrastructure.Persistence;
using PrescriptionManagement.Infrastructure.Security;

namespace PrescriptionManagement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<PrescriptionDbContext>(options =>
                options.UseMySQL(connectionString));
        }

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IIdGenerator, CryptoIdGenerator>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ICustomerMatchThrottle, SlidingWindowCustomerMatchThrottle>();

        services.AddScoped<IPrescriptionRepository, EfPrescriptionRepository>();

        // Application services
        services.AddScoped<SessionService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<PrescriptionSupplyService>();
        services.AddScoped<ReportingAndAuditService>();

        return services;
    }
}
