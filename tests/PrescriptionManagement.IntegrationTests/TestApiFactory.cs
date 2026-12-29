using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrescriptionManagement.Api.Security;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Infrastructure.Persistence;

namespace PrescriptionManagement.IntegrationTests;

public sealed class FixedClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
}

public sealed class TestApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"pms_test_{Guid.NewGuid():N}";
    public FixedClock Clock { get; } = new(new DateTime(2027, 1, 15, 9, 12, 43, DateTimeKind.Utc));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", "");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<PrescriptionDbContext>>();
            services.RemoveAll<PrescriptionDbContext>();
            services.AddDbContext<PrescriptionDbContext>(o => o.UseInMemoryDatabase(_dbName));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    public async Task SeedBaselineAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PrescriptionDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var hash = hasher.Hash("Password123!");
        var since = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        db.Stores.AddRange(
            new Store { StoreId = "A", StoreName = "Drugs 4U Store A", TimeZone = "Europe/London" },
            new Store { StoreId = "B", StoreName = "Drugs 4U Store B", TimeZone = "Europe/London" });

        db.Staff.AddRange(
            new Staff { StaffId = "S001", IdentityRef = "id:s001", DisplayName = "Alex Counter" },
            new Staff { StaffId = "S005", IdentityRef = "id:s005", DisplayName = "Test Inventory" },
            new Staff { StaffId = "S006", IdentityRef = "id:s006", DisplayName = "Test Manager AB" },
            new Staff { StaffId = "S007", IdentityRef = "id:s007", DisplayName = "Test Manager A" },
            new Staff { StaffId = "S009", IdentityRef = "id:s009", DisplayName = "Test Administrator" });

        db.StaffAccounts.AddRange(
            new StaffAccount { IdentityRef = "id:s001", NormalizedUserName = "S001.EXAMPLE", PasswordHash = hash, IsActive = true },
            new StaffAccount { IdentityRef = "id:s005", NormalizedUserName = "S005.EXAMPLE", PasswordHash = hash, IsActive = true },
            new StaffAccount { IdentityRef = "id:s006", NormalizedUserName = "S006.EXAMPLE", PasswordHash = hash, IsActive = true },
            new StaffAccount { IdentityRef = "id:s007", NormalizedUserName = "S007.EXAMPLE", PasswordHash = hash, IsActive = true },
            new StaffAccount { IdentityRef = "id:s009", NormalizedUserName = "S009.EXAMPLE", PasswordHash = hash, IsActive = true });

        db.StaffAssignments.AddRange(
            new StaffAssignment { AssignmentId = "G1", StaffId = "S001", StoreId = "A", Role = StaffRoles.Counter, ActiveFrom = since },
            new StaffAssignment { AssignmentId = "S005G0", StaffId = "S005", StoreId = "B", Role = StaffRoles.Inventory, ActiveFrom = since },
            new StaffAssignment { AssignmentId = "S006G0", StaffId = "S006", StoreId = "A", Role = StaffRoles.Manager, ActiveFrom = since },
            new StaffAssignment { AssignmentId = "S006G1", StaffId = "S006", StoreId = "B", Role = StaffRoles.Manager, ActiveFrom = since },
            new StaffAssignment { AssignmentId = "S007G0", StaffId = "S007", StoreId = "A", Role = StaffRoles.Manager, ActiveFrom = since });

        db.OrganisationGrants.Add(
            new OrganisationGrant { GrantId = "S009G0", StaffId = "S009", ActiveFrom = since });

        db.Customers.AddRange(
            new Customer
            {
                CustomerId = "C001",
                FullName = "Alex Example",
                Address = "14 Example Street, Testford",
                BirthDate = new DateOnly(2000, 1, 15),
                Registration = RegistrationStatuses.Active,
                IdentityVersion = 1,
                AllergyReviewedAt = Clock.UtcNow,
                ConditionReviewedAt = Clock.UtcNow,
                HistoryReviewedAt = Clock.UtcNow
            },
            new Customer
            {
                CustomerId = "C002",
                FullName = "Alex Example",
                Address = "99 Inactive Road",
                BirthDate = new DateOnly(2000, 1, 15),
                Registration = RegistrationStatuses.Inactive,
                IdentityVersion = 1
            });

        db.Allergies.Add(new Allergy { AllergyId = "AL1", CustomerId = "C001", Substance = "Penicillin" });
        db.CustomerConditions.Add(new MedicalCondition { ConditionId = "CD1", CustomerId = "C001", Description = "Asthma" });
        db.PriorMedications.AddRange(
            new PriorMedication { PriorId = "H01", CustomerId = "C001", MedicineName = "Sample item M103", SourceRef = "EXT:1", TakenOn = new DateOnly(2026, 10, 21) },
            new PriorMedication { PriorId = "H02", CustomerId = "C001", MedicineName = "Sample item M102", SourceRef = "EXT:2", TakenOn = new DateOnly(2026, 12, 4) });

        db.Medicines.AddRange(
            new Medicine { MedicineId = "M101", DisplayName = "Sample item M101", DobCheck = true },
            new Medicine { MedicineId = "M102", DisplayName = "Sample item M102", DobCheck = false },
            new Medicine { MedicineId = "M103", DisplayName = "Sample item M103", DobCheck = false });

        db.StockBatches.AddRange(
            new StockBatch { BatchId = "A0", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A0", ExpiresOn = new DateOnly(2027, 1, 14), OnHand = 5 },
            new StockBatch { BatchId = "A1", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A1", ExpiresOn = new DateOnly(2027, 1, 31), OnHand = 4 },
            new StockBatch { BatchId = "A2", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A2", ExpiresOn = new DateOnly(2027, 2, 28), OnHand = 6 },
            new StockBatch { BatchId = "B1", StoreId = "B", MedicineId = "M101", LotCode = "LOT-B1", ExpiresOn = new DateOnly(2027, 3, 31), OnHand = 24 },
            new StockBatch { BatchId = "A3", StoreId = "A", MedicineId = "M102", LotCode = "LOT-A3", ExpiresOn = new DateOnly(2027, 6, 30), OnHand = 12 });

        await db.SaveChangesAsync();
    }

    public HttpClient CreateSecureClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost:7100"),
            HandleCookies = true
        });
}

