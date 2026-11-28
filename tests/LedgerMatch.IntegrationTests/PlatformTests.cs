using System.Net;
using System.Text.Json;
using LedgerMatch.IntegrationTests.Infrastructure;

namespace LedgerMatch.IntegrationTests;

public sealed class PlatformTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [IntegrationFact]
    public async Task Health_endpoint_is_anonymous_and_checks_the_database()
    {
        using var anonymous = Fixture.CreateClient(apiKey: null);

        var response = await anonymous.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("status").GetString().Should().Be("Healthy");
        body.RootElement.GetProperty("checks")[0].GetProperty("name").GetString().Should().Be("database");
    }

    [IntegrationTheory]
    [InlineData(null)]
    [InlineData("wrong-key-wrong-key")]
    public async Task Api_requires_a_valid_key(string? apiKey)
    {
        using var client = Fixture.CreateClient(apiKey);

        var response = await client.GetAsync("/api/customers");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Contain("X-Api-Key");
    }

    [IntegrationFact]
    public async Task Openapi_document_describes_the_endpoints()
    {
        var response = await Client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var document = await response.Content.ReadAsStringAsync();
        document.Should().Contain("/api/reconciliation/runs").And.Contain("/api/matches/{id}/confirm").And.Contain("X-Api-Key");
    }

    [IntegrationFact]
    public async Task Unknown_routes_return_problem_details()
    {
        var response = await Client.GetAsync("/api/nothing-here");

        await response.ReadProblemAsync(HttpStatusCode.NotFound);
    }
}
