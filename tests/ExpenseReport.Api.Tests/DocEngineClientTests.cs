using System.Net;
using System.Text;
using ExpenseReport.Application.DocEngine;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Recognition;
using ExpenseReport.Infrastructure.DocEngine;
using ExpenseReport.Infrastructure.Recognition;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Api.Tests;

/// <summary>Разбор ответов DocEngine: формат JSON задаёт Python-сервис (snake_case).</summary>
public sealed class DocEngineClientTests
{
    private const string ReceiptJson = """
        {
          "kind": "image",
          "doc_type": "fiscal_receipt",
          "page_count": 1,
          "fields": {
            "date": {"value": "2026-07-15", "source": "qr", "confidence": "high", "alternatives": []},
            "time": {"value": "13:45:00", "source": "qr", "confidence": "high", "alternatives": []},
            "total_kopecks": {"value": 123450, "source": "qr", "confidence": "high",
                              "alternatives": [{"source": "ocr", "value": 123450}]},
            "seller": {"value": "ООО \"Ромашка\"", "source": "ocr", "confidence": "medium", "alternatives": []},
            "seller_inn": {"value": "7707083893", "source": "ocr", "confidence": "low", "alternatives": []},
            "fn": {"value": "7380440800000001", "source": "qr", "confidence": "high", "alternatives": []},
            "operation": {"value": "income_return", "source": "qr", "confidence": "high", "alternatives": []}
          },
          "fee_kopecks": null,
          "needs_review": true,
          "warnings": ["Чек возврата: сумма будет вычтена."],
          "sources": {"qr": ["t=20260715T1345&s=1234.50"], "pdf_text": false,
                      "ocr": {"engine": "rapidocr", "mean_score": 0.934, "line_count": 30, "pages": 1},
                      "filename": false},
          "text": "КАССОВЫЙ ЧЕК",
          "duration_ms": 2100
        }
        """;

    [Fact]
    public async Task Extract_MapsFieldsSourcesAndWarnings()
    {
        var outcome = await ExtractAsync(HttpStatusCode.OK, ReceiptJson);

        var result = Assert.IsType<RecognitionResult>(outcome.Result);
        Assert.Equal(ReceiptType.FiscalReceipt, result.Type);
        Assert.Equal(new DateOnly(2026, 7, 15), result.Requisites.Date);
        Assert.Equal(new TimeOnly(13, 45), result.Requisites.Time);
        Assert.Equal(new Money(123450), result.Requisites.Amount);
        Assert.Equal("ООО \"Ромашка\"", result.Requisites.Seller);
        Assert.Equal(SettlementType.IncomeReturn, result.Requisites.Operation);
        Assert.Equal(new FieldEvidence(FieldSource.Qr, FieldConfidence.High), result.Evidence[ReceiptField.Amount]);
        Assert.Equal(new FieldEvidence(FieldSource.Ocr, FieldConfidence.Low), result.Evidence[ReceiptField.SellerInn]);
        Assert.False(result.Evidence.ContainsKey(ReceiptField.Fd));
        Assert.True(result.NeedsReview);
        Assert.Equal(["Чек возврата: сумма будет вычтена."], result.Warnings);
        Assert.Equal("QR + OCR rapidocr (0.93)", result.Engine);
        Assert.Equal("КАССОВЫЙ ЧЕК", result.Text);
    }

    [Fact]
    public async Task Extract_WithoutAmount_NeedsReviewAndHasNoDanglingEvidence()
    {
        const string json = """
            {"doc_type": "other", "page_count": 2, "needs_review": false, "warnings": [],
             "fields": {"total_kopecks": {"value": "не число", "source": "filename", "confidence": "low"},
                        "date": {"value": "2026-07-01", "source": "pdf_text", "confidence": "medium"}},
             "fee_kopecks": 3000, "sources": {"qr": [], "pdf_text": true, "ocr": null, "filename": true}, "text": ""}
            """;

        var outcome = await ExtractAsync(HttpStatusCode.OK, json);

        var result = Assert.IsType<RecognitionResult>(outcome.Result);
        Assert.Null(result.Requisites.Amount);
        Assert.False(result.Evidence.ContainsKey(ReceiptField.Amount));
        Assert.Equal(new FieldEvidence(FieldSource.PdfText, FieldConfidence.Medium), result.Evidence[ReceiptField.Date]);
        Assert.Equal(new Money(3000), result.Fee);
        Assert.True(result.NeedsReview);
        Assert.Equal("текст PDF + имя файла", result.Engine);
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"detail": "PDF защищён паролем."}""", "PDF защищён паролем.", false)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, """{"detail": "Файл больше 128 МБ."}""", "Файл больше 128 МБ.", false)]
    [InlineData(HttpStatusCode.InternalServerError, "oops", "Ошибка DocEngine (500).", false)]
    [InlineData(HttpStatusCode.Unauthorized, "", "DocEngine отклонил токен.", true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"detail": "Не установлены компоненты DocEngine: PyMuPDF."}""", "Не установлены компоненты DocEngine: PyMuPDF.", true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", "DocEngine временно недоступен.", true)]
    [InlineData(HttpStatusCode.OK, "{not json", "Непонятный ответ DocEngine", false)]
    public async Task Extract_MapsErrors(HttpStatusCode status, string body, string error, bool retryLater)
    {
        var outcome = await ExtractAsync(status, body);

        Assert.Null(outcome.Result);
        Assert.StartsWith(error, outcome.Error, StringComparison.Ordinal);
        Assert.Equal(retryLater, outcome.RetryLater);
    }

