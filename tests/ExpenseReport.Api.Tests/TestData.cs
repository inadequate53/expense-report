using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ExpenseReport.Api.Tests;

/// <summary>Минимальные файлы нужных форматов и помощники для запросов.</summary>
internal static class TestData
{
    public static byte[] Pdf(string marker) => Encoding.ASCII.GetBytes($"%PDF-1.4\n% {marker}\n%%EOF\n");

    public static byte[] Png(string marker) =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Encoding.UTF8.GetBytes(marker)];

    public static byte[] Jpeg(string marker) => [0xFF, 0xD8, 0xFF, 0xE0, .. Encoding.UTF8.GetBytes(marker)];

    public static MultipartFormDataContent Form(params (string Path, byte[] Content)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (path, content) in files)
        {
            form.Add(new StringContent(path), "paths");
            form.Add(new ByteArrayContent(content), "files", path.Split('/')[^1]);
        }

        return form;
    }

    /// <summary>ZIP с именами в CP866 без флага UTF-8 — так архивирует проводник Windows.</summary>
    public static byte[] Zip(Encoding? entryNameEncoding, params (string Path, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding))
        {
            foreach (var (path, content) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var entryStream = entry.Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    public static async Task<Guid> CreatePeriodAsync(HttpClient client, string title = "Июль 2026")
    {
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/periods", UriKind.Relative),
            new { title, startDate = "2026-07-01", endDate = "2026-07-31" });
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task<JsonElement> UploadAsync(HttpClient client, Guid periodId, params (string Path, byte[] Content)[] files)
    {
        using var form = Form(files);
        using var response = await client.PostAsync(new Uri($"/api/periods/{periodId}/documents", UriKind.Relative), form);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<JsonElement[]> DocumentsAsync(HttpClient client, Guid periodId)
    {
        var body = await client.GetStringAsync(new Uri($"/api/periods/{periodId}/documents", UriKind.Relative));
        return [.. JsonDocument.Parse(body).RootElement.Clone().EnumerateArray()];
    }

    public static async Task<JsonElement> PeriodAsync(HttpClient client, Guid periodId)
    {
        var body = await client.GetStringAsync(new Uri($"/api/periods/{periodId}", UriKind.Relative));
        return JsonDocument.Parse(body).RootElement.Clone();
    }
}
