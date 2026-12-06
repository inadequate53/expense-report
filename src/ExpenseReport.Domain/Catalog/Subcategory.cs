using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Catalog;

/// <summary>Подкатегория расхода. Всегда принадлежит ровно одной категории.</summary>
public sealed class Subcategory
{
    public Subcategory(string code, string name, IEnumerable<string>? aliases = null)
    {
        Code = Guard.NotBlank(code, nameof(code));
        Name = Guard.NotBlank(name, nameof(name));
        Aliases = (aliases ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToArray();
    }

    public string Code { get; }

    public string Name { get; }

    /// <summary>Другие варианты названия папки, например «ДМС» для «ДМС (страховка)».</summary>
    public IReadOnlyList<string> Aliases { get; }

    internal IEnumerable<string> MatchKeys =>
        new[] { Name }.Concat(Aliases).Select(NameNormalizer.Normalize).Where(k => k.Length > 0).Distinct();
}
