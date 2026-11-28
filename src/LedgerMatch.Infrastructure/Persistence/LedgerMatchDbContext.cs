using LedgerMatch.Domain.Customers;
using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Matching;
using LedgerMatch.Domain.Statements;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Infrastructure.Persistence;

public sealed class LedgerMatchDbContext(DbContextOptions<LedgerMatchDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<BankStatement> BankStatements => Set<BankStatement>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
    public DbSet<Match> Matches => Set<Match>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LedgerMatchDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money is always numeric(18,2); enums are stored by name so the data stays readable.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }
}
