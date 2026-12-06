using System.Net;
using System.Text.Json;

namespace ExpenseReport.Api.Tests;

public sealed class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_ReportsApiOkAndDisabledDocEngine()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("ok", json.RootElement.GetProperty("api").GetString());
        Assert.Equal("disabled", json.RootElement.GetProperty("docEngine").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Catalog_ReturnsFourCategoriesFromConfig()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/catalog", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var categories = json.RootElement.GetProperty("categories").EnumerateArray().ToArray();

        Assert.Equal(["office", "loyalty", "tech", "travel"], categories.Select(c => c.GetProperty("code").GetString()));
        Assert.Equal([11, 7, 2, 2], categories.Select(c => c.GetProperty("subcategories").GetArrayLength()));
        Assert.Equal("01_Обеспечение", categories[0].GetProperty("folderName").GetString());
        Assert.Equal("1. Обеспечение офисов", categories[0].GetProperty("reportName").GetString());
        Assert.Equal(["ОФ", "ЛС", "ТЕХНИКА", "ТРИП"], categories.Select(c => c.GetProperty("sheetName").GetString()));
    }

    [Fact]
    public async Task UnknownApiRoute_ReturnsProblemDetails404()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/nope", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
