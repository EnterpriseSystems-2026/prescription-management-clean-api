using System.Text;
using System.Text.RegularExpressions;
using PrescriptionManagement.Domain.Entities;
using PrescriptionManagement.Domain.Enums;

namespace PrescriptionManagement.Domain.Rules;

public sealed record FefoAllocation(string BatchId, int DeductedUnits);

public sealed record FefoAllocationResult(
    bool Succeeded,
    int UsableBefore,
    int UsableAfter,
    IReadOnlyList<FefoAllocation> Allocations);

public static partial class DomainRules
{
    public const int LowStockThreshold = 10;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    public static bool IsValidIdentifier(string? value) =>
        !string.IsNullOrEmpty(value) && IdentifierRegex().IsMatch(value);

    /// <summary>
    /// KAN-4 Decision 1: NFC normalisation, trim, collapse whitespace, ordinal case-insensitive compare.
    /// </summary>
    public static string NormalizeCustomerName(string name)
    {
        var nfc = name.Normalize(NormalizationForm.FormC).Trim();
        return WhitespaceRegex().Replace(nfc, " ");
    }

    public static bool CustomerNameMatches(string storedFullName, string providedName) =>
        string.Equals(
            NormalizeCustomerName(storedFullName),
            NormalizeCustomerName(providedName),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Derive completed years at the store business date; never persist age.
    /// </summary>
    public static int ComputeAge(DateOnly birthDate, DateOnly businessDate)
    {
        var age = businessDate.Year - birthDate.Year;
        if (birthDate > businessDate.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }

    public static string ComputeReviewStatus(DateTime? reviewedAt, int entryCount)
    {
        if (entryCount > 0)
        {
            return ReviewStatuses.Recorded;
        }

        return reviewedAt.HasValue ? ReviewStatuses.ReviewedEmpty : ReviewStatuses.Unknown;
    }

    public static string ComputeAvailabilityState(int usableUnits, int physicalUnits)
    {
        if (usableUnits > 0)
        {
            return AvailabilityStates.Available;
        }

        return physicalUnits > 0 ? AvailabilityStates.ExpiredOnly : AvailabilityStates.OutOfStock;
    }

    public static bool IsLowStock(int usableUnits) => usableUnits < LowStockThreshold;

    public static string? FormatLowStockWarning(string storeId, string medicineId, int usableUnits) =>
        usableUnits < LowStockThreshold
            ? $"Store {storeId} · {medicineId} · {usableUnits} usable units remaining"
            : null;

    /// <summary>
    /// Deterministic FEFO allocation (earliest expiry first, tie-break by ordinal batchId ascending).
    /// Eligible batches have OnHand &gt; 0 and ExpiresOn &gt;= businessDate (BR3).
    /// </summary>
    public static FefoAllocationResult PlanFefoAllocation(
        IEnumerable<StockBatch> batches,
        int requestedUnits,
        DateOnly businessDate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedUnits);

        var eligible = batches
            .Where(b => b.OnHand > 0 && b.ExpiresOn >= businessDate)
            .OrderBy(b => b.ExpiresOn)
            .ThenBy(b => b.BatchId, StringComparer.Ordinal)
            .ToList();

        long totalUsable = 0;
        foreach (var batch in eligible)
        {
            totalUsable += batch.OnHand;
        }

        if (totalUsable > int.MaxValue)
        {
            throw new OverflowException("Usable stock total exceeds contract integer range.");
        }

        var usableBefore = (int)totalUsable;
        if (usableBefore < requestedUnits)
        {
            return new FefoAllocationResult(false, usableBefore, usableBefore, []);
        }

        var remaining = requestedUnits;
        var allocations = new List<FefoAllocation>();

        foreach (var batch in eligible)
        {
            if (remaining == 0)
            {
                break;
            }

            var take = Math.Min(batch.OnHand, remaining);
            allocations.Add(new FefoAllocation(batch.BatchId, take));
            remaining -= take;
        }

        return new FefoAllocationResult(true, usableBefore, usableBefore - requestedUnits, allocations);
    }

    public static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static DateOnly GetStoreLocalDate(DateTime utcInstant, string timeZoneId)
    {
        var utc = DateTime.SpecifyKind(utcInstant, DateTimeKind.Utc);
        var tz = ResolveTimeZone(timeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        return DateOnly.FromDateTime(local);
    }

    /// <summary>
    /// Converts inclusive store-local dates [from..to] to a UTC half-open interval [startUtc, endUtc).
    /// Uses store calendar midnight rather than adding 24 hours across DST transitions.
    /// </summary>
    public static (DateTime? StartUtc, DateTime? EndUtcExclusive) GetUtcHalfOpenRange(
        DateOnly? from,
        DateOnly? to,
        string timeZoneId)
    {
        var tz = ResolveTimeZone(timeZoneId);
        DateTime? startUtc = from.HasValue
            ? ConvertLocalMidnightToUtc(from.Value, tz)
            : null;
        DateTime? endUtcExclusive = to.HasValue
            ? ConvertLocalMidnightToUtc(to.Value.AddDays(1), tz)
            : null;
        return (startUtc, endUtcExclusive);
    }

    private static DateTime ConvertLocalMidnightToUtc(DateOnly date, TimeZoneInfo tz)
    {
        var unspecified = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(unspecified))
        {
            unspecified = unspecified.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
    }

    public static string ComputeNextAction(string state, bool hasLine, bool hasCurrentCustomerMatch) => state switch
    {
        RequestStates.Draft => hasLine && !hasCurrentCustomerMatch ? NextActions.MatchAgain : NextActions.SelectItem,
        RequestStates.PendingId => NextActions.ProductDob,
        RequestStates.Ready => NextActions.Confirm,
        RequestStates.Refused or RequestStates.Cancelled => NextActions.Stop,
        RequestStates.Completed => NextActions.Receipt,
        _ => NextActions.Stop
    };
}
