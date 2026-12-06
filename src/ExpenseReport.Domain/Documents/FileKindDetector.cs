namespace ExpenseReport.Domain.Documents;

/// <summary>
/// Определяет формат файла по сигнатуре в начале содержимого. Расширение может не совпадать
/// с содержимым (скриншот, сохранённый как .pdf), поэтому ему не доверяем.
/// </summary>
public static class FileKindDetector
{
    /// <summary>Сколько первых байтов нужно для определения. Сигнатура PDF может стоять не в самом начале.</summary>
    public const int HeaderLength = 1024;

    private static readonly string[] HeicBrands = ["heic", "heix", "hevc", "hevx", "heim", "heis", "mif1", "msf1"];

    public static FileKind? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length < 4)
        {
            return null;
        }

        if (header.IndexOf("%PDF-"u8) >= 0)
        {
            return FileKind.Pdf;
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return FileKind.Jpeg;
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return FileKind.Png;
        }

        if (header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8))
        {
            return FileKind.Gif;
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0x49, 0x49, 0x2A, 0x00])
            || header.StartsWith((ReadOnlySpan<byte>)[0x4D, 0x4D, 0x00, 0x2A]))
        {
            return FileKind.Tiff;
        }

        if (header.Length >= 12 && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return FileKind.Webp;
        }

        if (header.Length >= 12 && header[4..8].SequenceEqual("ftyp"u8))
        {
            var brand = System.Text.Encoding.ASCII.GetString(header[8..12]);
            if (HeicBrands.Contains(brand, StringComparer.Ordinal))
            {
                return FileKind.Heic;
            }
        }

        if (header.Length >= 14 && header.StartsWith("BM"u8))
        {
            return FileKind.Bmp;
        }

        return null;
    }

    /// <summary>Расширение файла в хранилище.</summary>
    public static string Extension(FileKind kind) => kind switch
    {
        FileKind.Pdf => ".pdf",
        FileKind.Jpeg => ".jpg",
        FileKind.Png => ".png",
        FileKind.Heic => ".heic",
        FileKind.Webp => ".webp",
        FileKind.Tiff => ".tif",
        FileKind.Bmp => ".bmp",
        FileKind.Gif => ".gif",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string ContentType(FileKind kind) => kind switch
    {
        FileKind.Pdf => "application/pdf",
        FileKind.Jpeg => "image/jpeg",
        FileKind.Png => "image/png",
        FileKind.Heic => "image/heic",
        FileKind.Webp => "image/webp",
        FileKind.Tiff => "image/tiff",
        FileKind.Bmp => "image/bmp",
        FileKind.Gif => "image/gif",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
