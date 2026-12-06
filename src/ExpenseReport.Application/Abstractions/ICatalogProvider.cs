using ExpenseReport.Domain.Catalog;

namespace ExpenseReport.Application.Abstractions;

/// <summary>Источник справочника категорий.</summary>
public interface ICatalogProvider
{
    ExpenseCatalog GetCatalog();
}
