using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Domain.Expenses;

/// <summary>
/// Строка расхода — то, что попадёт в лист «Траты»: дата, сумма, детали платежа и комментарий.
/// Категория и подкатегория хранятся у документа. Пока пользователь не исправил поле, его значение
/// берётся из распознавания; исправленное поле распознавание больше не меняет. Подтверждённая строка
/// не меняется совсем, даже если документ распознать заново.
/// </summary>
public sealed class ExpenseLine
{
    public const int MaxDetailsLength = 300;
    public const int MaxCommentLength = 500;

    public DateOnly? Date { get; private set; }

    /// <summary>Сумма со знаком: у чека возврата она отрицательная и уменьшает итог.</summary>
    public Money? Amount { get; private set; }

    /// <summary>Детали платежа: продавец или назначение, как в колонке «Детали платежа» шаблона.</summary>
    public string? Details { get; private set; }

    public string? Comment { get; private set; }

    /// <summary>Поле исправлено вручную и отличается от распознанного значения.</summary>
    public bool DateEdited { get; private set; }

    public bool AmountEdited { get; private set; }

    public bool DetailsEdited { get; private set; }

    public LineStatus Status { get; private set; } = LineStatus.New;

    public DateTime? ConfirmedAt { get; private set; }

    public bool IsConfirmed => Status == LineStatus.Confirmed;

    /// <summary>Исправленные вручную поля — для подсказки «было распознано…» и журнала.</summary>
    public IReadOnlyList<string> EditedFields
    {
        get
        {
            var fields = new List<string>(3);
            if (DateEdited)
            {
                fields.Add(LineField.Date);
            }

            if (AmountEdited)
            {
                fields.Add(LineField.Amount);
            }

            if (DetailsEdited)
            {
                fields.Add(LineField.Details);
            }

            return fields;
        }
    }

    /// <summary>Что предлагает распознавание: дата, сумма (у возврата — со знаком минус) и продавец.</summary>
    public static LineSuggestion Suggest(DocumentRecognition recognition)
    {
        ArgumentNullException.ThrowIfNull(recognition);
        if (recognition.Status != RecognitionStatus.Done)
        {
            return LineSuggestion.Empty;
        }

        var amount = recognition.Amount is { } value && recognition.IsReturn ? new Money(-value.Kopecks) : recognition.Amount;
        return new LineSuggestion(recognition.Date, amount, NormalizeText(recognition.Seller, MaxDetailsLength));
    }

    /// <summary>Подставляет результат распознавания в поля, которые пользователь не трогал.</summary>
    internal void Refresh(DocumentRecognition recognition)
    {
        if (IsConfirmed)
        {
            return;
        }

        var suggested = Suggest(recognition);
        if (!DateEdited || Date == suggested.Date)
        {
            Date = suggested.Date;
            DateEdited = false;
        }

        if (!AmountEdited || Amount == suggested.Amount)
        {
            Amount = suggested.Amount;
            AmountEdited = false;
        }

        if (!DetailsEdited || string.Equals(Details, suggested.Details, StringComparison.Ordinal))
        {
            Details = suggested.Details;
            DetailsEdited = false;
        }
    }

    /// <summary>
    /// Значения от пользователя. Поле считается исправленным, только если отличается от распознанного:
    /// ввести распознанное значение обратно — значит вернуть поле под управление распознавания.
    /// </summary>
    internal void Edit(LineEdit edit, DocumentRecognition recognition)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var details = NormalizeText(edit.Details, int.MaxValue);
        if (details is { Length: > MaxDetailsLength })
        {
            throw new ArgumentException($"Детали платежа длиннее {MaxDetailsLength} символов.", nameof(edit));
        }

        var comment = edit.Comment?.Trim() is { Length: > 0 } text ? text : null;
        if (comment is { Length: > MaxCommentLength })
        {
            throw new ArgumentException($"Комментарий длиннее {MaxCommentLength} символов.", nameof(edit));
        }

        var suggested = Suggest(recognition);
        Date = edit.Date;
        DateEdited = edit.Date != suggested.Date;
        Amount = edit.Amount;
        AmountEdited = edit.Amount != suggested.Amount;
        Details = details;
        DetailsEdited = !string.Equals(details, suggested.Details, StringComparison.Ordinal);
        Comment = comment;
    }

    internal void Confirm(DateTime confirmedAtUtc)
    {
        Status = LineStatus.Confirmed;
        ConfirmedAt = DateTime.SpecifyKind(confirmedAtUtc, DateTimeKind.Utc);
    }

    internal void Unconfirm()
    {
        Status = LineStatus.New;
        ConfirmedAt = null;
    }

    /// <summary>Пробелы по краям убираются, повторы пробелов и переносы строк схлопываются.</summary>
    private static string? NormalizeText(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var normalized = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length > maxLength ? normalized[..maxLength].TrimEnd() : normalized;
    }
}
