using LedgerMatch.Domain.Customers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerMatch.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.NormalizedName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Iban).HasMaxLength(34);

        builder.HasIndex(c => c.NormalizedName);
        builder.HasIndex(c => c.Iban);
    }
}
