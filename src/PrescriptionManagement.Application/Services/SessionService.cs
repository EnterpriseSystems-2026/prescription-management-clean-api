using System.Text.Json;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Application.Security;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Errors;
using PrescriptionManagement.Domain.Rules;

namespace PrescriptionManagement.Application.Services;

public sealed class SessionService(
    IPrescriptionRepository repo,
    IClock clock,
    IIdGenerator ids,
    IPasswordHasher passwordHasher)
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    public async Task<LoginResult> LoginAsync(
        CredentialsRequest request,
        string correlationId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput);
        }

        var utcNow = clock.UtcNow;
        var normalized = request.Username.Trim().ToUpperInvariant();
        var account = await repo.FindStaffAccountByNormalizedUserNameAsync(normalized, ct);

        if (account is null || !account.IsActive || !passwordHasher.Verify(request.Password, account.PasswordHash))
        {
            await AppendAuditAsync(null, null, [], "StaffLogin", AuditOutcomes.Denied, "INVALID_CREDENTIALS", null, correlationId, utcNow, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.Unauthenticated();
        }

        var staff = await repo.FindStaffByIdentityRefAsync(account.IdentityRef, ct);
        if (staff is null)
        {
            await AppendAuditAsync(null, null, [], "StaffLogin", AuditOutcomes.Denied, "STAFF_NOT_FOUND", null, correlationId, utcNow, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.Unauthenticated();
        }

        var (rawTicket, digest) = ids.GenerateSessionTicket();
        var session = new StaffSession
        {
            SessionId = ids.NewId("SES"),
            StaffId = staff.StaffId,
            TicketDigest = digest,
            SelectedRole = StaffRoles.None,
            GrantId = null,
            ContextVersion = 1,
            IssuedAt = utcNow,
            LastSeen = utcNow,
            ExpiresAt = utcNow.Add(SessionLifetime),
            RevokedAt = null
        };

        await using var tx = await repo.BeginTransactionAsync(ct);
        await repo.AddSessionAsync(session, ct);
        await AppendAuditAsync(staff.StaffId, null, [], "StaffLogin", AuditOutcomes.Allowed, "LOGIN_SUCCESS", session.SessionId, correlationId, utcNow, ct);
        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var grants = await GetActiveGrantsAsync(staff.StaffId, utcNow, ct);
        var dto = new SessionDto(
            staff.StaffId,
            staff.DisplayName,
            session.ContextVersion,
            grants,
            [],
            session.ExpiresAt);

        return new LoginResult(dto, rawTicket);
    }

    public async Task<AuthenticatedContext> ResolveSessionAsync(
        string? rawTicket,
        string correlationId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawTicket))
        {
            throw ApiProblemException.Unauthenticated();
        }

        var utcNow = clock.UtcNow;
        var digest = ids.HashTicket(rawTicket);
        var session = await repo.FindSessionByTicketDigestAsync(digest, ct);
        if (session is null || !session.IsActiveAt(utcNow))
        {
            throw ApiProblemException.Unauthenticated();
        }

        var staff = await repo.FindStaffByIdAsync(session.StaffId, ct)
            ?? throw ApiProblemException.Unauthenticated();

        if (session.SelectedRole == StaffRoles.None)
        {
            return new AuthenticatedContext(session, staff, StaffRoles.None, [], [], null, correlationId);
        }

        if (session.SelectedRole == StaffRoles.Administrator)
        {
            var orgGrants = await repo.GetOrganisationGrantsAsync(staff.StaffId, ct);
            var activeGrant = orgGrants.FirstOrDefault(g =>
                string.Equals(g.GrantId, session.GrantId, StringComparison.Ordinal) && g.IsActiveAt(utcNow));

            if (activeGrant is null)
            {
                throw ApiProblemException.Forbidden(ProblemCodes.ContextRevoked);
            }

            return new AuthenticatedContext(session, staff, StaffRoles.Administrator, [], [], activeGrant.GrantId, correlationId);
        }

        var selectedLinks = await repo.GetSessionAssignmentsAsync(session.SessionId, ct);
        if (selectedLinks.Count == 0)
        {
            throw ApiProblemException.Forbidden(ProblemCodes.ContextRevoked);
        }

        var allAssignments = await repo.GetStaffAssignmentsAsync(staff.StaffId, ct);
        var activeAssignments = new List<StaffAssignment>();

        foreach (var link in selectedLinks)
        {
            var match = allAssignments.FirstOrDefault(a =>
                string.Equals(a.AssignmentId, link.AssignmentId, StringComparison.Ordinal) &&
                string.Equals(a.Role, session.SelectedRole, StringComparison.Ordinal) &&
                a.IsActiveAt(utcNow));

            if (match is null)
            {
                throw ApiProblemException.Forbidden(ProblemCodes.ContextRevoked);
            }

            activeAssignments.Add(match);
        }

        var storeIds = activeAssignments
            .Select(a => a.StoreId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        return new AuthenticatedContext(
            session,
            staff,
            session.SelectedRole,
            activeAssignments,
            storeIds,
            null,
            correlationId);
    }

    public async Task<SessionDto> GetSessionAsync(AuthenticatedContext ctx, CancellationToken ct = default)
    {
        var utcNow = clock.UtcNow;
        var grants = await GetActiveGrantsAsync(ctx.Staff.StaffId, utcNow, ct);
        var activeIds = ctx.ActiveRole == StaffRoles.Administrator
            ? (ctx.ActiveOrganisationGrantId is not null ? new[] { ctx.ActiveOrganisationGrantId } : Array.Empty<string>())
            : ctx.ActiveAssignments.Select(a => a.AssignmentId).OrderBy(x => x, StringComparer.Ordinal).ToArray();

        return new SessionDto(
            ctx.Staff.StaffId,
            ctx.Staff.DisplayName,
            ctx.Session.ContextVersion,
            grants,
            activeIds,
            ctx.Session.ExpiresAt);
    }

    public async Task<WorkspaceSwitchResult> ChooseWorkspaceAsync(
        AuthenticatedContext ctx,
        int? contextVersion,
        WorkspaceChoiceRequest request,
        CancellationToken ct = default)
    {
        AuthorizationGuard.RequireContextVersion(ctx, contextVersion);

        if (request.GrantIds is null || request.GrantIds.Count == 0 || request.GrantIds.Count > 100)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "grantIds");
        }

        if (request.GrantIds.Any(id => !DomainRules.IsValidIdentifier(id)) ||
            request.GrantIds.Distinct(StringComparer.Ordinal).Count() != request.GrantIds.Count)
        {
            throw ApiProblemException.Unprocessable(ProblemCodes.InvalidInput, "grantIds");
        }

        var utcNow = clock.UtcNow;
        var assignments = (await repo.GetStaffAssignmentsAsync(ctx.Staff.StaffId, ct))
            .Where(a => a.IsActiveAt(utcNow))
            .ToDictionary(a => a.AssignmentId, StringComparer.Ordinal);
        var orgGrants = (await repo.GetOrganisationGrantsAsync(ctx.Staff.StaffId, ct))
            .Where(g => g.IsActiveAt(utcNow))
            .ToDictionary(g => g.GrantId, StringComparer.Ordinal);

        var matchedOrg = request.GrantIds.Where(orgGrants.ContainsKey).ToList();
        var matchedAssign = request.GrantIds.Where(assignments.ContainsKey).ToList();

        if (matchedOrg.Count + matchedAssign.Count != request.GrantIds.Count)
        {
            await AppendAuditAsync(ctx.Staff.StaffId, ctx.ActiveRole == StaffRoles.None ? null : ctx.ActiveRole,
                ctx.ActiveStoreIds, "WorkspaceSelect", AuditOutcomes.Denied, "UNGRANTED_SELECTION", null, ctx.CorrelationId, utcNow, ct);
            await repo.SaveChangesAsync(ct);
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        // Administrator grant cannot be mixed with store assignments and must be single.
        string newRole;
        string? newOrgGrantId = null;
        var newSessionAssignments = new List<SessionAssignment>();
        var newStoreIds = new List<string>();

        if (matchedOrg.Count > 0)
        {
            if (matchedAssign.Count > 0 || matchedOrg.Count != 1)
            {
                throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
            }

            newRole = StaffRoles.Administrator;
            newOrgGrantId = matchedOrg[0];
        }
        else
        {
            var chosen = matchedAssign.Select(id => assignments[id]).ToList();
            var roles = chosen.Select(a => a.Role).Distinct(StringComparer.Ordinal).ToList();
            if (roles.Count != 1)
            {
                throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
            }

            newRole = roles[0];
            if (newRole is StaffRoles.Counter or StaffRoles.Inventory && chosen.Count != 1)
            {
                throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
            }

            newSessionAssignments = chosen.Select(a => new SessionAssignment
            {
                SessionId = ctx.Session.SessionId,
                AssignmentId = a.AssignmentId,
                StaffId = ctx.Staff.StaffId,
                Role = a.Role
            }).ToList();

            newStoreIds = chosen.Select(a => a.StoreId).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        var (rawTicket, digest) = ids.GenerateSessionTicket();
        await using var tx = await repo.BeginTransactionAsync(ct);

        ctx.Session.TicketDigest = digest;
        ctx.Session.SelectedRole = newRole;
        ctx.Session.GrantId = newOrgGrantId;
        ctx.Session.ContextVersion += 1;
        ctx.Session.LastSeen = utcNow;

        await repo.ReplaceSessionAssignmentsAsync(ctx.Session.SessionId, newSessionAssignments, ct);

        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        encounter?.ClearBinding(ctx.Session.ContextVersion);

        await AppendAuditAsync(
            ctx.Staff.StaffId,
            newRole,
            newStoreIds,
            "WorkspaceSelect",
            AuditOutcomes.Allowed,
            "WORKSPACE_UPDATED",
            ctx.Session.SessionId,
            ctx.CorrelationId,
            utcNow,
            ct);

        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var allGrants = await GetActiveGrantsAsync(ctx.Staff.StaffId, utcNow, ct);
        var dto = new SessionDto(
            ctx.Staff.StaffId,
            ctx.Staff.DisplayName,
            ctx.Session.ContextVersion,
            allGrants,
            request.GrantIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            ctx.Session.ExpiresAt);

        return new WorkspaceSwitchResult(dto, rawTicket);
    }

    public async Task LogoutAsync(AuthenticatedContext ctx, CancellationToken ct = default)
    {
        var utcNow = clock.UtcNow;
        await using var tx = await repo.BeginTransactionAsync(ct);

        ctx.Session.RevokedAt = utcNow;
        var encounter = await repo.FindEncounterAsync(ctx.Session.SessionId, ct);
        encounter?.ClearBinding(ctx.Session.ContextVersion);

        await AppendAuditAsync(
            ctx.Staff.StaffId,
            ctx.ActiveRole == StaffRoles.None ? null : ctx.ActiveRole,
            ctx.ActiveStoreIds,
            "StaffLogout",
            AuditOutcomes.Allowed,
            "SESSION_REVOKED",
            ctx.Session.SessionId,
            ctx.CorrelationId,
            utcNow,
            ct);

        await repo.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task<IReadOnlyList<GrantDto>> GetActiveGrantsAsync(string staffId, DateTime utcNow, CancellationToken ct)
    {
        var assignments = await repo.GetStaffAssignmentsAsync(staffId, ct);
        var orgGrants = await repo.GetOrganisationGrantsAsync(staffId, ct);

        var result = new List<GrantDto>();
        result.AddRange(assignments
            .Where(a => a.IsActiveAt(utcNow))
            .OrderBy(a => a.AssignmentId, StringComparer.Ordinal)
            .Select(a => new GrantDto(a.AssignmentId, a.Role, a.StoreId)));

        result.AddRange(orgGrants
            .Where(g => g.IsActiveAt(utcNow))
            .OrderBy(g => g.GrantId, StringComparer.Ordinal)
            .Select(g => new GrantDto(g.GrantId, StaffRoles.Administrator, null)));

        return result;
    }

    private Task AppendAuditAsync(
        string? staffId,
        string? role,
        IReadOnlyList<string> storeIds,
        string action,
        string outcome,
        string reason,
        string? targetRef,
        string correlationId,
        DateTime utcNow,
        CancellationToken ct)
    {
        var scopeJson = JsonSerializer.Serialize(new { role, storeIds });
        return repo.AddAuditEventAsync(new AuditEvent
        {
            EventId = ids.NewId("EVT"),
            AtUtc = utcNow,
            ActorStaffId = staffId,
            Role = role,
            ScopeSnapshot = scopeJson,
            Action = action,
            Outcome = outcome,
            Reason = reason,
            TargetRef = targetRef,
            CorrelationId = correlationId
        }, ct);
    }
}
