using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using PrescriptionManagement.Application.Contracts;
using PrescriptionManagement.Domain.Errors;

namespace PrescriptionManagement.Api.Middleware;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";
        var correlationId = NormalizeCorrelationId(httpContext.TraceIdentifier);

        ProblemResponse problem;
        if (exception is ApiProblemException apiEx)
        {
            httpContext.Response.StatusCode = apiEx.StatusCode;
            if (apiEx.StatusCode == StatusCodes.Status401Unauthorized)
            {
                httpContext.Response.Headers.WWWAuthenticate = "Session realm=\"staff\"";
            }

            if (apiEx.StatusCode == StatusCodes.Status429TooManyRequests && apiEx.RetryAfterSeconds.HasValue)
            {
                httpContext.Response.Headers.RetryAfter = apiEx.RetryAfterSeconds.Value.ToString();
            }

            problem = new ProblemResponse(
                $"urn:drugs4u:problem:{apiEx.Code}",
                apiEx.Title,
                apiEx.StatusCode,
                apiEx.Code,
                correlationId,
                apiEx.Field);
        }
        else if (exception is BadHttpRequestException)
        {
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            problem = new ProblemResponse(
                $"urn:drugs4u:problem:{ProblemCodes.InvalidRequest}",
                "Malformed request",
                StatusCodes.Status400BadRequest,
                ProblemCodes.InvalidRequest,
                correlationId);
        }
        else
        {
            logger.LogError(exception, "Unhandled error for correlationId {CorrelationId}", correlationId);
            httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            problem = new ProblemResponse(
                $"urn:drugs4u:problem:{ProblemCodes.Unavailable}",
                "Service unavailable. Reconcile an uncertain save before retrying.",
                StatusCodes.Status503ServiceUnavailable,
                ProblemCodes.Unavailable,
                correlationId);
        }

        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(problem, JsonOptions, "application/problem+json", cancellationToken);
        return true;
    }

    public static string NormalizeCorrelationId(string traceIdentifier)
    {
        var chars = traceIdentifier
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_')
            .Take(64)
            .ToArray();

        if (chars.Length == 0 || !char.IsLetterOrDigit(chars[0]))
        {
            return $"C{Guid.NewGuid():N}"[..24];
        }

        return new string(chars);
    }
}
