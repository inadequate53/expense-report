using ExpenseReport.Api.Contracts;
using ExpenseReport.Application.Documents;
using ExpenseReport.Application.Recognition;
using ExpenseReport.Domain.Documents;
using Microsoft.Net.Http.Headers;

namespace ExpenseReport.Api.Endpoints;

internal static class DocumentEndpoints
{
    public static RouteGroupBuilder MapDocumentEndpoints(this RouteGroupBuilder api)
    {
        var documents = api.MapGroup("/documents").WithTags("Документы");

        documents.MapPatch("/{id:guid}", async (Guid id, ClassifyDocumentRequest request, DocumentService service, CancellationToken ct) =>
                TypedResults.Ok(DocumentDto.From(await service.ClassifyAsync(id, request.CategoryCode, request.SubcategoryCode, ct))))
            .WithSummary("Выбрать категорию и подкатегорию документа вручную");

        documents.MapPut("/{id:guid}/line", async (Guid id, UpdateLineRequest request, DocumentService service, CancellationToken ct) =>
                TypedResults.Ok(DocumentDto.From(await service.UpdateLineAsync(id, request.ToInput(), ct))))
            .WithSummary("Сохранить строку расхода: дату, сумму, детали, комментарий, категорию и отметку о проверке");

        documents.MapPut("/{id:guid}/rotation", async (Guid id, RotateDocumentRequest request, DocumentService service, CancellationToken ct) =>
                TypedResults.Ok(DocumentDto.From(await service.RotateAsync(id, request.Degrees, ct))))
            .WithSummary("Повернуть документ по часовой стрелке: 0, 90, 180 или 270 градусов");

        documents.MapGet("/{id:guid}/pages/{page:int}", GetPageAsync)
            .WithSummary("Картинка страницы для просмотра (width — ширина в пикселях, rotation — поворот)");

        documents.MapDelete("/{id:guid}", async (Guid id, DocumentService service, CancellationToken ct) =>
            {
                await service.DeleteAsync(id, ct);
                return TypedResults.NoContent();
            })
            .WithSummary("Убрать документ из периода");

        documents.MapGet("/{id:guid}/content", async (Guid id, DocumentService service, HttpResponse response, CancellationToken ct) =>
            {
                var (document, content) = await service.OpenAsync(id, ct);
                var disposition = new ContentDispositionHeaderValue("inline");
                disposition.SetHttpFileName(document.FileName);
                response.Headers.ContentDisposition = disposition.ToString();
                response.Headers.XContentTypeOptions = "nosniff";
                return TypedResults.Stream(content, FileKindDetector.ContentType(document.Kind), enableRangeProcessing: true);
            })
            .WithSummary("Оригинал документа для просмотра");

        documents.MapPost("/{id:guid}/recognize", async (Guid id, RecognitionService service, CancellationToken ct) =>
            {
                await service.RestartDocumentAsync(id, ct);
                return TypedResults.Accepted($"/api/documents/{id}/recognition", new RestartRecognitionResponse(1));
            })
            .WithSummary("Распознать документ заново");

        documents.MapGet("/{id:guid}/recognition", async (Guid id, DocumentService service, CancellationToken ct) =>
            {
                var document = await service.GetAsync(id, ct);
                return TypedResults.Ok(new RecognitionTextDto(document.Id, document.Recognition.Text, document.Recognition.Engine));
            })
            .WithSummary("Распознанный текст документа");

        return api;
    }

    /// <summary>
    /// Картинка страницы. Если поворот указан в адресе, картинка по этому адресу не меняется никогда
    /// (содержимое документа неизменно) и браузер может держать её в кэше.
    /// </summary>
    private static async Task<IResult> GetPageAsync(
        Guid id,
        int page,
        int? width,
        int? rotation,
        DocumentPreviewService previews,
        HttpResponse response,
        CancellationToken ct)
    {
        var preview = await previews.GetPageAsync(id, page, width ?? 1200, rotation, ct);
        response.Headers.CacheControl = rotation is null ? "no-cache" : "private, max-age=31536000, immutable";
        response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.Stream(preview.Content, preview.ContentType);
    }
}
