namespace ExpenseReport.Domain.Documents;

/// <summary>Откуда взялись категория и подкатегория документа.</summary>
public enum ClassificationSource
{
    /// <summary>Не определены.</summary>
    None,

    /// <summary>По названиям папок в пути файла.</summary>
    Folder,

    /// <summary>Выбраны пользователем.</summary>
    Manual,
}
