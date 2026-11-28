using System.Net;
using System.Text;
using System.Text.Json;
using LedgerMatch.Api.Common;
using LedgerMatch.Api.Features.Statements;
using LedgerMatch.Domain.Statements;
using LedgerMatch.IntegrationTests.Infrastructure;

namespace LedgerMatch.IntegrationTests;

public sealed class StatementImportTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [IntegrationFact]
    public async Task Imports_the_sample_csv()
    {
        var response = await Client.UploadAsync("statement-2026-11.csv", SampleData.Sample("statement-2026-11.csv"));

        var import = await response.ReadAsAsync<StatementImportResponse>(HttpStatusCode.Created);
        import.Format.Should().Be(StatementFormat.Csv);
        import.TransactionCount.Should().Be(10);
        import.CreditCount.Should().Be(9);
        import.TotalCredits.Should().Be(8244.99m);
        import.AlreadyImported.Should().BeFalse();

        var transactions = await (await Client.GetAsync($"/api/transactions?statementId={import.StatementId}&pageSize=100"))
            .ReadAsAsync<PagedResponse<TransactionResponse>>();
        transactions.Items.Should().HaveCount(10);
        transactions.Items.Count(t => t.Status == TransactionStatus.Ignored).Should().Be(1);
        transactions.Items[0].CounterpartyIban.Should().Be("ES9121000418450200051332");
    }

    [IntegrationFact]
    public async Task Reimporting_the_same_file_is_idempotent()
    {
        var content = SampleData.Sample("statement-2026-11.csv");
        var first = await (await Client.UploadAsync("a.csv", content)).ReadAsAsync<StatementImportResponse>(HttpStatusCode.Created);

        var second = await (await Client.UploadAsync("renamed.csv", content)).ReadAsAsync<StatementImportResponse>();

        second.AlreadyImported.Should().BeTrue();
        second.StatementId.Should().Be(first.StatementId);
        second.FileName.Should().Be("a.csv");
        var statements = await (await Client.GetAsync("/api/statements")).ReadAsAsync<PagedResponse<StatementResponse>>();
        statements.TotalCount.Should().Be(1);
    }

    [IntegrationFact]
    public async Task Concurrent_uploads_of_the_same_file_store_it_once()
    {
        var content = SampleData.Sample("statement-2026-11.csv");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Client.UploadAsync("same.csv", content)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.OK);
        var statements = await (await Client.GetAsync("/api/statements")).ReadAsAsync<PagedResponse<StatementResponse>>();
        statements.TotalCount.Should().Be(1);
    }

    [IntegrationFact]
    public async Task Imports_camt053_xml()
    {
        var response = await Client.UploadAsync("statement-2026-12.camt053.xml", SampleData.Sample("statement-2026-12.camt053.xml"));

        var import = await response.ReadAsAsync<StatementImportResponse>(HttpStatusCode.Created);
        import.Format.Should().Be(StatementFormat.Camt053);
        import.TransactionCount.Should().Be(2);
        import.CreditCount.Should().Be(1);
    }

    [IntegrationFact]
    public async Task Invalid_files_are_rejected_with_line_errors_and_nothing_is_stored()
    {
        var csv = Encoding.UTF8.GetBytes("Fecha;Importe\n05/11/2026;10,00\n99/99/2026;10,00\n");

        var response = await Client.UploadAsync("broken.csv", csv);

        var problem = await response.ReadProblemAsync(HttpStatusCode.UnprocessableEntity);
        ((JsonElement)problem.Extensions["errors"]!).EnumerateArray().Select(e => e.GetString())
            .Should().ContainSingle().Which.Should().StartWith("Line 3");
        var statements = await (await Client.GetAsync("/api/statements")).ReadAsAsync<PagedResponse<StatementResponse>>();
        statements.TotalCount.Should().Be(0);
    }

    [IntegrationFact]
    public async Task Missing_or_empty_file_is_a_validation_error()
    {
        var empty = await Client.UploadAsync("empty.csv", []);
        var noFile = await Client.PostAsync("/api/statements", new MultipartFormDataContent { { new StringContent("x"), "other" } });

        (await empty.ReadValidationProblemAsync()).Errors.Keys.Should().Equal("file");
        (await noFile.ReadValidationProblemAsync()).Errors.Keys.Should().Equal("file");
    }
}
