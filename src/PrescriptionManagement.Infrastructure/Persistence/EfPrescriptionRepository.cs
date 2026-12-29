using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;

namespace PrescriptionManagement.Infrastructure.Persistence;

public sealed class EfPrescriptionRepository(PrescriptionDbContext db) : IPrescriptionRepository
{
    public async Task<ITransactionScope> BeginTransactionAsync(CancellationToken ct = default)
    {
        if (!db.Database.IsRelational())
        {
            return new NoOpTransactionScope();
        }

        var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        return new EfTransactionScope(tx);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);

    public Task<StaffAccount?> FindStaffAccountByNormalizedUserNameAsync(string normalizedUserName, CancellationToken ct = default) =>
        db.StaffAccounts.FirstOrDefaultAsync(x => x.NormalizedUserName == normalizedUserName, ct);

    public Task<Staff?> FindStaffByIdentityRefAsync(string identityRef, CancellationToken ct = default) =>
        db.Staff.FirstOrDefaultAsync(x => x.IdentityRef == identityRef, ct);

    public Task<Staff?> FindStaffByIdAsync(string staffId, CancellationToken ct = default) =>
        db.Staff.FirstOrDefaultAsync(x => x.StaffId == staffId, ct);

    public async Task<IReadOnlyList<StaffAssignment>> GetStaffAssignmentsAsync(string staffId, CancellationToken ct = default) =>
        await db.StaffAssignments.Where(x => x.StaffId == staffId).ToListAsync(ct);

    public Task<StaffAssignment?> FindAssignmentByIdAsync(string assignmentId, CancellationToken ct = default) =>
        db.StaffAssignments.FirstOrDefaultAsync(x => x.AssignmentId == assignmentId, ct);

    public async Task<IReadOnlyList<OrganisationGrant>> GetOrganisationGrantsAsync(string staffId, CancellationToken ct = default) =>
        await db.OrganisationGrants.Where(x => x.StaffId == staffId).ToListAsync(ct);

    public Task<StaffSession?> FindSessionByTicketDigestAsync(byte[] ticketDigest, CancellationToken ct = default) =>
        db.StaffSessions.FirstOrDefaultAsync(x => x.TicketDigest == ticketDigest, ct);

    public async Task<IReadOnlyList<SessionAssignment>> GetSessionAssignmentsAsync(string sessionId, CancellationToken ct = default) =>
        await db.SessionAssignments.Where(x => x.SessionId == sessionId).ToListAsync(ct);

    public async Task AddSessionAsync(StaffSession session, CancellationToken ct = default) =>
        await db.StaffSessions.AddAsync(session, ct);

    public async Task ReplaceSessionAssignmentsAsync(string sessionId, IReadOnlyList<SessionAssignment> assignments, CancellationToken ct = default)
    {
        var existing = await db.SessionAssignments.Where(x => x.SessionId == sessionId).ToListAsync(ct);
        if (existing.Count > 0)
        {
            db.SessionAssignments.RemoveRange(existing);
        }

        if (assignments.Count > 0)
        {
            await db.SessionAssignments.AddRangeAsync(assignments, ct);
        }
    }

    public Task<SessionEncounter?> FindEncounterAsync(string sessionId, CancellationToken ct = default) =>
        db.SessionEncounters.FirstOrDefaultAsync(x => x.SessionId == sessionId, ct);

    public async Task AddEncounterAsync(SessionEncounter encounter, CancellationToken ct = default) =>
        await db.SessionEncounters.AddAsync(encounter, ct);

    public Task<Store?> FindStoreAsync(string storeId, CancellationToken ct = default) =>
        db.Stores.FirstOrDefaultAsync(x => x.StoreId == storeId, ct);

    public async Task<IReadOnlyList<Store>> GetAllStoresAsync(CancellationToken ct = default) =>
        await db.Stores.OrderBy(s => s.StoreId).ToListAsync(ct);

    public Task<Medicine?> FindMedicineAsync(string medicineId, CancellationToken ct = default) =>
        db.Medicines.FirstOrDefaultAsync(x => x.MedicineId == medicineId, ct);

    public async Task<IReadOnlyList<StockBatch>> GetStockBatchesAsync(string storeId, string medicineId, bool forUpdate, CancellationToken ct = default)
    {
        if (forUpdate && db.Database.IsRelational())
        {
            return await db.StockBatches
                .FromSqlInterpolated(
                    $"SELECT batch_id, store_id, medicine_id, lot_code, expires_on, on_hand FROM stock_batches WHERE store_id = {storeId} AND medicine_id = {medicineId} ORDER BY expires_on ASC, batch_id ASC FOR UPDATE")
                .ToListAsync(ct);
        }

        return await db.StockBatches
            .Where(b => b.StoreId == storeId && b.MedicineId == medicineId)
            .OrderBy(b => b.ExpiresOn)
            .ThenBy(b => b.BatchId)
            .ToListAsync(ct);
    }

    public Task<Customer?> FindCustomerAsync(string customerId, CancellationToken ct = default) =>
        db.Customers.FirstOrDefaultAsync(x => x.CustomerId == customerId, ct);

    public async Task<IReadOnlyList<Allergy>> GetCustomerAllergiesAsync(string customerId, CancellationToken ct = default) =>
        await db.Allergies.Where(a => a.CustomerId == customerId).ToListAsync(ct);

    public async Task<IReadOnlyList<MedicalCondition>> GetCustomerConditionsAsync(string customerId, CancellationToken ct = default) =>
        await db.CustomerConditions.Where(c => c.CustomerId == customerId).ToListAsync(ct);

