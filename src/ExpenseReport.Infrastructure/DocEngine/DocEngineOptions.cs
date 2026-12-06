namespace ExpenseReport.Infrastructure.DocEngine;

public enum DocEngineMode
{
    /// <summary>Приложение само запускает DocEngine и выключает его при выходе.</summary>
    Managed,

    /// <summary>DocEngine уже запущен отдельно, например в отладчике Python.</summary>
    External,

    /// <summary>DocEngine не используется (тесты, работа без обработки документов).</summary>
    Disabled,
}

public sealed class DocEngineOptions
{
    public const string SectionName = "DocEngine";

    public DocEngineMode Mode { get; set; } = DocEngineMode.Managed;

    /// <summary>Папка Python-проекта DocEngine. Относительный путь считается от каталога приложения.</summary>
    public string Root { get; set; } = "docengine";

    /// <summary>Путь к python. По умолчанию берётся из виртуального окружения .venv в папке DocEngine.</summary>
    public string? PythonPath { get; set; }

    /// <summary>Адрес DocEngine для режима External, например http://127.0.0.1:8765/.</summary>
    public string? Url { get; set; }

    /// <summary>Токен DocEngine для режима External.</summary>
    public string? Token { get; set; }

    public int StartupTimeoutSeconds { get; set; } = 60;
}
