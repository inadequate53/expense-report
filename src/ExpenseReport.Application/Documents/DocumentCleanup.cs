using ExpenseReport.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ExpenseReport.Application.Documents;

/// <summary>
/// Удаляет оригиналы из хранилища, когда на них не осталось ни одного документа, вместе с картинками
/// страниц для просмотра.
/// </summary>
public sealed partial class DocumentCleanup(
    IAppDbContext db,
    IDocumentStorage storage,
    IPreviewCache previews,
    ILogger<DocumentCleanup> logger)
{
    public async Task DeleteUnreferencedAsync(IEnumerable<string> storagePaths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(storagePaths);
        var candidates = storagePaths.Distinct(StringComparer.Ordinal).ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        var stillUsed = await db.Documents
            .AsNoTracking()
            .Where(d => candidates.Contains(d.StoragePath))
            .Select(d => d.StoragePath)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var path in candidates.Except(stillUsed, StringComparer.Ordinal))
        {
            try
            {
                storage.Delete(path);
                // Имя оригинала — SHA-256 содержимого (см. IDocumentStorage).
                previews.DeleteAll(Path.GetFileNameWithoutExtension(path));
            }
            catch (IOException ex)
            {
                // Файл может быть открыт в другой программе. Запись в базе уже удалена, оригинал останется на диске.
                LogDeleteFailed(logger, ex, path);
            }
            catch (UnauthorizedAccessException ex)
            {
                LogDeleteFailed(logger, ex, path);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Не удалось удалить оригинал {StoragePath} из хранилища.")]
    private static partial void LogDeleteFailed(ILogger logger, Exception exception, string storagePath);
}
