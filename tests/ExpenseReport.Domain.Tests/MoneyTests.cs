using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Tests;

public sealed class MoneyTests
{
    [Theory]
    [InlineData("3490", 349000)]
    [InlineData("3490,5", 349050)]
    [InlineData("3490.50", 349050)]
    [InlineData("3 490,00", 349000)]
    [InlineData("3\u00A0490,00 ₽", 349000)]
    [InlineData("1 234 567,89 руб.", 123456789)]
    [InlineData("0,01", 1)]
    [InlineData("-15,00", -1500)]
    public void TryParse_AcceptsRussianFormats(string text, long expectedKopecks)
    {
        Assert.True(Money.TryParse(text, out var money));
        Assert.Equal(expectedKopecks, money.Kopecks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("12,345")]
    [InlineData("1,2,3")]
    [InlineData("12 34,00")]
    public void TryParse_RejectsInvalidText(string? text)
    {
        Assert.False(Money.TryParse(text, out var money));
        Assert.Equal(Money.Zero, money);
    }

    [Fact]
    public void ToString_UsesRussianFormat()
    {
        Assert.Equal("3 490,00", new Money(349000).ToString());
        Assert.Equal("0,05", new Money(5).ToString());
    }

    [Fact]
    public void FromRubles_RejectsFractionsOfKopeck()
    {
        Assert.Equal(new Money(12345), Money.FromRubles(123.45m));
        Assert.Throws<ArgumentException>(() => Money.FromRubles(1.005m));
    }

    [Fact]
    public void Sum_AddsKopecksExactly()
    {
        var total = Money.Sum([new Money(10), new Money(20), new Money(70)]);
        Assert.Equal(new Money(100), total);
        Assert.Equal(new Money(30), new Money(10) + new Money(20));
        Assert.True(new Money(10) < new Money(20));
    }
}
