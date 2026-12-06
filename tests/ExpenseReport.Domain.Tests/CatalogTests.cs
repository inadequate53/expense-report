using ExpenseReport.Domain.Catalog;

namespace ExpenseReport.Domain.Tests;

public sealed class CatalogTests
{
    private static ExpenseCatalog CreateCatalog() => new(
    [
        new Category(
            "office",
            1,
            "Обеспечение офисов",
            "Обеспечение",
            [
                new Subcategory("office.rent", "Аренда"),
                new Subcategory("office.water", "Вода", ["Питьевая вода"]),
            ]),
        new Category(
            "travel",
            4,
            "Поездки",
            "Поездки",
            [
                new Subcategory("travel.taxi", "Такси"),
                new Subcategory("travel.hotel", "Проживание", ["Гостиница"]),
            ],
            ["Командировки"],
            "ТРИП"),
    ]);

    [Theory]
    [InlineData("01_Обеспечение", "обеспечение")]
    [InlineData("  Ёлки-Палки  ", "елки палки")]
    [InlineData("4. Поездки", "поездки")]
    [InlineData("Связь / Интернет", "связь интернет")]
    [InlineData(null, "")]
    public void Normalize_IgnoresCaseOrderPrefixAndSeparators(string? input, string expected) =>
        Assert.Equal(expected, NameNormalizer.Normalize(input));

    [Fact]
    public void FolderName_UsesOrderAndShortName()
    {
        var catalog = CreateCatalog();
        Assert.Equal("01_Обеспечение", catalog.FindCategory("office")!.FolderName);
        Assert.Equal("04_Поездки", catalog.FindCategory("travel")!.FolderName);
    }

    [Fact]
    public void ReportNameAndSheetName_FollowCustomerTemplate()
    {
        var catalog = CreateCatalog();
        Assert.Equal("1. Обеспечение офисов", catalog.FindCategory("office")!.ReportName);
        Assert.Equal("Обеспечение", catalog.FindCategory("office")!.SheetName);
        Assert.Equal("ТРИП", catalog.FindCategory("travel")!.SheetName);
    }

    [Theory]
    [InlineData("Лист:1")]
    [InlineData("Отчёт/июль")]
    [InlineData("[ОФ]")]
    [InlineData("'ОФ'")]
    [InlineData("Очень длинное название листа категории")]
    public void Constructor_RejectsInvalidExcelSheetNames(string sheetName) =>
        Assert.Throws<CatalogException>(() =>
            new Category("a", 1, "Первая", "Первая", [new Subcategory("a.1", "Ремонт")], sheetName: sheetName));

    [Fact]
    public void Constructor_RejectsDuplicateSheetNames() =>
        Assert.Throws<CatalogException>(() => new ExpenseCatalog(
        [
            new Category("a", 1, "Первая", "Первая", [new Subcategory("a.1", "Ремонт")], sheetName: "ЛИСТ"),
            new Category("b", 2, "Вторая", "Вторая", [new Subcategory("b.1", "Связь")], sheetName: "лист"),
        ]));

    [Fact]
    public void IsValidPair_ChecksCategorySubcategoryMembership()
    {
        var catalog = CreateCatalog();
        Assert.True(catalog.IsValidPair("office", "office.rent"));
        Assert.False(catalog.IsValidPair("travel", "office.rent"));
        Assert.False(catalog.IsValidPair("unknown", "office.rent"));
        Assert.False(catalog.IsValidPair(null, null));
    }

    [Theory]
    [InlineData(@"01_Обеспечение\Аренда\чек.pdf", "office", "office.rent")]
    [InlineData("июль/обеспечение офисов/питьевая вода/scan.jpg", "office", "office.water")]
    [InlineData("Командировки/Гостиница/1.png", "travel", "travel.hotel")]
    public void ClassifyRelativePath_FindsCategoryAndSubcategory(string path, string category, string subcategory)
    {
        var result = CreateCatalog().ClassifyRelativePath(path);

        Assert.True(result.IsComplete);
        Assert.Equal(category, result.Category!.Code);
        Assert.Equal(subcategory, result.Subcategory!.Code);
        Assert.Null(result.Problem);
    }

    [Fact]
    public void ClassifyRelativePath_ReportsMissingSubcategoryFolder()
    {
        var result = CreateCatalog().ClassifyRelativePath("04_Поездки/чек.pdf");

        Assert.Equal("travel", result.Category?.Code);
        Assert.Null(result.Subcategory);
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public void ClassifyRelativePath_ReportsUnknownSubcategoryFolder()
    {
        var result = CreateCatalog().ClassifyRelativePath("04_Поездки/Самолёт/чек.pdf");

        Assert.Equal("travel", result.Category?.Code);
        Assert.Null(result.Subcategory);
        Assert.Contains("Самолёт", result.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("чек.pdf")]
    [InlineData("Разное/чек.pdf")]
    public void ClassifyRelativePath_ReportsUnknownCategory(string path)
    {
        var result = CreateCatalog().ClassifyRelativePath(path);

        Assert.False(result.IsComplete);
        Assert.Null(result.Category);
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public void ClassifyRelativePath_InfersCategoryFromSubcategoryFolder()
    {
        var result = CreateCatalog().ClassifyRelativePath("Июль/Такси/чек.jpg");

        Assert.True(result.IsComplete);
        Assert.Equal("travel.taxi", result.Subcategory!.Code);
        Assert.Null(result.Problem);
        Assert.Contains("Такси", result.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void ClassifyRelativePath_DoesNotGuessAmbiguousSubcategoryFolder()
    {
        var catalog = new ExpenseCatalog(
        [
            new Category("a", 1, "Первая", "Первая", [new Subcategory("a.repair", "Ремонт")]),
            new Category("b", 2, "Вторая", "Вторая", [new Subcategory("b.repair", "Ремонт")]),
        ]);

        var result = catalog.ClassifyRelativePath("Ремонт/чек.pdf");

        Assert.Null(result.Category);
        Assert.Contains("нескольких категорий", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_RejectsAmbiguousNames() =>
        Assert.Throws<CatalogException>(() => new ExpenseCatalog(
        [
            new Category("a", 1, "Техника", "Техника", [new Subcategory("a.1", "Ремонт")]),
            new Category("b", 2, "Оборудование", "Оборудование", [new Subcategory("b.1", "Ремонт")], ["техника"]),
        ]));

    [Fact]
    public void Constructor_RejectsDuplicateSubcategoryCodes() =>
        Assert.Throws<CatalogException>(() => new ExpenseCatalog(
        [
            new Category("a", 1, "Первая", "Первая", [new Subcategory("x", "Ремонт")]),
            new Category("b", 2, "Вторая", "Вторая", [new Subcategory("x", "Связь")]),
        ]));
}
