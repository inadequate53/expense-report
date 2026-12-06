using ExpenseReport.Application.DocEngine;

namespace ExpenseReport.Infrastructure.DocEngine;

/// <summary>Текущее подключение к DocEngine: состояние, адрес и токен.</summary>
public sealed record DocEngineState(DocEngineStatus Status, Uri? BaseAddress, string? Token, string? Message);

/// <summary>Общее состояние подключения. Его обновляет <see cref="DocEngineProcessHost"/>, а читает клиент.</summary>
public sealed class DocEngineConnection
{
    private DocEngineState _state = new(DocEngineStatus.Starting, null, null, "Сервис обработки документов ещё не запущен.");

    public DocEngineState Current => Volatile.Read(ref _state);

    internal void Update(DocEngineState state) => Volatile.Write(ref _state, state);
}
