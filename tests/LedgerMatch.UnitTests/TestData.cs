using LedgerMatch.Domain.Invoices;
using LedgerMatch.Domain.Reconciliation;

namespace LedgerMatch.UnitTests;

/// <summary>Builders with sensible defaults so each test only states what matters to it.</summary>
internal static class TestData
{
    public static readonly Guid Pena = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid Garcia = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid Levante = Guid.Parse("10000000-0000-0000-0000-000000000003");

    public const string PenaIban = "ES9121000418450200051332";
    public const string GarciaIban = "ES6000491500051234567892";

    private static readonly Dictionary<Guid, (string Name, string? Iban)> Customers = new()
    {
        [Pena] = ("Construcciones Peña S.L.", PenaIban),
        [Garcia] = ("Talleres Hermanos García, S.A.", GarciaIban),
        [Levante] = ("Distribuciones Levante SL", null),
    };

    public static InvoiceCandidate Invoice(
        string number,
        decimal outstanding,
        Guid? customer = null,
        DateOnly? issued = null,
        DateOnly? due = null)
    {
        var customerId = customer ?? Pena;
        var (name, iban) = Customers[customerId];
        var issueDate = issued ?? new DateOnly(2026, 10, 1);
        return new InvoiceCandidate(
            Guid.NewGuid(),
            InvoiceNumber.Parse(number),
            customerId,
            name,
            iban,
            issueDate,
            due ?? issueDate.AddDays(30),
            outstanding);
    }

    public static TransactionCandidate Payment(
        decimal amount,
        string? remittance = null,
        string? name = null,
        string? iban = null,
        DateOnly? booked = null) =>
        new(Guid.NewGuid(), booked ?? new DateOnly(2026, 11, 5), amount, name, iban, remittance);

    public static MatchingContext Context(
        IReadOnlyList<InvoiceCandidate> invoices,
        ReconciliationOptions? options = null,
        IReadOnlySet<MatchKey>? rejected = null) =>
        new(invoices, rejected ?? new HashSet<MatchKey>(), options ?? new ReconciliationOptions());
}
