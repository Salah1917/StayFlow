using System.Diagnostics;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Api.Infrastructure.Exceptions;

/// <summary>
/// Global exception handler returning RFC 7807 <see cref="ProblemDetails"/>
/// with <c>trace_id</c> and <c>correlation_id</c>, mapping FluentValidation
/// and domain errors to 422 and hiding stack traces outside Development.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ICorrelationContext _correlationContext;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        ICorrelationContext correlationContext,
        IHostEnvironment environment,
        ILogger<GlobalExceptionHandler> logger)
    {
        _correlationContext = correlationContext;
        _environment = environment;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        var correlationId = _correlationContext.CorrelationId;

        if (exception is ValidationException validationException)
        {
            _logger.LogWarning(
                "Validation failed for {Method} {Path} (TraceId: {TraceId}, CorrelationId: {CorrelationId})",
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId,
                correlationId);

            var errors = validationException.Errors
                .GroupBy(e => JsonNamingPolicy.SnakeCaseLower.ConvertName(e.PropertyName ?? string.Empty))
                .ToDictionary(
                    g => string.IsNullOrEmpty(g.Key) ? "request" : g.Key,
                    g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = ReasonPhrases.GetReasonPhrase(StatusCodes.Status422UnprocessableEntity),
                Detail = "One or more validation errors occurred.",
                Instance = httpContext.Request.Path
            };

            problem.Extensions["code"] = "validation_failed";
            problem.Extensions["errors"] = errors;
            problem.Extensions["trace_id"] = traceId;
            if (!string.IsNullOrWhiteSpace(correlationId))
            {
                problem.Extensions["correlation_id"] = correlationId;
            }

            httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            return true;
        }

        if (exception is DomainException domainException)
        {
            _logger.LogWarning(
                domainException,
                "Domain rule violation on {Method} {Path} (TraceId: {TraceId}, CorrelationId: {CorrelationId})",
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId,
                correlationId);

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = ReasonPhrases.GetReasonPhrase(StatusCodes.Status422UnprocessableEntity),
                Detail = domainException.Message,
                Instance = httpContext.Request.Path
            };

            problem.Extensions["code"] = "domain_rule_violation";
            problem.Extensions["trace_id"] = traceId;
            if (!string.IsNullOrWhiteSpace(correlationId))
            {
                problem.Extensions["correlation_id"] = correlationId;
            }

            httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            return true;
        }

        _logger.LogError(
            exception,
            "Unhandled exception on {Method} {Path} (TraceId: {TraceId}, CorrelationId: {CorrelationId})",
            httpContext.Request.Method,
            httpContext.Request.Path,
            traceId,
            correlationId);

        var serverProblem = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = ReasonPhrases.GetReasonPhrase(StatusCodes.Status500InternalServerError),
            Detail = _environment.IsDevelopment()
                ? exception.Message
                : "An unexpected error occurred. Please try again later.",
            Instance = httpContext.Request.Path
        };

        serverProblem.Extensions["code"] = "internal_server_error";
        serverProblem.Extensions["trace_id"] = traceId;
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            serverProblem.Extensions["correlation_id"] = correlationId;
        }

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(serverProblem, cancellationToken);
        return true;
    }
}
