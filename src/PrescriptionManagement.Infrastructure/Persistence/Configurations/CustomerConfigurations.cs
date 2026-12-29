using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrescriptionManagement.Domain.Entities;

namespace PrescriptionManagement.Infrastructure.Persistence.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", t =>
        {
            t.HasCheckConstraint("ck_customers_registration", "registration IN ('active','inactive')");
            t.HasCheckConstraint("ck_customers_identity_version", "identity_version >= 1");
        });

        builder.HasKey(x => x.CustomerId);
        builder.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(300).IsRequired();
        builder.Property(x => x.BirthDate).IsRequired();
        builder.Property(x => x.Registration).HasMaxLength(16).IsRequired();
        builder.Property(x => x.IdentityVersion).HasDefaultValue(1L).IsRequired();
    }
}

public sealed class AllergyConfiguration : IEntityTypeConfiguration<Allergy>
{
    public void Configure(EntityTypeBuilder<Allergy> builder)
    {
        builder.ToTable("allergies");
        builder.HasKey(x => x.AllergyId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
        builder.Property(x => x.Substance).HasMaxLength(160).IsRequired();
        builder.HasIndex(x => x.CustomerId);
    }
}

public sealed class MedicalConditionConfiguration : IEntityTypeConfiguration<MedicalCondition>
{
    public void Configure(EntityTypeBuilder<MedicalCondition> builder)
    {
        builder.ToTable("customer_conditions");
        builder.HasKey(x => x.ConditionId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.HasIndex(x => x.CustomerId);
    }
}

public sealed class PriorMedicationConfiguration : IEntityTypeConfiguration<PriorMedication>
{
    public void Configure(EntityTypeBuilder<PriorMedication> builder)
    {
        builder.ToTable("prior_medications");
        builder.HasKey(x => x.PriorId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
        builder.Property(x => x.MedicineName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.SourceRef).HasMaxLength(128).UseCollation("utf8mb4_0900_bin").IsRequired();
        builder.HasIndex(x => x.SourceRef).IsUnique();
        builder.HasIndex(x => new { x.CustomerId, x.TakenOn, x.PriorId });
    }
}
