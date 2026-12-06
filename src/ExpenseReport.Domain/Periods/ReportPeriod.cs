using System.Globalization;

namespace ExpenseReport.Domain.Periods;

/// <summary>Отчётный период: даты начала и конца включительно.</summary>
public sealed record ReportPeriod
{
    public ReportPeriod(DateOnly start, DateOnly end)
    {
        if (end < start)
        {
            throw new ArgumentException("Дата окончания периода раньше даты начала.", nameof(end));
        }

        Start = start;
        End = end;
    }

    public DateOnly Start { get; }

    public DateOnly End { get; }

    public bool IsWholeMonth => Start.Day == 1 && End == Start.AddMonths(1).AddDays(-1);

    /// <summary>Имя комплекта по умолчанию: «Отчет_2026-07» для месяца или «Отчет_2026-07-01_2026-07-15».</summary>
    public string DefaultName => IsWholeMonth
        ? $"Отчет_{Start.ToString("yyyy-MM", CultureInfo.InvariantCulture)}"
        : $"Отчет_{Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}_{End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    public static ReportPeriod ForMonth(int year, int month)
    {
        var start = new DateOnly(year, month, 1);
        return new ReportPeriod(start, start.AddMonths(1).AddDays(-1));
    }

    public bool Contains(DateOnly date) => date >= Start && date <= End;
}
