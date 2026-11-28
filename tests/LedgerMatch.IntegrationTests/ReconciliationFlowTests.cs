using System.Net;
using LedgerMatch.Api.Common;
using LedgerMatch.Api.Features.Invoices;
using LedgerMatch.Api.Features.Matches;
using LedgerMatch.Api.Features.Reconciliation;
using LedgerMatch.Api.Features.Reports;
using LedgerMatch.Api.Features.Statements;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Statements;
using LedgerMatch.IntegrationTests.Infrastructure;

namespace LedgerMatch.IntegrationTests;

/// <summary>End-to-end: seed the sample customers and invoices, import the sample statements and reconcile.</summary>
public sealed class ReconciliationFlowTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [IntegrationFact]
    public async Task Reconciles_the_sample_statement()
    {
        var invoices = await SampleData.SeedAsync(Client);
        await ImportAsync("statement-2026-11.csv");

        var run = await RunAsync();

        run.TransactionsEvaluated.Should().Be(9);
        run.AutoMatched.Should().Be(7);
        run.Suggested.Should().Be(1);
        run.Unmatched.Should().Be(1);
        run.MatchesCreated.Should().Be(9);
        run.ProposalsByRule.Should().BeEquivalentTo(new Dictionary<MatchRule, int>
        {
            [MatchRule.InvoiceReference] = 4,
            [MatchRule.ExactAmountSameCustomer] = 2,
            [MatchRule.MultiInvoiceSubsetSum] = 1,
            [MatchRule.FuzzyName] = 1,
        });

        (await StatusesAsync(invoices)).Should().BeEquivalentTo(new Dictionary<string, InvoiceStatus>
        {
            ["2026/0040"] = InvoiceStatus.Paid,
            ["2026/0041"] = InvoiceStatus.Overpaid,
            ["2026/0042"] = InvoiceStatus.Paid,
            ["2026/0043"] = InvoiceStatus.Paid,
            ["2026/0044"] = InvoiceStatus.Paid,
            ["2026/0045"] = InvoiceStatus.Paid,
            ["2026/0046"] = InvoiceStatus.PartiallyPaid,
            ["2026/0047"] = InvoiceStatus.Open,
            ["2026/0048"] = InvoiceStatus.Paid,
        });

        var report = await (await Client.GetAsync("/api/reports/reconciliation")).ReadAsAsync<ReconciliationReport>();
        report.TotalInvoiced.Should().Be(8864.99m);
        report.TotalPaid.Should().Be(7852.99m);
        report.TotalOutstanding.Should().Be(1057.00m);
        report.TotalOverpaid.Should().Be(45.00m);
        report.PendingSuggestions.Should().Be(1);
        report.Invoices.Single(i => i.Status == InvoiceStatus.PartiallyPaid).Outstanding.Should().Be(815.00m);
        report.Transactions.Select(t => (t.Status, t.Count)).Should().BeEquivalentTo(new[]
        {
            (TransactionStatus.Unmatched, 1),
            (TransactionStatus.Suggested, 1),
            (TransactionStatus.Matched, 7),
            (TransactionStatus.Ignored, 1),
        });
    }

    [IntegrationFact]
    public async Task Confirming_a_suggestion_pays_the_invoice()
    {
        var invoices = await SampleData.SeedAsync(Client);
        await ImportAsync("statement-2026-11.csv");
        await RunAsync();

        var suggestion = (await SuggestionsAsync()).Should().ContainSingle().Subject;
        suggestion.Rule.Should().Be(MatchRule.FuzzyName);
        suggestion.InvoiceNumber.Should().Be("2026/0047");
        suggestion.CounterpartyName.Should().Be("PANADERIA ARTESANA MARTIN");
        suggestion.Confidence.Should().BeInRange(0.6m, 0.85m);

        var confirmed = await (await Client.PostAsync($"/api/matches/{suggestion.Id}/confirm", null)).ReadAsAsync<MatchResponse>();

        confirmed.Status.Should().Be(MatchStatus.Accepted);
        confirmed.ConfirmedByUser.Should().BeTrue();
        (await StatusesAsync(invoices))["2026/0047"].Should().Be(InvoiceStatus.Paid);
        (await SuggestionsAsync()).Should().BeEmpty();

        var again = await Client.PostAsync($"/api/matches/{suggestion.Id}/confirm", null);
        (await again.ReadProblemAsync(HttpStatusCode.Conflict)).Detail.Should().Contain("already Accepted");
    }

    [IntegrationFact]
    public async Task Rejected_suggestions_are_not_proposed_again()
    {
        await SampleData.SeedAsync(Client);
        await ImportAsync("statement-2026-11.csv");
        await RunAsync();
        var suggestion = (await SuggestionsAsync()).Single();

        var rejected = await (await Client.PostAsync($"/api/matches/{suggestion.Id}/reject", null)).ReadAsAsync<MatchResponse>();
        var rerun = await RunAsync();

        rejected.Status.Should().Be(MatchStatus.Rejected);
        rerun.TransactionsEvaluated.Should().Be(2, "the rejected transaction and the unknown payer are unmatched again");
        rerun.MatchesCreated.Should().Be(0);
        (await SuggestionsAsync()).Should().BeEmpty();
    }

    [IntegrationFact]
    public async Task Unmatched_payments_can_be_matched_manually()
    {
        var invoices = await SampleData.SeedAsync(Client);
        await ImportAsync("statement-2026-11.csv");
        await RunAsync();
        var unmatched = await (await Client.GetAsync("/api/transactions?status=Unmatched")).ReadAsAsync<PagedResponse<TransactionResponse>>();
        var payment = unmatched.Items.Single();

        var tooMuch = await Client.PostJsonAsync("/api/matches", new CreateManualMatchRequest(payment.Id, invoices["2026/0046"], 150.01m));
        var created = await Client.PostJsonAsync("/api/matches", new CreateManualMatchRequest(payment.Id, invoices["2026/0046"], 150m));
        var missing = await Client.PostJsonAsync("/api/matches", new CreateManualMatchRequest(Guid.NewGuid(), invoices["2026/0046"], 1m));

        (await tooMuch.ReadProblemAsync(HttpStatusCode.Conflict)).Detail.Should().Contain("150.00");
        var match = await created.ReadAsAsync<MatchResponse>(HttpStatusCode.Created);
        match.Rule.Should().Be(MatchRule.Manual);
        match.InvoiceOutstanding.Should().Be(665m);
        await missing.ReadProblemAsync(HttpStatusCode.NotFound);

        var details = await (await Client.GetAsync($"/api/invoices/{invoices["2026/0046"]}")).ReadAsAsync<InvoiceDetailsResponse>();
        details.Invoice.PaidAmount.Should().Be(1150m);
        details.Matches.Should().HaveCount(2);
    }

    [IntegrationFact]
    public async Task A_later_camt053_statement_settles_the_remaining_balance()
    {
        var invoices = await SampleData.SeedAsync(Client);
        await ImportAsync("statement-2026-11.csv");
        await RunAsync();
        await ImportAsync("statement-2026-12.camt053.xml");

        var run = await RunAsync();

        run.AutoMatched.Should().Be(1);
        run.ProposalsByRule.Should().ContainKey(MatchRule.InvoiceReference);
        var invoice = await (await Client.GetAsync($"/api/invoices/{invoices["2026/0046"]}")).ReadAsAsync<InvoiceDetailsResponse>();
        invoice.Invoice.Status.Should().Be(InvoiceStatus.Paid);
        invoice.Matches.Select(m => m.Amount).Should().Equal(1000m, 815m);
    }

    [IntegrationFact]
    public async Task Concurrent_runs_never_double_allocate()
    {
        await SampleData.SeedAsync(Client);
        await ImportAsync("statement-2026-11.csv");

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Client.PostAsync("/api/reconciliation/runs", null)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict);
        var report = await (await Client.GetAsync("/api/reports/reconciliation")).ReadAsAsync<ReconciliationReport>();
        report.TotalPaid.Should().Be(7852.99m);
    }

    [IntegrationFact]
    public async Task Deciding_an_unknown_match_returns_404()
    {
        (await Client.PostAsync($"/api/matches/{Guid.NewGuid()}/confirm", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsync($"/api/matches/{Guid.NewGuid()}/reject", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task ImportAsync(string sample) =>
        (await Client.UploadAsync(sample, SampleData.Sample(sample))).StatusCode.Should().Be(HttpStatusCode.Created);

    private async Task<ReconciliationRunResponse> RunAsync() =>
        await (await Client.PostAsync("/api/reconciliation/runs", null)).ReadAsAsync<ReconciliationRunResponse>();

    private async Task<IReadOnlyList<MatchResponse>> SuggestionsAsync() =>
        (await (await Client.GetAsync("/api/matches/suggestions")).ReadAsAsync<PagedResponse<MatchResponse>>()).Items;

    private async Task<Dictionary<string, InvoiceStatus>> StatusesAsync(IReadOnlyDictionary<string, Guid> invoices)
    {
        var page = await (await Client.GetAsync("/api/invoices?pageSize=100")).ReadAsAsync<PagedResponse<InvoiceResponse>>();
        page.Items.Should().HaveCount(invoices.Count);
        return page.Items.ToDictionary(i => i.Number, i => i.Status);
    }
}
