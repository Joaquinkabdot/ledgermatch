using LedgerMatch.Domain.Common;
using LedgerMatch.Infrastructure.Statements;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LedgerMatch.Api.Common;

/// <summary>Translates expected exceptions into RFC 7807 responses. Anything else becomes a generic 500.</summary>
internal sealed class ProblemDetailsExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = exception switch
        {
            DomainException ex => Problem(StatusCodes.Status409Conflict, "Business rule violation", ex.Message),
            DbUpdateConcurrencyException => Problem(
                StatusCodes.Status409Conflict,
                "Concurrent update",
                "The resource was modified by another request. Reload it and try again."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => Problem(
                StatusCodes.Status409Conflict,
                "Duplicate resource",
                "A resource with the same unique key already exists."),
            StatementParseException ex => WithErrors(
                Problem(StatusCodes.Status422UnprocessableEntity, "Invalid bank statement", "The file could not be imported; nothing was stored."),
                ex.Errors),
            BadHttpRequestException ex => Problem(ex.StatusCode, "Bad request", ex.Message),
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem,
        });
    }

    private static ProblemDetails Problem(int status, string title, string detail) =>
        new() { Status = status, Title = title, Detail = detail };

    private static ProblemDetails WithErrors(ProblemDetails problem, IReadOnlyList<string> errors)
    {
        problem.Extensions["errors"] = errors;
        return problem;
    }
}
