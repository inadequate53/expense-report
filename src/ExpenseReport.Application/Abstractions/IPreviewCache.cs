namespace ExpenseReport.Application.Abstractions;

/// <summary>
/// Кэш картинок страниц для просмотра. Содержимое документа не меняется, поэтому картинка
/// однозначно задаётся хэшем, страницей, шириной и поворотом и хранится, пока жив оригинал.
/// </summary>
public interface IPreviewCache
{
    PagePreview? TryOpen(PreviewKey key);

    Task<PagePreview> SaveAsync(PreviewKey key, byte[] image, string contentType, CancellationToken cancellationToken);

    /// <summary>Удаляет все картинки документа с этим содержимым.</summary>
    void DeleteAll(string sha256);
}

public sealed record PreviewKey(string Sha256, int Page, int Width, int Rotation);

public sealed record PagePreview(Stream Content, string ContentType);
