using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;
using PrescriptionManagement.Domain.Rules;

namespace PrescriptionManagement.UnitTests;

public sealed class DomainRulesTests
{
    [Theory]
    [InlineData("Alex Example", "  alex   EXAMPLE  ", true)]
    [InlineData("José-María O'Connor", "josé-maría o'connor", true)]
    [InlineData("Alex Example", "Alex Other", false)]
    public void CustomerNameMatches_AppliesKan4Normalization(string stored, string provided, bool expected)
    {
        Assert.Equal(expected, DomainRules.CustomerNameMatches(stored, provided));
    }

    [Theory]
    [InlineData("2000-01-15", "2027-01-14", 26)]
    [InlineData("2000-01-15", "2027-01-15", 27)]
    [InlineData("2000-01-15", "2027-01-16", 27)]
    public void ComputeAge_ReturnsCompletedYearsAtStoreDate(string dob, string businessDate, int expectedAge)
    {
        var actual = DomainRules.ComputeAge(DateOnly.Parse(dob), DateOnly.Parse(businessDate));
        Assert.Equal(expectedAge, actual);
    }

    [Fact]
    public void PlanFefoAllocation_ExcludesExpiredAndAllocatesEarliestExpiryFirst()
    {
        var businessDate = new DateOnly(2027, 1, 15);
        var batches = new[]
        {
            new StockBatch { BatchId = "A0", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A0", ExpiresOn = new DateOnly(2027, 1, 14), OnHand = 5 },
            new StockBatch { BatchId = "A2", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A2", ExpiresOn = new DateOnly(2027, 2, 28), OnHand = 6 },
            new StockBatch { BatchId = "A1", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A1", ExpiresOn = new DateOnly(2027, 1, 15), OnHand = 4 }
        };

        // 5 units -> 4 from A1 (expiring today, eligible per BR3) + 1 from A2
        var result = DomainRules.PlanFefoAllocation(batches, 5, businessDate);

        Assert.True(result.Succeeded);
        Assert.Equal(10, result.UsableBefore);
        Assert.Equal(5, result.UsableAfter);
        Assert.Equal(2, result.Allocations.Count);
        Assert.Equal(new FefoAllocation("A1", 4), result.Allocations[0]);
        Assert.Equal(new FefoAllocation("A2", 1), result.Allocations[1]);
    }

    [Fact]
    public void PlanFefoAllocation_FailsWithoutDeductionWhenShort()
    {
        var businessDate = new DateOnly(2027, 1, 15);
        var batches = new[]
        {
            new StockBatch { BatchId = "A1", StoreId = "A", MedicineId = "M101", LotCode = "LOT-A1", ExpiresOn = new DateOnly(2027, 1, 31), OnHand = 3 }
        };

        var result = DomainRules.PlanFefoAllocation(batches, 4, businessDate);

        Assert.False(result.Succeeded);
        Assert.Equal(3, result.UsableBefore);
        Assert.Equal(3, result.UsableAfter);
        Assert.Empty(result.Allocations);
    }

    [Theory]
    [InlineData(10, false, null)]
    [InlineData(9, true, "Store A · M101 · 9 usable units remaining")]
    [InlineData(0, true, "Store A · M101 · 0 usable units remaining")]
    public void LowStockWarning_FollowsThresholdBelowTen(int usable, bool expectedLow, string? expectedWarning)
    {
        Assert.Equal(expectedLow, DomainRules.IsLowStock(usable));
        Assert.Equal(expectedWarning, DomainRules.FormatLowStockWarning("A", "M101", usable));
    }

    [Theory]
    [InlineData(1, 1, AvailabilityStates.Available)]
    [InlineData(0, 5, AvailabilityStates.ExpiredOnly)]
    [InlineData(0, 0, AvailabilityStates.OutOfStock)]
    public void ComputeAvailabilityState_MatchesContract(int usable, int physical, string expected)
    {
        Assert.Equal(expected, DomainRules.ComputeAvailabilityState(usable, physical));
    }

    [Fact]
    public void GetUtcHalfOpenRange_ConvertsStoreLocalDatesAccurately()
    {
        var (start, end) = DomainRules.GetUtcHalfOpenRange(
            new DateOnly(2027, 1, 15),
            new DateOnly(2027, 1, 15),
            "Europe/London");

        Assert.Equal(new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2027, 1, 16, 0, 0, 0, DateTimeKind.Utc), end);
    }
}
