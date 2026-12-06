namespace ExpenseReport.Infrastructure.Recognition;

public sealed class RecognitionOptions
{
    public const string SectionName = "Recognition";

    /// <summary>Распознавать документы в фоне. Если выключено, документы остаются в очереди.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Сколько документов обрабатывать одновременно. OCR в DocEngine всё равно идёт по одному,
    /// а PDF с текстом успевают проскочить параллельно.
    /// </summary>
    public int MaxParallelism { get; set; } = 2;

    /// <summary>Сколько ждать распознавания одного файла.</summary>
    public int TimeoutSeconds { get; set; } = 300;
}
