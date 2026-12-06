using System.Text.Json;
using ExpenseReport.Application.Abstractions;
using ExpenseReport.Domain.Catalog;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Infrastructure.Catalog;

/// <summary>Загружает справочник категорий из JSON-файла один раз и проверяет его целостность.</summary>
public sealed class JsonCatalogProvider : ICatalogProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Lazy<ExpenseCatalog> _catalog;

    public JsonCatalogProvider(IOptions<CatalogOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        FilePath = System.IO.Path.GetFullPath(System.IO.Path.Combine(environment.ContentRootPath, options.Value.Path));
        _catalog = new Lazy<ExpenseCatalog>(() => Load(FilePath), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string FilePath { get; }

    public ExpenseCatalog GetCatalog() => _catalog.Value;

    public static ExpenseCatalog Load(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new CatalogException($"Файл справочника категорий не найден: {filePath}");
        }

        CatalogFile? file;
        try
        {
            using var stream = File.OpenRead(filePath);
            file = JsonSerializer.Deserialize<CatalogFile>(stream, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new CatalogException($"Файл справочника {filePath} содержит ошибку JSON: {ex.Message}", ex);
        }

        if (file?.Categories is not { Count: > 0 } entries)
        {
            throw new CatalogException($"В файле справочника {filePath} нет категорий.");
        }

        try
        {
            return new ExpenseCatalog(entries.Select(ToCategory));
        }
        catch (ArgumentException ex)
        {
            throw new CatalogException($"Файл справочника {filePath} заполнен неверно: {ex.Message}", ex);
        }
    }

    private static Category ToCategory(CategoryEntry entry) => new(
        entry.Code ?? string.Empty,
        entry.Order,
        entry.Name ?? string.Empty,
        entry.ShortName ?? string.Empty,
        (entry.Subcategories ?? []).Select(s => new Subcategory(s.Code ?? string.Empty, s.Name ?? string.Empty, s.Aliases)),
        entry.Aliases,
        entry.SheetName);

    private sealed record CatalogFile(List<CategoryEntry>? Categories);

    private sealed record CategoryEntry(
        string? Code,
        int Order,
        string? Name,
        string? ShortName,
        string? SheetName,
        List<string>? Aliases,
        List<SubcategoryEntry>? Subcategories);

    private sealed record SubcategoryEntry(string? Code, string? Name, List<string>? Aliases);
}
