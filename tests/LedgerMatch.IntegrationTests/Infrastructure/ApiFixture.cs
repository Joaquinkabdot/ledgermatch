using System.Net.Http.Headers;
using LedgerMatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace LedgerMatch.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL container and one API host for the whole test run. The schema is created by the real EF Core
/// migrations at startup (Database:MigrateOnStartup), and every test class truncates the tables first.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string ApiKey = "integration-tests-api-key";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("ledgermatch")
        .WithUsername("ledgermatch")
        .WithPassword("ledgermatch")
        .Build();

    private WebApplicationFactory<Program>? _factory;
    private bool _started;

    private WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException("The fixture has not been initialized.");

    public async Task InitializeAsync()
    {
        if (DockerEnvironment.SkipReason is not null)
        {
            // Every test in the collection is skipped; don't try to start a container.
            return;
        }

        await _postgres.StartAsync();
        _started = true;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LedgerMatch"] = _postgres.GetConnectionString(),
                ["Authentication:ApiKey"] = ApiKey,
                ["Database:MigrateOnStartup"] = "true",
                ["Swagger:Enabled"] = "true",
                ["Serilog:MinimumLevel:Default"] = "Warning",
            }));
        });

        // Starting the host applies the migrations.
        _ = Factory.Services;
    }

    public HttpClient CreateClient(string? apiKey = ApiKey)
    {
        var client = Factory.CreateClient();
        if (apiKey is not null)
        {
            client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        }

        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    public async Task ResetDatabaseAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LedgerMatchDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE matches, bank_transactions, bank_statements, invoices, customers RESTART IDENTITY CASCADE");
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_started)
        {
            await _postgres.DisposeAsync();
        }
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}

/// <summary>Base class: a clean database and an authenticated client for every test.</summary>
[Collection(ApiCollection.Name)]
public abstract class ApiTestBase(ApiFixture fixture) : IAsyncLifetime
{
    protected ApiFixture Fixture { get; } = fixture;

    protected HttpClient Client { get; } = fixture.CreateClient();

    public Task InitializeAsync() => Fixture.ResetDatabaseAsync();

    public Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }
}
