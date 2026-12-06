using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Api.Contracts;

/// <summary>Значение поля вместе с источником и уверенностью.</summary>
public sealed record RecognizedValue<T>(T Value, FieldSource Source, FieldConfidence Confidence);

/// <summary>Распознанные реквизиты документа. Отсутствующее поле — <c>null</c>.</summary>
public sealed record RecognitionDto(
    RecognitionStatus Status,
    string? Error,
    DateTime? CompletedAt,
    ReceiptType Type,
    RecognizedValue<DateOnly>? Date,
    RecognizedValue<TimeOnly>? Time,
    RecognizedValue<long>? AmountKopecks,
    RecognizedValue<string>? Seller,
    RecognizedValue<string>? SellerInn,
    RecognizedValue<string>? Fn,
    RecognizedValue<string>? Fd,
    RecognizedValue<string>? Fp,
    RecognizedValue<SettlementType>? Operation,
    long? FeeKopecks,
    bool NeedsReview,
    IReadOnlyList<string> Warnings,
    int PageCount,
    string? Engine)
{
    public static RecognitionDto From(DocumentRecognition recognition)
    {
        ArgumentNullException.ThrowIfNull(recognition);
        if (recognition.Status == RecognitionStatus.Pending)
        {
            return new(RecognitionStatus.Pending, null, null, ReceiptType.Other, null, null, null, null, null, null, null,
                null, null, null, false, [], 0, null);
        }

        RecognizedValue<T>? Value<T>(string field, T? value)
            where T : struct =>
            value is { } v && recognition.EvidenceFor(field) is { } e ? new RecognizedValue<T>(v, e.Source, e.Confidence) : null;

        RecognizedValue<string>? Text(string field, string? value) =>
            value is not null && recognition.EvidenceFor(field) is { } e ? new RecognizedValue<string>(value, e.Source, e.Confidence) : null;

        return new(
            recognition.Status,
            recognition.Error,
            recognition.CompletedAt,
            recognition.Type,
            Value(ReceiptField.Date, recognition.Date),
            Value(ReceiptField.Time, recognition.Time),
            Value(ReceiptField.Amount, recognition.Amount?.Kopecks),
            Text(ReceiptField.Seller, recognition.Seller),
            Text(ReceiptField.SellerInn, recognition.SellerInn),
            Text(ReceiptField.Fn, recognition.Fn),
            Text(ReceiptField.Fd, recognition.Fd),
            Text(ReceiptField.Fp, recognition.Fp),
            Value(ReceiptField.Operation, recognition.Operation),
            recognition.Fee?.Kopecks,
            recognition.NeedsReview,
            recognition.Warnings,
            recognition.PageCount,
            recognition.Engine);
    }
}

/// <summary>Текст документа, из которого извлекались реквизиты.</summary>
public sealed record RecognitionTextDto(Guid DocumentId, string? Text, string? Engine);

public sealed record RestartRecognitionRequest(bool OnlyProblems = false);

public sealed record RestartRecognitionResponse(int Queued);
