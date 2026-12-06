using ExpenseReport.Domain.Catalog;
using ExpenseReport.Domain.Documents;

namespace ExpenseReport.Domain.Tests;

public sealed class DocumentTests
{
    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    private static readonly ExpenseCatalog Catalog = new(
    [
        new Category("office", 1, "Обеспечение офисов", "Обеспечение", [new Subcategory("office.internet", "интернет")]),
        new Category("travel", 4, "Поездки", "Поездки", [new Subcategory("travel.hotel", "проживание")]),
    ]);

    private static Document Create(string path = "01_Обеспечение/Интернет/чек.pdf", string? hash = null) =>
        new(Guid.NewGuid(), path, hash ?? HashA, 1024, FileKind.Pdf, "originals/aa/x.pdf", DateTime.UtcNow);

    [Fact]
    public void Constructor_NormalizesPathAndTakesFileName()
    {
        var document = Create(@"Июль\01_Обеспечение\Интернет\чек.pdf");

        Assert.Equal("Июль/01_Обеспечение/Интернет/чек.pdf", document.SourcePath);
        Assert.Equal("чек.pdf", document.FileName);
        Assert.False(document.IsClassified);
        Assert.False(document.IsDuplicate);
    }

    [Theory]
    [InlineData("ABC")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Constructor_RejectsInvalidHash(string hash) =>
        Assert.Throws<ArgumentException>(() => Create(hash: hash));

    [Fact]
    public void ClassifyByPath_UsesFolders()
    {
        var document = Create();

        document.ClassifyByPath(Catalog.ClassifyRelativePath(document.SourcePath));

        Assert.True(document.IsClassified);
        Assert.Equal("office", document.CategoryCode);
        Assert.Equal("office.internet", document.SubcategoryCode);
        Assert.Equal(ClassificationSource.Folder, document.ClassificationSource);
        Assert.Null(document.ClassificationNote);
    }

    [Fact]
    public void ClassifyByPath_KeepsProblemWhenCategoryUnknown()
    {
        var document = Create("Разное/чек.pdf");

        document.ClassifyByPath(Catalog.ClassifyRelativePath(document.SourcePath));

        Assert.Null(document.CategoryCode);
        Assert.Equal(ClassificationSource.None, document.ClassificationSource);
        Assert.NotNull(document.ClassificationNote);
    }

    [Fact]
    public void ClassifyByPath_DoesNotOverrideManualChoice()
    {
        var document = Create();
        var travel = Catalog.FindCategory("travel")!;
        document.AssignManually(travel, travel.FindSubcategory("travel.hotel"));

        document.ClassifyByPath(Catalog.ClassifyRelativePath(document.SourcePath));

        Assert.Equal("travel.hotel", document.SubcategoryCode);
        Assert.Equal(ClassificationSource.Manual, document.ClassificationSource);
    }

    [Fact]
    public void AssignManually_RejectsSubcategoryOfAnotherCategory()
    {
        var document = Create();
        var office = Catalog.FindCategory("office")!;
        var hotel = Catalog.FindCategory("travel")!.FindSubcategory("travel.hotel");

        Assert.Throws<ArgumentException>(() => document.AssignManually(office, hotel));
    }

    [Fact]
    public void AssignManually_WithoutCategoryClearsClassification()
    {
        var document = Create();
        document.ClassifyByPath(Catalog.ClassifyRelativePath(document.SourcePath));

        document.AssignManually(null, null);

        Assert.Null(document.CategoryCode);
        Assert.Null(document.SubcategoryCode);
        Assert.Equal(ClassificationSource.None, document.ClassificationSource);
    }

    [Fact]
    public void MarkDuplicateOf_RequiresSameContent()
    {
        var original = Create();
        var copy = Create("02_Лояльность/чек.pdf");
        var other = Create(hash: HashB);

        copy.MarkDuplicateOf(original);

        Assert.Equal(original.Id, copy.DuplicateOfId);
        Assert.Throws<ArgumentException>(() => other.MarkDuplicateOf(original));
        Assert.Throws<ArgumentException>(() => original.MarkDuplicateOf(original));
    }
}
