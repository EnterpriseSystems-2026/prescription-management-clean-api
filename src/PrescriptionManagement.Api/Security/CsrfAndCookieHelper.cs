using System.Security.Cryptography;
using System.Text;
using PrescriptionManagement.Domain.Errors;

namespace PrescriptionManagement.Api.Security;

public static class CsrfAndCookieHelper
{
    public const string SessionCookieName = "__Host-pms";
    public const string CsrfCookieName = "__Host-pms-csrf";
    public const string CsrfHeaderName = "X-CSRF-Token";
    public const string ContextVersionHeaderName = "X-Context-Version";
    public const string RequestIdHeaderName = "X-Request-Id";

    public static string IssueCsrfToken(HttpContext context)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        context.Response.Cookies.Append(CsrfCookieName, token, BuildCookieOptions(context, httpOnly: true, expires: DateTimeOffset.UtcNow.AddHours(8)));
        return token;
    }

    public static void SetSessionCookie(HttpContext context, string rawTicket, DateTime expiresAtUtc)
    {
        context.Response.Cookies.Append(
            SessionCookieName,
            rawTicket,
            BuildCookieOptions(context, httpOnly: true, expires: new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc))));
    }

    public static void ExpireSessionCookies(HttpContext context)
    {
        var expired = BuildCookieOptions(context, httpOnly: true, expires: DateTimeOffset.UnixEpoch);
        context.Response.Cookies.Append(SessionCookieName, string.Empty, expired);
        context.Response.Cookies.Append(CsrfCookieName, string.Empty, expired);
    }

    public static void RequireCsrfAndOrigin(HttpContext context, IConfiguration configuration)
    {
        var allowedOriginsRaw = configuration["Sessions:Origin"];
        if (!string.IsNullOrWhiteSpace(allowedOriginsRaw) &&
            context.Request.Headers.TryGetValue("Origin", out var originValues))
        {
            var origin = originValues.ToString();
            var allowedOrigins = allowedOriginsRaw
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!allowedOrigins.Any(o => string.Equals(origin, o, StringComparison.OrdinalIgnoreCase)))
            {
                throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
            }
        }

        if (!context.Request.Cookies.TryGetValue(CsrfCookieName, out var cookieToken) ||
            string.IsNullOrWhiteSpace(cookieToken) ||
            !context.Request.Headers.TryGetValue(CsrfHeaderName, out var headerValues))
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        var headerToken = headerValues.ToString();
        if (string.IsNullOrWhiteSpace(headerToken))
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }

        var a = Encoding.UTF8.GetBytes(cookieToken);
        var b = Encoding.UTF8.GetBytes(headerToken);
        if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
        {
            throw ApiProblemException.Forbidden(ProblemCodes.AccessDenied);
        }
    }

    public static int? ReadContextVersion(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(ContextVersionHeaderName, out var raw))
        {
            return null;
        }

        return int.TryParse(raw.ToString(), out var version) ? version : null;
    }

    public static string? ReadSessionTicket(HttpContext context) =>
        context.Request.Cookies.TryGetValue(SessionCookieName, out var ticket) ? ticket : null;

    public static string? ReadRequestIdHeader(HttpContext context) =>
        context.Request.Headers.TryGetValue(RequestIdHeaderName, out var val) ? val.ToString() : null;

    private static CookieOptions BuildCookieOptions(HttpContext context, bool httpOnly, DateTimeOffset expires) =>
        new()
        {
            HttpOnly = httpOnly,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            Expires = expires
        };
}
