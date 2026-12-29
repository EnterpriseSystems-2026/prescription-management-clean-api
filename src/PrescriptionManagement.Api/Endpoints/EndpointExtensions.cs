using PrescriptionManagement.Api.Middleware;
using PrescriptionManagement.Api.Security;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Application.Security;
using PrescriptionManagement.Application.Services;

namespace PrescriptionManagement.Api.Endpoints;

public static class EndpointExtensions
{
    public static IEndpointRouteBuilder MapPrescriptionApi(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health/ready", (HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-store";
            return TypedResults.Ok(new { status = "ready" });
        })
        .WithName("GetReadiness")
        .WithSummary("Check that the API host can serve requests.");

        var v1 = app.MapGroup("/api/v1");

        MapSessionEndpoints(v1);
        MapCustomerEndpoints(v1);
        MapInventoryEndpoints(v1);
        MapSupplyEndpoints(v1);
        MapReportingAndAuditEndpoints(v1);

        return app;
    }

    private static void MapSessionEndpoints(RouteGroupBuilder v1)
    {
        var group = v1.MapGroup("/session").WithTags("Staff sessions");

        group.MapGet("/csrf", (HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var token = CsrfAndCookieHelper.IssueCsrfToken(http);
            return TypedResults.Ok(new CsrfResponse(token));
        }).WithName("getCsrf");

        group.MapPost("", async (
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            CredentialsRequest body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var correlationId = ApiExceptionHandler.NormalizeCorrelationId(http.TraceIdentifier);
            var result = await sessions.LoginAsync(body, correlationId, ct);

            CsrfAndCookieHelper.SetSessionCookie(http, result.RawTicket, result.Session.ExpiresAt);
            return TypedResults.Ok(result.Session);
        }).WithName("login");

        group.MapGet("", async (HttpContext http, SessionService sessions, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await sessions.GetSessionAsync(ctx, ct);
            return TypedResults.Ok(dto);
        }).WithName("getSession");

        group.MapPut("/workspace", async (
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            WorkspaceChoiceRequest body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            var version = CsrfAndCookieHelper.ReadContextVersion(http);
            var result = await sessions.ChooseWorkspaceAsync(ctx, version, body, ct);

            CsrfAndCookieHelper.SetSessionCookie(http, result.RawTicket, result.Session.ExpiresAt);
            return TypedResults.Ok(result.Session);
        }).WithName("chooseWorkspace");

        group.MapPost("/logout", async (
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            await sessions.LogoutAsync(ctx, ct);

            CsrfAndCookieHelper.ExpireSessionCookies(http);
            return TypedResults.NoContent();
        }).WithName("logout");
    }

    private static void MapCustomerEndpoints(RouteGroupBuilder v1)
    {
        var group = v1.MapGroup("/customers").WithTags("Customers");

        group.MapGet("/{customerId}", async (
            string customerId,
            HttpContext http,
            SessionService sessions,
            CustomerService customers,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await customers.GetCustomerProfileAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                customerId,
                CsrfAndCookieHelper.ReadRequestIdHeader(http),
                ct);
            return TypedResults.Ok(dto);
        }).WithName("getCustomer");

        group.MapGet("/{customerId}/medication-history", async (
            string customerId,
            HttpContext http,
            SessionService sessions,
            CustomerService customers,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await customers.GetMedicationHistoryAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                customerId,
                CsrfAndCookieHelper.ReadRequestIdHeader(http),
                ct);
            return TypedResults.Ok(dto);
        }).WithName("getHistory");
    }

    private static void MapInventoryEndpoints(RouteGroupBuilder v1)
    {
        var group = v1.MapGroup("/stores").WithTags("Inventory");

        group.MapGet("/{storeId}/availability", async (
            string storeId,
            string? medicineId,
            HttpContext http,
            SessionService sessions,
            InventoryService inventory,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await inventory.GetAvailabilityAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                storeId,
                medicineId,
                ct);
            return TypedResults.Ok(dto);
        }).WithName("getAvailability");

        group.MapGet("/{storeId}/inventory", async (
            string storeId,
            string? medicineId,
            HttpContext http,
            SessionService sessions,
            InventoryService inventory,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await inventory.GetInventoryAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                storeId,
                medicineId,
                ct);
            return TypedResults.Ok(dto);
        }).WithName("getInventory");
    }

    private static void MapSupplyEndpoints(RouteGroupBuilder v1)
    {
        var group = v1.MapGroup("/prescriptions").WithTags("Supply");

        group.MapPost("", async (
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            CustomerService customers,
            CustomerMatchRequest body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await customers.OpenRequestAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                body,
                ct);
            return TypedResults.Created($"/api/v1/prescriptions/{dto.RequestId}", dto);
        }).WithName("openRequest");

        group.MapGet("/{requestId}", async (
            string requestId,
            HttpContext http,
            SessionService sessions,
            PrescriptionSupplyService supply,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var result = await supply.GetRequestAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                requestId,
                ct);
            return TypedResults.Ok(result);
        }).WithName("getRequest");

        group.MapPatch("/{requestId}", async (
            string requestId,
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            PrescriptionSupplyService supply,
            EditRequestDto body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await supply.EditRequestAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                requestId,
                body,
                ct);
            return TypedResults.Ok(dto);
        }).WithName("editRequest");

        group.MapPost("/{requestId}/verifications", async (
            string requestId,
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            PrescriptionSupplyService supply,
            VerificationRequestDto body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await supply.VerifyRequestAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                requestId,
                body,
                ct);
            return TypedResults.Ok(dto);
        }).WithName("verifyRequest");

        group.MapPost("/{requestId}/confirm", async (
            string requestId,
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            PrescriptionSupplyService supply,
            RevisionRequestDto body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await supply.ConfirmRequestAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                requestId,
                body,
                ct);
            return TypedResults.Ok(dto);
        }).WithName("confirmRequest");

        group.MapPost("/{requestId}/cancel", async (
            string requestId,
            HttpContext http,
            IConfiguration config,
            SessionService sessions,
            PrescriptionSupplyService supply,
            RevisionRequestDto body,
            CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            CsrfAndCookieHelper.RequireCsrfAndOrigin(http, config);

            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await supply.CancelRequestAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                requestId,
                body,
                ct);
            return TypedResults.Ok(dto);
        }).WithName("cancelRequest");
    }

    private static void MapReportingAndAuditEndpoints(RouteGroupBuilder v1)
    {
        v1.MapGet("/reports/prescriptions", async (
            HttpContext http,
            SessionService sessions,
            ReportingAndAuditService reporting,
            string[]? storeId,
            DateOnly? from,
            DateOnly? to,
            string? customerId,
            string? medicineId,
            int page = 1,
            int pageSize = 25,
            CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await reporting.GetPrescriptionReportAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                storeId,
                from,
                to,
                customerId,
                medicineId,
                page,
                pageSize,
                ct);
            return TypedResults.Ok(dto);
        })
        .WithTags("Reporting")
        .WithName("listPrescriptions");

        v1.MapGet("/audit-events", async (
            HttpContext http,
            SessionService sessions,
            ReportingAndAuditService reporting,
            DateTime start,
            DateTime end,
            string? action,
            int page = 1,
            int pageSize = 25,
            CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var ctx = await ResolveAsync(http, sessions, ct);
            var dto = await reporting.GetAuditEventsAsync(
                ctx,
                CsrfAndCookieHelper.ReadContextVersion(http),
                start,
                end,
                action,
                page,
                pageSize,
                ct);
            return TypedResults.Ok(dto);
        })
        .WithTags("Audit")
        .WithName("listAuditEvents");
    }

    private static Task<AuthenticatedContext> ResolveAsync(
        HttpContext http,
        SessionService sessions,
        CancellationToken ct)
    {
        var ticket = CsrfAndCookieHelper.ReadSessionTicket(http);
        var correlationId = ApiExceptionHandler.NormalizeCorrelationId(http.TraceIdentifier);
        return sessions.ResolveSessionAsync(ticket, correlationId, ct);
    }
}
