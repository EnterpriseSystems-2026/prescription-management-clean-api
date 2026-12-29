using System.Text.Json.Serialization;

namespace PrescriptionManagement.Application.Contracts;

public sealed record CsrfResponse(string Token);

public sealed record CredentialsRequest(string Username, string Password);

public sealed record GrantDto(string GrantId, string Role, string? StoreId);

public sealed record WorkspaceChoiceRequest(IReadOnlyList<string> GrantIds);

public sealed record SessionDto(
    string StaffId,
    string DisplayName,
    int ContextVersion,
    IReadOnlyList<GrantDto> Grants,
    IReadOnlyList<string> Active,
    DateTime ExpiresAt);

public sealed record LoginResult(SessionDto Session, string RawTicket);

public sealed record WorkspaceSwitchResult(SessionDto Session, string RawTicket);

public sealed record CustomerMatchRequest(string CustomerId, string Name, DateOnly BirthDate);

public sealed record ReviewSectionDto(
    DateTime? ReviewedAt,
    string Status,
    IReadOnlyList<string> Entries);

public sealed record CustomerProfileDto(
    string CustomerId,
    string Name,
    DateOnly BirthDate,
    string Address,
    int Age,
    bool Active,
    ReviewSectionDto Allergies,
    ReviewSectionDto Conditions);

public sealed record HistoryEntryDto(
    string Source,
    string Reference,
    string MedicineName,
    DateOnly? TakenOn);

public sealed record MedicationHistoryDto(
    DateTime? ReviewedAt,
    string Status,
    IReadOnlyList<HistoryEntryDto> Entries);

public sealed record AvailabilityDto(
    string StoreId,
    string MedicineId,
    string MedicineName,
    int UsableUnits,
    bool LowStock,
    string? WarningText,
    DateOnly BusinessDate,
    bool DobCheck,
    string Availability);

public sealed record BatchDto(
    string BatchId,
    string LotCode,
    DateOnly ExpiresOn,
    int OnHand,
    int UsableUnits);

public sealed record InventoryBatchesDto(
    AvailabilityDto Summary,
    int PhysicalUnits,
    IReadOnlyList<BatchDto> Batches);

public sealed record LineDto(string MedicineId, int Units);

public sealed record EditRequestDto(int ExpectedRevision, string MedicineId, int Units);

public sealed record RevisionRequestDto(int ExpectedRevision);

public sealed record VerificationRequestDto(
    int ExpectedRevision,
    string Type,
    string? Outcome = null,
    string? Name = null,
    DateOnly? BirthDate = null);

public sealed record VerificationStatusDto(
    string RequestId,
    int Revision,
    string State,
    string? ProductOutcome);

public sealed record ReceiptLineDto(
    string MedicineId,
    int Units,
    int UsableBefore,
    int UsableAfter,
    bool LowStock,
    string? WarningText);

public sealed record ReceiptDto(
    string ReceiptRef,
    string RequestId,
    int Revision,
    string CustomerId,
    string StoreId,
    DateTime CompletedAt,
    IReadOnlyList<ReceiptLineDto> Lines);

public sealed record PrescriptionRequestDto(
    string RequestId,
    string CustomerId,
    string StoreId,
    int Revision,
    string State,
    LineDto? Line,
    string Next,
    ReceiptDto? Receipt);

public sealed record ReportFilterDto(
    IReadOnlyList<string> StoreIds,
    DateOnly? From,
    DateOnly? To,
    string? CustomerId,
    string? MedicineId);

public sealed record ReportRowDto(
    string ReceiptRef,
    DateTime CompletedAt,
    string StoreId,
    string CustomerId,
    string MedicineId,
    int Units);

public sealed record PrescriptionReportDto(
    ReportFilterDto Filters,
    int TotalPrescriptions,
    int TotalUnits,
    int TotalRows,
    int Page,
    int PageSize,
    IReadOnlyList<ReportRowDto> Rows);

public sealed record AuditEventDto(
    string EventId,
    DateTime AtUtc,
    string? ActorStaffId,
    string? Role,
    IReadOnlyList<string> StoreIds,
    string Action,
    string Outcome,
    string Reason,
    string? TargetRef,
    string CorrelationId);

public sealed record AuditPageDto(
    int Page,
    int PageSize,
    int TotalRows,
    IReadOnlyList<AuditEventDto> Events);

public sealed record ProblemResponse(
    string Type,
    string Title,
    int Status,
    string Code,
    string CorrelationId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Field = null);
