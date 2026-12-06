using ExpenseReport.Domain.Common;

namespace ExpenseReport.Domain.Recognition;

/// <summary>Имена полей реквизитов — ключи в <see cref="RecognitionResult.Evidence"/>.</summary>
public static class ReceiptField
{
    public const string Date = "date";
    public const string Time = "time";
    public const string Amount = "amount";
    public const string Seller = "seller";
    public const string SellerInn = "sellerInn";
    public const string Fn = "fn";
    public const string Fd = "fd";
    public const string Fp = "fp";
    public const string Operation = "operation";

    public static readonly IReadOnlyList<string> All = [Date, Time, Amount, Seller, SellerInn, Fn, Fd, Fp, Operation];
}

/// <summary>Реквизиты, которые DocEngine нашёл в документе. Отсутствующее поле — <c>null</c>.</summary>
public sealed record ReceiptRequisites(
    DateOnly? Date,
    TimeOnly? Time,
    Money? Amount,
    string? Seller,
    string? SellerInn,
    string? Fn,
    string? Fd,
    string? Fp,
    SettlementType? Operation)
{
    public static readonly ReceiptRequisites Empty = new(null, null, null, null, null, null, null, null, null);
}

/// <summary>Результат распознавания одного файла.</summary>
public sealed record RecognitionResult(
    ReceiptType Type,
    ReceiptRequisites Requisites,
    IReadOnlyDictionary<string, FieldEvidence> Evidence,
    Money? Fee,
    bool NeedsReview,
    IReadOnlyList<string> Warnings,
    int PageCount,
    string? Text,
    string Engine);
