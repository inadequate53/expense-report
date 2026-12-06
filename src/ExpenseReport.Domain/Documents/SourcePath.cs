namespace ExpenseReport.Domain.Documents;

/// <summary>
/// Относительный путь файла в том виде, в каком его загрузил пользователь:
/// «Июль/01_Обеспечение/Интернет/чек.pdf». По папкам в пути определяются категория и подкатегория.
/// </summary>
public static class SourcePath
{
    public const int MaxLength = 500;

    private static readonly char[] Separators = ['/', '\\'];

    private static readonly HashSet<string> JunkFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".DS_Store",
        "Thumbs.db",
        "desktop.ini",
    };

    /// <summary>
    /// Приводит путь к виду «папка/папка/файл»: разделитель «/», без пустых частей, «.», «..» и букв дисков.
    /// Путь длиннее <see cref="MaxLength"/> укорачивается слева, имя файла сохраняется.
    /// </summary>
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var segments = path
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s is not "." and not ".." && !s.EndsWith(':'))
            .Select(s => new string(s.Where(c => !char.IsControl(c)).ToArray()))
            .Where(s => s.Length > 0)
            .ToList();

        while (segments.Count > 1 && string.Join('/', segments).Length > MaxLength)
        {
            segments.RemoveAt(0);
        }

        var result = string.Join('/', segments);
        return result.Length > MaxLength ? result[^MaxLength..] : result;
    }

    public static string FileName(string normalizedPath)
    {
        ArgumentNullException.ThrowIfNull(normalizedPath);
        var index = normalizedPath.LastIndexOf('/');
        return index < 0 ? normalizedPath : normalizedPath[(index + 1)..];
    }

    public static string Folder(string normalizedPath)
    {
        ArgumentNullException.ThrowIfNull(normalizedPath);
        var index = normalizedPath.LastIndexOf('/');
        return index < 0 ? string.Empty : normalizedPath[..index];
    }

    /// <summary>
    /// Служебные файлы систем и программ, которые не являются чеками: «__MACOSX», «._чек.pdf»,
    /// «Thumbs.db», «desktop.ini», временные файлы Office «~$…».
    /// </summary>
    public static bool IsSystemJunk(string normalizedPath)
    {
        ArgumentNullException.ThrowIfNull(normalizedPath);
        var segments = normalizedPath.Split('/');
        if (segments.Any(s => s.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var fileName = segments[^1];
        return JunkFileNames.Contains(fileName)
            || fileName.StartsWith("._", StringComparison.Ordinal)
            || fileName.StartsWith("~$", StringComparison.Ordinal);
    }
}
