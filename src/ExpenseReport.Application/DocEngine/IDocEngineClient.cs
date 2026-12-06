using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Application.DocEngine;

/// <summary>
/// Клиент сервиса обработки документов (DocEngine, Python).
/// Всё, что касается содержимого файлов, приложение делает только через этот интерфейс.
/// </summary>
public interface IDocEngineClient
{
    Task<DocEngineHealth> GetHealthAsync(CancellationToken cancellationToken);

    /// <summary>Распознаёт реквизиты файла. Содержимое передаётся байтами — DocEngine не читает диск.</summary>
    Task<ExtractionOutcome> ExtractAsync(
        Stream content,
        string fileName,
        FileKind kind,
        CancellationToken cancellationToken);

    /// <summary>Картинка страницы для просмотра: страница с единицы, ширина в пикселях, поворот по часовой.</summary>
    Task<RenderOutcome> RenderAsync(Stream content, RenderRequest request, CancellationToken cancellationToken);
}

public sealed record RenderRequest(int Page, int Width, int Rotation);

/// <summary>Картинка страницы, отказ по существу файла или временная недоступность DocEngine.</summary>
public sealed record RenderOutcome(byte[]? Image, string? ContentType, string? Error, bool RetryLater)
{
    public static RenderOutcome Success(byte[] image, string contentType) => new(image, contentType, null, false);

    public static RenderOutcome Rejected(string error) => new(null, null, error, false);

    public static RenderOutcome Unavailable(string reason) => new(null, null, reason, true);
}

/// <summary>
/// Итог запроса к DocEngine: результат, отказ по существу файла (<see cref="Error"/>)
/// или временная недоступность сервиса (<see cref="RetryLater"/> — документ остаётся в очереди).
/// </summary>
public sealed record ExtractionOutcome(RecognitionResult? Result, string? Error, bool RetryLater)
{
    public static ExtractionOutcome Success(RecognitionResult result) => new(result, null, false);

    public static ExtractionOutcome Rejected(string error) => new(null, error, false);

    public static ExtractionOutcome Unavailable(string reason) => new(null, reason, true);
}
