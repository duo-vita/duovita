using System.Text.Json;
using DuoVita.Application;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DuoVita.Api.ErrorHandling;

/// <summary>
/// Converts malformed route values, headers and request bodies into ProblemDetails instead of an empty
/// 400 (or an unhandled 500 for route values). Enabled by RouteHandlerOptions.ThrowOnBadRequest, which
/// surfaces minimal API binding failures as exceptions.
/// The raw parser message (which can echo parts of the payload) is never written to the response.
/// </summary>
public sealed class BadRequestExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<BadRequestExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (Microsoft.AspNetCore.Http.BadHttpRequestException or JsonException or FormatException))
        {
            return false;
        }

        logger.LogInformation(
            "Rejected malformed request on {Method} {Path}: {ExceptionType}",
            httpContext.Request.Method,
            httpContext.Request.Path,
            exception.GetType().Name);

        return await ProblemDetailsHelpers.WriteAsync(
            problemDetailsService,
            httpContext,
            StatusCodes.Status400BadRequest,
            "Bad Request",
            "The request is malformed: a route value, header or body is missing or not valid for this endpoint.",
            "validation",
            cancellationToken);
    }
}

/// <summary>
/// Database failures never leak SQL text, parameter values or constraint details into the response;
/// the log records only the exception type and the PostgreSQL SqlState. Parameter values are already
/// redacted by EF (sensitive data logging stays disabled).
/// </summary>
public sealed class DatabaseExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<DatabaseExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (DbUpdateException or NpgsqlException or InvalidOperationException { InnerException: NpgsqlException }))
        {
            return false;
        }

        var postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
        logger.LogError(
            "Database operation failed on {Method} {Path}: {ExceptionType} SqlState={SqlState}",
            httpContext.Request.Method,
            httpContext.Request.Path,
            exception.GetType().Name,
            postgres?.SqlState ?? "n/a");

        return await ProblemDetailsHelpers.WriteAsync(
            problemDetailsService,
            httpContext,
            StatusCodes.Status500InternalServerError,
            "An error occurred",
            "A database error occurred while processing the request.",
            "error",
            cancellationToken);
    }
}

internal static class ProblemDetailsHelpers
{
    public static async Task<bool> WriteAsync(
        IProblemDetailsService problemDetailsService,
        HttpContext httpContext,
        int statusCode,
        string title,
        string detail,
        string type,
        CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = statusCode;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Type = $"https://duovita.invalid/problems/{type}",
            },
        });
    }
}
