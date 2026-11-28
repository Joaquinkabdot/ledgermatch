using LedgerMatch.Infrastructure.Persistence;
using LedgerMatch.Infrastructure.Statements;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LedgerMatch.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public const string ConnectionStringName = "LedgerMatch";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Read through options (not eagerly from IConfiguration) so every configuration source, including test
        // hosts, is honoured; ValidateOnStart makes a missing connection string fail at startup.
        services.AddOptions<DatabaseOptions>()
            .Configure<IConfiguration>((options, configuration) =>
                options.ConnectionString = configuration.GetConnectionString(ConnectionStringName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                $"Connection string 'ConnectionStrings:{ConnectionStringName}' is not configured.")
            .ValidateOnStart();

        services.AddDbContext<LedgerMatchDbContext>((provider, options) =>
            ConfigureDbContext(options, provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));

        services.AddSingleton<StatementParser>();
        return services;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

    private sealed class DatabaseOptions
    {
        public string? ConnectionString { get; set; }
    }
}
