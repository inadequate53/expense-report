using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Recognition;

/// <summary>
/// Распознанные реквизиты документа и их происхождение. Хранится вместе с документом;
/// повторное распознавание полностью заменяет прежний результат.
/// </summary>
public sealed class DocumentRecognition
{
    public const int MaxErrorLength = 500;
    public const int MaxSellerLength = 200;
    public const int MaxTextLength = 20_000;

    public RecognitionStatus Status { get; private set; } = RecognitionStatus.Pending;

    public string? Error { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public ReceiptType Type { get; private set; }

    public DateOnly? Date { get; private set; }

    public TimeOnly? Time { get; private set; }

    public Money? Amount { get; private set; }

    public string? Seller { get; private set; }

    public string? SellerInn { get; private set; }

    public string? Fn { get; private set; }

    public string? Fd { get; private set; }

    public string? Fp { get; private set; }

    public SettlementType? Operation { get; private set; }

    /// <summary>Комиссия банка — отдельно от суммы расхода.</summary>
    public Money? Fee { get; private set; }

    /// <summary>Нужна проверка человеком: расхождение источников, нет даты/суммы, низкая уверенность, возврат.</summary>
    public bool NeedsReview { get; private set; }

    public IReadOnlyList<string> Warnings { get; private set; } = [];

    public IReadOnlyDictionary<string, FieldEvidence> Evidence { get; private set; } =
        new Dictionary<string, FieldEvidence>();

    public int PageCount { get; private set; }

    /// <summary>Текст документа (текстовый слой PDF или OCR) — для поиска и проверки.</summary>
    public string? Text { get; private set; }

    /// <summary>Чем распознан: «qr + ocr (rapidocr…)».</summary>
    public string? Engine { get; private set; }

    public bool IsReturn => Operation is SettlementType.IncomeReturn or SettlementType.ExpenseReturn;

    public FieldEvidence? EvidenceFor(string field) => Evidence.GetValueOrDefault(field);

    internal void Reset()
    {
        Status = RecognitionStatus.Pending;
        Error = null;
        CompletedAt = null;
    }

    internal void Complete(RecognitionResult result, DateTime completedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(result);
        var requisites = result.Requisites;
        Status = RecognitionStatus.Done;
        Error = null;
        CompletedAt = DateTime.SpecifyKind(completedAtUtc, DateTimeKind.Utc);
        Type = result.Type;
        Date = requisites.Date;
        Time = requisites.Time;
        Amount = requisites.Amount;
        Seller = Truncate(requisites.Seller, MaxSellerLength);
        SellerInn = DigitsOrNull(requisites.SellerInn, 12);
        Fn = DigitsOrNull(requisites.Fn, 16);
        Fd = DigitsOrNull(requisites.Fd, 10);
        Fp = DigitsOrNull(requisites.Fp, 10);
        Operation = requisites.Operation;
        Fee = result.Fee;
        NeedsReview = result.NeedsReview;
        Warnings = result.Warnings.ToArray();
        Evidence = result.Evidence
            .Where(pair => ReceiptField.All.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        PageCount = Math.Max(0, result.PageCount);
        Text = Truncate(result.Text, MaxTextLength);
        Engine = Truncate(result.Engine, 100);
    }

    /// <summary>Документ не распознаётся: прежние реквизиты стираются, чтобы не выдавать их за актуальные.</summary>
    internal void Fail(string error, DateTime completedAtUtc)
    {
        var message = Truncate(Guard.NotBlank(error, nameof(error)), MaxErrorLength);
        CopyFrom(new DocumentRecognition());
        Status = RecognitionStatus.Failed;
        Error = message;
        CompletedAt = DateTime.SpecifyKind(completedAtUtc, DateTimeKind.Utc);
        NeedsReview = true;
    }

    /// <summary>Копия результата другого документа с тем же содержимым — без повторного распознавания.</summary>
    internal void CopyFrom(DocumentRecognition other)
    {
        Status = other.Status;
        Error = other.Error;
        CompletedAt = other.CompletedAt;
        Type = other.Type;
        Date = other.Date;
        Time = other.Time;
        Amount = other.Amount;
        Seller = other.Seller;
        SellerInn = other.SellerInn;
        Fn = other.Fn;
        Fd = other.Fd;
        Fp = other.Fp;
        Operation = other.Operation;
        Fee = other.Fee;
        NeedsReview = other.NeedsReview;
        Warnings = other.Warnings.ToArray();
        Evidence = new Dictionary<string, FieldEvidence>(other.Evidence);
        PageCount = other.PageCount;
        Text = other.Text;
        Engine = other.Engine;
    }

    private static string? Truncate(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length > max ? text[..max] : text;

    private static string? DigitsOrNull(string? text, int maxLength) =>
        text is { Length: > 0 } && text.Length <= maxLength && text.All(char.IsAsciiDigit) ? text : null;
}
