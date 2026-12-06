using System.Globalization;
using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Catalog;

/// <summary>Одна из основных категорий расходов со своим закрытым набором подкатегорий.</summary>
public sealed class Category
{
    private const int MaxSheetNameLength = 31;
    private static readonly char[] ForbiddenSheetNameChars = [':', '\\', '/', '?', '*', '[', ']'];

    private readonly Dictionary<string, Subcategory> _byCode = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Subcategory> _byKey = new(StringComparer.Ordinal);

    public Category(
        string code,
        int order,
        string name,
        string shortName,
        IEnumerable<Subcategory> subcategories,
        IEnumerable<string>? aliases = null,
        string? sheetName = null)
    {
        ArgumentNullException.ThrowIfNull(subcategories);
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(order, 99);

        Code = Guard.NotBlank(code, nameof(code));
        Order = order;
        Name = Guard.NotBlank(name, nameof(name));
        ShortName = Guard.NotBlank(shortName, nameof(shortName));
        SheetName = ValidateSheetName(string.IsNullOrWhiteSpace(sheetName) ? ShortName : sheetName.Trim());
        Aliases = (aliases ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToArray();
        Subcategories = subcategories.ToArray();

        if (Subcategories.Count == 0)
        {
            throw new CatalogException($"У категории «{Name}» нет подкатегорий.");
        }

        foreach (var subcategory in Subcategories)
        {
            if (!_byCode.TryAdd(subcategory.Code, subcategory))
            {
                throw new CatalogException($"Код подкатегории «{subcategory.Code}» повторяется в категории «{Name}».");
            }

            foreach (var key in subcategory.MatchKeys)
            {
                if (!_byKey.TryAdd(key, subcategory))
                {
                    throw new CatalogException(
                        $"Название «{key}» подходит сразу к двум подкатегориям категории «{Name}»: " +
                        $"«{_byKey[key].Name}» и «{subcategory.Name}».");
                }
            }
        }
    }

    public string Code { get; }

    /// <summary>Порядковый номер: задаёт префикс папки и порядок листов и PDF-файлов.</summary>
    public int Order { get; }

    /// <summary>Полное название, например «Обеспечение офисов».</summary>
    public string Name { get; }

    /// <summary>Короткое название для листа таблицы и файла PDF, например «Обеспечение».</summary>
    public string ShortName { get; }

    /// <summary>Имя листа категории в Excel, например «ОФ».</summary>
    public string SheetName { get; }

    /// <summary>Название категории в таблице, как в шаблоне заказчика: «1. Обеспечение офисов».</summary>
    public string ReportName => $"{Order.ToString(CultureInfo.InvariantCulture)}. {Name}";

    public IReadOnlyList<string> Aliases { get; }

    public IReadOnlyList<Subcategory> Subcategories { get; }

    /// <summary>Рекомендуемое имя папки: «01_Обеспечение».</summary>
    public string FolderName => $"{Order.ToString("00", CultureInfo.InvariantCulture)}_{ShortName}";

    internal IEnumerable<string> MatchKeys =>
        new[] { Name, ShortName }.Concat(Aliases).Select(NameNormalizer.Normalize).Where(k => k.Length > 0).Distinct();

    public Subcategory? FindSubcategory(string? code) =>
        code is not null && _byCode.TryGetValue(code, out var subcategory) ? subcategory : null;

    public Subcategory? MatchSubcategoryFolder(string? folderName)
    {
        var key = NameNormalizer.Normalize(folderName);
        return key.Length > 0 && _byKey.TryGetValue(key, out var subcategory) ? subcategory : null;
    }

    private static string ValidateSheetName(string sheetName)
    {
        if (sheetName.Length > MaxSheetNameLength
            || sheetName.IndexOfAny(ForbiddenSheetNameChars) >= 0
            || sheetName[0] == '\''
            || sheetName[^1] == '\'')
        {
            throw new CatalogException(
                $"Имя листа «{sheetName}» не подходит для Excel: не длиннее {MaxSheetNameLength} символов, " +
                "без символов : \\ / ? * [ ] и без апострофа в начале или в конце.");
        }

        return sheetName;
    }
}
