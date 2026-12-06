namespace ExpenseReport.Domain.Recognition;

/// <summary>Стадия распознавания документа.</summary>
public enum RecognitionStatus
{
    /// <summary>В очереди: ждёт DocEngine.</summary>
    Pending,

    /// <summary>Распознан (часть полей может быть не найдена — см. <see cref="DocumentRecognition.NeedsReview"/>).</summary>
    Done,

    /// <summary>DocEngine не смог прочитать файл (битый PDF, пароль и т. п.).</summary>
    Failed,
}
