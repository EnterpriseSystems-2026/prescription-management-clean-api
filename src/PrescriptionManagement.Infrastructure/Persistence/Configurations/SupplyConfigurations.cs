using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrescriptionManagement.Domain.Entities;

namespace PrescriptionManagement.Infrastructure.Persistence.Configurations;

public sealed class MedicineConfiguration : IEntityTypeConfiguration<Medicine>
{
    public void Configure(EntityTypeBuilder<Medicine> builder)
    {
        builder.ToTable("medicines");
        builder.HasKey(x => x.MedicineId);
        builder.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.DobCheck).IsRequired();
    }
}

public sealed class StockBatchConfiguration : IEntityTypeConfiguration<StockBatch>
{
    public void Configure(EntityTypeBuilder<StockBatch> builder)
    {
        builder.ToTable("stock_batches", t =>
            t.HasCheckConstraint("ck_stock_batches_on_hand", "on_hand >= 0"));

        builder.HasKey(x => x.BatchId);
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId);
        builder.HasOne<Medicine>().WithMany().HasForeignKey(x => x.MedicineId);
        builder.Property(x => x.LotCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExpiresOn).IsRequired();
        builder.Property(x => x.OnHand).IsRequired();

        builder.HasIndex(x => new { x.StoreId, x.MedicineId, x.LotCode }).IsUnique();
        builder.HasIndex(x => new { x.StoreId, x.MedicineId, x.ExpiresOn, x.BatchId });
    }
}

public sealed class PrescriptionRequestConfiguration : IEntityTypeConfiguration<PrescriptionRequest>
{
    public void Configure(EntityTypeBuilder<PrescriptionRequest> builder)
    {
        builder.ToTable("prescription_requests", t =>
        {
            t.HasCheckConstraint("ck_prescription_requests_state",
                "state IN ('draft','pendingId','ready','refused','cancelled','completed')");
            t.HasCheckConstraint("ck_prescription_requests_revision", "revision >= 1");
            t.HasCheckConstraint("ck_prescription_requests_dates", "updated_at >= opened_at");
        });

        builder.HasKey(x => x.RequestId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
        builder.HasOne<StaffAssignment>().WithMany().HasForeignKey(x => x.OpenedBy);
        builder.Property(x => x.State).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Revision).IsConcurrencyToken();

        builder.HasIndex(x => new { x.CustomerId, x.State, x.RequestId });
        builder.HasIndex(x => new { x.OpenedBy, x.State });
    }
}

public sealed class RequestItemConfiguration : IEntityTypeConfiguration<RequestItem>
{
    public void Configure(EntityTypeBuilder<RequestItem> builder)
    {
        builder.ToTable("request_items", t =>
        {
            t.HasCheckConstraint("ck_request_items_units", "units >= 1");
            t.HasCheckConstraint("ck_request_items_usable_after", "usable_after IS NULL OR usable_after >= 0");
        });

        builder.HasKey(x => x.ItemId);
        builder.HasOne<PrescriptionRequest>().WithMany().HasForeignKey(x => x.RequestId);
        builder.HasOne<Medicine>().WithMany().HasForeignKey(x => x.MedicineId);
        builder.Property(x => x.MedicineNameSnapshot).HasMaxLength(150);

        builder.HasIndex(x => new { x.RequestId, x.MedicineId }).IsUnique();
        builder.HasIndex(x => new { x.MedicineId, x.RequestId });
    }
}

public sealed class VerificationConfiguration : IEntityTypeConfiguration<Verification>
{
    public void Configure(EntityTypeBuilder<Verification> builder)
    {
        builder.ToTable("verifications", t =>
        {
            t.HasCheckConstraint("ck_verifications_revision", "revision >= 1");
            t.HasCheckConstraint("ck_verifications_type", "check_type IN ('customerMatch','productDob')");
            t.HasCheckConstraint("ck_verifications_outcome", "outcome IN ('pass','fail','unavailable')");
        });

        builder.HasKey(x => x.EventId);
        builder.HasOne<PrescriptionRequest>().WithMany().HasForeignKey(x => x.RequestId);
        builder.HasOne<StaffAssignment>().WithMany().HasForeignKey(x => x.CheckedBy);

        builder.HasIndex(x => new { x.RequestId, x.Revision, x.CheckType, x.CheckedAt, x.EventId });
    }
}

public sealed class CompletionConfiguration : IEntityTypeConfiguration<Completion>
{
    public void Configure(EntityTypeBuilder<Completion> builder)
    {
        builder.ToTable("completions");
        builder.HasKey(x => x.RequestId);
        builder.HasOne<PrescriptionRequest>().WithOne().HasForeignKey<Completion>(x => x.RequestId);
        builder.HasOne<StaffAssignment>().WithMany().HasForeignKey(x => x.ConfirmedBy);

        builder.HasIndex(x => x.ReceiptRef).IsUnique();
        builder.HasIndex(x => new { x.CompletedAt, x.RequestId });
    }
}

public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements", t =>
            t.HasCheckConstraint("ck_stock_movements_units", "units >= 1"));

        builder.HasKey(x => new { x.ItemId, x.BatchId });
        builder.HasOne<RequestItem>().WithMany().HasForeignKey(x => x.ItemId);
        builder.HasOne<StockBatch>().WithMany().HasForeignKey(x => x.BatchId);

        builder.HasIndex(x => new { x.BatchId, x.ItemId });
    }
}
