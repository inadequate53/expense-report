namespace ExpenseReport.Application.Import;

/// <summary>Ограничения загрузки. Раздел «Import» в appsettings.json.</summary>
public sealed class ImportOptions
{
    public const string SectionName = "Import";

    private const long Megabyte = 1024 * 1024;

    /// <summary>Наибольший размер одного файла, в том числе внутри архива.</summary>
    public int MaxFileSizeMb { get; set; } = 100;

    /// <summary>Наибольший размер одного запроса загрузки (несколько файлов или архив).</summary>
    public int MaxUploadSizeMb { get; set; } = 2048;

    /// <summary>Сколько файлов может быть в одном архиве.</summary>
    public int MaxArchiveEntries { get; set; } = 5000;

    /// <summary>Сколько может занимать содержимое архива после распаковки. Защита от «ZIP-бомб».</summary>
    public int MaxArchiveUnpackedSizeMb { get; set; } = 4096;

    public long MaxFileBytes => MaxFileSizeMb * Megabyte;

    public long MaxUploadBytes => MaxUploadSizeMb * Megabyte;

    public long MaxArchiveUnpackedBytes => MaxArchiveUnpackedSizeMb * Megabyte;
}
