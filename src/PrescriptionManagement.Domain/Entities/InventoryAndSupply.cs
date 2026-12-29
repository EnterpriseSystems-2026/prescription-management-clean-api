namespace PrescriptionManagement.Domain.Entities;

public sealed class Medicine
{
    public required string MedicineId { get; init; }
    public required string DisplayName { get; set; }
    public bool DobCheck { get; set; }
}

public sealed class StockBatch
{
    public required string BatchId { get; init; }
    public required string StoreId { get; init; }
    public required string MedicineId { get; init; }
    public required string LotCode { get; init; }
    public DateOnly ExpiresOn { get; init; }
    public int OnHand { get; set; }

    public int UsableUnitsOn(DateOnly businessDate) =>
        OnHand > 0 && ExpiresOn >= businessDate ? OnHand : 0;
}

public sealed class PrescriptionRequest
{
    public required string RequestId { get; init; }
    public required string CustomerId { get; init; }
    public required string OpenedBy { get; init; }
    public required string State { get; set; }
    public int Revision { get; set; } = 1;
    public DateTime OpenedAt { get; init; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class RequestItem
{
    public required string ItemId { get; init; }
    public required string RequestId { get; init; }
    public required string MedicineId { get; set; }
    public int Units { get; set; }
    public string? MedicineNameSnapshot { get; set; }
    public int? UsableAfter { get; set; }
}

public sealed class Verification
{
    public required string EventId { get; init; }
    public required string RequestId { get; init; }
    public required string CheckedBy { get; init; }
    public int Revision { get; init; }
    public required string CheckType { get; init; }
    public required string Outcome { get; init; }
    public DateTime CheckedAt { get; init; }
}

public sealed class Completion
{
    public required string RequestId { get; init; }
    public required string ReceiptRef { get; init; }
    public required string ConfirmedBy { get; init; }
    public DateTime CompletedAt { get; init; }
}

public sealed class StockMovement
{
    public required string ItemId { get; init; }
    public required string BatchId { get; init; }
    public int Units { get; init; }
}
