namespace PrescriptionManagement.Domain.Entities;

public sealed class Staff
{
    public required string StaffId { get; init; }
    public required string IdentityRef { get; set; }
    public required string DisplayName { get; set; }
}

public sealed class StaffAccount
{
    public required string IdentityRef { get; init; }
    public required string NormalizedUserName { get; set; }
    public required string PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Store
{
    public required string StoreId { get; init; }
    public required string StoreName { get; set; }
    public required string TimeZone { get; set; }
}

public sealed class StaffAssignment
{
    public required string AssignmentId { get; init; }
    public required string StaffId { get; init; }
    public required string StoreId { get; init; }
    public required string Role { get; init; }
    public DateTime ActiveFrom { get; init; }
    public DateTime? ActiveUntil { get; set; }

    public bool IsActiveAt(DateTime utcNow) =>
        ActiveFrom <= utcNow && (ActiveUntil is null || utcNow < ActiveUntil.Value);
}

public sealed class OrganisationGrant
{
    public required string GrantId { get; init; }
    public required string StaffId { get; init; }
    public DateTime ActiveFrom { get; init; }
    public DateTime? ActiveUntil { get; set; }

    public bool IsActiveAt(DateTime utcNow) =>
        ActiveFrom <= utcNow && (ActiveUntil is null || utcNow < ActiveUntil.Value);
}

public sealed class StaffSession
{
    public required string SessionId { get; init; }
    public required string StaffId { get; init; }
    public required byte[] TicketDigest { get; set; }
    public required string SelectedRole { get; set; }
    public string? GrantId { get; set; }
    public int ContextVersion { get; set; } = 1;
    public DateTime IssuedAt { get; init; }
    public DateTime LastSeen { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public bool IsActiveAt(DateTime utcNow) =>
        RevokedAt is null && utcNow < ExpiresAt;
}

public sealed class SessionAssignment
{
    public required string SessionId { get; init; }
    public required string AssignmentId { get; init; }
    public required string StaffId { get; init; }
    public required string Role { get; init; }
}

public sealed class SessionEncounter
{
    public required string SessionId { get; init; }
    public long LookupGeneration { get; set; } = 1;
    public int ContextVersion { get; set; }
    public string? RequestId { get; set; }
    public string? VerificationId { get; set; }
    public string? AssignmentId { get; set; }
    public int? RequestRevision { get; set; }
    public long? IdentityVersion { get; set; }

    public bool IsBound =>
        RequestId is not null &&
        VerificationId is not null &&
        AssignmentId is not null &&
        RequestRevision is not null &&
        IdentityVersion is not null;

    public void ClearBinding(int currentContextVersion)
    {
        ContextVersion = currentContextVersion;
        RequestId = null;
        VerificationId = null;
        AssignmentId = null;
        RequestRevision = null;
        IdentityVersion = null;
    }

    public void Bind(
        int currentContextVersion,
        string requestId,
        string verificationId,
        string assignmentId,
        int requestRevision,
        long identityVersion)
    {
        ContextVersion = currentContextVersion;
        RequestId = requestId;
        VerificationId = verificationId;
        AssignmentId = assignmentId;
        RequestRevision = requestRevision;
        IdentityVersion = identityVersion;
    }
}

public sealed class AuditEvent
{
    public required string EventId { get; init; }
    public DateTime AtUtc { get; init; }
    public string? ActorStaffId { get; init; }
    public string? Role { get; init; }
    public required string ScopeSnapshot { get; init; }
    public required string Action { get; init; }
    public required string Outcome { get; init; }
    public required string Reason { get; init; }
    public string? TargetRef { get; init; }
    public required string CorrelationId { get; init; }
}
