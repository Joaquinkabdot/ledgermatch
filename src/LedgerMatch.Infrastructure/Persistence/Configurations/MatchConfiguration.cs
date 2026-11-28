using LedgerMatch.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerMatch.Infrastructure.Persistence.Configurations;

internal sealed class MatchConfiguration : IEntityTypeConfiguration<Match>
{
    public void Configure(EntityTypeBuilder<Match> builder)
    {
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Confidence).HasPrecision(4, 3);
        builder.Property(m => m.Version).IsRowVersion();

        builder.HasOne(m => m.BankTransaction)
            .WithMany()
            .HasForeignKey(m => m.BankTransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(m => m.Invoice)
            .WithMany()
            .HasForeignKey(m => m.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.Status, m.CreatedAt });
        builder.HasIndex(m => new { m.BankTransactionId, m.InvoiceId });
        builder.HasIndex(m => m.InvoiceId);
    }
}
