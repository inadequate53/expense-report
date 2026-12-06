using ExpenseReport.Domain.Catalog;

namespace ExpenseReport.Api.Contracts;

internal sealed record CatalogDto(IReadOnlyList<CategoryDto> Categories)
{
    public static CatalogDto From(ExpenseCatalog catalog) =>
        new(catalog.Categories.Select(CategoryDto.From).ToArray());
}

internal sealed record CategoryDto(
    string Code,
    int Order,
    string Name,
    string ShortName,
    string ReportName,
    string SheetName,
    string FolderName,
    IReadOnlyList<SubcategoryDto> Subcategories)
{
    public static CategoryDto From(Category category) => new(
        category.Code,
        category.Order,
        category.Name,
        category.ShortName,
        category.ReportName,
        category.SheetName,
        category.FolderName,
        category.Subcategories.Select(s => new SubcategoryDto(s.Code, s.Name)).ToArray());
}

internal sealed record SubcategoryDto(string Code, string Name);
