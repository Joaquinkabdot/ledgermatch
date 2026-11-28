using LedgerMatch.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerMatch.Infrastructure.Persistence.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Number).HasMaxLength(16).IsRequired();
        builder.Property(i => i.Currency).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Ignore(i => i.Outstanding);

        // uint + IsRowVersion is mapped by Npgsql to the xmin system column: optimistic concurrency for free.
        builder.Property(i => i.Version).IsRowVersion();

        builder.HasOne(i => i.Customer)
            .WithMany()
            .HasForeignKey(i => i.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(i => i.Number).IsUnique();
        builder.HasIndex(i => new { i.Status, i.DueDate });
        builder.HasIndex(i => i.CustomerId);
    }
}
