using LedgerMatch.Domain.Text;

namespace LedgerMatch.Domain.Customers;

public sealed class Customer
{
    // Used by EF Core (constructor binding); application code goes through Create.
    private Customer(Guid id, string name, string normalizedName, string? iban, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        NormalizedName = normalizedName;
        Iban = iban;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }

    /// <summary>Name without accents, punctuation and legal suffixes (S.L., S.A., ...), used for matching.</summary>
    public string NormalizedName { get; private set; }

    /// <summary>IBAN in electronic format (no spaces, upper case), or null when unknown.</summary>
    public string? Iban { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Customer Create(string name, string? iban, DateTimeOffset now)
    {
        var customer = new Customer(Guid.NewGuid(), string.Empty, string.Empty, null, now);
        customer.Update(name, iban);
        return customer;
    }

    public void Update(string name, string? iban)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        NormalizedName = NameNormalizer.Normalize(Name);
        Iban = IbanNormalizer.Normalize(iban);
    }
}
