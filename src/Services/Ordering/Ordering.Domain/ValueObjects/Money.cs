using Ordering.Domain.Exceptions;

namespace Ordering.Domain.ValueObjects;

public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

   public static Money Of(decimal amount, string currency)
    {
        if (amount < 0)
            throw new DomainException("Amount cannot be negative.");
        return new Money(amount, NormalizeCurrency(currency));
    }

    public static Money Zero(string currency) => Of(0, currency);

    public Money Add(Money other)
    {
        if (Currency != other.Currency)
            throw new DomainException("Cannot add different currencies.");

        return new Money(Amount + other.Amount, Currency);
    }

    public Money Multiply(int quantity) => new(Amount * quantity, Currency);

    public override string ToString() => $"{Amount:0.00} {Currency}";
    public static string NormalizeCurrency(string currency)
{
    if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3)
        throw new DomainException("Currency must be a 3-letter code (e.g. EGP).");

    return currency.ToUpperInvariant();
}
}