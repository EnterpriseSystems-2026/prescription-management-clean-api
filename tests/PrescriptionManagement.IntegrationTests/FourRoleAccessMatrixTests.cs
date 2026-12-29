using System.Net;
using System.Net.Http.Json;
using PrescriptionManagement.Application.Contracts;

namespace PrescriptionManagement.IntegrationTests;

/// <summary>
/// Verifies the KAN-50 four-role access matrix (Counter, Inventory, Manager, Administrator) and store boundaries.
/// </summary>
public sealed class FourRoleAccessMatrixTests
{
    [Fact]
    public async Task HealthReady_ReturnsReadyWithNoStore()
    {
        await using var factory = new TestApiFactory();
        var client = factory.CreateSecureClient();

        var res = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("no-store", res.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task SwaggerUiAndOpenApiSpec_Return200()
    {
        await using var factory = new TestApiFactory();
        var client = factory.CreateSecureClient();

        var specRes = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, specRes.StatusCode);

        var swaggerRes = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, swaggerRes.StatusCode);
    }

    [Fact]
    public async Task UnauthenticatedRequest_Returns401WithSessionChallenge()
    {
        await using var factory = new TestApiFactory();
        var client = factory.CreateSecureClient();

        var res = await client.GetAsync("/api/v1/session");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Contains("Session", res.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task CounterStaff_CanReadAssignedStoreAvailability_DeniedInventoryOtherStoreReportsAndAudit()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();
        var counter = await StaffClientSession.LoginAndSelectAsync(factory, "s001.example", "G1");

        // Allowed: Store A availability summary
        var availA = await counter.Client.SendAsync(counter.CreateRequest(HttpMethod.Get, "/api/v1/stores/A/availability?medicineId=M101"));
        Assert.Equal(HttpStatusCode.OK, availA.StatusCode);
        var dto = await availA.Content.ReadFromJsonAsync<AvailabilityDto>();
        Assert.NotNull(dto);
        Assert.Equal(10, dto.UsableUnits);
        Assert.False(dto.LowStock);

        // Denied: Store B availability (outside store scope)
        var availB = await counter.Client.SendAsync(counter.CreateRequest(HttpMethod.Get, "/api/v1/stores/B/availability?medicineId=M101"));
        Assert.Equal(HttpStatusCode.Forbidden, availB.StatusCode);

        // Denied: Store A batch-level inventory
        var invA = await counter.Client.SendAsync(counter.CreateRequest(HttpMethod.Get, "/api/v1/stores/A/inventory?medicineId=M101"));
        Assert.Equal(HttpStatusCode.Forbidden, invA.StatusCode);

        // Denied: Reports & Audit
        var rep = await counter.Client.SendAsync(counter.CreateRequest(HttpMethod.Get, "/api/v1/reports/prescriptions"));
        Assert.Equal(HttpStatusCode.Forbidden, rep.StatusCode);

        var audit = await counter.Client.SendAsync(counter.CreateRequest(HttpMethod.Get, "/api/v1/audit-events?start=2027-01-01T00:00:00Z&end=2027-01-20T00:00:00Z"));
        Assert.Equal(HttpStatusCode.Forbidden, audit.StatusCode);
    }

    [Fact]
    public async Task InventoryStaff_CanInspectAssignedStoreBatches_DeniedOtherStoreAndSupply()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();
        var inventory = await StaffClientSession.LoginAndSelectAsync(factory, "s005.example", "S005G0");

        // Allowed: Store B inventory
        var invB = await inventory.Client.SendAsync(inventory.CreateRequest(HttpMethod.Get, "/api/v1/stores/B/inventory?medicineId=M101"));
        Assert.Equal(HttpStatusCode.OK, invB.StatusCode);
        var batches = await invB.Content.ReadFromJsonAsync<InventoryBatchesDto>();
        Assert.NotNull(batches);
        Assert.Equal(24, batches.PhysicalUnits);
        Assert.Equal(24, batches.Summary.UsableUnits);

        // Denied: Store A inventory
        var invA = await inventory.Client.SendAsync(inventory.CreateRequest(HttpMethod.Get, "/api/v1/stores/A/inventory?medicineId=M101"));
        Assert.Equal(HttpStatusCode.Forbidden, invA.StatusCode);

        // Denied: Open prescription
        var openRes = await inventory.Client.SendAsync(inventory.CreateRequest(
            HttpMethod.Post,
            "/api/v1/prescriptions",
            new CustomerMatchRequest("C001", "Alex Example", new DateOnly(2000, 1, 15))));
        Assert.Equal(HttpStatusCode.Forbidden, openRes.StatusCode);
    }

    [Fact]
    public async Task Manager_ScopedToExplicitStores_DeniedUngrantedStoreAndAudit()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();
        var mgrA = await StaffClientSession.LoginAndSelectAsync(factory, "s007.example", "S007G0");

        // Allowed: Store A report
        var repA = await mgrA.Client.SendAsync(mgrA.CreateRequest(HttpMethod.Get, "/api/v1/reports/prescriptions?storeId=A"));
        Assert.Equal(HttpStatusCode.OK, repA.StatusCode);

        // Denied: Store B report
        var repB = await mgrA.Client.SendAsync(mgrA.CreateRequest(HttpMethod.Get, "/api/v1/reports/prescriptions?storeId=B"));
        Assert.Equal(HttpStatusCode.Forbidden, repB.StatusCode);

        // Denied: Audit events
        var audit = await mgrA.Client.SendAsync(mgrA.CreateRequest(HttpMethod.Get, "/api/v1/audit-events?start=2027-01-01T00:00:00Z&end=2027-01-20T00:00:00Z"));
        Assert.Equal(HttpStatusCode.Forbidden, audit.StatusCode);
    }

    [Fact]
    public async Task Administrator_CanReadAllStoresReportsAndAudit_DeniedCounterSupply()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedBaselineAsync();
        var admin = await StaffClientSession.LoginAndSelectAsync(factory, "s009.example", "S009G0");

        // Allowed: Store A & B inventory
        var invA = await admin.Client.SendAsync(admin.CreateRequest(HttpMethod.Get, "/api/v1/stores/A/inventory?medicineId=M101"));
        Assert.Equal(HttpStatusCode.OK, invA.StatusCode);
        var dto = await invA.Content.ReadFromJsonAsync<InventoryBatchesDto>();
        Assert.NotNull(dto);
        Assert.Equal(15, dto.PhysicalUnits);
        Assert.Equal(10, dto.Summary.UsableUnits);

        // Allowed: Reports across all stores
        var rep = await admin.Client.SendAsync(admin.CreateRequest(HttpMethod.Get, "/api/v1/reports/prescriptions"));
        Assert.Equal(HttpStatusCode.OK, rep.StatusCode);

        // Allowed: Audit events (appends AuditRead event)
        var audit = await admin.Client.SendAsync(admin.CreateRequest(HttpMethod.Get, "/api/v1/audit-events?start=2027-01-15T00:00:00Z&end=2027-01-16T00:00:00Z"));
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var page = await audit.Content.ReadFromJsonAsync<AuditPageDto>();
        Assert.NotNull(page);
        Assert.Contains(page.Events, e => e.Action == "AuditRead");

        // Denied: Counter supply
        var openRes = await admin.Client.SendAsync(admin.CreateRequest(
            HttpMethod.Post,
            "/api/v1/prescriptions",
            new CustomerMatchRequest("C001", "Alex Example", new DateOnly(2000, 1, 15))));
        Assert.Equal(HttpStatusCode.Forbidden, openRes.StatusCode);
    }
}
