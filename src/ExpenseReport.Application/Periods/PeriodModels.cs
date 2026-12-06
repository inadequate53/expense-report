using ExpenseReport.Domain.Periods;

namespace ExpenseReport.Application.Periods;

public sealed record PeriodInput(string? Title, DateOnly? StartDate, DateOnly? EndDate);

public sealed record PeriodListItem(
    Period Period,
    int DocumentCount,
    int NeedsCategoryCount,
    int DuplicateCount,
    int LineCount,
    int ConfirmedCount);

public sealed record PeriodDetails(Period Period, PeriodSummary Summary);

/// <summary>Счётчики периода. Документ без подкатегории учитывается в своей категории и в <see cref="NeedsCategoryCount"/>.</summary>
public sealed record PeriodSummary(
    int DocumentCount,
    long TotalSizeBytes,
    int DuplicateCount,
    int NeedsCategoryCount,
    int WithoutCategoryCount,
    IReadOnlyList<CategoryCount> Categories,
    RecognitionSummary Recognition,
    ReviewSummary Review);

/// <summary>
/// Ход распознавания. <see cref="NeedsReviewCount"/> — неподтверждённые строки, которым нужно внимание
/// (см. Document.NeedsAttention). <see cref="AmountKopecks"/> — сумма строк без дубликатов; возвраты вычтены.
/// </summary>
public sealed record RecognitionSummary(
    int PendingCount,
    int DoneCount,
    int FailedCount,
    int NeedsReviewCount,
    long AmountKopecks);

public sealed record CategoryCount(
    string Code,
    string ReportName,
    int Count,
    int WithoutSubcategoryCount,
    IReadOnlyList<SubcategoryCount> Subcategories);

public sealed record SubcategoryCount(string Code, string Name, int Count);

/// <summary>
/// Ход проверки. Строка — документ без дубликатов. <see cref="AutoConfirmableCount"/> — сколько строк
/// можно подтвердить разом, <see cref="OutOfPeriodCount"/> — строк с датой вне периода.
/// </summary>
public sealed record ReviewSummary(
    int LineCount,
    int ConfirmedCount,
    int AutoConfirmableCount,
    int OutOfPeriodCount,
    long ConfirmedAmountKopecks);
