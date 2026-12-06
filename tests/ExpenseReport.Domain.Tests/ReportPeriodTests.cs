using ExpenseReport.Domain.Periods;

namespace ExpenseReport.Domain.Tests;

public sealed class ReportPeriodTests
{
    [Fact]
    public void ForMonth_CoversWholeMonth()
    {
        var period = ReportPeriod.ForMonth(2028, 2);

        Assert.Equal(new DateOnly(2028, 2, 1), period.Start);
        Assert.Equal(new DateOnly(2028, 2, 29), period.End);
        Assert.True(period.IsWholeMonth);
        Assert.Equal("Отчет_2028-02", period.DefaultName);
    }

    [Fact]
    public void Contains_IncludesBoundaries()
    {
        var period = ReportPeriod.ForMonth(2026, 7);

        Assert.True(period.Contains(new DateOnly(2026, 7, 1)));
        Assert.True(period.Contains(new DateOnly(2026, 7, 31)));
        Assert.False(period.Contains(new DateOnly(2026, 6, 30)));
        Assert.False(period.Contains(new DateOnly(2026, 8, 1)));
    }

    [Fact]
    public void CustomPeriod_HasDatedName()
    {
        var period = new ReportPeriod(new DateOnly(2026, 7, 5), new DateOnly(2026, 7, 20));

        Assert.False(period.IsWholeMonth);
        Assert.Equal("Отчет_2026-07-05_2026-07-20", period.DefaultName);
    }

    [Fact]
    public void Constructor_RejectsReversedDates() =>
        Assert.Throws<ArgumentException>(() => new ReportPeriod(new DateOnly(2026, 7, 2), new DateOnly(2026, 7, 1)));
}
