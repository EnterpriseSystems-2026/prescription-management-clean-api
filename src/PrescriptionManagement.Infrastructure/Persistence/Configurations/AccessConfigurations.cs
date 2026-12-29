using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrescriptionManagement.Domain.Entities;

namespace PrescriptionManagement.Infrastructure.Persistence.Configurations;

public sealed class StaffConfiguration : IEntityTypeConfiguration<Staff>
{
    public void Configure(EntityTypeBuilder<Staff> builder)
    {
        builder.ToTable("staff");
        builder.HasKey(x => x.StaffId);
        builder.Property(x => x.IdentityRef).HasMaxLength(255).UseCollation("utf8mb4_0900_bin").IsRequired();
        builder.HasIndex(x => x.IdentityRef).IsUnique();
        builder.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
    }
}

public sealed class StaffAccountConfiguration : IEntityTypeConfiguration<StaffAccount>
{
    public void Configure(EntityTypeBuilder<StaffAccount> builder)
    {
        builder.ToTable("staff_accounts");
        builder.HasKey(x => x.IdentityRef);
        builder.Property(x => x.IdentityRef).HasMaxLength(255).UseCollation("utf8mb4_0900_bin").IsRequired();
        builder.Property(x => x.NormalizedUserName).HasMaxLength(128).UseCollation("utf8mb4_0900_bin").IsRequired();
        builder.HasIndex(x => x.NormalizedUserName).IsUnique();
        builder.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
    }
}

public sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("stores");
        builder.HasKey(x => x.StoreId);
        builder.Property(x => x.StoreName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.TimeZone).HasMaxLength(64).IsRequired();
    }
}

public sealed class StaffAssignmentConfiguration : IEntityTypeConfiguration<StaffAssignment>
{
    public void Configure(EntityTypeBuilder<StaffAssignment> builder)
    {
        builder.ToTable("staff_assignments", t =>
        {
            t.HasCheckConstraint("ck_staff_assignments_dates", "active_until IS NULL OR active_until > active_from");
            t.HasCheckConstraint("ck_staff_assignments_role", "role IN ('counter','inventory','manager')");
        });

        builder.HasKey(x => x.AssignmentId);
        builder.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId);
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId);
        builder.HasIndex(x => new { x.StaffId, x.Role, x.StoreId, x.ActiveFrom }).IsUnique();
        builder.HasAlternateKey(x => new { x.AssignmentId, x.StaffId, x.Role });
    }
}

public sealed class OrganisationGrantConfiguration : IEntityTypeConfiguration<OrganisationGrant>
{
    public void Configure(EntityTypeBuilder<OrganisationGrant> builder)
    {
        builder.ToTable("organisation_grants", t =>
            t.HasCheckConstraint("ck_organisation_grants_dates", "active_until IS NULL OR active_until > active_from"));

        builder.HasKey(x => x.GrantId);
        builder.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId);
        builder.HasAlternateKey(x => new { x.GrantId, x.StaffId });
        builder.HasIndex(x => new { x.StaffId, x.ActiveFrom }).IsUnique();
    }
}

public sealed class StaffSessionConfiguration : IEntityTypeConfiguration<StaffSession>
{
    public void Configure(EntityTypeBuilder<StaffSession> builder)
    {
        builder.ToTable("staff_sessions", t =>
        {
            t.HasCheckConstraint("ck_staff_sessions_version", "context_version >= 1");
            t.HasCheckConstraint("ck_staff_sessions_time", "last_seen < expires_at");
            t.HasCheckConstraint("ck_staff_sessions_scope",
                "(grant_id IS NULL AND selected_role IN ('none','counter','inventory','manager')) OR " +
                "(grant_id IS NOT NULL AND selected_role = 'administrator')");
            t.HasCheckConstraint("ck_staff_sessions_ticket_len", "OCTET_LENGTH(ticket_digest) = 32");
        });

        builder.HasKey(x => x.SessionId);
        builder.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId);
        builder.HasOne<OrganisationGrant>().WithMany()
            .HasForeignKey(x => new { x.GrantId, x.StaffId })
            .HasPrincipalKey(x => new { x.GrantId, x.StaffId });

        builder.Property(x => x.TicketDigest).HasColumnType("varbinary(32)").IsRequired();
        builder.HasIndex(x => x.TicketDigest).IsUnique();
        builder.HasIndex(x => new { x.StaffId, x.RevokedAt });
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasIndex(x => new { x.SessionId, x.StaffId, x.SelectedRole }).IsUnique();
        builder.HasAlternateKey(x => new { x.SessionId, x.StaffId });

        builder.Property(x => x.ContextVersion).IsConcurrencyToken();
        builder.Property(x => x.RevokedAt).IsConcurrencyToken();
    }
}

public sealed class SessionAssignmentConfiguration : IEntityTypeConfiguration<SessionAssignment>
{
    public void Configure(EntityTypeBuilder<SessionAssignment> builder)
    {
        builder.ToTable("session_assignments");
        builder.HasKey(x => new { x.SessionId, x.AssignmentId });

        builder.HasOne<StaffSession>().WithMany()
            .HasForeignKey(x => new { x.SessionId, x.StaffId })
            .HasPrincipalKey(x => new { x.SessionId, x.StaffId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<StaffAssignment>().WithMany()
            .HasForeignKey(x => new { x.AssignmentId, x.StaffId, x.Role })
            .HasPrincipalKey(x => new { x.AssignmentId, x.StaffId, x.Role });
    }
}

public sealed class SessionEncounterConfiguration : IEntityTypeConfiguration<SessionEncounter>
{
    public void Configure(EntityTypeBuilder<SessionEncounter> builder)
    {
        builder.ToTable("session_encounters", t =>
        {
            t.HasCheckConstraint("ck_session_encounters_gen", "lookup_generation >= 1");
            t.HasCheckConstraint("ck_session_encounters_ctx", "context_version >= 1");
            t.HasCheckConstraint("ck_session_encounters_binding",
                "(request_id IS NULL AND verification_id IS NULL AND assignment_id IS NULL AND request_revision IS NULL AND identity_version IS NULL) OR " +
                "(request_id IS NOT NULL AND verification_id IS NOT NULL AND assignment_id IS NOT NULL AND request_revision >= 1 AND identity_version >= 1)");
        });

        builder.HasKey(x => x.SessionId);
        builder.HasOne<StaffSession>().WithOne()
            .HasForeignKey<SessionEncounter>(x => x.SessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<PrescriptionRequest>().WithMany().HasForeignKey(x => x.RequestId);
        builder.HasOne<Verification>().WithMany().HasForeignKey(x => x.VerificationId);
        builder.HasOne<StaffAssignment>().WithMany().HasForeignKey(x => x.AssignmentId);
    }
}

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("audit_events", t =>
            t.HasCheckConstraint("ck_audit_events_outcome", "outcome IN ('allowed','denied','failed')"));

        builder.HasKey(x => x.EventId);
        builder.HasOne<Staff>().WithMany().HasForeignKey(x => x.ActorStaffId);
        builder.Property(x => x.ScopeSnapshot).HasColumnType("json").IsRequired();
        builder.HasIndex(x => new { x.AtUtc, x.EventId });
        builder.HasIndex(x => new { x.Action, x.AtUtc, x.EventId });
        builder.HasIndex(x => x.CorrelationId);
    }
}
