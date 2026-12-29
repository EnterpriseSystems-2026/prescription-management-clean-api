using Microsoft.EntityFrameworkCore;
using PrescriptionManagement.Application.Abstractions;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;

namespace PrescriptionManagement.Infrastructure.Persistence;

/// <summary>
/// Idempotent synthetic fixture seeder for local Development & E2E testing (based on fictional-cases.json).
/// Never runs in Production.
/// </summary>
public static class DevDataSeeder
{
    public const string DefaultDevPassword = "Password123!";

    public static async Task SeedAsync(
        PrescriptionDbContext db,
        IPasswordHasher hasher,
        CancellationToken ct = default)
    {
        var activeSince = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var reviewedAt = new DateTime(2026, 12, 29, 9, 12, 43, DateTimeKind.Utc);
        var passwordHash = hasher.Hash(DefaultDevPassword);

        // 1. Stores
        await EnsureAsync(db.Stores, s => s.StoreId, new[]
        {
            new Store { StoreId = "A", StoreName = "Example store A", TimeZone = "Europe/London" },
            new Store { StoreId = "B", StoreName = "Example store B", TimeZone = "Europe/London" }
        }, ct);

        // 2. Medicines (M101 requires DOB check; M102-M105 do not)
        await EnsureAsync(db.Medicines, m => m.MedicineId, new[]
        {
            new Medicine { MedicineId = "M101", DisplayName = "Sample item M101", DobCheck = true },
            new Medicine { MedicineId = "M102", DisplayName = "Sample item M102", DobCheck = false },
            new Medicine { MedicineId = "M103", DisplayName = "Sample item M103", DobCheck = false },
            new Medicine { MedicineId = "M104", DisplayName = "Sample item M104", DobCheck = false },
            new Medicine { MedicineId = "M105", DisplayName = "Sample item M105", DobCheck = false }
        }, ct);

        // 3. Staff & Accounts (all 11 synthetic staff from fictional-cases.json)
        var staffList = new[]
        {
            new Staff { StaffId = "S001", IdentityRef = "id:s001", DisplayName = "Alex Staff" },
            new Staff { StaffId = "S002", IdentityRef = "id:s002", DisplayName = "Store A stock" },
            new Staff { StaffId = "S003", IdentityRef = "id:s003", DisplayName = "A only" },
            new Staff { StaffId = "S004", IdentityRef = "id:s004", DisplayName = "Store B counter" },
            new Staff { StaffId = "S005", IdentityRef = "id:s005", DisplayName = "Test inventory" },
            new Staff { StaffId = "S006", IdentityRef = "id:s006", DisplayName = "Test manager" },
            new Staff { StaffId = "S007", IdentityRef = "id:s007", DisplayName = "Second counter" },
            new Staff { StaffId = "S008", IdentityRef = "id:s008", DisplayName = "Disabled example" },
            new Staff { StaffId = "S009", IdentityRef = "id:s009", DisplayName = "Test administrator" },
            new Staff { StaffId = "S010", IdentityRef = "id:s010", DisplayName = "No current grant" },
            new Staff { StaffId = "S011", IdentityRef = "id:s011", DisplayName = "Switch example" }
        };
        await EnsureAsync(db.Staff, s => s.StaffId, staffList, ct);

        var accounts = staffList.Select(s => new StaffAccount
        {
            IdentityRef = s.IdentityRef,
            NormalizedUserName = $"{s.StaffId}.EXAMPLE",
            PasswordHash = passwordHash,
            IsActive = s.StaffId != "S008"
        }).ToArray();
        await EnsureAsync(db.StaffAccounts, a => a.IdentityRef, accounts, ct);

        // 4. Operational Assignments & Organisation Grants
        await EnsureAsync(db.StaffAssignments, a => a.AssignmentId, new[]
        {
            new StaffAssignment { AssignmentId = "G1", StaffId = "S001", StoreId = "A", Role = StaffRoles.Counter, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S002G0", StaffId = "S002", StoreId = "A", Role = StaffRoles.Inventory, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S003G0", StaffId = "S003", StoreId = "A", Role = StaffRoles.Manager, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S004G0", StaffId = "S004", StoreId = "B", Role = StaffRoles.Counter, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S005G0", StaffId = "S005", StoreId = "B", Role = StaffRoles.Inventory, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S006G0", StaffId = "S006", StoreId = "A", Role = StaffRoles.Manager, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S006G1", StaffId = "S006", StoreId = "B", Role = StaffRoles.Manager, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S007G0", StaffId = "S007", StoreId = "A", Role = StaffRoles.Counter, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S008G0", StaffId = "S008", StoreId = "A", Role = StaffRoles.Counter, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S011G0", StaffId = "S011", StoreId = "A", Role = StaffRoles.Inventory, ActiveFrom = activeSince },
            new StaffAssignment { AssignmentId = "S011G1", StaffId = "S011", StoreId = "B", Role = StaffRoles.Inventory, ActiveFrom = activeSince }
        }, ct);

        await EnsureAsync(db.OrganisationGrants, g => g.GrantId, new[]
        {
            new OrganisationGrant { GrantId = "S009G0", StaffId = "S009", ActiveFrom = activeSince }
        }, ct);

        // 5. Customers & Clinical Records (C001 recorded, C002 unknown, C003 inactive, C004 reviewedEmpty)
        await EnsureAsync(db.Customers, c => c.CustomerId, new[]
        {
            new Customer
            {
                CustomerId = "C001",
                FullName = "Alex Example",
                Address = "14 Example Street, Testford",
                BirthDate = new DateOnly(2000, 1, 15),
                Registration = RegistrationStatuses.Active,
                IdentityVersion = 1,
                AllergyReviewedAt = reviewedAt,
                ConditionReviewedAt = reviewedAt,
                HistoryReviewedAt = reviewedAt
            },
            new Customer
            {
                CustomerId = "C002",
                FullName = "Alex Example",
                Address = "22 Example Street, Testford",
                BirthDate = new DateOnly(1995, 3, 21),
                Registration = RegistrationStatuses.Active,
                IdentityVersion = 1
            },
            new Customer
            {
                CustomerId = "C003",
                FullName = "Robin Sample",
                Address = "3 Example Street, Testford",
                BirthDate = new DateOnly(1988, 9, 10),
                Registration = RegistrationStatuses.Inactive,
                IdentityVersion = 1
            },
            new Customer
            {
                CustomerId = "C004",
                FullName = "Lee Fiction",
                Address = "4 Example Street, Testford",
                BirthDate = new DateOnly(1991, 2, 8),
                Registration = RegistrationStatuses.Active,
                IdentityVersion = 1,
                AllergyReviewedAt = reviewedAt,
                ConditionReviewedAt = reviewedAt,
                HistoryReviewedAt = reviewedAt
            }
        }, ct);

        await EnsureAsync(db.Allergies, a => a.AllergyId, new[]
        {
            new Allergy { AllergyId = "AL1", CustomerId = "C001", Substance = "Example A" }
        }, ct);

        await EnsureAsync(db.CustomerConditions, c => c.ConditionId, new[]
        {
            new MedicalCondition { ConditionId = "CD1", CustomerId = "C001", Description = "Example B" }
        }, ct);

        await EnsureAsync(db.PriorMedications, p => p.PriorId, new[]
        {
            new PriorMedication { PriorId = "H02", CustomerId = "C001", MedicineName = "Sample item M102", SourceRef = "EXT:H02", TakenOn = new DateOnly(2026, 12, 4) },
            new PriorMedication { PriorId = "H01", CustomerId = "C001", MedicineName = "Sample item M103", SourceRef = "EXT:H01", TakenOn = new DateOnly(2026, 10, 21) }
        }, ct);

        // 6. Stock Batches (A0 and A4 expired relative to 2026-12-29; A1+A2 = 10 usable, B1 = 24 usable)
        await EnsureAsync(db.StockBatches, b => b.BatchId, new[]
        {
            new StockBatch { BatchId = "A0", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A0", ExpiresOn = new DateOnly(2026, 12, 28), OnHand = 5 },
            new StockBatch { BatchId = "A1", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A1", ExpiresOn = new DateOnly(2027, 1, 31), OnHand = 4 },
            new StockBatch { BatchId = "A2", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A2", ExpiresOn = new DateOnly(2027, 2, 28), OnHand = 6 },
            new StockBatch { BatchId = "B1", StoreId = "B", MedicineId = "M101", LotCode = "LOT-B1", ExpiresOn = new DateOnly(2027, 3, 31), OnHand = 24 },
            new StockBatch { BatchId = "A3", StoreId = "A", MedicineId = "M102", LotCode = "LOT-A3", ExpiresOn = new DateOnly(2027, 5, 31), OnHand = 12 },
            new StockBatch { BatchId = "B2", StoreId = "B", MedicineId = "M102", LotCode = "LOT-B2", ExpiresOn = new DateOnly(2027, 5, 31), OnHand = 14 },
            new StockBatch { BatchId = "A4", StoreId = "A", MedicineId = "M104", LotCode = "LOT-A4", ExpiresOn = new DateOnly(2026, 12, 28), OnHand = 3 },
            new StockBatch { BatchId = "A5", StoreId = "A", MedicineId = "M105", LotCode = "LOT-A5", ExpiresOn = new DateOnly(2027, 1, 31), OnHand = 0 }
        }, ct);

        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureAsync<T>(
        DbSet<T> set,
        Func<T, string> keySelector,
        IEnumerable<T> items,
        CancellationToken ct) where T : class
    {
        var existing = (await set.AsNoTracking().ToListAsync(ct))
            .Select(keySelector)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var item in items)
        {
            if (!existing.Contains(keySelector(item)))
            {
                await set.AddAsync(item, ct);
            }
        }
    }
}
