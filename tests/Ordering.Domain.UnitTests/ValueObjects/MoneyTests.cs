
using Ordering.Domain.Exceptions;
using Ordering.Domain.ValueObjects;

namespace Ordering.Domain.UnitTests.ValueObjects;

public class MonetTests
{
    
    [Fact]
    public void Of_NegativeAmount_Throws()
    {
        Assert.Throws<DomainException>(() => Money.Of(-1, "EGP"));    
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("EG")]
    [InlineData("EGPX")]
    public void Of_InvalidCurrency_Throws(string currency)
    {
        Assert.Throws<DomainException>(() => Money.Of(10, currency));
    }

    [Fact]
    public void Of_LowercaseCurrency_IsNormalizedToUppercase()
    {
        var money = Money.Of(10, "egp");

        Assert.Equal("EGP", money.Currency);
    }

    [Fact]
    public void Add_SameCurrency_SumsAmounts()
    {
        var result = Money.Of(10, "EGP").Add(Money.Of(5.5m, "EGP"));

        Assert.Equal(Money.Of(15.5m, "EGP"), result);
    }
       [Fact]
    public void Add_DifferentCurrencies_Throws()
    {
        var egp = Money.Of(10, "EGP");
        var usd = Money.Of(10, "USD");

        Assert.Throws<DomainException>(() => egp.Add(usd));
    }
}