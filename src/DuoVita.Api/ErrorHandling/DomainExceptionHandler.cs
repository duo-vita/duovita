using DuoVita.Application;
using DuoVita.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Diagnostics;

namespace DuoVita.Api.ErrorHandling;

/// <summary>Maps framework-independent domain exceptions to RFC 7807 ProblemDetails.</summary>
public sealed class DomainExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not DomainException domainException)
        {
            return false;
        }

        var statusCode = domainException.Code.ToHttpStatusCode();
        logger.LogInformation(
            "Domain error {ErrorCode} on {Method} {Path}: {Message}",
            domainException.Code,
            httpContext.Request.Method,
            httpContext.Request.Path,
            domainException.Message);

        httpContext.Response.StatusCode = statusCode;
        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = TitleFor(statusCode),
            Detail = domainException.Message,
            Type = $"https://duovita.invalid/problems/{domainException.Code.ToString().ToLowerInvariant()}",
        };

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails,
            Exception = exception,
        });
    }

    private static string TitleFor(int statusCode) => statusCode switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        _ => "An error occurred",
    };
}
