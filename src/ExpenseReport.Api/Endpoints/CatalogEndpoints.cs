using ExpenseReport.Api.Contracts;
using ExpenseReport.Application.Abstractions;

namespace ExpenseReport.Api.Endpoints;

internal static class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalogEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/catalog", (ICatalogProvider provider) => TypedResults.Ok(CatalogDto.From(provider.GetCatalog())))
            .WithName("GetCatalog")
            .WithSummary("Справочник категорий и подкатегорий");

        return api;
    }
}
