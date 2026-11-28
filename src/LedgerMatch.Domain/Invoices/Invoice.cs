using LedgerMatch.Domain.Common;
using LedgerMatch.Domain.Customers;

namespace LedgerMatch.Domain.Invoices;

public sealed class Invoice
{
    // Used by EF Core (constructor binding); application code goes through Issue.
    private Invoice(
        Guid id,
        string number,
        Guid customerId,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal amount,
        string currency,
        decimal paidAmount,
        InvoiceStatus status,
        DateTimeOffset createdAt)
    {
        Id = id;
        Number = number;
        CustomerId = customerId;
        IssueDate = issueDate;
        DueDate = dueDate;
        Amount = amount;
        Currency = currency;
        PaidAmount = paidAmount;
        Status = status;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    /// <summary>Canonical invoice number, e.g. <c>2026/0042</c>.</summary>
    public string Number { get; private set; }

    public Guid CustomerId { get; private set; }
    public Customer? Customer { get; private set; }
    public DateOnly IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; }

    /// <summary>Sum of all accepted matches against this invoice.</summary>
    public decimal PaidAmount { get; private set; }

    public InvoiceStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Optimistic concurrency token (mapped to PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    public decimal Outstanding => Math.Max(0m, Amount - PaidAmount);

    public static Invoice Issue(
        InvoiceNumber number,
        Guid customerId,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal amount,
        DateTimeOffset now)
    {
        if (amount <= 0m)
        {
            throw new DomainException("Invoice amount must be greater than zero.");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new DomainException("Invoice amount cannot have more than two decimals.");
        }

        if (dueDate < issueDate)
        {
            throw new DomainException("Due date cannot be earlier than the issue date.");
        }

        return new Invoice(
            Guid.NewGuid(),
            number.ToString(),
            customerId,
            issueDate,
            dueDate,
            amount,
            Common.Currency.Euro,
            paidAmount: 0m,
            InvoiceStatus.Open,
            now);
    }

    public void ApplyPayment(decimal amount)
    {
        if (amount <= 0m)
        {
            throw new DomainException("A payment allocation must be greater than zero.");
        }

        PaidAmount += amount;
        Status = PaidAmount.CompareTo(Amount) switch
        {
            < 0 => InvoiceStatus.PartiallyPaid,
            0 => InvoiceStatus.Paid,
            _ => InvoiceStatus.Overpaid,
        };
    }
}
