using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PrescriptionManagement.Infrastructure.Persistence;

/// <summary>
/// Design-time factory for generating EF Core migrations targeting MySQL 8.4 (separate schema pms_v2_dev).
/// Never hardcodes production credentials; override via PMS_MIGRATION_CONNECTION if needed.
/// </summary>
public sealed class PrescriptionDesignTimeFactory : IDesignTimeDbContextFactory<PrescriptionDbContext>
{
    public PrescriptionDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("PMS_MIGRATION_CONNECTION")
            ?? "Server=127.0.0.1;Port=3306;Database=pms_v2_dev;User ID=pms_migrate;Password=design-time-only;SslMode=Required;";

        var optionsBuilder = new DbContextOptionsBuilder<PrescriptionDbContext>();
        optionsBuilder.UseMySQL(connectionString);
        return new PrescriptionDbContext(optionsBuilder.Options);
    }
}
