using ExpenseReport.Domain.Documents;

namespace ExpenseReport.Application.Abstractions;

/// <summary>
/// Хранилище оригиналов. Файл кладётся по своему SHA-256 и помечается «только для чтения»:
/// одинаковое содержимое хранится один раз, а оригинал никто не изменит.
/// </summary>
public interface IDocumentStorage
{
    /// <summary>
    /// Читает поток до конца, считает SHA-256 и определяет формат. Поддерживаемый файл кладёт в хранилище,
    /// остальные отклоняет с понятной причиной.
    /// </summary>
    Task<StoreResult> StoreAsync(Stream content, long maxBytes, CancellationToken cancellationToken);

    Stream OpenRead(string storagePath);

    void Delete(string storagePath);

    /// <summary>Временный файл, который удалится при закрытии потока.</summary>
    Stream CreateTemporaryFile();
}

public sealed record StoredFile(string Sha256, long SizeBytes, FileKind Kind, string StoragePath);

public sealed record StoreResult(StoredFile? File, string? RejectReason)
{
    public static StoreResult Stored(StoredFile file) => new(file, null);

    public static StoreResult Rejected(string reason) => new(null, reason);
}
