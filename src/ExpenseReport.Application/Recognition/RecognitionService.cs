using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.Common;
using ExpenseReport.Application.DocEngine;
using ExpenseReport.Domain.Expenses;
using ExpenseReport.Domain.Recognition;
using Microsoft.EntityFrameworkCore;

namespace ExpenseReport.Application.Recognition;

/// <summary>Что произошло с документом при обработке очереди.</summary>
public enum RecognitionStep
{
    /// <summary>Распознан или помечен как нераспознаваемый.</summary>
    Completed,

    /// <summary>Результат взят у документа с тем же содержимым.</summary>
    Copied,

    /// <summary>Документ удалён или уже обработан — делать нечего.</summary>
    Skipped,

    /// <summary>DocEngine недоступен: документ остался в очереди.</summary>
    RetryLater,
}

public sealed class RecognitionService(
    IAppDbContext db,
    IDocumentStorage storage,
    IDocEngineClient docEngine,
    IRecognitionQueue queue,
    ContentLocks locks,
    TimeProvider time)
{
    /// <summary>Распознаёт документ, если он ждёт в очереди. Повторный вызов для готового документа ничего не делает.</summary>
    public async Task<RecognitionStep> ProcessAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var sha256 = await db.Documents
            .Where(d => d.Id == documentId)
            .Select(d => d.Sha256)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (sha256 is null)
        {
            return RecognitionStep.Skipped;
        }

        // Документ читаем уже под блокировкой: его могли поставить в очередь дважды или распознать копию.
        using var contentLock = await locks.AcquireAsync(sha256, cancellationToken).ConfigureAwait(false);
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken)
            .ConfigureAwait(false);
        if (document is null || document.Recognition.Status != RecognitionStatus.Pending)
        {
            return RecognitionStep.Skipped;
        }

        // Одинаковое содержимое распознаётся один раз — в том числе между периодами.
        var twin = await db.Documents
            .Where(d => d.Sha256 == document.Sha256 && d.Id != document.Id)
            .Where(d => d.Recognition.Status == RecognitionStatus.Done)
            .OrderByDescending(d => d.Recognition.CompletedAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (twin is not null)
        {
            document.CopyRecognitionFrom(twin);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return RecognitionStep.Copied;
        }

        ExtractionOutcome outcome;
        try
        {
            await using var content = storage.OpenRead(document.StoragePath);
            outcome = await docEngine.ExtractAsync(content, document.FileName, document.Kind, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            outcome = ExtractionOutcome.Rejected("Оригинал не найден в хранилище.");
        }

        if (outcome.RetryLater)
        {
            return RecognitionStep.RetryLater;
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (outcome.Result is not null)
        {
            document.CompleteRecognition(outcome.Result, now);
        }
        else
        {
            document.FailRecognition(outcome.Error ?? "Не удалось распознать документ.", now);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return RecognitionStep.Completed;
    }

    /// <summary>Документы, которые ждут распознавания (после перезапуска приложения очередь восстанавливается из БД).</summary>
    public async Task<IReadOnlyList<Guid>> PendingAsync(CancellationToken cancellationToken) =>
        await db.Documents
            .Where(d => d.Recognition.Status == RecognitionStatus.Pending)
            .OrderBy(d => d.ImportedAt)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Распознать документы периода заново. <paramref name="onlyProblems"/> — только с ошибкой
    /// или помеченные «требует проверки». Подтверждённые строки пользователь уже проверил — их не трогаем.
    /// </summary>
    public async Task<int> RestartPeriodAsync(Guid periodId, bool onlyProblems, CancellationToken cancellationToken)
    {
        if (!await db.Periods.AnyAsync(p => p.Id == periodId, cancellationToken).ConfigureAwait(false))
        {
            throw NotFoundException.Period(periodId);
        }

        var query = db.Documents.Where(d => d.PeriodId == periodId && d.Line.Status != LineStatus.Confirmed);
        if (onlyProblems)
        {
            query = query.Where(d => d.Recognition.Status == RecognitionStatus.Failed || d.Recognition.NeedsReview);
        }

        var documents = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        return await RestartAsync(documents, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Распознать один документ заново по просьбе пользователя. Отметка о проверке снимается, чтобы новые
    /// значения попали в строку; поля, исправленные вручную, сохраняются.
    /// </summary>
    public async Task RestartDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken)
            .ConfigureAwait(false) ?? throw NotFoundException.Document(documentId);
        document.UnconfirmLine();
        await RestartAsync([document], cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> RestartAsync(IReadOnlyCollection<Domain.Documents.Document> documents, CancellationToken cancellationToken)
    {
        if (documents.Count == 0)
        {
            return 0;
        }

        // Сбрасываем и копии с тем же содержимым, иначе документ тут же получит старый результат «по наследству».
        var hashes = documents.Select(d => d.Sha256).Distinct().ToArray();
        var related = await db.Documents
            .Where(d => hashes.Contains(d.Sha256))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var document in related)
        {
            document.ResetRecognition();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        queue.Enqueue(documents.Select(d => d.Id).Concat(related.Select(d => d.Id)).Distinct());
        return documents.Count;
    }
}
