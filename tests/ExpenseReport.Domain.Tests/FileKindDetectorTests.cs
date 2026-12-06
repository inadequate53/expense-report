using System.Text;
using ExpenseReport.Domain.Documents;

namespace ExpenseReport.Domain.Tests;

public sealed class FileKindDetectorTests
{
    public static TheoryData<byte[], FileKind> KnownSignatures => new()
    {
        { Encoding.ASCII.GetBytes("%PDF-1.7\n%âãÏÓ"), FileKind.Pdf },
        { [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46], FileKind.Jpeg },
        { [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00], FileKind.Png },
        { Encoding.ASCII.GetBytes("GIF89a......"), FileKind.Gif },
        { [0x49, 0x49, 0x2A, 0x00, 0x08, 0x00], FileKind.Tiff },
        { [.. Encoding.ASCII.GetBytes("RIFF"), 0x24, 0x00, 0x00, 0x00, .. Encoding.ASCII.GetBytes("WEBPVP8 ")], FileKind.Webp },
        { [0x00, 0x00, 0x00, 0x18, .. Encoding.ASCII.GetBytes("ftypheic"), 0x00, 0x00], FileKind.Heic },
        { [0x42, 0x4D, 0x3A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x36, 0x00, 0x00, 0x00], FileKind.Bmp },
    };

    [Theory]
    [MemberData(nameof(KnownSignatures))]
    public void Detect_RecognizesSignature(byte[] header, FileKind expected) =>
        Assert.Equal(expected, FileKindDetector.Detect(header));

    [Fact]
    public void Detect_FindsPdfSignatureAfterLeadingBytes()
    {
        byte[] header = [.. Encoding.ASCII.GetBytes("\r\n\r\n"), .. Encoding.ASCII.GetBytes("%PDF-1.4")];

        Assert.Equal(FileKind.Pdf, FileKindDetector.Detect(header));
    }

    [Theory]
    [InlineData("Просто текстовая заметка")]
    [InlineData("PK\u0003\u0004 docx внутри")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("ab")]
    public void Detect_ReturnsNullForUnsupportedContent(string content) =>
        Assert.Null(FileKindDetector.Detect(Encoding.UTF8.GetBytes(content)));

    [Fact]
    public void EveryKindHasExtensionAndContentType()
    {
        foreach (var kind in Enum.GetValues<FileKind>())
        {
            Assert.StartsWith(".", FileKindDetector.Extension(kind), StringComparison.Ordinal);
            Assert.Contains('/', FileKindDetector.ContentType(kind));
        }
    }
}
