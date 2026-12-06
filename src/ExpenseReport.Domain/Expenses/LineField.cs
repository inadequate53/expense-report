using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Expenses;

/// <summary>Имена полей строки расхода — в ошибках проверки и в списке исправленных полей.</summary>
public static class LineField
{
    public const string Date = "date";
    public const string Amount = "amountKopecks";
    public const string Details = "details";
    public const string Comment = "comment";
    public const string Category = "categoryCode";
    public const string Subcategory = "subcategoryCode";
}

/// <summary>Почему строку нельзя подтвердить: поле и понятное объяснение.</summary>
public sealed record LineProblem(string Field, string Message);

/// <summary>Значения строки, которые ввёл пользователь. Пустое поле — <c>null</c>.</summary>
public sealed record LineEdit(DateOnly? Date, Money? Amount, string? Details, string? Comment);

/// <summary>Значения, которые предлагает распознавание.</summary>
public sealed record LineSuggestion(DateOnly? Date, Money? Amount, string? Details)
{
    public static readonly LineSuggestion Empty = new(null, null, null);
}
