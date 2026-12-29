using PrescriptionManagement.Domain.Entities;

namespace PrescriptionManagement.Application.Abstractions;

public interface IClock
{
    DateTime UtcNow { get; }
}

public interface IIdGenerator
{
    string NewId(string prefix);
    (string RawToken, byte[] Digest) GenerateSessionTicket();
    byte[] HashTicket(string rawToken);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

public interface ICustomerMatchThrottle
{
    (bool Allowed, int RetryAfterSeconds) TryConsume(string staffId, DateTime utcNow);
}

public interface ITransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}

public interface IAuditWriter
{
    Task WriteAsync(AuditEvent auditEvent, CancellationToken ct = default);
}

public interface IPrescriptionRepository
{
    Task<ITransactionScope> BeginTransactionAsync(CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);

    // Staff, sessions & grants
    Task<StaffAccount?> FindStaffAccountByNormalizedUserNameAsync(string normalizedUserName, CancellationToken ct = default);
    Task<Staff?> FindStaffByIdentityRefAsync(string identityRef, CancellationToken ct = default);
    Task<Staff?> FindStaffByIdAsync(string staffId, CancellationToken ct = default);
    Task<IReadOnlyList<StaffAssignment>> GetStaffAssignmentsAsync(string staffId, CancellationToken ct = default);
    Task<StaffAssignment?> FindAssignmentByIdAsync(string assignmentId, CancellationToken ct = default);
    Task<IReadOnlyList<OrganisationGrant>> GetOrganisationGrantsAsync(string staffId, CancellationToken ct = default);
    Task<StaffSession?> FindSessionByTicketDigestAsync(byte[] ticketDigest, CancellationToken ct = default);
    Task<IReadOnlyList<SessionAssignment>> GetSessionAssignmentsAsync(string sessionId, CancellationToken ct = default);
    Task AddSessionAsync(StaffSession session, CancellationToken ct = default);
    Task ReplaceSessionAssignmentsAsync(string sessionId, IReadOnlyList<SessionAssignment> assignments, CancellationToken ct = default);
    Task<SessionEncounter?> FindEncounterAsync(string sessionId, CancellationToken ct = default);
    Task AddEncounterAsync(SessionEncounter encounter, CancellationToken ct = default);

    // Stores & medicines
    Task<Store?> FindStoreAsync(string storeId, CancellationToken ct = default);
    Task<IReadOnlyList<Store>> GetAllStoresAsync(CancellationToken ct = default);
    Task<Medicine?> FindMedicineAsync(string medicineId, CancellationToken ct = default);
    Task<IReadOnlyList<StockBatch>> GetStockBatchesAsync(string storeId, string medicineId, bool forUpdate, CancellationToken ct = default);

    // Customers & clinical profile
    Task<Customer?> FindCustomerAsync(string customerId, CancellationToken ct = default);
    Task<IReadOnlyList<Allergy>> GetCustomerAllergiesAsync(string customerId, CancellationToken ct = default);
    Task<IReadOnlyList<MedicalCondition>> GetCustomerConditionsAsync(string customerId, CancellationToken ct = default);
    Task<IReadOnlyList<PriorMedication>> GetCustomerPriorMedicationsAsync(string customerId, CancellationToken ct = default);

    // Prescriptions, verifications, completions & movements
    Task<PrescriptionRequest?> FindPrescriptionRequestAsync(string requestId, bool forUpdate, CancellationToken ct = default);
    Task AddPrescriptionRequestAsync(PrescriptionRequest request, CancellationToken ct = default);
    Task<RequestItem?> FindRequestItemByRequestIdAsync(string requestId, CancellationToken ct = default);
    Task AddRequestItemAsync(RequestItem item, CancellationToken ct = default);
    Task<IReadOnlyList<Verification>> GetVerificationsForRequestAsync(string requestId, CancellationToken ct = default);
    Task AddVerificationAsync(Verification verification, CancellationToken ct = default);
    Task<Completion?> FindCompletionAsync(string requestId, CancellationToken ct = default);
    Task AddCompletionAsync(Completion completion, CancellationToken ct = default);
    Task AddStockMovementsAsync(IEnumerable<StockMovement> movements, CancellationToken ct = default);

    // Cross-store completed history for a customer
    Task<IReadOnlyList<CompletedHistoryRow>> GetCompletedHistoryForCustomerAsync(string customerId, CancellationToken ct = default);

    // Reporting & audit reads
    Task<IReadOnlyList<CompletedReportSourceRow>> GetCompletedReportSourceRowsAsync(
        IReadOnlyList<string> storeIds,
        string? customerId,
        string? medicineId,
        CancellationToken ct = default);

    Task<(int TotalRows, IReadOnlyList<AuditEvent> Events)> QueryAuditEventsAsync(
        DateTime startUtc,
        DateTime endUtcExclusive,
        string? action,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task AddAuditEventAsync(AuditEvent auditEvent, CancellationToken ct = default);
}

public sealed record CompletedHistoryRow(
    string ItemId,
    string MedicineNameSnapshot,
    DateTime CompletedAtUtc,
    string StoreTimeZone);

public sealed record CompletedReportSourceRow(
    string ReceiptRef,
    DateTime CompletedAtUtc,
    string StoreId,
    string StoreTimeZone,
    string CustomerId,
    string MedicineId,
    int Units);
