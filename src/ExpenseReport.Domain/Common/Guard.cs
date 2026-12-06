namespace ExpenseReport.Domain.Common;

internal static class Guard
{
    public static string NotBlank(string? value, string paramName) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("Значение не может быть пустым.", paramName)
            : value.Trim();
}
