using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Application.Security;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Errors;
using PrescriptionManagement.Domain.Rules;

namespace PrescriptionManagement.Application.Services;

public sealed class InventoryService(
    IPrescriptionRepository repo,
    IClock clock,
    IIdGenerator ids)
{
    /// <summary>
    /// GET /api/v1/stores/{storeId}/availability — All 4 roles within scope (KAN-6).
    /// </summary>
    public async Task<AvailabilityDto> GetAvailabilityAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string storeId,
        string? medicineId,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter, StaffRoles.Inventory, StaffRoles.Manager, StaffRoles.Administrator);
        ValidateStoreAndMedicineIds(storeId, medicineId);
        AuthorizationGuard.RequireStoreAccess(ctx, storeId);

        var (summary, _, _) = await ComputeSnapshotAsync(storeId, medicineId!, ct);

        await RecordAuditAsync(ctx, "AvailabilityRead", AuditOutcomes.Allowed, "AVAILABILITY_READ", $"{storeId}:{medicineId}", ct);
        await repo.SaveChangesAsync(ct);

        return summary;
    }

    /// <summary>
    /// GET /api/v1/stores/{storeId}/inventory — Inventory, Manager (assigned), Admin (all). Counter DENIED (KAN-6).
    /// </summary>
    public async Task<InventoryBatchesDto> GetInventoryAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string storeId,
        string? medicineId,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Inventory, StaffRoles.Manager, StaffRoles.Administrator);
        ValidateStoreAndMedicineIds(storeId, medicineId);
        AuthorizationGuard.RequireStoreAccess(ctx, storeId);

        var (summary, physicalUnits, batches) = await ComputeSnapshotAsync(storeId, medicineId!, ct);

        await RecordAuditAsync(ctx, "InventoryRead", AuditOutcomes.Allowed, "INVENTORY_READ", $"{storeId}:{medicineId}", ct);
        await repo.SaveChangesAsync(ct);

        return new InventoryBatchesDto(summary, physicalUnits, batches);
    }

    private async Task<(AvailabilityDto Summary, int PhysicalUnits, IReadOnlyList<BatchDto> Batches)> ComputeSnapshotAsync(
        string storeId,
        string medicineId,
        CancellationToken ct)
    {
        var store = await repo.FindStoreAsync(storeId, ct)
            ?? throw ApiProblemException.NotFound(ProblemCodes.NotFound);

        var medicine = await repo.FindMedicineAsync(medicineId, ct)
            ?? throw ApiProblemException.NotFound(ProblemCodes.UnknownMedicine);

        var businessDate = DomainRules.GetStoreLocalDate(clock.UtcNow, store.TimeZone);
        var rows = await repo.GetStockBatchesAsync(storeId, medicineId, forUpdate: false, ct);

        long physicalTotal = 0;
        long usableTotal = 0;
        var batchDtos = new List<BatchDto>(rows.Count);

        foreach (var batch in rows.OrderBy(b => b.ExpiresOn).ThenBy(b => b.BatchId, StringComparer.Ordinal))
        {
            var usable = batch.UsableUnitsOn(businessDate);
            physicalTotal += batch.OnHand;
            usableTotal += usable;

            batchDtos.Add(new BatchDto(
                batch.BatchId,
                batch.LotCode,
                batch.ExpiresOn,
                batch.OnHand,
                usable));
        }

        if (physicalTotal > int.MaxValue || usableTotal > int.MaxValue)
        {
            throw ApiProblemException.ServiceUnavailable();
        }

        var physicalInt = (int)physicalTotal;
        var usableInt = (int)usableTotal;
        var lowStock = DomainRules.IsLowStock(usableInt);
        var warning = DomainRules.FormatLowStockWarning(store.StoreId, medicine.MedicineId, usableInt);
        var availability = DomainRules.ComputeAvailabilityState(usableInt, physicalInt);

        var summary = new AvailabilityDto(
            store.StoreId,
            medicine.MedicineId,
            medicine.DisplayName,
            usableInt,
            lowStock,
            warning,
            businessDate,
            medicine.DobCheck,
            availability);

        return (summary, physicalInt, batchDtos);
    }

    private static void ValidateStoreAndMedicineIds(string storeId, string? medicineId)
    {
        if (!DomainRules.IsValidIdentifier(storeId))
        {
            throw ApiProblemException.BadRequest(ProblemCodes.InvalidRequest, "storeId");
        }

        if (!DomainRules.IsValidIdentifier(medicineId))
        {
            throw ApiProblemException.BadRequest(ProblemCodes.InvalidRequest, "medicineId");
        }
    }

    private Task RecordAuditAsync(
        AuthenticatedContext ctx,
        string action,
        string outcome,
        string reason,
        string? targetRef,
        CancellationToken ct) =>
        repo.AddAuditEventAsync(new AuditEvent
        {
            EventId = ids.NewId("EVT"),
            AtUtc = clock.UtcNow,
            ActorStaffId = ctx.Staff.StaffId,
            Role = ctx.ActiveRole,
            ScopeSnapshot = ctx.BuildScopeSnapshotJson(),
            Action = action,
            Outcome = outcome,
            Reason = reason,
            TargetRef = targetRef,
            CorrelationId = ctx.CorrelationId
        }, ct);
}
