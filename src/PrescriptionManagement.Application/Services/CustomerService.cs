using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Application.Security;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Errors;
using PrescriptionManagement.Domain.Rules;

namespace PrescriptionManagement.Application.Services;

public sealed class CustomerService(
    IPrescriptionRepository repo,
    IClock clock,
    IIdGenerator ids,
    ICustomerMatchThrottle throttle)
{
    /// <summary>
    /// POST /api/v1/prescriptions — Match customer and open a draft (KAN-4).
    /// </summary>
    public async Task<PrescriptionRequestDto> OpenRequestAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        CustomerMatchRequest request,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);

        if (!DomainRules.IsValidIdentifier(request.CustomerId))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "customerId");
        }

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 150)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "name");
        }

        var assignmentId = ctx.SingleCounterAssignmentId
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        var storeId = ctx.SingleCounterStoreId
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);

        var utcNow = clock.UtcNow;

        // KAN-4: Clear previous encounter binding BEFORE throttling.
        await using (var clearTx = await repo.BeginTransactionAsync(ct))
        {
            var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
            if (encounter is null)
            {
                encounter = new SessionEncounter
                {
                    SessionId = ctx.Session.SessionId,
                    LookupGeneration = 1,
                    ContextVersion = ctx.Session.ContextVersion
                };
                await repo.AddEncounterAsync(encounter, ct);
            }
            else
            {
                encounter.LookupGeneration += 1;
                encounter.ClearBinding(ctx.Session.ContextVersion);
            }

            await repo.SaveChangesAsync(ct);
            await clearTx.CommitAsync(ct);
        }

        var (allowed, retryAfter) = throttle.TryConsume(ctx.Staff.StaffId, utcNow);
        if (!allowed)
        {
            await RecordAuditAsync(ctx, "CustomerMatch", AuditOutcomes.Denied, "RATE_LIMITED", null, utcNow, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.RateLimited(retryAfter);
        }

        var customer = await repo.FindCustomerAsync(request.CustomerId, ct);
        var matched = customer is not null &&
                      customer.IsActive &&
                      customer.BirthDate == request.BirthDate &&
                      DomainRules.CustomerNameMatches(customer.FullName, request.Name);

        if (!matched || customer is null)
        {
            await RecordAuditAsync(ctx, "CustomerMatch", AuditOutcomes.Denied, "MATCH_FAILED", null, utcNow, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.Forbidden(ProblemCodes.MatchFailed);
        }

        await using var tx = await repo.BeginTransactionAsync(ct);
        var requestId = ids.NewId("REQ");
        var verificationId = ids.NewId("VER");

        var prescriptionRequest = new PrescriptionRequest
        {
            RequestId = requestId,
            CustomerId = customer.CustomerId,
            OpenedBy = assignmentId,
            State = RequestStates.Draft,
            Revision = 1,
            OpenedAt = utcNow,
            UpdatedAt = utcNow
        };

        var verification = new Verification
        {
            EventId = verificationId,
            RequestId = requestId,
            CheckedBy = assignmentId,
            Revision = 1,
            CheckType = VerificationCheckTypes.CustomerMatch,
            Outcome = VerificationOutcomes.Pass,
            CheckedAt = utcNow
        };

        await repo.AddPrescriptionRequestAsync(prescriptionRequest, ct);
        await repo.AddVerificationAsync(verification, ct);

        var encounterToBind = await repo.FindEncounterAsync(ctx.Session.SessionId, ct)
            ?? throw ApiProblemException.ServiceUnavailable();

        encounterToBind.Bind(
            ctx.Session.ContextVersion,
            requestId,
            verificationId,
            assignmentId,
            1,
            customer.IdentityVersion);

        await RecordAuditAsync(ctx, "CustomerMatch", AuditOutcomes.Allowed, "MATCH_PASSED", requestId, utcNow, ct);
        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PrescriptionRequestDto(
            requestId,
            customer.CustomerId,
            storeId,
            1,
            RequestStates.Draft,
            null,
            NextActions.SelectItem,
            null);
    }

    /// <summary>
    /// GET /api/v1/customers/{customerId} — Read verified profile (KAN-4).
    /// </summary>
    public async Task<CustomerProfileDto> GetCustomerProfileAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string customerId,
        string? requestId,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);

        var (customer, store) = await ValidateVerifiedEncounterAsync(ctx, customerId, requestId, ct);

        var allergies = await repo.GetCustomerAllergiesAsync(customer.CustomerId, ct);
        var conditions = await repo.GetCustomerConditionsAsync(customer.CustomerId, ct);

        var utcNow = clock.UtcNow;
        var businessDate = DomainRules.GetStoreLocalDate(utcNow, store.TimeZone);
        var age = DomainRules.ComputeAge(customer.BirthDate, businessDate);

        var allergyEntries = allergies.Select(a => a.Substance).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var conditionEntries = conditions.Select(c => c.Description).OrderBy(x => x, StringComparer.Ordinal).ToList();

        await RecordAuditAsync(ctx, "CustomerProfileRead", AuditOutcomes.Allowed, "PROFILE_VIEWED", customer.CustomerId, utcNow, ct);
        await repo.SaveChangesAsync(ct);

        return new CustomerProfileDto(
            customer.CustomerId,
            customer.FullName,
            customer.BirthDate,
            customer.Address,
            age,
            customer.IsActive,
            new ReviewSectionDto(
                customer.AllergyReviewedAt,
                DomainRules.ComputeReviewStatus(customer.AllergyReviewedAt, allergyEntries.Count),
                allergyEntries),
            new ReviewSectionDto(
                customer.ConditionReviewedAt,
                DomainRules.ComputeReviewStatus(customer.ConditionReviewedAt, conditionEntries.Count),
                conditionEntries));
    }

    /// <summary>
    /// GET /api/v1/customers/{customerId}/medication-history — Read complete verified history (KAN-5).
    /// </summary>
    public async Task<MedicationHistoryDto> GetMedicationHistoryAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string customerId,
        string? requestId,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);

        var (customer, _) = await ValidateVerifiedEncounterAsync(ctx, customerId, requestId, ct);

        var prior = await repo.GetCustomerPriorMedicationsAsync(customer.CustomerId, ct);
        var completed = await repo.GetCompletedHistoryForCustomerAsync(customer.CustomerId, ct);

        var merged = new Dictionary<(string Source, string Reference), HistoryEntryDto>();

        foreach (var p in prior)
        {
            merged[(HistorySources.Prior, p.PriorId)] = new HistoryEntryDto(
                HistorySources.Prior,
                p.PriorId,
                p.MedicineName,
                p.TakenOn);
        }

        foreach (var c in completed)
        {
            var localDate = DomainRules.GetStoreLocalDate(c.CompletedAtUtc, c.StoreTimeZone);
            merged[(HistorySources.Completed, c.ItemId)] = new HistoryEntryDto(
                HistorySources.Completed,
                c.ItemId,
                c.MedicineNameSnapshot,
                localDate);
        }

        // KAN-5 Decision 4: Known takenOn desc, null last, tie-break by source asc then reference asc.
        var sorted = merged.Values
            .OrderBy(e => e.TakenOn.HasValue ? 0 : 1)
            .ThenByDescending(e => e.TakenOn)
            .ThenBy(e => e.Source, StringComparer.Ordinal)
            .ThenBy(e => e.Reference, StringComparer.Ordinal)
            .ToList();

        var utcNow = clock.UtcNow;
        await RecordAuditAsync(ctx, "HistoryRead", AuditOutcomes.Allowed, "HISTORY_VIEWED", customer.CustomerId, utcNow, ct);
        await repo.SaveChangesAsync(ct);

        return new MedicationHistoryDto(
            customer.HistoryReviewedAt,
            DomainRules.ComputeReviewStatus(customer.HistoryReviewedAt, sorted.Count),
            sorted);
    }

    private async Task<(Customer Customer, Store Store)> ValidateVerifiedEncounterAsync(
        AuthenticatedContext ctx,
        string customerId,
        string? requestId,
        CancellationToken ct)
    {
        if (!DomainRules.IsValidIdentifier(customerId))
        {
            throw ApiProblemException.BadRequest(ProblemCodes.InvalidRequest, "customerId");
        }

        if (!DomainRules.IsValidIdentifier(requestId))
        {
            throw ApiProblemException.BadRequest(ProblemCodes.InvalidRequest, "X-Request-Id");
        }

        var assignmentId = ctx.SingleCounterAssignmentId
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        var storeId = ctx.SingleCounterStoreId
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);

        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        if (encounter is null ||
            !encounter.IsBound ||
            encounter.ContextVersion != ctx.Session.ContextVersion ||
            !string.Equals(encounter.RequestId, requestId, StringComparison.Ordinal) ||
            !string.Equals(encounter.AssignmentId, assignmentId, StringComparison.Ordinal))
        {
            await RecordAuditAsync(ctx, "EncounterCheck", AuditOutcomes.Denied, "ENCOUNTER_MISSING", customerId, clock.UtcNow, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        var req = await repo.FindPrescriptionRequestAsync(requestId!, false, ct);
        if (req is null ||
            !string.Equals(req.CustomerId, customerId, StringComparison.Ordinal) ||
            req.Revision != encounter.RequestRevision)
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        var customer = await repo.FindCustomerAsync(customerId, ct);
        if (customer is null || !customer.IsActive || customer.IdentityVersion != encounter.IdentityVersion)
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        var store = await repo.FindStoreAsync(storeId, ct)
            ?? throw ApiProblemException.NotFound();

        return (customer, store);
    }

    private Task RecordAuditAsync(
        AuthenticatedContext ctx,
        string action,
        string outcome,
        string reason,
        string? targetRef,
        DateTime utcNow,
        CancellationToken ct) =>
        repo.AddAuditEventAsync(new AuditEvent
        {
            EventId = ids.NewId("EVT"),
            AtUtc = utcNow,
            ActorStaffId = ctx.Staff.StaffId,
            Role = ctx.ActiveRole == StaffRoles.None ? null : ctx.ActiveRole,
            ScopeSnapshot = ctx.BuildScopeSnapshotJson(),
            Action = action,
            Outcome = outcome,
            Reason = reason,
            TargetRef = targetRef,
            CorrelationId = ctx.CorrelationId
        }, ct);
}
