namespace ExpenseReport.Application.Documents;

/// <summary>
/// Строка расхода с экрана проверки. Поля передаются целиком: пустое значение — <c>null</c>.
/// <see cref="Confirm"/>: <c>true</c> — подтвердить, <c>false</c> — снять подтверждение,
/// <c>null</c> — оставить как есть.
/// </summary>
public sealed record LineInput(
    DateOnly? Date,
    long? AmountKopecks,
    string? Details,
    string? Comment,
    string? CategoryCode,
    string? SubcategoryCode,
    bool? Confirm);
