using LedgerMatch.Api.Common;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Features.Statements;

internal static class StatementEndpoints
{
    internal const long MaxUploadBytes = 5 * 1024 * 1024;

    public static IEndpointRouteBuilder MapStatementEndpoints(this IEndpointRouteBuilder app)
    {
        var statements = app.MapGroup("/api/statements").WithTags("Statements");

        // Clients authenticate with an API key header, not cookies, so there is no CSRF surface to protect.
        statements.MapPost("/", ImportAsync)
            .WithName("ImportStatement")
            .WithSummary("Upload a bank statement (CSV or camt.053 XML) as multipart/form-data field 'file'.")
            .WithDescription("Idempotent: re-uploading the same file returns 200 with alreadyImported = true.")
            .DisableAntiforgery()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        statements.MapGet("/", ListAsync)
            .WithName("ListStatements")
            .WithSummary("List imported statements, newest first.")
            .WithValidation<StatementListQuery>();

        app.MapGroup("/api/transactions").WithTags("Statements")
            .MapGet("/", ListTransactionsAsync)
            .WithName("ListTransactions")
            .WithSummary("List bank transactions, filtered by status and/or statement.")
            .WithValidation<TransactionListQuery>();

        return app;
    }

    private static async Task<Results<Created<StatementImportResponse>, Ok<StatementImportResponse>, ValidationProblem>> ImportAsync(
        IFormFile? file,
        StatementImportService importer,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return FileError("A non-empty file is required in the 'file' form field.");
        }

        if (file.Length > MaxUploadBytes)
        {
            return FileError($"The file exceeds the {MaxUploadBytes / (1024 * 1024)} MB limit.");
        }

        using var buffer = new MemoryStream(capacity: (int)file.Length);
        await using (var upload = file.OpenReadStream())
        {
            await upload.CopyToAsync(buffer, cancellationToken);
        }

        var result = await importer.ImportAsync(file.FileName, buffer.GetBuffer().AsMemory(0, (int)buffer.Length), cancellationToken);
        return result.AlreadyImported
            ? TypedResults.Ok(result)
            : TypedResults.Created($"/api/transactions?statementId={result.StatementId}", result);
    }

    private static async Task<Ok<PagedResponse<StatementResponse>>> ListAsync(
        [AsParameters] StatementListQuery query,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var page = await db.BankStatements
            .AsNoTracking()
            .OrderByDescending(s => s.ImportedAt)
            .ThenBy(s => s.Id)
            .ToPagedResponseAsync(query, StatementResponse.Projection, cancellationToken);

        return TypedResults.Ok(page);
    }

    private static async Task<Ok<PagedResponse<TransactionResponse>>> ListTransactionsAsync(
        [AsParameters] TransactionListQuery query,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var transactions = db.BankTransactions.AsNoTracking();
        if (query.Status is { } status)
        {
            transactions = transactions.Where(t => t.Status == status);
        }

        if (query.StatementId is { } statementId)
        {
            transactions = transactions.Where(t => t.BankStatementId == statementId);
        }

        var page = await transactions
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToPagedResponseAsync(query, TransactionResponse.Projection, cancellationToken);

        return TypedResults.Ok(page);
    }

    private static ValidationProblem FileError(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [message] });
}
