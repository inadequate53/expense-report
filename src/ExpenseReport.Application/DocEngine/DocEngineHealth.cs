namespace ExpenseReport.Application.DocEngine;

/// <summary>Результат проверки сервиса обработки документов.</summary>
/// <param name="Capabilities">Что умеет DocEngine в этой установке: qr, pdf_text, ocr, heic.</param>
public sealed record DocEngineHealth(
    DocEngineStatus Status,
    string? Version,
    string? Message,
    IReadOnlyList<string>? Capabilities = null);
