using CognitiveLoad.Application.Common;
using CognitiveLoad.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Api.Errors;

internal sealed class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            ArgumentException => (StatusCodes.Status400BadRequest, "Перевірте введені дані", exception.Message),
            CognitiveLoad.Application.Telemetry.TelemetryRequestException telemetry => (telemetry.StatusCode, "Telemetry request rejected", telemetry.Message),
            RequestValidationException => (
                StatusCodes.Status400BadRequest,
                "Validation failed",
                exception.Message),
            ResourceNotFoundException => (
                StatusCodes.Status404NotFound,
                "Resource not found",
                exception.Message),
            PublicAccessUnavailableException => (
                StatusCodes.Status410Gone,
                "Access unavailable",
                exception.Message),
            DomainRuleViolationException => (
                StatusCodes.Status409Conflict,
                "Domain rule violation",
                exception.Message),
            DbUpdateException => (
                StatusCodes.Status409Conflict,
                "Persistence conflict",
                "The operation conflicts with the current persisted state."),
            _ => (
                StatusCodes.Status500InternalServerError,
                "Unexpected error",
                "An unexpected error occurred.")
        };

        if (status >= 500)
        {
            logger.LogError(exception, "Unhandled API exception");
        }
        else
        {
            logger.LogInformation("API request rejected with {StatusCode}: {Message}", status, exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        if (exception is RequestValidationException validationException)
        {
            problem.Extensions["errors"] = validationException.Errors;
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception
        });
    }
}
