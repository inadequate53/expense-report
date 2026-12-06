using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ExpenseReport.Api.Tests;

/// <summary>Экран проверки: строка расхода, подтверждение, поворот и картинки страниц.</summary>
public sealed class ReviewApiTests(RecognitionApiFactory factory) : IClassFixture<RecognitionApiFactory>
{
    private const string Office = "01_Обеспечение/Канцелярия";

    [Fact]
    public async Task Line_IsPrefilled_EditedAndConfirmed()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, periodId, ($"{Office}/чек.pdf", TestData.Pdf("sum=123450 date=2026-07-15 id=line")));
        await WaitForRecognitionAsync(client, periodId);
        var document = (await TestData.DocumentsAsync(client, periodId)).Single();
        var id = document.GetProperty("id").GetGuid();

        var line = document.GetProperty("line");
        Assert.Equal("2026-07-15", line.GetProperty("date").GetString());
        Assert.Equal(123450, line.GetProperty("amountKopecks").GetInt64());
        Assert.Equal("ООО \"Канцлер\"", line.GetProperty("details").GetString());
        Assert.Equal("new", line.GetProperty("status").GetString());
        Assert.Empty(line.GetProperty("editedFields").EnumerateArray());

        var edited = await PutLineAsync(client, id, Line(amount: 100000, comment: "  бумага для принтера "));
        line = edited.GetProperty("line");
        Assert.Equal(100000, line.GetProperty("amountKopecks").GetInt64());
        Assert.Equal("бумага для принтера", line.GetProperty("comment").GetString());
        Assert.Equal(["amountKopecks"], line.GetProperty("editedFields").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(123450, line.GetProperty("suggested").GetProperty("amountKopecks").GetInt64());
        Assert.Equal("new", line.GetProperty("status").GetString());

        var confirmed = await PutLineAsync(client, id, Line(amount: 100000, confirm: true));
        Assert.Equal("confirmed", confirmed.GetProperty("line").GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, confirmed.GetProperty("line").GetProperty("confirmedAt").ValueKind);

        var review = (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("review");
        Assert.Equal(1, review.GetProperty("lineCount").GetInt32());
        Assert.Equal(1, review.GetProperty("confirmedCount").GetInt32());
        Assert.Equal(100000, review.GetProperty("confirmedAmountKopecks").GetInt64());

        var listItem = (await client.GetFromJsonAsync<JsonElement>(new Uri("/api/periods", UriKind.Relative)))
            .EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == periodId);
        Assert.Equal(1, listItem.GetProperty("lineCount").GetInt32());
        Assert.Equal(1, listItem.GetProperty("confirmedCount").GetInt32());

        var unconfirmed = await PutLineAsync(client, id, Line(amount: 100000, confirm: false));
        Assert.Equal("new", unconfirmed.GetProperty("line").GetProperty("status").GetString());
    }

    [Fact]
    public async Task IncompleteOrInvalidLine_Returns400ByField()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, periodId, ($"{Office}/битый.pdf", TestData.Pdf("broken id=invalid")));
        await WaitForRecognitionAsync(client, periodId);
        var id = (await TestData.DocumentsAsync(client, periodId)).Single().GetProperty("id").GetGuid();

        var incomplete = await PutLineErrorsAsync(client, id, Line(date: null, amount: null, details: null, confirm: true));
        Assert.True(incomplete.TryGetProperty("date", out _));
        Assert.True(incomplete.TryGetProperty("amountKopecks", out _));
        Assert.True(incomplete.TryGetProperty("details", out _));

        var invalid = await PutLineErrorsAsync(
            client,
            id,
            Line(date: "1999-12-31", amount: 100_000_000_001, details: new string('x', 301), comment: new string('y', 501)));
        Assert.True(invalid.TryGetProperty("date", out _));
        Assert.True(invalid.TryGetProperty("amountKopecks", out _));
        Assert.True(invalid.TryGetProperty("details", out _));
        Assert.True(invalid.TryGetProperty("comment", out _));

        var noSubcategory = await PutLineErrorsAsync(client, id, Line(subcategory: null, confirm: true));
        Assert.True(noSubcategory.TryGetProperty("subcategoryCode", out _));

        var filledByHand = await PutLineAsync(client, id, Line(amount: 50000, details: "Канцтовары", confirm: true));
        Assert.Equal("confirmed", filledByHand.GetProperty("line").GetProperty("status").GetString());
    }

    [Fact]
    public async Task ConfirmConfident_SkipsDoubtfulRefundsOutOfPeriodAndUnclassified()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(
            client,
            periodId,
            ($"{Office}/уверенный.pdf", TestData.Pdf("sum=10000 date=2026-07-10 id=auto")),
            ($"{Office}/возврат.pdf", TestData.Pdf("sum=2000 date=2026-07-11 return id=auto")),
            ($"{Office}/без-даты.pdf", TestData.Pdf("sum=3000 id=auto")),
            ($"{Office}/август.pdf", TestData.Pdf("sum=4000 date=2026-08-02 id=auto")),
            ("Разное/без-категории.pdf", TestData.Pdf("sum=5000 date=2026-07-12 id=auto")));
        var recognition = await WaitForRecognitionAsync(client, periodId);
        Assert.Equal(3, recognition.GetProperty("needsReviewCount").GetInt32());

        var review = (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("review");
        Assert.Equal(5, review.GetProperty("lineCount").GetInt32());
        Assert.Equal(1, review.GetProperty("autoConfirmableCount").GetInt32());
        Assert.Equal(1, review.GetProperty("outOfPeriodCount").GetInt32());

        using var response = await client.PostAsync(new Uri($"/api/periods/{periodId}/confirm", UriKind.Relative), null);
        response.EnsureSuccessStatusCode();
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("confirmed").GetInt32());

        var documents = await TestData.DocumentsAsync(client, periodId);
        Assert.Equal(
            ["уверенный.pdf"],
            documents.Where(d => d.GetProperty("line").GetProperty("status").GetString() == "confirmed")
                .Select(d => d.GetProperty("fileName").GetString()));
        review = (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("review");
        Assert.Equal(0, review.GetProperty("autoConfirmableCount").GetInt32());
        Assert.Equal(10000, review.GetProperty("confirmedAmountKopecks").GetInt64());
    }

    [Fact]
    public async Task Restart_KeepsConfirmedLines_SingleRestartUnconfirms()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(
            client,
            periodId,
            ($"{Office}/первый.pdf", TestData.Pdf("sum=11100 date=2026-07-05 id=restart")),
            ($"{Office}/второй.pdf", TestData.Pdf("sum=22200 date=2026-07-06 id=restart")));
        await WaitForRecognitionAsync(client, periodId);
        var first = (await TestData.DocumentsAsync(client, periodId)).Single(d => d.GetProperty("fileName").GetString() == "первый.pdf");
        var id = first.GetProperty("id").GetGuid();
        await PutLineAsync(client, id, Line(date: "2026-07-05", amount: 11000, details: "Канцлер", confirm: true));

        using var restart = await client.PostAsJsonAsync(new Uri($"/api/periods/{periodId}/recognize", UriKind.Relative), new { });
        Assert.Equal(HttpStatusCode.Accepted, restart.StatusCode);
        Assert.Equal(1, (await restart.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("queued").GetInt32());
        await WaitForRecognitionAsync(client, periodId);

        using var single = await client.PostAsync(new Uri($"/api/documents/{id}/recognize", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Accepted, single.StatusCode);
        await WaitForRecognitionAsync(client, periodId);

        var line = (await TestData.DocumentsAsync(client, periodId)).Single(d => d.GetProperty("id").GetGuid() == id).GetProperty("line");
        Assert.Equal("new", line.GetProperty("status").GetString());
        Assert.Equal(11000, line.GetProperty("amountKopecks").GetInt64());
        Assert.Equal("Канцлер", line.GetProperty("details").GetString());
        Assert.Equal(["amountKopecks", "details"], line.GetProperty("editedFields").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task Pages_AreRenderedOnceAndCached()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(
            client,
            periodId,
            ($"{Office}/фото.png", TestData.Png("sum=7000 date=2026-07-07 id=pages")),
            ($"{Office}/битый.pdf", TestData.Pdf("broken id=pages")));
        await WaitForRecognitionAsync(client, periodId);
        var documents = await TestData.DocumentsAsync(client, periodId);
        var photo = documents.Single(d => d.GetProperty("fileName").GetString() == "фото.png").GetProperty("id").GetGuid();
        var broken = documents.Single(d => d.GetProperty("fileName").GetString() == "битый.pdf").GetProperty("id").GetGuid();
        var before = factory.DocEngine.RenderCalls;

        using (var page = await client.GetAsync(PageUri(photo, "?width=700&rotation=90")))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Equal("image/png", page.Content.Headers.ContentType?.MediaType);
            Assert.Contains("immutable", page.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
            Assert.Equal(FakeDocEngine.Pixel, await page.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal(new Application.DocEngine.RenderRequest(1, 800, 90), factory.DocEngine.LastRender);
        using (var cached = await client.GetAsync(PageUri(photo, "?width=800&rotation=90")))
        {
            Assert.Equal(HttpStatusCode.OK, cached.StatusCode);
        }

        Assert.Equal(before + 1, factory.DocEngine.RenderCalls);

        using (var current = await client.GetAsync(PageUri(photo, "?width=480")))
        {
            Assert.Equal(HttpStatusCode.OK, current.StatusCode);
            Assert.True(current.Headers.CacheControl?.NoCache);
        }

        Assert.Equal(new Application.DocEngine.RenderRequest(1, 480, 0), factory.DocEngine.LastRender);

        using var missingPage = await client.GetAsync(PageUri(photo, string.Empty, page: 2));
        Assert.Equal(HttpStatusCode.NotFound, missingPage.StatusCode);
        using var badRotation = await client.GetAsync(PageUri(photo, "?rotation=45"));
        Assert.Equal(HttpStatusCode.BadRequest, badRotation.StatusCode);
        using var unreadable = await client.GetAsync(PageUri(broken, string.Empty));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unreadable.StatusCode);

        var previews = Path.Combine(factory.DataRoot, "cache", "previews");
        var sha = documents.Single(d => d.GetProperty("id").GetGuid() == photo).GetProperty("sha256").GetString()!;
        Assert.NotEmpty(Directory.GetFiles(previews, $"{sha}*", SearchOption.AllDirectories));
        using var deleted = await client.DeleteAsync(new Uri($"/api/documents/{photo}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(Directory.GetFiles(previews, $"{sha}*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Rotation_IsSavedAndUsedForPages()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, periodId, ($"{Office}/скан.jpg", TestData.Jpeg("sum=8000 date=2026-07-08 id=rotation")));
        await WaitForRecognitionAsync(client, periodId);
        var id = (await TestData.DocumentsAsync(client, periodId)).Single().GetProperty("id").GetGuid();

        using var rotated = await client.PutAsJsonAsync(new Uri($"/api/documents/{id}/rotation", UriKind.Relative), new { degrees = 270 });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        Assert.Equal(270, (await rotated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rotation").GetInt32());

        using (var page = await client.GetAsync(PageUri(id, "?width=1600")))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        }

        Assert.Equal(new Application.DocEngine.RenderRequest(1, 1600, 270), factory.DocEngine.LastRender);

        using var invalid = await client.PutAsJsonAsync(new Uri($"/api/documents/{id}/rotation", UriKind.Relative), new { degrees = 45 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private static Uri PageUri(Guid id, string query, int page = 1) => new($"/api/documents/{id}/pages/{page}{query}", UriKind.Relative);

    private static object Line(
        string? date = "2026-07-15",
        long? amount = 123450,
        string? details = "ООО \"Канцлер\"",
        string? comment = null,
        string? subcategory = "office.stationery",
        bool? confirm = null) =>
        new
        {
            date,
            amountKopecks = amount,
            details,
            comment,
            categoryCode = "office",
            subcategoryCode = subcategory,
            confirm,
        };

    private static async Task<JsonElement> PutLineAsync(HttpClient client, Guid id, object line)
    {
        using var response = await client.PutAsJsonAsync(new Uri($"/api/documents/{id}/line", UriKind.Relative), line);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<JsonElement> PutLineErrorsAsync(HttpClient client, Guid id, object line)
    {
        using var response = await client.PutAsJsonAsync(new Uri($"/api/documents/{id}/line", UriKind.Relative), line);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("errors").Clone();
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

/// <summary>Без DocEngine картинку страницы нарисовать нельзя: API отвечает 503, интерфейс показывает оригинал.</summary>
public sealed class PreviewWithoutDocEngineTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Page_Returns503()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, periodId, ("01_Обеспечение/Интернет/счёт.pdf", TestData.Pdf("offline")));
        var id = (await TestData.DocumentsAsync(client, periodId)).Single().GetProperty("id").GetGuid();

        using var page = await client.GetAsync(new Uri($"/api/documents/{id}/pages/1", UriKind.Relative));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, page.StatusCode);
        var problem = await page.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("Предпросмотр недоступен", problem.GetProperty("title").GetString(), StringComparison.Ordinal);
    }
}
