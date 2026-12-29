using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Application.Security;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Errors;
using PrescriptionManagement.Domain.Rules;

namespace PrescriptionManagement.Application.Services;

public sealed class PrescriptionSupplyService(
    IPrescriptionRepository repo,
    IClock clock,
    IIdGenerator ids,
    ICustomerMatchThrottle throttle)
{
    /// <summary>
    /// GET /api/v1/prescriptions/{requestId} — Recover VerificationStatus or original completed Request (KAN-7, KAN-8).
    /// </summary>
    public async Task<object> GetRequestAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string requestId,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);
        ValidateRequestId(requestId);

        var (req, storeId) = await LoadAndAuthorizeRequestAsync(ctx, requestId, forUpdate: false, ct);
        var item = await repo.FindRequestItemByRequestIdAsync(req.RequestId, ct);

        if (req.State == RequestStates.Completed)
        {
            var completion = await repo.FindCompletionAsync(req.RequestId, ct)
                ?? throw ApiProblemException.ServiceUnavailable(ProblemCodes.OutcomeUnknown);

            var receipt = BuildFrozenReceipt(req, storeId, item!, completion);
            await RecordAuditAsync(ctx, "ReceiptRead", AuditOutcomes.Allowed, "RECEIPT_RECOVERED", req.RequestId, ct);
            await repo.SaveChangesAsync(ct);

            return new PrescriptionRequestDto(
                req.RequestId,
                req.CustomerId,
                storeId,
                req.Revision,
                RequestStates.Completed,
                new LineDto(item!.MedicineId, item.Units),
                NextActions.Receipt,
                receipt);
        }

        var verifications = await repo.GetVerificationsForRequestAsync(req.RequestId, ct);
        var latestProductDob = verifications
            .Where(v => v.Revision == req.Revision && v.CheckType == VerificationCheckTypes.ProductDob)
            .OrderByDescending(v => v.CheckedAt)
            .FirstOrDefault();

        var productOutcome = req.State is RequestStates.Draft or RequestStates.PendingId or RequestStates.Cancelled
            ? null
            : latestProductDob?.Outcome;

        await RecordAuditAsync(ctx, "RequestStatusRead", AuditOutcomes.Allowed, "STATUS_READ", req.RequestId, ct);
        await repo.SaveChangesAsync(ct);

        return new VerificationStatusDto(req.RequestId, req.Revision, req.State, productOutcome);
    }

    /// <summary>
    /// PATCH /api/v1/prescriptions/{requestId} — Select or replace the whole line (KAN-7, KAN-8).
    /// </summary>
    public async Task<PrescriptionRequestDto> EditRequestAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string requestId,
        EditRequestDto edit,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);
        ValidateRequestId(requestId);

        if (edit.ExpectedRevision < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "expectedRevision");
        }

        if (!DomainRules.IsValidIdentifier(edit.MedicineId))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "medicineId");
        }

        if (edit.Units < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidQuantity, "units");
        }

        await using var tx = await repo.BeginTransactionAsync(ct);
        var (req, storeId) = await LoadAndAuthorizeRequestAsync(ctx, requestId, forUpdate: true, ct);
        var assignment = AuthorizationGuard.RequireCounterAtStore(ctx, storeId);

        if (RequestStates.IsTerminal(req.State))
        {
            throw ApiProblemException.Conflict(ProblemCodes.TerminalState);
        }

        if (req.Revision != edit.ExpectedRevision)
        {
            throw ApiProblemException.Conflict(ProblemCodes.StaleRevision);
        }

        var medicine = await repo.FindMedicineAsync(edit.MedicineId, ct)
            ?? throw ApiProblemException.NotFound(ProblemCodes.UnknownMedicine);

        var store = await repo.FindStoreAsync(storeId, ct)
            ?? throw ApiProblemException.NotFound();

        var utcNow = clock.UtcNow;
        var businessDate = DomainRules.GetStoreLocalDate(utcNow, store.TimeZone);
        var batches = await repo.GetStockBatchesAsync(storeId, medicine.MedicineId, forUpdate: false, ct);
        var usable = batches.Sum(b => (long)b.UsableUnitsOn(businessDate));
        if (usable < edit.Units)
        {
            throw ApiProblemException.Conflict(ProblemCodes.InsufficientStock);
        }

        var existingItem = await repo.FindRequestItemByRequestIdAsync(req.RequestId, ct);
        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        var customer = await repo.FindCustomerAsync(req.CustomerId, ct)
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);

        if (existingItem is null)
        {
            // First line selection: rev 1 -> 2, revalidate encounter & identity version, record rev-2 customerMatch.
            RequireValidEncounterForRequest(ctx, encounter, req, customer, assignment.AssignmentId);

            var newItem = new RequestItem
            {
                ItemId = ids.NewId("ITM"),
                RequestId = req.RequestId,
                MedicineId = medicine.MedicineId,
                Units = edit.Units
            };
            await repo.AddRequestItemAsync(newItem, ct);

            req.Revision += 1;
            req.State = medicine.DobCheck ? RequestStates.PendingId : RequestStates.Ready;
            req.UpdatedAt = utcNow;

            var rev2Verification = new Verification
            {
                EventId = ids.NewId("VER"),
                RequestId = req.RequestId,
                CheckedBy = assignment.AssignmentId,
                Revision = req.Revision,
                CheckType = VerificationCheckTypes.CustomerMatch,
                Outcome = VerificationOutcomes.Pass,
                CheckedAt = utcNow
            };
            await repo.AddVerificationAsync(rev2Verification, ct);

            encounter!.Bind(
                ctx.Session.ContextVersion,
                req.RequestId,
                rev2Verification.EventId,
                assignment.AssignmentId,
                req.Revision,
                customer.IdentityVersion);

            await RecordAuditAsync(ctx, "RequestEdit", AuditOutcomes.Allowed, "LINE_SELECTED", req.RequestId, ct);
            await repo.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return new PrescriptionRequestDto(
                req.RequestId,
                req.CustomerId,
                storeId,
                req.Revision,
                req.State,
                new LineDto(newItem.MedicineId, newItem.Units),
                DomainRules.ComputeNextAction(req.State, true, true),
                null);
        }

        // Subsequent edit: increment revision once, clear binding, return to draft (matchAgain).
        existingItem.MedicineId = medicine.MedicineId;
        existingItem.Units = edit.Units;
        req.Revision += 1;
        req.State = RequestStates.Draft;
        req.UpdatedAt = utcNow;

        encounter?.ClearBinding(ctx.Session.ContextVersion);

        await RecordAuditAsync(ctx, "RequestEdit", AuditOutcomes.Allowed, "LINE_REPLACED", req.RequestId, ct);
        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PrescriptionRequestDto(
            req.RequestId,
            req.CustomerId,
            storeId,
            req.Revision,
            req.State,
            new LineDto(existingItem.MedicineId, existingItem.Units),
            NextActions.MatchAgain,
            null);
    }

    /// <summary>
    /// POST /api/v1/prescriptions/{requestId}/verifications — Customer recheck or Product DOB decision (KAN-7).
    /// </summary>
    public async Task<PrescriptionRequestDto> VerifyRequestAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string requestId,
        VerificationRequestDto verification,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);
        ValidateRequestId(requestId);

        if (verification.ExpectedRevision < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "expectedRevision");
        }

        if (verification.Type == VerificationCheckTypes.CustomerMatch)
        {
            return await HandleCustomerRecheckAsync(ctx, requestId, verification, ct);
        }

        if (verification.Type == VerificationCheckTypes.ProductDob)
        {
            return await HandleProductDobDecisionAsync(ctx, requestId, verification, ct);
        }

        throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "type");
    }

    /// <summary>
    /// POST /api/v1/prescriptions/{requestId}/confirm — Atomic FEFO deduction, frozen receipt & idempotent retry (KAN-8, KAN-9).
    /// </summary>
    public async Task<ReceiptDto> ConfirmRequestAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string requestId,
        RevisionRequestDto revisionRequest,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);
        ValidateRequestId(requestId);

        if (revisionRequest.ExpectedRevision < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "expectedRevision");
        }

        await using var tx = await repo.BeginTransactionAsync(ct);
        var (req, storeId) = await LoadAndAuthorizeRequestAsync(ctx, requestId, forUpdate: true, ct);
        var assignment = AuthorizationGuard.RequireCounterAtStore(ctx, storeId);

        if (req.Revision != revisionRequest.ExpectedRevision)
        {
            throw ApiProblemException.Conflict(ProblemCodes.StaleRevision);
        }

        var item = await repo.FindRequestItemByRequestIdAsync(req.RequestId, ct);

        // Idempotent retry: already completed at this exact revision -> return original frozen receipt.
        if (req.State == RequestStates.Completed)
        {
            var existingCompletion = await repo.FindCompletionAsync(req.RequestId, ct)
                ?? throw ApiProblemException.ServiceUnavailable(ProblemCodes.OutcomeUnknown);

            var existingReceipt = BuildFrozenReceipt(req, storeId, item!, existingCompletion);
            await RecordAuditAsync(ctx, "PrescriptionConfirm", AuditOutcomes.Allowed, "RECEIPT_REPLAYED", req.RequestId, ct);
            await repo.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return existingReceipt;
        }

        if (RequestStates.IsTerminal(req.State))
        {
            throw ApiProblemException.Conflict(ProblemCodes.TerminalState);
        }

        if (req.State != RequestStates.Ready || item is null)
        {
            throw ApiProblemException.Conflict(ProblemCodes.NotReady);
        }

        var customer = await repo.FindCustomerAsync(req.CustomerId, ct)
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        RequireValidEncounterForRequest(ctx, encounter, req, customer, assignment.AssignmentId);

        var medicine = await repo.FindMedicineAsync(item.MedicineId, ct)
            ?? throw ApiProblemException.NotFound(ProblemCodes.UnknownMedicine);

        // Recheck product DOB rule at confirmation time (a newly enabled DOB check blocks old approval!).
        if (medicine.DobCheck)
        {
            var verifications = await repo.GetVerificationsForRequestAsync(req.RequestId, ct);
            var hasDobPass = verifications.Any(v =>
                v.Revision == req.Revision &&
                v.CheckType == VerificationCheckTypes.ProductDob &&
                v.Outcome == VerificationOutcomes.Pass);

            if (!hasDobPass)
            {
                throw ApiProblemException.Conflict(ProblemCodes.RuleChanged);
            }
        }

        var store = await repo.FindStoreAsync(storeId, ct)
            ?? throw ApiProblemException.NotFound();

        var utcNow = clock.UtcNow;
        var businessDate = DomainRules.GetStoreLocalDate(utcNow, store.TimeZone);

        // Lock eligible stock rows in deterministic order and allocate FEFO.
        var batches = await repo.GetStockBatchesAsync(storeId, medicine.MedicineId, forUpdate: true, ct);
        var plan = DomainRules.PlanFefoAllocation(batches, item.Units, businessDate);
        if (!plan.Succeeded)
        {
            await tx.RollbackAsync(ct);
            throw ApiProblemException.Conflict(ProblemCodes.InsufficientStock);
        }

        var batchLookup = batches.ToDictionary(b => b.BatchId, StringComparer.Ordinal);
        var movements = new List<StockMovement>(plan.Allocations.Count);
        foreach (var alloc in plan.Allocations)
        {
            var batch = batchLookup[alloc.BatchId];
            if (batch.OnHand < alloc.DeductedUnits)
            {
                await tx.RollbackAsync(ct);
                throw ApiProblemException.Conflict(ProblemCodes.InsufficientStock);
            }

            batch.OnHand -= alloc.DeductedUnits;
            movements.Add(new StockMovement
            {
                ItemId = item.ItemId,
                BatchId = batch.BatchId,
                Units = alloc.DeductedUnits
            });
        }

        item.MedicineNameSnapshot = medicine.DisplayName;
        item.UsableAfter = plan.UsableAfter;

        var completion = new Completion
        {
            RequestId = req.RequestId,
            ReceiptRef = ids.NewId("RCP"),
            ConfirmedBy = assignment.AssignmentId,
            CompletedAt = utcNow
        };

        req.State = RequestStates.Completed;
        req.UpdatedAt = utcNow;

        await repo.AddStockMovementsAsync(movements, ct);
        await repo.AddCompletionAsync(completion, ct);
        await RecordAuditAsync(ctx, "PrescriptionConfirm", AuditOutcomes.Allowed, "CONFIRMED", completion.ReceiptRef, ct);

        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return BuildFrozenReceipt(req, storeId, item, completion);
    }

    /// <summary>
    /// POST /api/v1/prescriptions/{requestId}/cancel — Safely cancel an open request (KAN-7, KAN-8).
    /// </summary>
    public async Task<PrescriptionRequestDto> CancelRequestAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        string requestId,
        RevisionRequestDto revisionRequest,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);
        AuthorizationGuard.RequireRole(ctx, StaffRoles.Counter);
        ValidateRequestId(requestId);

        if (revisionRequest.ExpectedRevision < 1)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "expectedRevision");
        }

        await using var tx = await repo.BeginTransactionAsync(ct);
        var (req, storeId) = await LoadAndAuthorizeRequestAsync(ctx, requestId, forUpdate: true, ct);
        AuthorizationGuard.RequireCounterAtStore(ctx, storeId);

        if (RequestStates.IsTerminal(req.State))
        {
            throw ApiProblemException.Conflict(ProblemCodes.TerminalState);
        }

        if (req.Revision != revisionRequest.ExpectedRevision)
        {
            throw ApiProblemException.Conflict(ProblemCodes.StaleRevision);
        }

        req.State = RequestStates.Cancelled;
        req.UpdatedAt = clock.UtcNow;

        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        encounter?.ClearBinding(ctx.Session.ContextVersion);

        var item = await repo.FindRequestItemByRequestIdAsync(req.RequestId, ct);

        await RecordAuditAsync(ctx, "PrescriptionCancel", AuditOutcomes.Allowed, "CANCELLED", req.RequestId, ct);
        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PrescriptionRequestDto(
            req.RequestId,
            req.CustomerId,
            storeId,
            req.Revision,
            RequestStates.Cancelled,
            item is null ? null : new LineDto(item.MedicineId, item.Units),
            NextActions.Stop,
            null);
    }

    private async Task<PrescriptionRequestDto> HandleCustomerRecheckAsync(
        AuthenticatedContext ctx,
        string requestId,
        VerificationRequestDto verification,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(verification.Name) || verification.BirthDate is null)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput);
        }

        var utcNow = clock.UtcNow;
        var (allowed, retryAfter) = throttle.TryConsume(ctx.Staff.StaffId, utcNow);
        if (!allowed)
        {
            await RecordAuditAsync(ctx, "CustomerRecheck", AuditOutcomes.Denied, "RATE_LIMITED", requestId, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.RateLimited(retryAfter);
        }

        await using var tx = await repo.BeginTransactionAsync(ct);
        var (req, storeId) = await LoadAndAuthorizeRequestAsync(ctx, requestId, forUpdate: true, ct);
        var assignment = AuthorizationGuard.RequireCounterAtStore(ctx, storeId);

        if (RequestStates.IsTerminal(req.State))
        {
            throw ApiProblemException.Conflict(ProblemCodes.TerminalState);
        }

        if (req.Revision != verification.ExpectedRevision)
        {
            throw ApiProblemException.Conflict(ProblemCodes.StaleRevision);
        }

        if (req.State != RequestStates.Draft)
        {
            throw ApiProblemException.Conflict(ProblemCodes.NotReady);
        }

        var item = await repo.FindRequestItemByRequestIdAsync(req.RequestId, ct)
            ?? throw ApiProblemException.Conflict(ProblemCodes.NotReady);

        var customer = await repo.FindCustomerAsync(req.CustomerId, ct);
        var matched = customer is not null &&
                      customer.IsActive &&
                      customer.BirthDate == verification.BirthDate.Value &&
                      DomainRules.CustomerNameMatches(customer.FullName, verification.Name);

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

        if (!matched || customer is null)
        {
            await RecordAuditAsync(ctx, "CustomerRecheck", AuditOutcomes.Denied, "MATCH_FAILED", req.RequestId, ct);
            await repo.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            throw ApiProblemException.Forbidden(ProblemCodes.MatchFailed);
        }

        var medicine = await repo.FindMedicineAsync(item.MedicineId, ct)
            ?? throw ApiProblemException.NotFound(ProblemCodes.UnknownMedicine);

        var ver = new Verification
        {
            EventId = ids.NewId("VER"),
            RequestId = req.RequestId,
            CheckedBy = assignment.AssignmentId,
            Revision = req.Revision,
            CheckType = VerificationCheckTypes.CustomerMatch,
            Outcome = VerificationOutcomes.Pass,
            CheckedAt = utcNow
        };
        await repo.AddVerificationAsync(ver, ct);

        req.State = medicine.DobCheck ? RequestStates.PendingId : RequestStates.Ready;
        req.UpdatedAt = utcNow;

        encounter.Bind(
            ctx.Session.ContextVersion,
            req.RequestId,
            ver.EventId,
            assignment.AssignmentId,
            req.Revision,
            customer.IdentityVersion);

        await RecordAuditAsync(ctx, "CustomerRecheck", AuditOutcomes.Allowed, "RECHECK_PASSED", req.RequestId, ct);
        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PrescriptionRequestDto(
            req.RequestId,
            req.CustomerId,
            storeId,
            req.Revision,
            req.State,
            new LineDto(item.MedicineId, item.Units),
            DomainRules.ComputeNextAction(req.State, true, true),
            null);
    }

    private async Task<PrescriptionRequestDto> HandleProductDobDecisionAsync(
        AuthenticatedContext ctx,
        string requestId,
        VerificationRequestDto verification,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(verification.Outcome) ||
            !VerificationOutcomes.IsValidProductOutcome(verification.Outcome))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "outcome");
        }

        await using var tx = await repo.BeginTransactionAsync(ct);
        var (req, storeId) = await LoadAndAuthorizeRequestAsync(ctx, requestId, forUpdate: true, ct);
        var assignment = AuthorizationGuard.RequireCounterAtStore(ctx, storeId);

        if (RequestStates.IsTerminal(req.State))
        {
            throw ApiProblemException.Conflict(ProblemCodes.TerminalState);
        }

        if (req.Revision != verification.ExpectedRevision)
        {
            throw ApiProblemException.Conflict(ProblemCodes.StaleRevision);
        }

        if (req.State != RequestStates.PendingId)
        {
            throw ApiProblemException.Conflict(ProblemCodes.NotReady);
        }

        var item = await repo.FindRequestItemByRequestIdAsync(req.RequestId, ct)
            ?? throw ApiProblemException.Conflict(ProblemCodes.NotReady);

        var customer = await repo.FindCustomerAsync(req.CustomerId, ct)
            ?? throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        RequireValidEncounterForRequest(ctx, encounter, req, customer, assignment.AssignmentId);

        var medicine = await repo.FindMedicineAsync(item.MedicineId, ct)
            ?? throw ApiProblemException.NotFound(ProblemCodes.UnknownMedicine);

        if (!medicine.DobCheck)
        {
            throw ApiProblemException.Conflict(ProblemCodes.RuleChanged);
        }

        var utcNow = clock.UtcNow;
        var ver = new Verification
        {
            EventId = ids.NewId("VER"),
            RequestId = req.RequestId,
            CheckedBy = assignment.AssignmentId,
            Revision = req.Revision,
            CheckType = VerificationCheckTypes.ProductDob,
            Outcome = verification.Outcome,
            CheckedAt = utcNow
        };
        await repo.AddVerificationAsync(ver, ct);

        if (verification.Outcome == VerificationOutcomes.Pass)
        {
            req.State = RequestStates.Ready;
        }
        else
        {
            req.State = RequestStates.Refused;
            encounter?.ClearBinding(ctx.Session.ContextVersion);
        }

        req.UpdatedAt = utcNow;

        await RecordAuditAsync(
            ctx,
            "ProductDobCheck",
            verification.Outcome == VerificationOutcomes.Pass ? AuditOutcomes.Allowed : AuditOutcomes.Denied,
            $"DOB_{verification.Outcome.ToUpperInvariant()}",
            req.RequestId,
            ct);

        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new PrescriptionRequestDto(
            req.RequestId,
            req.CustomerId,
            storeId,
            req.Revision,
            req.State,
            new LineDto(item.MedicineId, item.Units),
            DomainRules.ComputeNextAction(req.State, true, req.State == RequestStates.Ready),
            null);
    }

    private async Task<(PrescriptionRequest Request, string StoreId)> LoadAndAuthorizeRequestAsync(
        AuthenticatedContext ctx,
        string requestId,
        bool forUpdate,
        CancellationToken ct)
    {
        var req = await repo.FindPrescriptionRequestAsync(requestId, forUpdate, ct)
            ?? throw ApiProblemException.NotFound();

        var openingAssignment = await repo.FindAssignmentByIdAsync(req.OpenedBy, ct)
            ?? throw ApiProblemException.NotFound();

        AuthorizationGuard.RequireStoreAccess(ctx, openingAssignment.StoreId);
        return (req, openingAssignment.StoreId);
    }

    private static void RequireValidEncounterForRequest(
        AuthenticatedContext ctx,
        SessionEncounter? encounter,
        PrescriptionRequest req,
        Customer customer,
        string assignmentId)
    {
        if (encounter is null ||
            !encounter.IsBound ||
            encounter.ContextVersion != ctx.Session.ContextVersion ||
            !string.Equals(encounter.RequestId, req.RequestId, StringComparison.Ordinal) ||
            !string.Equals(encounter.AssignmentId, assignmentId, StringComparison.Ordinal) ||
            encounter.RequestRevision != req.Revision ||
            !customer.IsActive ||
            encounter.IdentityVersion != customer.IdentityVersion)
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }
    }

    private static ReceiptDto BuildFrozenReceipt(
        PrescriptionRequest req,
        string storeId,
        RequestItem item,
        Completion completion)
    {
        var usableAfter = item.UsableAfter ?? 0;
        var usableBefore = usableAfter + item.Units;
        var lowStock = DomainRules.IsLowStock(usableAfter);
        var warningText = DomainRules.FormatLowStockWarning(storeId, item.MedicineId, usableAfter);

        return new ReceiptDto(
            completion.ReceiptRef,
            req.RequestId,
            req.Revision,
            req.CustomerId,
            storeId,
            completion.CompletedAt,
            [
                new ReceiptLineDto(
                    item.MedicineId,
                    item.Units,
                    usableBefore,
                    usableAfter,
                    lowStock,
                    warningText)
            ]);
    }

    private static void ValidateRequestId(string requestId)
    {
        if (!DomainRules.IsValidIdentifier(requestId))
        {
            throw ApiProblemException.BadRequest(ProblemCodes.InvalidRequest, "requestId");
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
