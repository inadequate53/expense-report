using ExpenseReport.Application.Periods;

namespace ExpenseReport.Api.Contracts;

public sealed record PeriodRequest(string? Title, DateOnly? StartDate, DateOnly? EndDate)
{
    public PeriodInput ToInput() => new(Title, StartDate, EndDate);
}

public sealed record PeriodListItemDto(
    Guid Id,
    string Title,
    DateOnly StartDate,
    DateOnly EndDate,
    string DefaultName,
    int DocumentCount,
    int NeedsCategoryCount,
    int DuplicateCount,
    int LineCount,
    int ConfirmedCount)
{
    public static PeriodListItemDto From(PeriodListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var p = item.Period;
        return new(
            p.Id,
            p.Title,
            p.Start,
            p.End,
            p.Dates.DefaultName,
            item.DocumentCount,
            item.NeedsCategoryCount,
            item.DuplicateCount,
            item.LineCount,
            item.ConfirmedCount);
    }
}

public sealed record PeriodDto(
    Guid Id,
    string Title,
    DateOnly StartDate,
    DateOnly EndDate,
    string DefaultName,
    DateTime CreatedAt,
    PeriodSummary Summary)
{
    public static PeriodDto From(PeriodDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var p = details.Period;
        return new(p.Id, p.Title, p.Start, p.End, p.Dates.DefaultName, p.CreatedAt, details.Summary);
    }
}
