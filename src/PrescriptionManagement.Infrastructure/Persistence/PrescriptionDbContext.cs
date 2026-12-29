using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PrescriptionManagement.Domain.Entities;

namespace PrescriptionManagement.Infrastructure.Persistence;

public sealed class DateOnlyToDateTimeConverter()
    : ValueConverter<DateOnly, DateTime>(
        d => d.ToDateTime(TimeOnly.MinValue),
        dt => DateOnly.FromDateTime(dt));

public sealed class PrescriptionDbContext(DbContextOptions<PrescriptionDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateOnly>()
            .HaveConversion<DateOnlyToDateTimeConverter>()
            .HaveColumnType("date");
    }
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<StaffAccount> StaffAccounts => Set<StaffAccount>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StaffAssignment> StaffAssignments => Set<StaffAssignment>();
    public DbSet<OrganisationGrant> OrganisationGrants => Set<OrganisationGrant>();
    public DbSet<StaffSession> StaffSessions => Set<StaffSession>();
    public DbSet<SessionAssignment> SessionAssignments => Set<SessionAssignment>();
    public DbSet<SessionEncounter> SessionEncounters => Set<SessionEncounter>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Allergy> Allergies => Set<Allergy>();
    public DbSet<MedicalCondition> CustomerConditions => Set<MedicalCondition>();
    public DbSet<PriorMedication> PriorMedications => Set<PriorMedication>();

    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<StockBatch> StockBatches => Set<StockBatch>();
    public DbSet<PrescriptionRequest> PrescriptionRequests => Set<PrescriptionRequest>();
    public DbSet<RequestItem> RequestItems => Set<RequestItem>();
    public DbSet<Verification> Verifications => Set<Verification>();
    public DbSet<Completion> Completions => Set<Completion>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PrescriptionDbContext).Assembly);
        ApplyDatabaseConventions(modelBuilder);
    }

    private static void ApplyDatabaseConventions(ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName()!;
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));

                if (property.ClrType == typeof(string) &&
                    property.GetMaxLength() is null &&
                    property.Name != nameof(AuditEvent.ScopeSnapshot))
                {
                    property.SetMaxLength(64);
                    property.SetCollation("utf8mb4_0900_bin");
                }

                var underlying = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (underlying == typeof(DateTime))
                {
                    property.SetColumnType("datetime(6)");
                }
            }

            foreach (var key in entity.GetKeys())
            {
                if (key.IsPrimaryKey())
                {
                    key.SetName($"pk_{table}");
                }
                else if (key.GetName() is null || !key.GetName()!.StartsWith("uq_", StringComparison.Ordinal))
                {
                    key.SetName($"uq_{table}_{string.Join("_", key.Properties.Select(p => ToSnakeCase(p.Name)))}");
                }
            }

            foreach (var index in entity.GetIndexes())
            {
                if (index.FindAnnotation(RelationalAnnotationNames.Name) is null)
                {
                    var prefix = index.IsUnique ? "uq_" : "ix_";
                    var name = $"{prefix}{table}_{string.Join("_", index.Properties.Select(p => ToSnakeCase(p.Name)))}";
                    index.SetDatabaseName(name.Length <= 64 ? name : name[..64]);
                }
            }

            foreach (var fk in entity.GetForeignKeys())
            {
                if (fk.PrincipalEntityType.ClrType != typeof(StaffSession))
                {
                    fk.DeleteBehavior = DeleteBehavior.Restrict;
                }

                var fkName = $"fk_{table}_{fk.PrincipalEntityType.GetTableName()}";
                if (fk.GetConstraintName() is null || !fk.GetConstraintName()!.StartsWith("fk_", StringComparison.Ordinal))
                {
                    fk.SetConstraintName(fkName.Length <= 64 ? fkName : fkName[..64]);
                }
            }
        }
    }

    private static string ToSnakeCase(string name) =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(name);
}
