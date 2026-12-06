using ExpenseReport.Domain.Periods;

namespace ExpenseReport.Domain.Tests;

public sealed class PeriodTests
{
    private static readonly DateTime Now = new(2026, 11, 5, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Constructor_AcceptsArbitraryDatesLikeCustomerTemplate()
    {
        var period = new Period("  Июль - август 2026 ", new DateOnly(2026, 6, 29), new DateOnly(2026, 8, 4), Now);

        Assert.Equal("Июль - август 2026", period.Title);
        Assert.Equal(new DateOnly(2026, 6, 29), period.Start);
        Assert.Equal(new DateOnly(2026, 8, 4), period.End);
        Assert.Equal("Отчет_2026-06-29_2026-08-04", period.Dates.DefaultName);
        Assert.Equal(DateTimeKind.Utc, period.CreatedAt.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsBlankTitle(string title) =>
        Assert.Throws<ArgumentException>(() => new Period(title, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), Now));

    [Fact]
    public void Constructor_RejectsTooLongTitle() =>
        Assert.Throws<ArgumentException>(() =>
            new Period(new string('а', Period.MaxTitleLength + 1), new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), Now));

    [Fact]
    public void Reschedule_RejectsPeriodLongerThanYear()
    {
        var period = new Period("Июль 2026", new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), Now);

        Assert.Throws<ArgumentException>(() => period.Reschedule(new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 2)));
        Assert.Equal(new DateOnly(2026, 7, 31), period.End);
    }

    [Fact]
    public void Reschedule_RejectsReversedDates()
    {
        var period = new Period("Июль 2026", new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), Now);

        Assert.Throws<ArgumentException>(() => period.Reschedule(new DateOnly(2026, 7, 31), new DateOnly(2026, 7, 1)));
    }
}
