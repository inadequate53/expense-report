using ExpenseReport.Domain.Documents;

namespace ExpenseReport.Domain.Tests;

public sealed class SourcePathTests
{
    [Theory]
    [InlineData(@"Июль\01_Обеспечение\Интернет\чек.pdf", "Июль/01_Обеспечение/Интернет/чек.pdf")]
    [InlineData("/Июль//./01_Обеспечение/ чек.pdf ", "Июль/01_Обеспечение/чек.pdf")]
    [InlineData("../../etc/чек.pdf", "etc/чек.pdf")]
    [InlineData(@"C:\Users\Анна\чек.pdf", "Users/Анна/чек.pdf")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Normalize_ProducesSafeRelativePath(string? input, string expected) =>
        Assert.Equal(expected, SourcePath.Normalize(input));

    [Fact]
    public void Normalize_ShortensLongPathFromTheLeftAndKeepsFileName()
    {
        var path = string.Join('/', Enumerable.Repeat("очень-длинная-папка", 40)) + "/чек.pdf";

        var result = SourcePath.Normalize(path);

        Assert.True(result.Length <= SourcePath.MaxLength);
        Assert.EndsWith("/чек.pdf", result, StringComparison.Ordinal);
    }

    [Fact]
    public void FileNameAndFolder_SplitPath()
    {
        Assert.Equal("чек.pdf", SourcePath.FileName("Июль/Интернет/чек.pdf"));
        Assert.Equal("Июль/Интернет", SourcePath.Folder("Июль/Интернет/чек.pdf"));
        Assert.Equal(string.Empty, SourcePath.Folder("чек.pdf"));
    }

    [Theory]
    [InlineData("__MACOSX/Июль/._чек.pdf", true)]
    [InlineData("Июль/._чек.pdf", true)]
    [InlineData("Июль/Thumbs.db", true)]
    [InlineData("Июль/desktop.ini", true)]
    [InlineData("Июль/.DS_Store", true)]
    [InlineData("Июль/~$отчет.xlsx", true)]
    [InlineData("Июль/чек.pdf", false)]
    public void IsSystemJunk_DetectsServiceFiles(string path, bool expected) =>
        Assert.Equal(expected, SourcePath.IsSystemJunk(path));
}
