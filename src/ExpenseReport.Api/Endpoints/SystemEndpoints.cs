using ExpenseReport.Application.Status;

namespace ExpenseReport.Api.Endpoints;

internal static class SystemEndpoints
{
    public static RouteGroupBuilder MapSystemEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/health", async (SystemStatusService status, CancellationToken cancellationToken) =>
                TypedResults.Ok(await status.GetAsync(cancellationToken).ConfigureAwait(false)))
            .WithName("GetHealth")
            .WithSummary("Состояние приложения и сервиса обработки документов");

        return api;
    }
}
