using LedgerMatch.Domain.Statements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerMatch.Infrastructure.Persistence.Configurations;

internal sealed class BankStatementConfiguration : IEntityTypeConfiguration<BankStatement>
{
    public void Configure(EntityTypeBuilder<BankStatement> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.FileName).HasMaxLength(255).IsRequired();
        builder.Property(s => s.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();

        builder.HasMany(s => s.Transactions)
            .WithOne()
            .HasForeignKey(t => t.BankStatementId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(s => s.Transactions).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Idempotent imports: the same file can only be stored once.
        builder.HasIndex(s => s.ContentHash).IsUnique();
    }
}
