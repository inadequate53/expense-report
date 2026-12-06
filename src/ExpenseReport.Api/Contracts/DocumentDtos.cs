using ExpenseReport.Application.Documents;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Expenses;

namespace ExpenseReport.Api.Contracts;

public sealed record ClassifyDocumentRequest(string? CategoryCode, string? SubcategoryCode);

/// <summary>Строка расхода с экрана проверки; см. <see cref="LineInput"/>.</summary>
public sealed record UpdateLineRequest(
    DateOnly? Date,
    long? AmountKopecks,
    string? Details,
    string? Comment,
    string? CategoryCode,
    string? SubcategoryCode,
    bool? Confirm)
{
    public LineInput ToInput() => new(Date, AmountKopecks, Details, Comment, CategoryCode, SubcategoryCode, Confirm);
}

public sealed record RotateDocumentRequest(int Degrees);

public sealed record ConfirmLinesResponse(int Confirmed);

/// <summary>Значения, которые предлагает распознавание: к ним возвращает кнопка «Как распознано».</summary>
public sealed record LineSuggestionDto(DateOnly? Date, long? AmountKopecks, string? Details);

/// <summary>Строка расхода: значения для листа «Траты», исправленные вручную поля и отметка о проверке.</summary>
public sealed record ExpenseLineDto(
    DateOnly? Date,
    long? AmountKopecks,
    string? Details,
    string? Comment,
    LineStatus Status,
    DateTime? ConfirmedAt,
    IReadOnlyList<string> EditedFields,
    LineSuggestionDto Suggested)
{
    public static ExpenseLineDto From(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var line = document.Line;
        var suggested = ExpenseLine.Suggest(document.Recognition);
        return new(
            line.Date,
            line.Amount?.Kopecks,
            line.Details,
            line.Comment,
            line.Status,
            line.ConfirmedAt,
            line.EditedFields,
            new LineSuggestionDto(suggested.Date, suggested.Amount?.Kopecks, suggested.Details));
    }
}

public sealed record DocumentDto(
    Guid Id,
    string FileName,
    string SourcePath,
    string Folder,
    FileKind Kind,
    long SizeBytes,
    string Sha256,
    string? CategoryCode,
    string? SubcategoryCode,
    ClassificationSource ClassificationSource,
    string? ClassificationNote,
    Guid? DuplicateOfId,
    DateTime ImportedAt,
    string ContentUrl,
    int Rotation,
    RecognitionDto Recognition,
    ExpenseLineDto Line)
{
    public static DocumentDto From(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new(
            document.Id,
            document.FileName,
            document.SourcePath,
            Domain.Documents.SourcePath.Folder(document.SourcePath),
            document.Kind,
            document.SizeBytes,
            document.Sha256,
            document.CategoryCode,
            document.SubcategoryCode,
            document.ClassificationSource,
            document.ClassificationNote,
            document.DuplicateOfId,
            document.ImportedAt,
            $"/api/documents/{document.Id}/content",
            document.Rotation,
            RecognitionDto.From(document.Recognition),
            ExpenseLineDto.From(document));
    }
}
