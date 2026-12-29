using System.Text.Json;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Errors;

namespace PrescriptionManagement.Application.Security;

public sealed record AuthenticatedContext(
    StaffSession Session,
    Staff Staff,
    string ActiveRole,
    IReadOnlyList<StaffAssignment> ActiveAssignments,
    IReadOnlyList<string> ActiveStoreIds,
    string? ActiveOrganisationGrantId,
    string CorrelationId)
{
    public string? SingleCounterAssignmentId =>
        ActiveRole == StaffRoles.Counter && ActiveAssignments.Count == 1
            ? ActiveAssignments[0].AssignmentId
            : null;

    public string? SingleCounterStoreId =>
        ActiveRole == StaffRoles.Counter && ActiveAssignments.Count == 1
            ? ActiveAssignments[0].StoreId
            : null;

    public string BuildScopeSnapshotJson() =>
        JsonSerializer.Serialize(new
        {
            role = ActiveRole == StaffRoles.None ? null : ActiveRole,
            storeIds = ActiveStoreIds,
            grantId = ActiveOrganisationGrantId
        });
}

public static class AuthorizationGuard
{
    public static void RequireContextVersion(AuthenticatedContext ctx, int? providedVersion)
    {
        if (providedVersion is null || providedVersion < 1)
        {
            throw ApiProblemException.BadRequest(ProblemCodes.InvalidRequest, "X-Context-Version");
        }

        if (providedVersion.Value != ctx.Session.ContextVersion)
        {
            throw ApiProblemException.Conflict(ProblemCodes.StaleContext);
        }
    }

    public static void RequireActiveWorkspace(AuthenticatedContext ctx)
    {
        if (ctx.ActiveRole == StaffRoles.None)
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }
    }

    public static void RequireRole(AuthenticatedContext ctx, params string[] allowedRoles)
    {
        RequireActiveWorkspace(ctx);
        if (!allowedRoles.Contains(ctx.ActiveRole, StringComparer.Ordinal))
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }
    }

    public static void RequireStoreAccess(AuthenticatedContext ctx, string storeId)
    {
        RequireActiveWorkspace(ctx);
        if (ctx.ActiveRole == StaffRoles.Administrator)
        {
            return;
        }

        if (!ctx.ActiveStoreIds.Contains(storeId, StringComparer.Ordinal))
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }
    }

    public static StaffAssignment RequireCounterAtStore(AuthenticatedContext ctx, string storeId)
    {
        RequireRole(ctx, StaffRoles.Counter);
        var assignment = ctx.ActiveAssignments.FirstOrDefault(a =>
            string.Equals(a.StoreId, storeId, StringComparison.Ordinal));
        if (assignment is null)
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        return assignment;
    }
}