    [Fact]
    public async Task Extract_WhenDocEngineIsNotRunning_AsksToRetryLater()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, ReceiptJson);
        using var http = new HttpClient(handler);
        var client = new DocEngineClient(http, new DocEngineConnection(), Options.Create(new RecognitionOptions()));
        using var content = new MemoryStream([1, 2, 3]);

        var outcome = await client.ExtractAsync(content, "чек.jpg", FileKind.Jpeg, CancellationToken.None);

        Assert.True(outcome.RetryLater);
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task Extract_SendsBytesWithTokenAndEscapedFileName()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, ReceiptJson);
        await ExtractAsync(handler);

        var request = Assert.IsType<HttpRequestMessage>(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "/v1/extract?filename=%D1%87%D0%B5%D0%BA%20%E2%84%961.jpg&kind=jpeg",
            request.RequestUri!.PathAndQuery);
        Assert.Equal("secret", request.Headers.GetValues(DocEngineClient.TokenHeader).Single());
        Assert.Equal([1, 2, 3], handler.LastBody);
    }

    [Fact]
    public async Task Render_SendsPageWidthAndRotation_ReturnsImage()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, "PNG", "image/png");

        var outcome = await RenderAsync(handler);

        Assert.Equal("image/png", outcome.ContentType);
        Assert.Equal("PNG"u8.ToArray(), outcome.Image);
        var request = Assert.IsType<HttpRequestMessage>(handler.LastRequest);
        Assert.Equal("/v1/render?page=2&width=800&rotate=90", request.RequestUri!.PathAndQuery);
        Assert.Equal("secret", request.Headers.GetValues(DocEngineClient.TokenHeader).Single());
        Assert.Equal([1, 2, 3], handler.LastBody);
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"detail": "В документе 1 страница."}""", "application/json", "В документе 1 страница.", false)]
    [InlineData(HttpStatusCode.OK, "<html>", "text/html", "DocEngine вернул неожиданный формат", false)]
    [InlineData(HttpStatusCode.Unauthorized, "", "application/json", "DocEngine отклонил токен.", true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"detail": "Не установлены компоненты DocEngine: Pillow."}""", "application/json", "Не установлены компоненты DocEngine: Pillow.", true)]
    public async Task Render_MapsErrors(HttpStatusCode status, string body, string contentType, string error, bool retryLater)
    {
        using var handler = new StubHandler(status, body, contentType);

        var outcome = await RenderAsync(handler);

        Assert.Null(outcome.Image);
        Assert.StartsWith(error, outcome.Error, StringComparison.Ordinal);
        Assert.Equal(retryLater, outcome.RetryLater);
    }

    [Fact]
    public async Task Health_WithMissingPackages_ExplainsHowToInstallThem()
    {
        using var handler = new StubHandler(
            HttpStatusCode.OK,
            """{"status": "ok", "version": "0.3.1", "capabilities": ["heic"], "missing": ["PyMuPDF", "zxing-cpp"]}""");

        var health = await HealthAsync(handler);

        Assert.Equal(DocEngineStatus.Running, health.Status);
        Assert.Equal(["heic"], health.Capabilities);
        Assert.NotNull(health.Message);
        Assert.Contains("PyMuPDF, zxing-cpp", health.Message, StringComparison.Ordinal);
        Assert.Contains(@"scripts\setup.ps1", health.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Health_WithAllPackages_HasNoMessage()
    {
        using var handler = new StubHandler(
            HttpStatusCode.OK,
            """{"status": "ok", "version": "0.3.1", "capabilities": ["qr", "pdf_text", "ocr", "heic"], "missing": []}""");

        var health = await HealthAsync(handler);

        Assert.Equal(DocEngineStatus.Running, health.Status);
        Assert.Null(health.Message);
    }

    private static async Task<DocEngineHealth> HealthAsync(StubHandler handler)
    {
        using var http = new HttpClient(handler);
        var connection = new DocEngineConnection();
        connection.Update(new DocEngineState(DocEngineStatus.Running, new Uri("http://127.0.0.1:5000/"), "secret", null));
        var client = new DocEngineClient(http, connection, Options.Create(new RecognitionOptions()));
        return await client.GetHealthAsync(CancellationToken.None);
    }

    private static async Task<RenderOutcome> RenderAsync(StubHandler handler)
    {
        using var http = new HttpClient(handler);
        var connection = new DocEngineConnection();
        connection.Update(new DocEngineState(DocEngineStatus.Running, new Uri("http://127.0.0.1:5000/"), "secret", null));
        var client = new DocEngineClient(http, connection, Options.Create(new RecognitionOptions()));
        using var content = new MemoryStream([1, 2, 3]);
        return await client.RenderAsync(content, new RenderRequest(2, 800, 90), CancellationToken.None);
    }

    private static async Task<ExtractionOutcome> ExtractAsync(HttpStatusCode status, string body)
    {
        using var handler = new StubHandler(status, body);
        return await ExtractAsync(handler);
    }

    private static async Task<ExtractionOutcome> ExtractAsync(StubHandler handler)
    {
        using var http = new HttpClient(handler);
        var connection = new DocEngineConnection();
        connection.Update(new DocEngineState(DocEngineStatus.Running, new Uri("http://127.0.0.1:5000/"), "secret", null));
        var client = new DocEngineClient(http, connection, Options.Create(new RecognitionOptions()));
        using var content = new MemoryStream([1, 2, 3]);
        return await client.ExtractAsync(content, "чек №1.jpg", FileKind.Jpeg, CancellationToken.None);
    }

    private sealed class StubHandler(HttpStatusCode status, string body, string contentType = "application/json") : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        public byte[]? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, contentType) };
        }
    }
}
