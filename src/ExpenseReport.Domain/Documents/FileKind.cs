namespace ExpenseReport.Domain.Documents;

/// <summary>Формат загруженного документа, определённый по содержимому файла, а не по расширению.</summary>
public enum FileKind
{
    Pdf,
    Jpeg,
    Png,
    Heic,
    Webp,
    Tiff,
    Bmp,
    Gif,
}
