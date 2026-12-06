namespace ExpenseReport.Domain.Catalog;

/// <summary>
/// Справочник допустимых категорий и подкатегорий — единственный источник правды
/// о том, какие сочетания «категория + подкатегория» разрешены.
/// </summary>
public sealed class ExpenseCatalog
{
    private static readonly char[] PathSeparators = ['/', '\\'];

    private readonly Dictionary<string, Category> _byCode = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Category> _byKey = new(StringComparer.Ordinal);

    public ExpenseCatalog(IEnumerable<Category> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        Categories = categories.OrderBy(c => c.Order).ToArray();
        if (Categories.Count == 0)
        {
            throw new CatalogException("Справочник категорий пуст.");
        }

        var orders = new HashSet<int>();
        var sheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var subcategoryCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var category in Categories)
        {
            if (!_byCode.TryAdd(category.Code, category))
            {
                throw new CatalogException($"Код категории «{category.Code}» повторяется.");
            }

            if (!orders.Add(category.Order))
            {
                throw new CatalogException($"Порядковый номер {category.Order} повторяется у нескольких категорий.");
            }

            if (!sheetNames.Add(category.SheetName))
            {
                throw new CatalogException($"Имя листа «{category.SheetName}» повторяется у нескольких категорий.");
            }

            foreach (var key in category.MatchKeys)
            {
                if (!_byKey.TryAdd(key, category))
                {
                    throw new CatalogException(
                        $"Название «{key}» подходит сразу к двум категориям: «{_byKey[key].Name}» и «{category.Name}».");
                }
            }

            foreach (var subcategory in category.Subcategories)
            {
                if (!subcategoryCodes.Add(subcategory.Code))
                {
                    throw new CatalogException($"Код подкатегории «{subcategory.Code}» используется в нескольких категориях.");
                }
            }
        }
    }

    public IReadOnlyList<Category> Categories { get; }

    public Category? FindCategory(string? code) =>
        code is not null && _byCode.TryGetValue(code, out var category) ? category : null;

    /// <summary>Проверяет, что подкатегория относится именно к этой категории.</summary>
    public bool IsValidPair(string? categoryCode, string? subcategoryCode) =>
        FindCategory(categoryCode)?.FindSubcategory(subcategoryCode) is not null;

    public Category? MatchCategoryFolder(string? folderName)
    {
        var key = NameNormalizer.Normalize(folderName);
        return key.Length > 0 && _byKey.TryGetValue(key, out var category) ? category : null;
    }

    /// <summary>
    /// Определяет категорию и подкатегорию по относительному пути файла,
    /// например «Отчет_2026-07/01_Обеспечение/Интернет/чек.pdf».
    /// Первая папка, похожая на категорию, задаёт категорию, следующая за ней — подкатегорию.
    /// </summary>
    public PathClassification ClassifyRelativePath(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        var segments = relativePath.Split(
            PathSeparators,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var folders = segments.Length > 1 ? segments[..^1] : [];

        for (var i = 0; i < folders.Length; i++)
        {
            var category = MatchCategoryFolder(folders[i]);
            if (category is null)
            {
                continue;
            }

            if (i + 1 >= folders.Length)
            {
                return new PathClassification(
                    category,
                    null,
                    $"Файл лежит прямо в папке «{folders[i]}», без папки подкатегории.");
            }

            var subcategory = category.MatchSubcategoryFolder(folders[i + 1]);
            return subcategory is null
                ? new PathClassification(
                    category,
                    null,
                    $"Папка «{folders[i + 1]}» не найдена среди подкатегорий категории «{category.Name}».")
                : new PathClassification(category, subcategory, null);
        }

        return ClassifyBySubcategoryFolder(folders)
            ?? new PathClassification(null, null, "Не удалось определить категорию по названиям папок.");
    }

    /// <summary>
    /// Папки категории в пути нет, но есть папка подкатегории, например «Июль/Интернет/чек.pdf».
    /// Если название подходит к подкатегории только одной категории, категория определяется по ней.
    /// Ищем, начиная с ближайшей к файлу папки.
    /// </summary>
    private PathClassification? ClassifyBySubcategoryFolder(string[] folders)
    {
        for (var i = folders.Length - 1; i >= 0; i--)
        {
            var matches = Categories
                .Select(c => (Category: c, Subcategory: c.MatchSubcategoryFolder(folders[i])))
                .Where(m => m.Subcategory is not null)
                .ToArray();

            if (matches.Length == 1)
            {
                var (category, subcategory) = matches[0];
                return new PathClassification(
                    category,
                    subcategory,
                    null,
                    $"Категория определена по папке подкатегории «{folders[i]}».");
            }

            if (matches.Length > 1)
            {
                var names = string.Join(", ", matches.Select(m => $"«{m.Category.Name}»"));
                return new PathClassification(
                    null,
                    null,
                    $"Папка «{folders[i]}» подходит к подкатегориям нескольких категорий: {names}.");
            }
        }

        return null;
    }
}
