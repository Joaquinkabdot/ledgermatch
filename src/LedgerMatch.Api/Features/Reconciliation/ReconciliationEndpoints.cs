using Microsoft.AspNetCore.Http.HttpResults;

namespace LedgerMatch.Api.Features.Reconciliation;

internal static class ReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapReconciliationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/reconciliation").WithTags("Reconciliation")
            .MapPost("/runs", RunAsync)
            .WithName("RunReconciliation")
            .WithSummary("Match every unmatched incoming transaction against open invoices.")
            .WithDescription("High-confidence matches are accepted; the rest become suggestions. Returns 409 if a run is already in progress.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<Ok<ReconciliationRunResponse>> RunAsync(
        ReconciliationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RunAsync(cancellationToken));
}
