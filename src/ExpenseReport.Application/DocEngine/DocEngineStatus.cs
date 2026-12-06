namespace ExpenseReport.Application.DocEngine;

/// <summary>Состояние сервиса обработки документов.</summary>
public enum DocEngineStatus
{
    /// <summary>Отключён в настройках.</summary>
    Disabled,

    /// <summary>Запускается и ещё не ответил.</summary>
    Starting,

    /// <summary>Работает и отвечает на запросы.</summary>
    Running,

    /// <summary>Не удалось запустить, или сервис перестал отвечать.</summary>
    Unavailable,
}
