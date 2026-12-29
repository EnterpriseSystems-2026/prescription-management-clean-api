namespace PrescriptionManagement.Domain.Errors;

public static class ProblemCodes
{
    public const string InvalidRequest = "invalidRequest";
    public const string Unauthenticated = "unauthenticated";
    public const string AccessDenied = "accessDenied";
    public const string MatchFailed = "matchFailed";
    public const string ContextRevoked = "contextRevoked";
    public const string NotFound = "notFound";
    public const string UnknownMedicine = "unknownMedicine";
    public const string StaleRevision = "staleRevision";
    public const string StaleContext = "staleContext";
    public const string NotReady = "notReady";
    public const string InsufficientStock = "insufficientStock";
    public const string RuleChanged = "ruleChanged";
    public const string TerminalState = "terminalState";
    public const string SavePending = "savePending";
    public const string InvalidQuantity = "invalidQuantity";
    public const string InvalidDates = "invalidDates";
    public const string InvalidInput = "invalidInput";
    public const string RateLimited = "rateLimited";
    public const string Unavailable = "unavailable";
    public const string OutcomeUnknown = "outcomeUnknown";
    public const string RolledBack = "rolledBack";
    public const string AuditUnavailable = "auditUnavailable";
}

public sealed class ApiProblemException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }
    public string Title { get; }
    public string? Field { get; }
    public int? RetryAfterSeconds { get; }

    public ApiProblemException(
        int statusCode,
        string code,
        string title,
        string? field = null,
        int? retryAfterSeconds = null,
        Exception? innerException = null)
        : base(title, innerException)
    {
        StatusCode = statusCode;
        Code = code;
        Title = title;
        Field = field;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public static ApiProblemException BadRequest(string code = ProblemCodes.InvalidRequest, string? field = null) =>
        new(400, code, "Malformed request", field);

    public static ApiProblemException Unauthenticated() =>
        new(401, ProblemCodes.Unauthenticated, "Missing, expired or invalid credentials");

    public static ApiProblemException Forbidden(string code = ProblemCodes.AccessDenied) =>
        new(403, code, "Role, store, encounter or antiforgery check denied");

    public static ApiProblemException NotFound(string code = ProblemCodes.NotFound) =>
        new(404, code, "Unknown or concealed resource");

    public static ApiProblemException Conflict(string code) =>
        new(409, code, "Resolve state before another write");

    public static ApiProblemException Unprocessable(string code = ProblemCodes.InvalidInput, string? field = null) =>
        new(422, code, "Correct the indicated input", field);

    public static ApiProblemException RateLimited(int retryAfterSeconds) =>
        new(429, ProblemCodes.RateLimited, "Wait before retrying", retryAfterSeconds: Math.Max(1, retryAfterSeconds));

    public static ApiProblemException ServiceUnavailable(string code = ProblemCodes.Unavailable) =>
        new(503, code, "Service unavailable. Reconcile an uncertain save before retrying.");
}
