using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.Common;
using ExpenseReport.Application.DocEngine;
using Microsoft.EntityFrameworkCore;

namespace ExpenseReport.Application.Documents;

/// <summary>Картинки страниц для экрана проверки. Рисует DocEngine, результат кэшируется на диске.</summary>
public sealed class DocumentPreviewService(
    IAppDbContext db,
    IDocumentStorage storage,
    IPreviewCache cache,
    IDocEngineClient docEngine)
{
    /// <summary>Ширины картинок. Запрошенная ширина округляется вверх, чтобы кэш не разрастался.</summary>
    public static readonly IReadOnlyList<int> Widths = [480, 800, 1200, 1600, 2400, 3200];

    public static int SnapWidth(int requested) => Widths.FirstOrDefault(w => w >= requested, Widths[^1]);

    /// <param name="rotation">Поворот; <c>null</c> — сохранённый у документа.</param>
    public async Task<PagePreview> GetPageAsync(Guid id, int page, int width, int? rotation, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.Document(id);

        var pageCount = document.Recognition.PageCount;
        if (page < 1 || (pageCount > 0 && page > pageCount))
        {
            throw new NotFoundException($"В документе «{document.FileName}» нет страницы {page}.");
        }

        if (rotation is { } r && r is not (0 or 90 or 180 or 270))
        {
            throw AppValidationException.For("rotation", "Поворот задаётся в градусах: 0, 90, 180 или 270.");
        }

        var key = new PreviewKey(document.Sha256, page, SnapWidth(width), rotation ?? document.Rotation);
        if (cache.TryOpen(key) is { } cached)
        {
            return cached;
        }

        RenderOutcome outcome;
        try
        {
            await using var content = storage.OpenRead(document.StoragePath);
            outcome = await docEngine.RenderAsync(content, new RenderRequest(key.Page, key.Width, key.Rotation), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new NotFoundException($"Оригинал документа «{document.FileName}» не найден в хранилище.", ex);
        }

        if (outcome is { Image: { } image, ContentType: { } contentType })
        {
            return await cache.SaveAsync(key, image, contentType, cancellationToken).ConfigureAwait(false);
        }

        throw new PreviewUnavailableException(
            outcome.RetryLater
                ? $"Предпросмотр недоступен: {outcome.Error ?? "DocEngine не запущен."}"
                : $"Не удалось показать страницу: {outcome.Error ?? "файл не читается."}",
            outcome.RetryLater);
    }
}
