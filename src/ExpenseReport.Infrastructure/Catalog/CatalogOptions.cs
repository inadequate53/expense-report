namespace ExpenseReport.Infrastructure.Catalog;

public sealed class CatalogOptions
{
    public const string SectionName = "Catalog";

    /// <summary>Путь к файлу справочника. Относительный путь считается от каталога приложения.</summary>
    public string Path { get; set; } = "config/catalog.json";
}
