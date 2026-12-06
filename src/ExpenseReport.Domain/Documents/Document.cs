using ExpenseReport.Domain.Catalog;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Expenses;
using ExpenseReport.Domain.Periods;
using ExpenseReport.Domain.Recognition;

namespace ExpenseReport.Domain.Documents;

/// <summary>
/// Загруженный файл: чек, квитанция, скриншот. Оригинал лежит в хранилище только для чтения,
/// здесь — его описание, хэш, категория, распознанные реквизиты и строка расхода для отчёта.
/// </summary>
public sealed class Document
{
    public const int MaxNoteLength = 500;

    // Конструктор для EF Core.
    private Document()
    {
        FileName = string.Empty;
        SourcePath = string.Empty;
        Sha256 = string.Empty;
        StoragePath = string.Empty;
    }

    public Document(
        Guid periodId,
        string sourcePath,
        string sha256,
        long sizeBytes,
        FileKind kind,
        string storagePath,
        DateTime importedAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        if (sha256 is not { Length: 64 } || !sha256.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("Ожидается SHA-256 из 64 строчных шестнадцатеричных символов.", nameof(sha256));
        }

        Id = Guid.NewGuid();
        PeriodId = periodId;
        SourcePath = Guard.NotBlank(Documents.SourcePath.Normalize(sourcePath), nameof(sourcePath));
        FileName = Documents.SourcePath.FileName(SourcePath);
        Sha256 = sha256;
        SizeBytes = sizeBytes;
        Kind = kind;
        StoragePath = Guard.NotBlank(storagePath, nameof(storagePath));
        ImportedAt = DateTime.SpecifyKind(importedAtUtc, DateTimeKind.Utc);
    }

    public Guid Id { get; private set; }

    public Guid PeriodId { get; private set; }

    /// <summary>Исходное имя файла.</summary>
    public string FileName { get; private set; }

    /// <summary>Путь файла внутри загруженной папки или архива.</summary>
    public string SourcePath { get; private set; }

    public string Sha256 { get; private set; }

    public long SizeBytes { get; private set; }

    public FileKind Kind { get; private set; }

    /// <summary>Путь к оригиналу относительно корня хранилища.</summary>
    public string StoragePath { get; private set; }

    public DateTime ImportedAt { get; private set; }

    public string? CategoryCode { get; private set; }

    public string? SubcategoryCode { get; private set; }

    public ClassificationSource ClassificationSource { get; private set; }

    /// <summary>Пояснение: почему категория не определена или как она определена.</summary>
    public string? ClassificationNote { get; private set; }

    /// <summary>Первый документ периода с тем же содержимым (совпадает SHA-256).</summary>
    public Guid? DuplicateOfId { get; private set; }

    /// <summary>Распознанные реквизиты: дата, сумма, продавец, ФН/ФД/ФП и их источники.</summary>
    public DocumentRecognition Recognition { get; private set; } = new();

    /// <summary>Строка расхода: значения для листа «Траты» и отметка о проверке.</summary>
    public ExpenseLine Line { get; private set; } = new();

    /// <summary>Поворот для просмотра и сборки PDF, по часовой стрелке: 0, 90, 180 или 270 градусов.</summary>
    public int Rotation { get; private set; }

    public bool IsClassified => CategoryCode is not null && SubcategoryCode is not null;

    public bool IsDuplicate => DuplicateOfId is not null;

    /// <summary>Категория по пути файла. Ручной выбор пользователя путь не перезаписывает.</summary>
    public void ClassifyByPath(PathClassification classification)
    {
        ArgumentNullException.ThrowIfNull(classification);
        if (ClassificationSource == ClassificationSource.Manual)
        {
            return;
        }

        CategoryCode = classification.Category?.Code;
        SubcategoryCode = classification.Subcategory?.Code;
        ClassificationSource = classification.Category is null ? ClassificationSource.None : ClassificationSource.Folder;
        ClassificationNote = Truncate(classification.Problem ?? classification.Note);
    }

    /// <summary>Категорию выбрал пользователь. Подкатегория обязана принадлежать категории.</summary>
    public void AssignManually(Category? category, Subcategory? subcategory)
    {
        if (category is null)
        {
            if (subcategory is not null)
            {
                throw new ArgumentException("Подкатегория без категории.", nameof(subcategory));
            }

            CategoryCode = null;
            SubcategoryCode = null;
            ClassificationSource = ClassificationSource.None;
            ClassificationNote = null;
            Line.Unconfirm();
            return;
        }

        if (subcategory is not null && category.FindSubcategory(subcategory.Code) is null)
        {
            throw new ArgumentException(
                $"Подкатегория «{subcategory.Name}» не относится к категории «{category.Name}».", nameof(subcategory));
        }

        CategoryCode = category.Code;
        SubcategoryCode = subcategory?.Code;
        ClassificationSource = ClassificationSource.Manual;
        ClassificationNote = subcategory is null ? "Подкатегория не выбрана." : null;
        if (subcategory is null)
        {
            Line.Unconfirm();
        }
    }

