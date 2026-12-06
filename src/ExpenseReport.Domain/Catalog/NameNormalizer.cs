using System.Text.RegularExpressions;

namespace ExpenseReport.Domain.Catalog;

/// <summary>
/// Приводит названия папок и подкатегорий к сравнимому виду. Убирает порядковый префикс «01_»,
/// регистр, «ё» и разделители. Так «01_Обеспечение», «обеспечение» и «Аренда_коммуналка»
/// совпадают с «Обеспечение» и «Аренда/коммуналка». Символ «/» в имени папки Windows запрещён.
/// </summary>
public static partial class NameNormalizer
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var text = value.Trim().ToLowerInvariant().Replace('ё', 'е');
        text = OrderPrefix().Replace(text, string.Empty);
        text = Separators().Replace(text, " ");
        return Spaces().Replace(text, " ").Trim();
    }

    [GeneratedRegex(@"^\d{1,2}[\s._\-)]+")]
    private static partial Regex OrderPrefix();

    [GeneratedRegex(@"[/\\_\-–—,.;:()\[\]«»""'+&]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
