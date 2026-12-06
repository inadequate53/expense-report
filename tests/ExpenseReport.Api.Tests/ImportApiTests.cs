using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ExpenseReport.Api.Tests;

public sealed class ImportApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static ImportApiTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Fact]
    public async Task Upload_StoresReadOnlyOriginalsAndClassifiesByFolders()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        var pdf = TestData.Pdf("internet-july");

        var result = await TestData.UploadAsync(
            client,
            periodId,
            ("Июль/01_Обеспечение/Интернет/счёт.pdf", pdf),
            ("Июль/04_Поездки/конференции/билет.jpg", TestData.Jpeg("ticket")),
            ("Июль/такси/поездка.png", TestData.Png("taxi")));

        Assert.Equal(3, result.GetProperty("added").GetInt32());
        Assert.Equal(0, result.GetProperty("needsCategory").GetInt32());

        var documents = await TestData.DocumentsAsync(client, periodId);
        var internet = documents.Single(d => d.GetProperty("fileName").GetString() == "счёт.pdf");
        Assert.Equal("office", internet.GetProperty("categoryCode").GetString());
        Assert.Equal("office.internet", internet.GetProperty("subcategoryCode").GetString());
        Assert.Equal("folder", internet.GetProperty("classificationSource").GetString());
        Assert.Equal("pdf", internet.GetProperty("kind").GetString());
        Assert.Equal("Июль/01_Обеспечение/Интернет", internet.GetProperty("folder").GetString());

        var taxi = documents.Single(d => d.GetProperty("fileName").GetString() == "поездка.png");
        Assert.Equal("loyalty.taxi", taxi.GetProperty("subcategoryCode").GetString());
        Assert.Contains("такси", taxi.GetProperty("classificationNote").GetString(), StringComparison.Ordinal);

        var sha = internet.GetProperty("sha256").GetString()!;
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pdf)), sha);
        var original = Path.Combine(factory.DataRoot, "originals", sha[..2], sha + ".pdf");
        Assert.Equal(pdf, await File.ReadAllBytesAsync(original));
        Assert.True(File.GetAttributes(original).HasFlag(FileAttributes.ReadOnly));

        var period = await TestData.PeriodAsync(client, periodId);
        var counts = period.GetProperty("summary").GetProperty("categories").EnumerateArray()
            .ToDictionary(c => c.GetProperty("code").GetString()!, c => c.GetProperty("count").GetInt32());
        Assert.Equal(new Dictionary<string, int> { ["office"] = 1, ["loyalty"] = 1, ["tech"] = 0, ["travel"] = 1 }, counts);
    }

    [Fact]
    public async Task Upload_SkipsReuploadAndMarksDuplicates()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        var pdf = TestData.Pdf("duplicate");

        await TestData.UploadAsync(client, periodId, ("01_Обеспечение/интернет/a.pdf", pdf));
        var again = await TestData.UploadAsync(client, periodId, ("01_Обеспечение/интернет/a.pdf", pdf));
        var copy = await TestData.UploadAsync(client, periodId, ("02_Лояльность/такси/копия.pdf", pdf));

        Assert.Equal(0, again.GetProperty("added").GetInt32());
        Assert.Equal(1, again.GetProperty("alreadyImported").GetInt32());
        Assert.Equal(1, copy.GetProperty("added").GetInt32());
        Assert.Equal(1, copy.GetProperty("duplicates").GetInt32());

        var documents = await TestData.DocumentsAsync(client, periodId);
        var first = documents.Single(d => d.GetProperty("fileName").GetString() == "a.pdf");
        var second = documents.Single(d => d.GetProperty("fileName").GetString() == "копия.pdf");
        Assert.Equal(first.GetProperty("id").GetGuid(), second.GetProperty("duplicateOfId").GetGuid());
        Assert.Equal(1, (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("duplicateCount").GetInt32());

        // Удаляем оригинал: копия перестаёт быть дубликатом, файл в хранилище остаётся.
        using var deleted = await client.DeleteAsync(new Uri($"/api/documents/{first.GetProperty("id").GetGuid()}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var remaining = Assert.Single(await TestData.DocumentsAsync(client, periodId));
        Assert.Equal(JsonValueKind.Null, remaining.GetProperty("duplicateOfId").ValueKind);
        using var content = await client.GetAsync(new Uri(remaining.GetProperty("contentUrl").GetString()!, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
    }

    [Fact]
    public async Task Upload_ReportsSkippedFilesWithReasons()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);

        var result = await TestData.UploadAsync(
            client,
            periodId,
            ("Июль/заметка.txt", Encoding.UTF8.GetBytes("не чек")),
            ("Июль/пустой.pdf", []),
            ("Июль/Thumbs.db", [1, 2, 3, 4, 5]),
            ("Июль/битый.zip", Encoding.ASCII.GetBytes("это не архив")));

        Assert.Equal(0, result.GetProperty("added").GetInt32());
        Assert.Equal(1, result.GetProperty("ignoredSystemFiles").GetInt32());
        var skipped = result.GetProperty("skipped").EnumerateArray()
            .ToDictionary(s => s.GetProperty("path").GetString()!, s => s.GetProperty("reason").GetString()!);
        Assert.Contains("Формат не поддерживается", skipped["Июль/заметка.txt"], StringComparison.Ordinal);
        Assert.Equal("Пустой файл.", skipped["Июль/пустой.pdf"]);
        Assert.Contains("Архив повреждён", skipped["Июль/битый.zip"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_UnpacksWindowsZipWithRussianNames()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        var zip = TestData.Zip(
            Encoding.GetEncoding(866),
            ("Июль/01_Обеспечение/Интернет/счёт.pdf", TestData.Pdf("zip-internet")),
            ("Июль/03_Техника/подписки/облако.png", TestData.Png("zip-cloud")),
            ("Июль/Разное/непонятно.jpg", TestData.Jpeg("zip-unknown")),
            ("Июль/вложенный.zip", [0x50, 0x4B, 0x05, 0x06]),
            ("__MACOSX/Июль/._счёт.pdf", [0, 1, 2, 3]));

        var result = await TestData.UploadAsync(client, periodId, ("чеки июль.zip", zip));

        Assert.Equal(3, result.GetProperty("added").GetInt32());
        Assert.Equal(1, result.GetProperty("needsCategory").GetInt32());
        Assert.Equal(1, result.GetProperty("ignoredSystemFiles").GetInt32());
        var skipped = Assert.Single(result.GetProperty("skipped").EnumerateArray());
        Assert.Equal("чеки июль.zip/Июль/вложенный.zip", skipped.GetProperty("path").GetString());

        var documents = await TestData.DocumentsAsync(client, periodId);
        Assert.Contains(documents, d => d.GetProperty("sourcePath").GetString() == "чеки июль.zip/Июль/01_Обеспечение/Интернет/счёт.pdf"
            && d.GetProperty("subcategoryCode").GetString() == "office.internet");
        Assert.Contains(documents, d => d.GetProperty("subcategoryCode").GetString() == "tech.cloud");
    }

    [Fact]
    public async Task Upload_ReadsUtf8ZipToo()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        var zip = TestData.Zip(null, ("Поездки/проживание/отель.pdf", TestData.Pdf("utf8-zip")));

        await TestData.UploadAsync(client, periodId, ("архив.zip", zip));

        var document = Assert.Single(await TestData.DocumentsAsync(client, periodId));
        Assert.Equal("архив.zip/Поездки/проживание/отель.pdf", document.GetProperty("sourcePath").GetString());
        Assert.Equal("travel.logistics", document.GetProperty("subcategoryCode").GetString());
    }

    [Fact]
    public async Task Classify_AcceptsOnlyPairsFromCatalog()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, periodId, ("Разное/x.png", TestData.Png("manual")));
        var document = Assert.Single(await TestData.DocumentsAsync(client, periodId));
        var url = new Uri($"/api/documents/{document.GetProperty("id").GetGuid()}", UriKind.Relative);
        Assert.Equal(JsonValueKind.Null, document.GetProperty("categoryCode").ValueKind);
        Assert.Equal(1, (await TestData.PeriodAsync(client, periodId)).GetProperty("summary").GetProperty("needsCategoryCount").GetInt32());

        using var wrongPair = await client.PatchAsJsonAsync(url, new { categoryCode = "tech", subcategoryCode = "office.internet" });
        using var unknown = await client.PatchAsJsonAsync(url, new { categoryCode = "food", subcategoryCode = (string?)null });
        using var ok = await client.PatchAsJsonAsync(url, new { categoryCode = "tech", subcategoryCode = "tech.cloud" });

        Assert.Equal(HttpStatusCode.BadRequest, wrongPair.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var json = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
        Assert.Equal("manual", json.RootElement.GetProperty("classificationSource").GetString());

        var summary = (await TestData.PeriodAsync(client, periodId)).GetProperty("summary");
        Assert.Equal(0, summary.GetProperty("needsCategoryCount").GetInt32());
        Assert.Equal(1, summary.GetProperty("categories").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "tech").GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Content_ReturnsOriginalInline()
    {
        using var client = factory.CreateApiClient();
        var periodId = await TestData.CreatePeriodAsync(client);
        var pdf = TestData.Pdf("content");
        await TestData.UploadAsync(client, periodId, ("01_Обеспечение/интернет/квитанция.pdf", pdf));
        var document = Assert.Single(await TestData.DocumentsAsync(client, periodId));

        using var response = await client.GetAsync(new Uri(document.GetProperty("contentUrl").GetString()!, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("квитанция.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(pdf, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Upload_ToUnknownPeriod_Returns404()
    {
        using var client = factory.CreateApiClient();
        using var form = TestData.Form(("чек.pdf", TestData.Pdf("404")));

        using var response = await client.PostAsync(new Uri($"/api/periods/{Guid.NewGuid()}/documents", UriKind.Relative), form);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