public sealed class StaffClientSession(HttpClient client, string csrfToken, int contextVersion)
{
    public HttpClient Client { get; } = client;
    public string CsrfToken { get; set; } = csrfToken;
    public int ContextVersion { get; set; } = contextVersion;

    public static async Task<StaffClientSession> LoginAndSelectAsync(
        TestApiFactory factory,
        string username,
        params string[] grantIds)
    {
        var client = factory.CreateSecureClient();
        var csrfResp = await client.GetFromJsonAsync<CsrfResponse>("/api/v1/session/csrf");
        Assert.NotNull(csrfResp);

        using var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/session")
        {
            Content = JsonContent.Create(new CredentialsRequest(username, "Password123!"))
        };
        loginReq.Headers.Add(CsrfAndCookieHelper.CsrfHeaderName, csrfResp.Token);
        var loginRes = await client.SendAsync(loginReq);
        loginRes.EnsureSuccessStatusCode();
        var session = await loginRes.Content.ReadFromJsonAsync<SessionDto>();
        Assert.NotNull(session);

        var ctxVersion = session.ContextVersion;
        if (grantIds.Length > 0)
        {
            using var wsReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/session/workspace")
            {
                Content = JsonContent.Create(new WorkspaceChoiceRequest(grantIds))
            };
            wsReq.Headers.Add(CsrfAndCookieHelper.CsrfHeaderName, csrfResp.Token);
            wsReq.Headers.Add(CsrfAndCookieHelper.ContextVersionHeaderName, ctxVersion.ToString());

            var wsRes = await client.SendAsync(wsReq);
            wsRes.EnsureSuccessStatusCode();
            var updated = await wsRes.Content.ReadFromJsonAsync<SessionDto>();
            Assert.NotNull(updated);
            ctxVersion = updated.ContextVersion;
        }

        return new StaffClientSession(client, csrfResp.Token, ctxVersion);
    }

    public HttpRequestMessage CreateRequest(HttpMethod method, string uri, object? body = null, string? requestIdHeader = null)
    {
        var msg = new HttpRequestMessage(method, uri);
        msg.Headers.Add(CsrfAndCookieHelper.ContextVersionHeaderName, ContextVersion.ToString());
        if (method != HttpMethod.Get)
        {
            msg.Headers.Add(CsrfAndCookieHelper.CsrfHeaderName, CsrfToken);
        }

        if (requestIdHeader is not null)
        {
            msg.Headers.Add(CsrfAndCookieHelper.RequestIdHeaderName, requestIdHeader);
        }

        if (body is not null)
        {
            msg.Content = JsonContent.Create(body);
        }

        return msg;
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement;
    }
}
