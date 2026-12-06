namespace ExpenseReport.Application.Common;

/// <summary>Запрошенный объект не найден. API превращает это в ответ 404.</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException()
        : base("Не найдено.")
    {
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public static NotFoundException Period(Guid id) => new($"Отчётный период {id} не найден.");

    public static NotFoundException Document(Guid id) => new($"Документ {id} не найден.");
}
