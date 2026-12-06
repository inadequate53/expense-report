namespace ExpenseReport.Domain.Recognition;

/// <summary>Откуда взято значение поля.</summary>
public enum FieldSource
{
    /// <summary>QR-код кассового чека — самый надёжный источник.</summary>
    Qr,

    /// <summary>Текстовый слой PDF.</summary>
    PdfText,

    /// <summary>Распознавание текста на изображении.</summary>
    Ocr,

    /// <summary>Имя файла.</summary>
    FileName,
}

/// <summary>Насколько можно доверять значению без проверки человеком.</summary>
public enum FieldConfidence
{
    Low,
    Medium,
    High,
}

/// <summary>Источник и уверенность для одного поля.</summary>
public sealed record FieldEvidence(FieldSource Source, FieldConfidence Confidence);
