namespace ExpenseReport.Domain.Catalog;

/// <summary>Ошибка в справочнике категорий: повторы, пустые значения, неоднозначные имена.</summary>
public sealed class CatalogException : Exception
{
    public CatalogException()
    {
    }

    public CatalogException(string message)
        : base(message)
    {
    }

    public CatalogException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
