using LedgerMatch.Domain.Statements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerMatch.Infrastructure.Persistence.Configurations;

internal sealed class BankTransactionConfiguration : IEntityTypeConfiguration<BankTransaction>
{
    public void Configure(EntityTypeBuilder<BankTransaction> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Currency).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(t => t.CounterpartyName).HasMaxLength(200);
        builder.Property(t => t.CounterpartyIban).HasMaxLength(34);
        builder.Property(t => t.RemittanceInfo).HasMaxLength(500);
        builder.Property(t => t.BankReference).HasMaxLength(100);
        builder.Ignore(t => t.IsCredit);
        builder.Property(t => t.Version).IsRowVersion();

        builder.HasIndex(t => new { t.Status, t.BookingDate });
    }
}
