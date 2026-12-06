namespace ExpenseReport.Application.Common;

/// <summary>
/// Страницу документа нельзя показать. <see cref="Temporary"/> — DocEngine сейчас не работает (ответ 503),
/// иначе файл не читается (ответ 422). Интерфейс в обоих случаях предлагает открыть оригинал.
/// </summary>
public sealed class PreviewUnavailableException : Exception
{
    public PreviewUnavailableException()
        : this("Предпросмотр недоступен.", temporary: true)
    {
    }

    public PreviewUnavailableException(string message)
        : this(message, temporary: true)
    {
    }

    public PreviewUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
        Temporary = true;
    }

    public PreviewUnavailableException(string message, bool temporary)
        : base(message)
    {
        Temporary = temporary;
    }

    public bool Temporary { get; }
}
