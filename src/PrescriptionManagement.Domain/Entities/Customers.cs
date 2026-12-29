using PrescriptionManagement.Domain.Enums;

namespace PrescriptionManagement.Domain.Entities;

public sealed class Customer
{
    public required string CustomerId { get; init; }
    public required string FullName { get; set; }
    public required string Address { get; set; }
    public DateOnly BirthDate { get; set; }
    public required string Registration { get; set; }
    public long IdentityVersion { get; set; } = 1;
    public DateTime? AllergyReviewedAt { get; set; }
    public DateTime? ConditionReviewedAt { get; set; }
    public DateTime? HistoryReviewedAt { get; set; }

    public bool IsActive =>
        string.Equals(Registration, RegistrationStatuses.Active, StringComparison.Ordinal);
}

public sealed class Allergy
{
    public required string AllergyId { get; init; }
    public required string CustomerId { get; init; }
    public required string Substance { get; set; }
}

public sealed class MedicalCondition
{
    public required string ConditionId { get; init; }
    public required string CustomerId { get; init; }
    public required string Description { get; set; }
}

public sealed class PriorMedication
{
    public required string PriorId { get; init; }
    public required string CustomerId { get; init; }
    public required string MedicineName { get; set; }
    public required string SourceRef { get; init; }
    public DateOnly? TakenOn { get; set; }
}
