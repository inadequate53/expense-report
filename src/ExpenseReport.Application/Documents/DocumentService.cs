using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.Common;
using ExpenseReport.Domain.Catalog;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Expenses;
using ExpenseReport.Domain.Recognition;
using Microsoft.EntityFrameworkCore;

namespace ExpenseReport.Application.Documents;

public sealed class DocumentService(
    IAppDbContext db,
    ICatalogProvider catalogProvider,
    IDocumentStorage storage,
    DocumentCleanup cleanup,
    TimeProvider time)
{
    /// <summary>Сумма одной строки — не больше миллиарда рублей: больше почти наверняка опечатка.</summary>
    public const long MaxAmountKopecks = 100_000_000_000;
    public async Task<IReadOnlyList<Document>> ListAsync(Guid periodId, CancellationToken cancellationToken)
    {
        if (!await db.Periods.AnyAsync(p => p.Id == periodId, cancellationToken).ConfigureAwait(false))
        {
            throw NotFoundException.Period(periodId);
        }

        var documents = await db.Documents
            .AsNoTracking()
            .Where(d => d.PeriodId == periodId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return documents
            .OrderBy(d => d.SourcePath, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(d => d.ImportedAt)
            .ToArray();
    }

    /// <summary>Пользователь выбрал категорию и подкатегорию. Пара проверяется по справочнику.</summary>
    public async Task<Document> ClassifyAsync(
        Guid id,
        string? categoryCode,
        string? subcategoryCode,
        CancellationToken cancellationToken)
    {
        var document = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        var (category, subcategory) = ResolveClassification(catalogProvider.GetCatalog(), categoryCode, subcategoryCode);
        document.AssignManually(category, subcategory);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return document;
    }

    /// <summary>
    /// Сохраняет строку расхода с экрана проверки: значения, категорию и отметку о проверке.
    /// Если строку просят подтвердить, а она неполная, ничего не сохраняется и возвращаются ошибки по полям.
    /// </summary>
    public async Task<Document> UpdateLineAsync(Guid id, LineInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var document = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        var catalog = catalogProvider.GetCatalog();
        var edit = ValidateLine(input);

        if (!string.Equals(document.CategoryCode, Blank(input.CategoryCode), StringComparison.Ordinal)
            || !string.Equals(document.SubcategoryCode, Blank(input.SubcategoryCode), StringComparison.Ordinal))
        {
            var (category, subcategory) = ResolveClassification(catalog, input.CategoryCode, input.SubcategoryCode);
            document.AssignManually(category, subcategory);
        }

        document.EditLine(edit, catalog);
        switch (input.Confirm)
        {
            case true:
                var problems = document.ConfirmationProblems(catalog);
                if (problems.Count > 0)
                {
                    throw new AppValidationException(problems
                        .GroupBy(p => p.Field, StringComparer.Ordinal)
                        .ToDictionary(g => g.Key, g => g.Select(p => p.Message).ToArray(), StringComparer.Ordinal));
                }

                if (!document.Line.IsConfirmed)
                {
                    document.ConfirmLine(catalog, time.GetUtcNow().UtcDateTime);
                }

                break;
            case false:
                document.UnconfirmLine();
                break;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return document;
    }

    /// <summary>
    /// Подтверждает строки, которые распознаны уверенно и заполнены полностью (см.
    /// <see cref="Document.CanConfirmAutomatically"/>). Возвращает число подтверждённых строк.
    /// </summary>
    public async Task<int> ConfirmConfidentAsync(Guid periodId, CancellationToken cancellationToken)
    {
        var period = await db.Periods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.Period(periodId);
        var catalog = catalogProvider.GetCatalog();
        var candidates = await db.Documents
            .Where(d => d.PeriodId == periodId && d.DuplicateOfId == null)
            .Where(d => d.Line.Status == LineStatus.New && d.Recognition.Status == RecognitionStatus.Done)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var now = time.GetUtcNow().UtcDateTime;
        var confirmed = 0;
        foreach (var document in candidates.Where(d => d.CanConfirmAutomatically(catalog, period.Dates)))
        {
            document.ConfirmLine(catalog, now);
            confirmed++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return confirmed;
    }

    /// <summary>Поворот документа для просмотра и будущей сборки PDF.</summary>
    public async Task<Document> RotateAsync(Guid id, int degrees, CancellationToken cancellationToken)
    {
        if (degrees is not (0 or 90 or 180 or 270))
        {
            throw AppValidationException.For("degrees", "Поворот задаётся в градусах: 0, 90, 180 или 270.");
        }

        var document = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        document.Rotate(degrees);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return document;
    }

    /// <summary>
    /// Удаляет документ из периода. Если у него были дубликаты, оригиналом становится самый ранний из них.
    /// Файл в хранилище удаляется, когда на него не ссылается ни один документ.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        var duplicates = await db.Documents
            .Where(d => d.DuplicateOfId == id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var newOriginal = duplicates.OrderBy(d => d.ImportedAt).ThenBy(d => d.SourcePath, StringComparer.Ordinal).FirstOrDefault();
        foreach (var duplicate in duplicates)
        {
            duplicate.MarkDuplicateOf(ReferenceEquals(duplicate, newOriginal) ? null : newOriginal);
        }

        db.Documents.Remove(document);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cleanup.DeleteUnreferencedAsync([document.StoragePath], cancellationToken).ConfigureAwait(false);
    }

    public async Task<(Document Document, Stream Content)> OpenAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.Document(id);
        try
        {
            return (document, storage.OpenRead(document.StoragePath));
        }
        catch (FileNotFoundException ex)
        {
            throw new NotFoundException($"Оригинал документа «{document.FileName}» не найден в хранилище.", ex);
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new NotFoundException($"Оригинал документа «{document.FileName}» не найден в хранилище.", ex);
        }
    }

    public async Task<Document> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false)
        ?? throw NotFoundException.Document(id);

    private async Task<Document> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Documents.FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false)
        ?? throw NotFoundException.Document(id);

    private static (Category? Category, Subcategory? Subcategory) ResolveClassification(
        ExpenseCatalog catalog,
        string? categoryCode,
        string? subcategoryCode)
    {
        var category = string.IsNullOrWhiteSpace(categoryCode) ? null : catalog.FindCategory(categoryCode);
        if (category is null && !string.IsNullOrWhiteSpace(categoryCode))
        {
            throw AppValidationException.For(LineField.Category, $"Категории «{categoryCode}» нет в справочнике.");
        }

        var subcategory = category is null || string.IsNullOrWhiteSpace(subcategoryCode)
            ? null
            : category.FindSubcategory(subcategoryCode);
        if (subcategory is null && !string.IsNullOrWhiteSpace(subcategoryCode))
        {
            throw AppValidationException.For(
                LineField.Subcategory,
                category is null
                    ? "Сначала выберите категорию."
                    : $"Подкатегория «{subcategoryCode}» не относится к категории «{category.Name}».");
        }

        return (category, subcategory);
    }

    private static LineEdit ValidateLine(LineInput input)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.Date is { Year: < 2000 or > 2099 })
        {
            errors[LineField.Date] = ["Проверьте год: ожидается дата с 2000 по 2099 год."];
        }

        if (input.AmountKopecks is { } amount && Math.Abs(amount) > MaxAmountKopecks)
        {
            errors[LineField.Amount] = ["Сумма больше миллиарда рублей — проверьте, нет ли опечатки."];
        }

        var details = input.Details?.Trim();
        if (details is { Length: > ExpenseLine.MaxDetailsLength })
        {
            errors[LineField.Details] = [$"Детали платежа — не длиннее {ExpenseLine.MaxDetailsLength} символов."];
        }

        var comment = input.Comment?.Trim();
        if (comment is { Length: > ExpenseLine.MaxCommentLength })
        {
            errors[LineField.Comment] = [$"Комментарий — не длиннее {ExpenseLine.MaxCommentLength} символов."];
        }

        return errors.Count > 0
            ? throw new AppValidationException(errors)
            : new LineEdit(input.Date, input.AmountKopecks is { } kopecks ? new Money(kopecks) : null, details, comment);
    }

    private static string? Blank(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim();
}
