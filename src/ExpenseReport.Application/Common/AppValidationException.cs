namespace ExpenseReport.Application.Common;

/// <summary>Ошибки во входных данных: поле → сообщения. API превращает их в ответ 400.</summary>
public sealed class AppValidationException : Exception
{
    public AppValidationException()
        : this(new Dictionary<string, string[]>())
    {
    }

    public AppValidationException(string message)
        : this(new Dictionary<string, string[]> { [string.Empty] = [message] })
    {
    }

    public AppValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Errors = new Dictionary<string, string[]> { [string.Empty] = [message] };
    }

    public AppValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("Проверьте введённые данные.")
    {
        Errors = errors;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public static AppValidationException For(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });
}
