using System.IO.Compression;
using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.Common;
using ExpenseReport.Application.Recognition;
using ExpenseReport.Domain.Catalog;
using ExpenseReport.Domain.Documents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Application.Import;

/// <summary>
/// Загрузка файлов и ZIP-архивов в отчётный период: копия в хранилище, SHA-256, формат по содержимому,
/// категория по папкам, отметка дубликатов. Пропущенные файлы возвращаются с причиной — ничего не теряется молча.
/// </summary>
public sealed class ImportService(
    IAppDbContext db,
    IDocumentStorage storage,
    ICatalogProvider catalogProvider,
    IOptions<ImportOptions> options,
    IRecognitionQueue recognitionQueue,
    TimeProvider time)
{
    // Загрузки выполняются по одной: так проверка дубликатов не зависит от гонок между запросами.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly ImportOptions _limits = options.Value;

    public async Task<ImportResult> ImportAsync(
        Guid periodId,
        IReadOnlyList<IncomingFile> files,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw AppValidationException.For("files", "Не выбрано ни одного файла.");
        }

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!await db.Periods.AnyAsync(p => p.Id == periodId, cancellationToken).ConfigureAwait(false))
            {
                throw NotFoundException.Period(periodId);
            }

            var existing = await db.Documents
                .Where(d => d.PeriodId == periodId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            var run = new ImportRun(periodId, catalogProvider.GetCatalog(), existing);
            foreach (var file in files)
            {
                var path = SourcePath.Normalize(file.RelativePath);
                if (path.Length == 0)
                {
                    path = "без имени";
                }

                if (IsArchive(path))
                {
                    await ImportArchiveAsync(run, path, file, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await ImportFileAsync(run, path, file.Length, file.OpenRead, cancellationToken).ConfigureAwait(false);
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            recognitionQueue.Enqueue(run.AddedIds);
            return run.ToResult();
        }
        finally
        {
            Gate.Release();
        }
    }

    private static bool IsArchive(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    private async Task ImportFileAsync(
        ImportRun run,
        string path,
        long length,
        Func<Stream> open,
        CancellationToken cancellationToken)
    {
        if (SourcePath.IsSystemJunk(path))
        {
            run.IgnoredSystemFiles++;
            return;
        }

        if (length == 0)
        {
            run.Skip(path, "Пустой файл.");
            return;
        }

        if (length > _limits.MaxFileBytes)
        {
            run.Skip(path, $"Файл больше {_limits.MaxFileSizeMb} МБ.");
            return;
        }

        StoreResult stored;
        try
        {
            var content = open();
            await using (content.ConfigureAwait(false))
            {
                stored = await storage.StoreAsync(content, _limits.MaxFileBytes, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (InvalidDataException)
        {
            run.Skip(path, "Файл в архиве повреждён.");
            return;
        }
        catch (IOException ex)
        {
            run.Skip(path, $"Не удалось сохранить файл: {ex.Message}");
            return;
        }

        if (stored.File is not { } file)
        {
            run.Skip(path, stored.RejectReason ?? "Файл не сохранён.");
            return;
        }

        var sameContent = run.Existing.Where(d => d.Sha256 == file.Sha256).ToArray();
        if (sameContent.Any(d => string.Equals(d.SourcePath, path, StringComparison.OrdinalIgnoreCase)))
        {
            run.AlreadyImported++;
            return;
        }

        var document = new Document(
            run.PeriodId,
            path,
            file.Sha256,
            file.SizeBytes,
            file.Kind,
            file.StoragePath,
            time.GetUtcNow().UtcDateTime);
        document.ClassifyByPath(run.Catalog.ClassifyRelativePath(path));

        var original = sameContent.FirstOrDefault(d => !d.IsDuplicate) ?? sameContent.FirstOrDefault();
        if (original is not null)
        {
            document.MarkDuplicateOf(original);
            run.Duplicates++;
        }

        if (!run.Catalog.IsValidPair(document.CategoryCode, document.SubcategoryCode))
        {
            run.NeedsCategory++;
        }

        db.Documents.Add(document);
        run.Existing.Add(document);
        run.AddedIds.Add(document.Id);
    }

    private async Task ImportArchiveAsync(ImportRun run, string archivePath, IncomingFile file, CancellationToken cancellationToken)
    {
        if (file.Length == 0)
        {
            run.Skip(archivePath, "Пустой архив.");
            return;
        }

        var source = file.OpenRead();
        await using (source.ConfigureAwait(false))
        {
            var seekable = source;
            if (!source.CanSeek)
            {
                seekable = storage.CreateTemporaryFile();
                await source.CopyToAsync(seekable, cancellationToken).ConfigureAwait(false);
                seekable.Position = 0;
            }

            try
            {
                await ImportArchiveEntriesAsync(run, archivePath, seekable, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (!ReferenceEquals(seekable, source))
                {
                    await seekable.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    private async Task ImportArchiveEntriesAsync(ImportRun run, string archivePath, Stream content, CancellationToken cancellationToken)
    {
        ZipArchive? archive = null;
        if (await LooksLikeZipAsync(content, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                archive = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true, ZipEntryNameEncoding.Instance);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentOutOfRangeException)
            {
                archive = null;
            }
        }

        if (archive is null)
        {
            run.Skip(archivePath, "Архив повреждён или это не ZIP.");
            return;
        }

        using (archive)
        {
            var entries = archive.Entries.Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\')).ToArray();
            if (entries.Length > _limits.MaxArchiveEntries)
            {
                run.Skip(archivePath, $"В архиве больше {_limits.MaxArchiveEntries} файлов. Разделите его на несколько.");
                return;
            }

            var unpackedBudget = _limits.MaxArchiveUnpackedBytes;
            foreach (var entry in entries)
            {
                var path = SourcePath.Normalize($"{archivePath}/{entry.FullName}");
                if (SourcePath.IsSystemJunk(path))
                {
                    run.IgnoredSystemFiles++;
                    continue;
                }

                if (IsArchive(path))
                {
                    run.Skip(path, "Архив внутри архива: распакуйте его и загрузите отдельно.");
                    continue;
                }

                if (entry.IsEncrypted)
                {
                    run.Skip(path, "Файл в архиве защищён паролем.");
                    continue;
                }

                unpackedBudget -= entry.Length;
                if (unpackedBudget < 0)
                {
                    run.Skip(archivePath, $"Содержимое архива больше {_limits.MaxArchiveUnpackedSizeMb} МБ, остальные файлы пропущены.");
                    return;
                }

                await ImportFileAsync(run, path, entry.Length, entry.Open, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>ZIP начинается с «PK» и не короче записи об окончании каталога (22 байта).</summary>
    private static async Task<bool> LooksLikeZipAsync(Stream content, CancellationToken cancellationToken)
    {
        const int EndOfCentralDirectoryLength = 22;
        if (content.Length < EndOfCentralDirectoryLength)
        {
            return false;
        }

        var signature = new byte[2];
        content.Position = 0;
        await content.ReadExactlyAsync(signature, cancellationToken).ConfigureAwait(false);
        content.Position = 0;
        return signature[0] == (byte)'P' && signature[1] == (byte)'K';
    }

    private sealed class ImportRun(Guid periodId, ExpenseCatalog catalog, List<Document> existing)
    {
        private readonly List<ImportIssue> _skipped = [];

        public Guid PeriodId { get; } = periodId;

        public ExpenseCatalog Catalog { get; } = catalog;

        public List<Document> Existing { get; } = existing;

        public List<Guid> AddedIds { get; } = [];

        public int AlreadyImported { get; set; }

        public int Duplicates { get; set; }

        public int NeedsCategory { get; set; }

        public int IgnoredSystemFiles { get; set; }

        public void Skip(string path, string reason) => _skipped.Add(new ImportIssue(path, reason));

        public ImportResult ToResult() =>
            new(AddedIds.Count, AlreadyImported, Duplicates, NeedsCategory, IgnoredSystemFiles, _skipped.ToArray());
    }
}
