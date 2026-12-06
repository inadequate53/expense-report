using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ExpenseReport.Api.Tests;

public sealed class RecognitionApiTests(RecognitionApiFactory factory) : IClassFixture<RecognitionApiFactory>
{
    private const string Office = "01_Обеспечение/Канцелярия";

    [Fact]
    public async Task Upload_RecognizesDocumentsInBackground()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);

        await TestData.UploadAsync(client, periodId, ($"{Office}/qr-чек.pdf", TestData.Pdf("sum=123450 date=2026-07-15")));
        var summary = await WaitForRecognitionAsync(client, periodId);

        var recognition = (await TestData.DocumentsAsync(client, periodId)).Single().GetProperty("recognition");
        Assert.Equal("done", recognition.GetProperty("status").GetString());
        Assert.Equal("fiscalReceipt", recognition.GetProperty("type").GetString());
        var amount = recognition.GetProperty("amountKopecks");
        Assert.Equal(123450, amount.GetProperty("value").GetInt64());
        Assert.Equal("qr", amount.GetProperty("source").GetString());
        Assert.Equal("high", amount.GetProperty("confidence").GetString());
        Assert.Equal("2026-07-15", recognition.GetProperty("date").GetProperty("value").GetString());
        Assert.Equal("ocr", recognition.GetProperty("seller").GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, recognition.GetProperty("fn").ValueKind);
        Assert.False(recognition.GetProperty("needsReview").GetBoolean());
        Assert.Equal("QR + OCR fake", recognition.GetProperty("engine").GetString());

        Assert.Equal(1, summary.GetProperty("doneCount").GetInt32());
        Assert.Equal(0, summary.GetProperty("needsReviewCount").GetInt32());
        Assert.Equal(123450, summary.GetProperty("amountKopecks").GetInt64());
    }

    [Fact]
    public async Task Summary_SubtractsReturnsAndSkipsDuplicates_SameContentRecognizedOnce()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        var receipt = TestData.Pdf("sum=100000 date=2026-07-02 id=summary");

        await TestData.UploadAsync(
            client,
            periodId,
            ($"{Office}/покупка.pdf", receipt),
            ($"{Office}/возврат.pdf", TestData.Pdf("sum=30000 date=2026-07-03 return")),
            ("04_Поездки/Такси/покупка-копия.pdf", receipt));
        var summary = await WaitForRecognitionAsync(client, periodId);

        Assert.Equal(3, summary.GetProperty("doneCount").GetInt32());
        Assert.Equal(70000, summary.GetProperty("amountKopecks").GetInt64());
        Assert.Equal(1, summary.GetProperty("needsReviewCount").GetInt32());
        Assert.Equal(1, factory.DocEngine.CallsFor("покупка.pdf") + factory.DocEngine.CallsFor("покупка-копия.pdf"));

        var documents = await TestData.DocumentsAsync(client, periodId);
        var refund = documents.Single(d => d.GetProperty("fileName").GetString() == "возврат.pdf").GetProperty("recognition");
        Assert.Equal("incomeReturn", refund.GetProperty("operation").GetProperty("value").GetString());
        Assert.True(refund.GetProperty("needsReview").GetBoolean());
        Assert.All(
            documents.Where(d => d.GetProperty("fileName").GetString()!.StartsWith("покупка", StringComparison.Ordinal)),
            d => Assert.Equal(100000, d.GetProperty("recognition").GetProperty("amountKopecks").GetProperty("value").GetInt64()));
    }

    [Fact]
    public async Task SameContentInAnotherPeriod_TakesReadyResult()
    {
        using var client = factory.CreateApiClient();
        var content = TestData.Png("sum=4200 date=2026-07-20 id=cross-period");
        var first = await TestData.CreatePeriodAsync(client, "Первый");
        await TestData.UploadAsync(client, first, ($"{Office}/фото.png", content));
        await WaitForRecognitionAsync(client, first);

        var second = await TestData.CreatePeriodAsync(client, "Второй");
        await TestData.UploadAsync(client, second, ($"{Office}/снова-фото.png", content));
        var summary = await WaitForRecognitionAsync(client, second);

        Assert.Equal(4200, summary.GetProperty("amountKopecks").GetInt64());
        Assert.Equal(0, factory.DocEngine.CallsFor("снова-фото.png"));
    }

    [Fact]
    public async Task UnreadableDocument_IsFailedAndRestartedWithOnlyProblems()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(
            client,
            periodId,
            ($"{Office}/пароль.pdf", TestData.Pdf("broken")),
            ($"{Office}/хороший.pdf", TestData.Pdf("sum=5000 date=2026-07-04 id=good")));
        var summary = await WaitForRecognitionAsync(client, periodId);

        Assert.Equal(1, summary.GetProperty("failedCount").GetInt32());
        Assert.Equal(1, summary.GetProperty("needsReviewCount").GetInt32());
        var failed = (await TestData.DocumentsAsync(client, periodId))
            .Single(d => d.GetProperty("fileName").GetString() == "пароль.pdf")
            .GetProperty("recognition");
        Assert.Equal("failed", failed.GetProperty("status").GetString());
        Assert.Equal("PDF защищён паролем.", failed.GetProperty("error").GetString());

        using var response = await client.PostAsJsonAsync(
            new Uri($"/api/periods/{periodId}/recognize", UriKind.Relative),
            new { onlyProblems = true });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, json.RootElement.GetProperty("queued").GetInt32());

        await WaitForRecognitionAsync(client, periodId);
        Assert.Equal(2, factory.DocEngine.CallsFor("пароль.pdf"));
        Assert.Equal(1, factory.DocEngine.CallsFor("хороший.pdf"));
    }

    [Fact]
    public async Task RecognizeDocument_RunsAgainAndRecognitionTextIsAvailable()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, periodId, ($"{Office}/повтор.jpg", TestData.Jpeg("sum=777 date=2026-07-05 id=again")));
        await WaitForRecognitionAsync(client, periodId);
        var id = (await TestData.DocumentsAsync(client, periodId)).Single().GetProperty("id").GetGuid();

        using (var response = await client.PostAsync(new Uri($"/api/documents/{id}/recognize", UriKind.Relative), null))
        {
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        await WaitForRecognitionAsync(client, periodId);
        Assert.Equal(2, factory.DocEngine.CallsFor("повтор.jpg"));

        var text = await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/documents/{id}/recognition", UriKind.Relative));
        Assert.Equal("Текст повтор.jpg", text.GetProperty("text").GetString());
        Assert.Equal("QR + OCR fake", text.GetProperty("engine").GetString());
    }

    [Fact]
    public async Task UnavailableDocEngine_KeepsDocumentPendingUntilItIsBack()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        factory.DocEngine.Available = false;
        try
        {
            await TestData.UploadAsync(client, periodId, ($"{Office}/позже.pdf", TestData.Pdf("later sum=9900 date=2026-07-06")));
            await Task.Delay(TimeSpan.FromMilliseconds(500));

            var pending = (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("recognition");
            Assert.Equal(1, pending.GetProperty("pendingCount").GetInt32());
            Assert.Equal("pending", (await TestData.DocumentsAsync(client, periodId)).Single()
                .GetProperty("recognition").GetProperty("status").GetString());
        }
        finally
        {
            factory.DocEngine.Available = true;
        }

        var summary = await WaitForRecognitionAsync(client, periodId);
        Assert.Equal(9900, summary.GetProperty("amountKopecks").GetInt64());
    }

    [Fact]
    public async Task Restart_ForUnknownPeriodOrDocument_Returns404()
    {
        using var client = factory.CreateApiClient();

        using var period = await client.PostAsJsonAsync(
            new Uri($"/api/periods/{Guid.NewGuid()}/recognize", UriKind.Relative),
            new { onlyProblems = false });
        using var document = await client.PostAsync(new Uri($"/api/documents/{Guid.NewGuid()}/recognize", UriKind.Relative), null);
        using var text = await client.GetAsync(new Uri($"/api/documents/{Guid.NewGuid()}/recognition", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, period.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, document.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, text.StatusCode);
    }

    [Fact]
    public async Task Health_ReportsDocEngineCapabilities()
    {
        using var client = factory.CreateClient();

        var health = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/health", UriKind.Relative));

        var docEngine = health.GetProperty("docEngine");
        Assert.Equal("running", docEngine.GetProperty("status").GetString());
        Assert.Equal(["qr", "pdf_text", "ocr"], docEngine.GetProperty("capabilities").EnumerateArray().Select(c => c.GetString()));
    }

    /// <summary>Ждёт, пока в периоде не останется документов в очереди, и возвращает сводку распознавания.</summary>
    private static async Task<JsonElement> WaitForRecognitionAsync(HttpClient client, Guid periodId)
    {
        var timer = Stopwatch.StartNew();
        while (true)
        {
            var summary = (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("recognition");
            if (summary.GetProperty("pendingCount").GetInt32() == 0)
            {
                return summary;
            }

            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(15), $"Распознавание не закончилось: {summary}");
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }
    }
}
