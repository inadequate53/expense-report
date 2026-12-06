using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Periods;

/// <summary>
/// Отчётный период: название, которое попадёт в заголовок листа «Траты», и даты.
/// Даты любые, не обязательно границы месяца (в шаблоне заказчика 29.06–04.08).
/// </summary>
public sealed class Period
{
    public const int MaxTitleLength = 120;

    /// <summary>Период длиннее года почти наверняка задан по ошибке.</summary>
    public const int MaxLengthDays = 366;

    // Конструктор для EF Core.
    private Period()
    {
        Title = string.Empty;
    }

    public Period(string title, DateOnly start, DateOnly end, DateTime createdAtUtc)
    {
        Id = Guid.NewGuid();
        Title = string.Empty;
        Rename(title);
        Reschedule(start, end);
        CreatedAt = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
    }

    public Guid Id { get; private set; }

    public string Title { get; private set; }

    public DateOnly Start { get; private set; }

    public DateOnly End { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public ReportPeriod Dates => new(Start, End);

    public void Rename(string title)
    {
        var value = Guard.NotBlank(title, nameof(title));
        if (value.Length > MaxTitleLength)
        {
            throw new ArgumentException($"Название длиннее {MaxTitleLength} символов.", nameof(title));
        }

        Title = value;
    }

    public void Reschedule(DateOnly start, DateOnly end)
    {
        var dates = new ReportPeriod(start, end);
        if (end.DayNumber - start.DayNumber + 1 > MaxLengthDays)
        {
            throw new ArgumentException($"Период длиннее {MaxLengthDays} дней.", nameof(end));
        }

        Start = dates.Start;
        End = dates.End;
    }
}
