namespace ExpenseReport.Application.Import;

/// <summary>Файл из запроса загрузки: путь внутри выбранной папки и способ прочитать содержимое.</summary>
public sealed record IncomingFile(string RelativePath, long Length, Func<Stream> OpenRead);

/// <summary>Файл, который не попал в период, и причина.</summary>
public sealed record ImportIssue(string Path, string Reason);

/// <summary>Итог загрузки.</summary>
/// <param name="Added">Новых документов в периоде.</param>
/// <param name="AlreadyImported">Файлов, которые уже были загружены по тому же пути, — пропущены.</param>
/// <param name="Duplicates">Новых документов, содержимое которых совпало с уже загруженными по другому пути.</param>
/// <param name="NeedsCategory">Новых документов, для которых не удалось определить категорию и подкатегорию.</param>
/// <param name="IgnoredSystemFiles">Служебных файлов (Thumbs.db, __MACOSX и подобных), которые пропущены молча.</param>
/// <param name="Skipped">Файлы, которые не удалось загрузить.</param>
public sealed record ImportResult(
    int Added,
    int AlreadyImported,
    int Duplicates,
    int NeedsCategory,
    int IgnoredSystemFiles,
    IReadOnlyList<ImportIssue> Skipped);
