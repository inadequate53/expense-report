using ExpenseReport.Application.DocEngine;
using ExpenseReport.Application.Recognition;
using ExpenseReport.Infrastructure.DocEngine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Infrastructure.Recognition;

/// <summary>
/// Фоновое распознавание: ждёт готовности DocEngine, подхватывает документы, оставшиеся в очереди
/// с прошлого запуска, и затем обрабатывает новые по мере загрузки.
/// </summary>
internal sealed partial class RecognitionWorker(
    RecognitionQueue queue,
    IServiceScopeFactory scopeFactory,
    DocEngineConnection connection,
    IOptions<RecognitionOptions> options,
    ILogger<RecognitionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Предел паузы между повторами одного документа. DocEngine может работать, но отказывать
    /// (например, не установлены пакеты распознавания) — тогда пауза растёт, чтобы не нагружать его зря.
    /// </summary>
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        if (!await WaitForDocEngineAsync(stoppingToken).ConfigureAwait(false))
        {
            return;
        }

        using (var scope = scopeFactory.CreateScope())
        {
            var pending = await scope.ServiceProvider.GetRequiredService<RecognitionService>()
                .PendingAsync(stoppingToken)
                .ConfigureAwait(false);
            if (pending.Count > 0)
            {
                LogResuming(logger, pending.Count);
                queue.Enqueue(pending);
            }
        }

        await Parallel.ForEachAsync(
                queue.Reader.ReadAllAsync(stoppingToken),
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Clamp(settings.MaxParallelism, 1, 8),
                    CancellationToken = stoppingToken,
                },
                ProcessAsync)
            .ConfigureAwait(false);
    }

    private async ValueTask ProcessAsync(Guid documentId, CancellationToken stoppingToken)
    {
        var retryDelay = PollInterval;
        while (!stoppingToken.IsCancellationRequested)
        {
            RecognitionStep step;
            try
            {
                using var scope = scopeFactory.CreateScope();
                step = await scope.ServiceProvider.GetRequiredService<RecognitionService>()
                    .ProcessAsync(documentId, stoppingToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Ошибка одного документа не должна останавливать очередь.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex, documentId);
                return;
            }

            if (step != RecognitionStep.RetryLater)
            {
                return;
            }

            // DocEngine пропал (перезапуск, сбой) или не готов — ждём и пробуем тот же документ снова.
            if (!await WaitForDocEngineAsync(stoppingToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                await Task.Delay(retryDelay, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, MaxRetryDelay.Ticks));
        }
    }

    /// <summary>Ждёт, пока DocEngine запустится. Если он отключён в настройках, распознавание не работает.</summary>
    private async Task<bool> WaitForDocEngineAsync(CancellationToken stoppingToken)
    {
        var reported = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            var state = connection.Current;
            switch (state.Status)
            {
                case DocEngineStatus.Running:
                    return true;
                case DocEngineStatus.Disabled:
                    LogDocEngineDisabled(logger);
                    return false;
                case DocEngineStatus.Unavailable when !reported:
                    LogWaiting(logger, state.Message ?? "нет подробностей");
                    reported = true;
                    break;
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Распознавание отключено в настройках (Recognition:Enabled).")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "DocEngine отключён — документы останутся в очереди распознавания.")]
    private static partial void LogDocEngineDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Распознавание ждёт DocEngine: {Reason}")]
    private static partial void LogWaiting(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Продолжаю распознавание: в очереди {Count} документов")]
    private static partial void LogResuming(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Ошибка распознавания документа {DocumentId}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid documentId);
}
