using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LedgerMatch.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model without starting the API.
/// Commands that touch a database take <c>--connection</c> explicitly.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<LedgerMatchDbContext>
{
    public LedgerMatchDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LedgerMatchDbContext>();
        InfrastructureServiceCollectionExtensions.ConfigureDbContext(options, "Host=localhost;Database=ledgermatch");
        return new LedgerMatchDbContext(options.Options);
    }
}