    public async Task<IReadOnlyList<PriorMedication>> GetCustomerPriorMedicationsAsync(string customerId, CancellationToken ct = default) =>
        await db.PriorMedications.Where(p => p.CustomerId == customerId).ToListAsync(ct);

    public async Task<PrescriptionRequest?> FindPrescriptionRequestAsync(string requestId, bool forUpdate, CancellationToken ct = default)
    {
        if (forUpdate && db.Database.IsRelational())
        {
            return await db.PrescriptionRequests
                .FromSqlInterpolated(
                    $"SELECT request_id, customer_id, opened_by, state, revision, opened_at, updated_at FROM prescription_requests WHERE request_id = {requestId} FOR UPDATE")
                .FirstOrDefaultAsync(ct);
        }

        return await db.PrescriptionRequests.FirstOrDefaultAsync(x => x.RequestId == requestId, ct);
    }

    public async Task AddPrescriptionRequestAsync(PrescriptionRequest request, CancellationToken ct = default) =>
        await db.PrescriptionRequests.AddAsync(request, ct);

    public Task<RequestItem?> FindRequestItemByRequestIdAsync(string requestId, CancellationToken ct = default) =>
        db.RequestItems.FirstOrDefaultAsync(x => x.RequestId == requestId, ct);

    public async Task AddRequestItemAsync(RequestItem item, CancellationToken ct = default) =>
        await db.RequestItems.AddAsync(item, ct);

    public async Task<IReadOnlyList<Verification>> GetVerificationsForRequestAsync(string requestId, CancellationToken ct = default) =>
        await db.Verifications.Where(v => v.RequestId == requestId).ToListAsync(ct);

    public async Task AddVerificationAsync(Verification verification, CancellationToken ct = default) =>
        await db.Verifications.AddAsync(verification, ct);

    public Task<Completion?> FindCompletionAsync(string requestId, CancellationToken ct = default) =>
        db.Completions.FirstOrDefaultAsync(x => x.RequestId == requestId, ct);

    public async Task AddCompletionAsync(Completion completion, CancellationToken ct = default) =>
        await db.Completions.AddAsync(completion, ct);

    public async Task AddStockMovementsAsync(IEnumerable<StockMovement> movements, CancellationToken ct = default) =>
        await db.StockMovements.AddRangeAsync(movements, ct);

    public async Task<IReadOnlyList<CompletedHistoryRow>> GetCompletedHistoryForCustomerAsync(string customerId, CancellationToken ct = default)
    {
        var query =
            from completion in db.Completions
            join request in db.PrescriptionRequests on completion.RequestId equals request.RequestId
            join item in db.RequestItems on request.RequestId equals item.RequestId
            join assignment in db.StaffAssignments on request.OpenedBy equals assignment.AssignmentId
            join store in db.Stores on assignment.StoreId equals store.StoreId
            where request.CustomerId == customerId && request.State == RequestStates.Completed
            select new CompletedHistoryRow(
                item.ItemId,
                item.MedicineNameSnapshot ?? item.MedicineId,
                completion.CompletedAt,
                store.TimeZone);

        return await query.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CompletedReportSourceRow>> GetCompletedReportSourceRowsAsync(
        IReadOnlyList<string> storeIds,
        string? customerId,
        string? medicineId,
        CancellationToken ct = default)
    {
        if (storeIds.Count == 0)
        {
            return [];
        }

        var query =
            from completion in db.Completions
            join request in db.PrescriptionRequests on completion.RequestId equals request.RequestId
            join item in db.RequestItems on request.RequestId equals item.RequestId
            join assignment in db.StaffAssignments on request.OpenedBy equals assignment.AssignmentId
            join store in db.Stores on assignment.StoreId equals store.StoreId
            where request.State == RequestStates.Completed && storeIds.Contains(store.StoreId)
            select new
            {
                completion.ReceiptRef,
                completion.CompletedAt,
                store.StoreId,
                store.TimeZone,
                request.CustomerId,
                item.MedicineId,
                item.Units
            };

        if (!string.IsNullOrEmpty(customerId))
        {
            query = query.Where(x => x.CustomerId == customerId);
        }

        if (!string.IsNullOrEmpty(medicineId))
        {
            query = query.Where(x => x.MedicineId == medicineId);
        }

        var rows = await query.ToListAsync(ct);
        return rows.Select(r => new CompletedReportSourceRow(
            r.ReceiptRef,
            r.CompletedAt,
            r.StoreId,
            r.TimeZone,
            r.CustomerId,
            r.MedicineId,
            r.Units)).ToList();
    }

    public async Task<(int TotalRows, IReadOnlyList<AuditEvent> Events)> QueryAuditEventsAsync(
        DateTime startUtc,
        DateTime endUtcExclusive,
        string? action,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = db.AuditEvents.Where(e => e.AtUtc >= startUtc && e.AtUtc < endUtcExclusive);
        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(e => e.Action == action);
        }

        var totalRows = await query.CountAsync(ct);
        var events = await query
            .OrderByDescending(e => e.AtUtc)
            .ThenByDescending(e => e.EventId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (totalRows, events);
    }

    public async Task AddAuditEventAsync(AuditEvent auditEvent, CancellationToken ct = default) =>
        await db.AuditEvents.AddAsync(auditEvent, ct);

    private sealed class EfTransactionScope(IDbContextTransaction tx) : ITransactionScope
    {
        public Task CommitAsync(CancellationToken ct = default) => tx.CommitAsync(ct);
        public Task RollbackAsync(CancellationToken ct = default) => tx.RollbackAsync(ct);
        public ValueTask DisposeAsync() => tx.DisposeAsync();
    }

    private sealed class NoOpTransactionScope : ITransactionScope
    {
        public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken ct = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
