namespace ExpenseReport.Domain.Catalog;

/// <summary>
/// Результат определения категории и подкатегории по пути файла.
/// Если что-то определить не удалось, поле остаётся пустым, а <see cref="Problem"/> объясняет причину.
/// <see cref="Note"/> поясняет, как определена категория, если это не очевидно из пути.
/// </summary>
public sealed record PathClassification(Category? Category, Subcategory? Subcategory, string? Problem, string? Note = null)
{
    public bool IsComplete => Category is not null && Subcategory is not null;
}
