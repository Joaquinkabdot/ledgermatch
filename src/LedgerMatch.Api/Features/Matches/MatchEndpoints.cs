using LedgerMatch.Api.Common;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Features.Matches;

internal static class MatchEndpoints
{
    public static IEndpointRouteBuilder MapMatchEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/matches").WithTags("Matches");

        group.MapGet("/suggestions", ListSuggestionsAsync)
            .WithName("ListSuggestions")
            .WithSummary("Matches waiting for a human decision, highest confidence first.")
            .WithValidation<SuggestionListQuery>();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetMatch")
            .WithSummary("Get a match by id.");

        group.MapPost("/{id:guid}/confirm", ConfirmAsync)
            .WithName("ConfirmMatch")
            .WithSummary("Accept a suggestion; the amount is applied to the invoice.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/reject", RejectAsync)
            .WithName("RejectMatch")
            .WithSummary("Reject a suggestion; the engine will not propose this pair again.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/", CreateManualAsync)
            .WithName("CreateManualMatch")
            .WithSummary("Allocate a transaction (or part of it) to an invoice by hand.")
            .WithValidation<CreateManualMatchRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<Ok<PagedResponse<MatchResponse>>> ListSuggestionsAsync(
        [AsParameters] SuggestionListQuery query,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var page = await db.Matches
            .AsNoTracking()
            .Where(m => m.Status == MatchStatus.Suggested)
            .OrderByDescending(m => m.Confidence)
            .ThenBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .ToPagedResponseAsync(query, MatchResponse.Projection, cancellationToken);

        return TypedResults.Ok(page);
    }

    private static async Task<Results<Ok<MatchResponse>, NotFound>> GetAsync(
        Guid id,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var match = await FindAsync(db, id, cancellationToken);
        return match is null ? TypedResults.NotFound() : TypedResults.Ok(match);
    }

    private static async Task<Results<Ok<MatchResponse>, NotFound>> ConfirmAsync(
        Guid id,
        MatchDecisionService decisions,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken) =>
        await ToResultAsync(await decisions.ConfirmAsync(id, cancellationToken), db, cancellationToken);

    private static async Task<Results<Ok<MatchResponse>, NotFound>> RejectAsync(
        Guid id,
        MatchDecisionService decisions,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken) =>
        await ToResultAsync(await decisions.RejectAsync(id, cancellationToken), db, cancellationToken);

    private static async Task<Results<CreatedAtRoute<MatchResponse>, NotFound<ProblemDetails>>> CreateManualAsync(
        CreateManualMatchRequest request,
        MatchDecisionService decisions,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken)
    {
        var matchId = await decisions.CreateManualAsync(request, cancellationToken);
        if (matchId is null)
        {
            return TypedResults.NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Not found",
                Detail = "The transaction or the invoice does not exist.",
            });
        }

        var match = await FindAsync(db, matchId.Value, cancellationToken);
        return TypedResults.CreatedAtRoute(match!, "GetMatch", new { id = matchId.Value });
    }

    private static async Task<Results<Ok<MatchResponse>, NotFound>> ToResultAsync(
        Guid? matchId,
        LedgerMatchDbContext db,
        CancellationToken cancellationToken) =>
        matchId is null
            ? TypedResults.NotFound()
            : TypedResults.Ok((await FindAsync(db, matchId.Value, cancellationToken))!);

    private static Task<MatchResponse?> FindAsync(LedgerMatchDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Matches
            .AsNoTracking()
            .Where(m => m.Id == id)
            .Select(MatchResponse.Projection)
            .SingleOrDefaultAsync(cancellationToken);
}