    public void MarkDuplicateOf(Document? original)
    {
        if (original is not null && (original.Id == Id || original.Sha256 != Sha256))
        {
            throw new ArgumentException("Дубликатом можно отметить только другой документ с тем же содержимым.", nameof(original));
        }

        DuplicateOfId = original?.Id;
    }

    public void CompleteRecognition(RecognitionResult result, DateTime completedAtUtc)
    {
        Recognition.Complete(result, completedAtUtc);
        Line.Refresh(Recognition);
    }

    public void FailRecognition(string error, DateTime completedAtUtc)
    {
        Recognition.Fail(error, completedAtUtc);
        Line.Refresh(Recognition);
    }

    /// <summary>
    /// Вернуть в очередь распознавания (например, по кнопке «Распознать заново»). Строка расхода
    /// сохраняет значения, пока не придёт новый результат.
    /// </summary>
    public void ResetRecognition() => Recognition.Reset();

    /// <summary>Взять готовый результат у документа с тем же содержимым.</summary>
    public void CopyRecognitionFrom(Document other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Id == Id || other.Sha256 != Sha256)
        {
            throw new ArgumentException("Копировать распознавание можно только у другого документа с тем же содержимым.", nameof(other));
        }

        Recognition.CopyFrom(other.Recognition);
        Line.Refresh(Recognition);
    }

    /// <summary>
    /// Пользователь исправил строку. Если подтверждённая строка стала неполной, отметка о проверке снимается.
    /// </summary>
    public void EditLine(LineEdit edit, ExpenseCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        Line.Edit(edit, Recognition);
        if (Line.IsConfirmed && ConfirmationProblems(catalog).Count > 0)
        {
            Line.Unconfirm();
        }
    }

    /// <summary>Чего не хватает, чтобы подтвердить строку. Пустой список — строку можно подтвердить.</summary>
    public IReadOnlyList<LineProblem> ConfirmationProblems(ExpenseCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var problems = new List<LineProblem>();
        if (IsDuplicate)
        {
            problems.Add(new LineProblem(string.Empty, "Это дубликат: в отчёт попадёт оригинал того же файла."));
        }

        if (Line.Date is null)
        {
            problems.Add(new LineProblem(LineField.Date, "Укажите дату."));
        }

        if (Line.Amount is not { } amount)
        {
            problems.Add(new LineProblem(LineField.Amount, "Укажите сумму."));
        }
        else if (amount.Kopecks == 0)
        {
            problems.Add(new LineProblem(LineField.Amount, "Сумма не может быть нулевой."));
        }

        if (Line.Details is null)
        {
            problems.Add(new LineProblem(LineField.Details, "Укажите детали платежа: продавца или назначение."));
        }

        var category = catalog.FindCategory(CategoryCode);
        if (category is null)
        {
            problems.Add(new LineProblem(LineField.Category, "Выберите категорию."));
        }
        else if (category.FindSubcategory(SubcategoryCode) is null)
        {
            problems.Add(new LineProblem(LineField.Subcategory, "Выберите подкатегорию."));
        }

        return problems;
    }

    /// <summary>Пользователь проверил строку по чеку. Неполную строку подтвердить нельзя.</summary>
    public void ConfirmLine(ExpenseCatalog catalog, DateTime confirmedAtUtc)
    {
        var problems = ConfirmationProblems(catalog);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", problems.Select(p => p.Message)));
        }

        Line.Confirm(confirmedAtUtc);
    }

    public void UnconfirmLine() => Line.Unconfirm();

    /// <summary>
    /// Строке нужно внимание человека: распознавание не удалось или сомнительно, либо дата вне периода.
    /// Подтверждённые строки и дубликаты сюда не попадают.
    /// </summary>
    public bool NeedsAttention(ReportPeriod period)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (IsDuplicate || Line.IsConfirmed || Recognition.Status == RecognitionStatus.Pending)
        {
            return false;
        }

        return Recognition.Status == RecognitionStatus.Failed
               || Recognition.NeedsReview
               || (Line.Date is { } date && !period.Contains(date));
    }

    /// <summary>
    /// Строку можно подтвердить без открытия чека: распознана уверенно, заполнена полностью,
    /// дата в периоде, это обычная покупка, а не возврат.
    /// </summary>
    public bool CanConfirmAutomatically(ExpenseCatalog catalog, ReportPeriod period) =>
        !Line.IsConfirmed
        && Recognition.Status == RecognitionStatus.Done
        && !NeedsAttention(period)
        && Line.Amount is { IsPositive: true }
        && ConfirmationProblems(catalog).Count == 0;

    /// <summary>Повернуть документ для просмотра; угол — кратный 90 градусам, по часовой стрелке.</summary>
    public void Rotate(int degrees)
    {
        if (degrees % 90 != 0)
        {
            throw new ArgumentException("Поворот возможен только на угол, кратный 90 градусам.", nameof(degrees));
        }

        Rotation = ((degrees % 360) + 360) % 360;
    }

    private static string? Truncate(string? text) =>
        text is { Length: > MaxNoteLength } ? text[..MaxNoteLength] : text;
}
