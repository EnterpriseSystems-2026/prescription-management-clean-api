namespace PrescriptionManagement.Domain.Enums;

public static class StaffRoles
{
    public const string None = "none";
    public const string Counter = "counter";
    public const string Inventory = "inventory";
    public const string Manager = "manager";
    public const string Administrator = "administrator";

    public static bool IsOperational(string role) =>
        role is Counter or Inventory or Manager;

    public static bool IsValid(string role) =>
        role is Counter or Inventory or Manager or Administrator;
}

public static class RegistrationStatuses
{
    public const string Active = "active";
    public const string Inactive = "inactive";
}

public static class RequestStates
{
    public const string Draft = "draft";
    public const string PendingId = "pendingId";
    public const string Ready = "ready";
    public const string Refused = "refused";
    public const string Cancelled = "cancelled";
    public const string Completed = "completed";

    public static bool IsTerminal(string state) =>
        state is Refused or Cancelled or Completed;

    public static bool IsEditable(string state) =>
        state is Draft or PendingId or Ready;
}

public static class NextActions
{
    public const string SelectItem = "selectItem";
    public const string MatchAgain = "matchAgain";
    public const string ProductDob = "productDob";
    public const string Confirm = "confirm";
    public const string Stop = "stop";
    public const string Receipt = "receipt";
}

public static class VerificationCheckTypes
{
    public const string CustomerMatch = "customerMatch";
    public const string ProductDob = "productDob";
}

public static class VerificationOutcomes
{
    public const string Pass = "pass";
    public const string Fail = "fail";
    public const string Unavailable = "unavailable";

    public static bool IsValidProductOutcome(string outcome) =>
        outcome is Pass or Fail or Unavailable;
}

public static class AuditOutcomes
{
    public const string Allowed = "allowed";
    public const string Denied = "denied";
    public const string Failed = "failed";
}

public static class AvailabilityStates
{
    public const string Available = "available";
    public const string ExpiredOnly = "expiredOnly";
    public const string OutOfStock = "outOfStock";
}

public static class ReviewStatuses
{
    public const string Unknown = "unknown";
    public const string ReviewedEmpty = "reviewedEmpty";
    public const string Recorded = "recorded";
}

public static class HistorySources
{
    public const string Prior = "prior";
    public const string Completed = "completed";
}
