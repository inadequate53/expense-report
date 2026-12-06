using ExpenseReport.Api.Contracts;
using ExpenseReport.Application.Common;
using ExpenseReport.Application.Documents;
using ExpenseReport.Application.Import;
using ExpenseReport.Application.Periods;
using ExpenseReport.Application.Recognition;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Api.Endpoints;

internal static class PeriodEndpoints
{
    public static RouteGroupBuilder MapPeriodEndpoints(this RouteGroupBuilder api)
    {
        var periods = api.MapGroup("/periods").WithTags("Периоды");

        periods.MapGet("/", async (PeriodService service, CancellationToken ct) =>
                TypedResults.Ok((await service.ListAsync(ct)).Select(PeriodListItemDto.From).ToArray()))
            .WithSummary("Отчётные периоды, новые сверху");

        periods.MapPost("/", async (PeriodRequest request, PeriodService service, CancellationToken ct) =>
            {
                var created = await service.CreateAsync(request.ToInput(), ct);
                return TypedResults.Created($"/api/periods/{created.Period.Id}", PeriodDto.From(created));
            })
            .WithSummary("Создать отчётный период");

        periods.MapGet("/{id:guid}", async (Guid id, PeriodService service, CancellationToken ct) =>
                TypedResults.Ok(PeriodDto.From(await service.GetAsync(id, ct))))
            .WithSummary("Период со счётчиками по категориям");

        periods.MapPut("/{id:guid}", async (Guid id, PeriodRequest request, PeriodService service, CancellationToken ct) =>
                TypedResults.Ok(PeriodDto.From(await service.UpdateAsync(id, request.ToInput(), ct))))
            .WithSummary("Изменить название и даты периода");

        periods.MapDelete("/{id:guid}", async (Guid id, PeriodService service, CancellationToken ct) =>
            {
                await service.DeleteAsync(id, ct);
                return TypedResults.NoContent();
            })
            .WithSummary("Удалить период вместе с загруженными документами");

        periods.MapGet("/{id:guid}/documents", async (Guid id, DocumentService service, CancellationToken ct) =>
                TypedResults.Ok((await service.ListAsync(id, ct)).Select(DocumentDto.From).ToArray()))
            .WithSummary("Документы периода");

        periods.MapPost("/{id:guid}/documents", UploadAsync)
            .WithSummary("Загрузить файлы и ZIP-архивы (multipart/form-data: files и paths)");

        periods.MapPost("/{id:guid}/recognize", async (Guid id, RestartRecognitionRequest? request, RecognitionService service, CancellationToken ct) =>
                TypedResults.Accepted(
                    $"/api/periods/{id}",
                    new RestartRecognitionResponse(await service.RestartPeriodAsync(id, request?.OnlyProblems ?? false, ct))))
            .WithSummary("Распознать документы периода заново (все или только проблемные)");

        periods.MapPost("/{id:guid}/confirm", async (Guid id, DocumentService service, CancellationToken ct) =>
                TypedResults.Ok(new ConfirmLinesResponse(await service.ConfirmConfidentAsync(id, ct))))
            .WithSummary("Подтвердить строки, распознанные уверенно и заполненные полностью");

        return api;
    }

    /// <summary>
    /// Поля формы: «files» — файлы, «paths» — их относительные пути в том же порядке
    /// («Июль/01_Обеспечение/Интернет/чек.pdf»). По папкам в пути определяется категория.
    /// </summary>
    private static async Task<IResult> UploadAsync(
        Guid id,
        HttpRequest request,
        ImportService import,
        IOptions<ImportOptions> options,
        CancellationToken ct)
    {
        var sizeLimit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeLimit is { IsReadOnly: false })
        {
            sizeLimit.MaxRequestBodySize = options.Value.MaxUploadBytes;
        }

        if (!request.HasFormContentType)
        {
            throw AppValidationException.For("files", "Ожидается форма multipart/form-data с файлами.");
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: $"Загрузка больше {options.Value.MaxUploadSizeMb} МБ. Загрузите файлы частями.");
        }

        var paths = form["paths"];
        var files = form.Files.GetFiles("files")
            .Select((file, index) => new IncomingFile(
                index < paths.Count && !string.IsNullOrWhiteSpace(paths[index]) ? paths[index]! : file.FileName,
                file.Length,
                file.OpenReadStream))
            .ToArray();

        return TypedResults.Ok(await import.ImportAsync(id, files, ct));
    }
}
