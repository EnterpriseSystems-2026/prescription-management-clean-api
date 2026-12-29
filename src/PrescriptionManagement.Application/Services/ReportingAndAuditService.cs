using System.Text.Json;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Application.Security;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Errors;
using PrescriptionManagement.Domain.Rules;

namespace PrescriptionManagement.Application.Services;

public sealed class ReportingAndAuditService(
    IPrescriptionRepository repo,
    IClock clock,
    IIdGenerator ids)
{
    private static readonly TimeSpan MaxAuditWindow = TimeSpan.FromDays(31);

    /// <summary>
    /// GET /api/v1/reports/prescriptions — Manager (explicit store grants) or Administrator (all stores) (KAN-10).
    /// </summary>
    public async Task<PrescriptionReportDto> GetPrescriptionReportAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        IReadOnlyList<string>? requestedStoreIds,
        DateOnly? from,
        DateOnly? to,
        string? customerId,
        string? medicineId,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Manager, StaffRoles.Administrator);

        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidDates, "from");
        }

        if (page < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "page");
        }

        if (pageSize is < 1 or > 100)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "pageSize");
        }

        if (customerId is not null && !DomainRules.IsValidIdentifier(customerId))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "customerId");
        }

        if (medicineId is not null && !DomainRules.IsValidIdentifier(medicineId))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "medicineId");
        }

        IReadOnlyList<string> permittedStoreIds;
        if (ctx.ActiveRole == StaffRoles.Administrator)
        {
            var allStores = await repo.GetAllStoresAsync(ct);
            permittedStoreIds = allStores.Select(s => s.StoreId).OrderBy(s => s, StringComparer.Ordinal).ToList();
        }
        else
        {
            permittedStoreIds = ctx.ActiveStoreIds;
        }

        IReadOnlyList<string> effectiveStoreIds;
        if (requestedStoreIds is null || requestedStoreIds.Count == 0)
        {
            effectiveStoreIds = permittedStoreIds;
        }
        else
        {
            if (requestedStoreIds.Count > 100 || requestedStoreIds.Any(id => !DomainRules.IsValidIdentifier(id)))
            {
                throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "storeId");
            }

            var permittedSet = new HashSet<string>(permittedStoreIds, StringComparer.Ordinal);
            foreach (var storeId in requestedStoreIds)
            {
                if (!permittedSet.Contains(storeId))
                {
                    await RecordAuditAsync(ctx, "ReportRead", AuditOutcomes.Denied, "STORE_DENIED", storeId, ct);
                    await repo.SaveChangesAsync(ct);
                    throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
                }
            }

            effectiveStoreIds = requestedStoreIds
                .Distinct(StringComparer.Ordinal)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
        }

        var sourceRows = await repo.GetCompletedReportSourceRowsAsync(effectiveStoreIds, customerId, medicineId, ct);

        // Apply inclusive store-local date bounds per store timezone (half-open UTC intervals).
        var rangeCache = new Dictionary<string, (DateTime? StartUtc, DateTime? EndUtc)>(StringComparer.Ordinal);
        var filtered = new List<CompletedReportSourceRow>();

        foreach (var row in sourceRows)
        {
            if (from.HasValue || to.HasValue)
            {
                if (!rangeCache.TryGetValue(row.StoreTimeZone, out var range))
                {
                    range = DomainRules.GetUtcHalfOpenRange(from, to, row.StoreTimeZone);
                    rangeCache[row.StoreTimeZone] = range;
                }

                var utc = DateTime.SpecifyKind(row.CompletedAtUtc, DateTimeKind.Utc);
                if (range.StartUtc.HasValue && utc < range.StartUtc.Value)
                {
                    continue;
                }

                if (range.EndUtc.HasValue && utc >= range.EndUtc.Value)
                {
                    continue;
                }
            }

            filtered.Add(row);
        }

        var ordered = filtered
            .OrderByDescending(r => r.CompletedAtUtc)
            .ThenBy(r => r.ReceiptRef, StringComparer.Ordinal)
            .ThenBy(r => r.MedicineId, StringComparer.Ordinal)
            .ToList();

        var totalPrescriptions = ordered.Select(r => r.ReceiptRef).Distinct(StringComparer.Ordinal).Count();
        long totalUnitsLong = ordered.Sum(r => (long)r.Units);
        if (totalUnitsLong > int.MaxValue)
        {
            throw ApiProblemException.ServiceUnavailable();
        }

        var pagedRows = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new ReportRowDto(
                r.ReceiptRef,
                r.CompletedAtUtc,
                r.StoreId,
                r.CustomerId,
                r.MedicineId,
                r.Units))
            .ToList();

        await RecordAuditAsync(ctx, "ReportRead", AuditOutcomes.Allowed, "REPORT_GENERATED", null, ct);
        await repo.SaveChangesAsync(ct);

        return new PrescriptionReportDto(
            new ReportFilterDto(effectiveStoreIds, from, to, customerId, medicineId),
            totalPrescriptions,
            (int)totalUnitsLong,
            ordered.Count,
            page,
            pageSize,
            pagedRows);
    }

    /// <summary>
    /// GET /api/v1/audit-events — Administrator only, bounded 31-day window, appends AuditRead before release (KAN-36).
    /// </summary>
    public async Task<AuditPageDto> GetAuditEventsAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        DateTime startUtc,
        DateTime endUtcExclusive,
        string? action,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Administrator);

        var start = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(endUtcExclusive, DateTimeKind.Utc);

        if (end <= start || (end - start) > MaxAuditWindow)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidDates, "end");
        }

        if (page < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "page");
        }

        if (pageSize is < 1 or > 100)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "pageSize");
        }

        if (action is not null && (string.IsNullOrWhiteSpace(action) || action.Length > 64))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "action");
        }

        // Append a separate review event before release.
        await RecordAuditAsync(ctx, "AuditRead", AuditOutcomes.Allowed, "AUDIT_REVIEWED", null, ct);
        await repo.SaveChangesAsync(ct);

        var (totalRows, events) = await repo.QueryAuditEventsAsync(start, end, action, page, pageSize, ct);
        var dtos = events.Select(e => new AuditEventDto(
            e.EventId,
            e.AtUtc,
            e.ActorStaffId,
            e.Role,
            ExtractStoreIds(e.ScopeSnapshot),
            e.Action,
            e.Outcome,
            e.Reason,
            e.TargetRef,
            e.CorrelationId)).ToList();

        return new AuditPageDto(page, pageSize, totalRows, dtos);
    }

    private static IReadOnlyList<string> ExtractStoreIds(string scopeSnapshotJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(scopeSnapshotJson);
            if (doc.RootElement.TryGetProperty("storeIds", out var prop) && prop.ValueKind == JsonValueKind.Array)
            {
                return prop.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!)
                    .ToList();
            }
        }
        catch (JsonException)
        {
        }

        return [];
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
