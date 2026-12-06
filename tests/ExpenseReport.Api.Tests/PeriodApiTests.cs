using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ExpenseReport.Api.Tests;

public sealed class PeriodApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Create_List_Update_Delete()
    {
        using var client = factory.CreateApiClient();

        using var created = await client.PostAsJsonAsync(
            new Uri("/api/periods", UriKind.Relative),
            new { title = "Июль - август 2026", startDate = "2026-06-29", endDate = "2026-08-04" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = createdJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal($"/api/periods/{id}", created.Headers.Location?.OriginalString);
        Assert.Equal("2026-06-29", createdJson.RootElement.GetProperty("startDate").GetString());
        Assert.Equal(0, createdJson.RootElement.GetProperty("summary").GetProperty("documentCount").GetInt32());
        Assert.Equal(4, createdJson.RootElement.GetProperty("summary").GetProperty("categories").GetArrayLength());

        var list = JsonDocument.Parse(await client.GetStringAsync(new Uri("/api/periods", UriKind.Relative))).RootElement;
        Assert.Contains(list.EnumerateArray(), p => p.GetProperty("id").GetGuid() == id);

        using var updated = await client.PutAsJsonAsync(
            new Uri($"/api/periods/{id}", UriKind.Relative),
            new { title = "Июль 2026", startDate = "2026-07-01", endDate = "2026-07-31" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var updatedJson = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.Equal("Июль 2026", updatedJson.RootElement.GetProperty("title").GetString());
        Assert.Equal("Отчет_2026-07", updatedJson.RootElement.GetProperty("defaultName").GetString());

        using var deleted = await client.DeleteAsync(new Uri($"/api/periods/{id}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var missing = await client.GetAsync(new Uri($"/api/periods/{id}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Create_ReturnsFieldErrors()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/periods", UriKind.Relative),
            new { title = " ", startDate = "2026-07-31", endDate = "2026-07-01" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = json.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("title", out _));
        Assert.True(errors.TryGetProperty("endDate", out _));
    }

    [Fact]
    public async Task ChangingRequests_RequireClientHeader()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/periods", UriKind.Relative),
            new { title = "Июль 2026", startDate = "2026-07-01", endDate = "2026-07-31" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Delete_RemovesDocumentsAndOriginals()
    {
        using var client = factory.CreateApiClient();
        var id = await TestData.CreatePeriodAsync(client);
        await TestData.UploadAsync(client, id, ("01_Обеспечение/интернет/удаляемый.pdf", TestData.Pdf("period-delete")));
        var stored = Path.Combine(factory.DataRoot, "originals", (await TestData.DocumentsAsync(client, id))[0].GetProperty("sha256").GetString()![..2]);
        Assert.Single(Directory.GetFiles(stored));

        using var deleted = await client.DeleteAsync(new Uri($"/api/periods/{id}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(Directory.GetFiles(stored));
    }
}
