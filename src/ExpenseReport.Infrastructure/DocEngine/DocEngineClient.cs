using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ExpenseReport.Application.DocEngine;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Recognition;
using ExpenseReport.Infrastructure.Recognition;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Infrastructure.DocEngine;

/// <summary>HTTP-клиент DocEngine. Каждый запрос подписывается токеном текущего подключения.</summary>
public sealed class DocEngineClient(
    HttpClient httpClient,
    DocEngineConnection connection,
    IOptions<RecognitionOptions> recognitionOptions) : IDocEngineClient
{
    public const string TokenHeader = "X-DocEngine-Token";
    public const string ProbeClientName = "DocEngineProbe";

    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Страница рисуется за доли секунды; минута — с запасом для огромного скана.</summary>
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async Task<DocEngineHealth> GetHealthAsync(CancellationToken cancellationToken)
    {
        var state = connection.Current;
        if (state.Status == DocEngineStatus.Disabled || state.BaseAddress is null)
        {
            return new DocEngineHealth(state.Status, null, state.Message);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(HealthTimeout);
        try
        {
            var response = await GetHealthResponseAsync(httpClient, state.BaseAddress, state.Token, timeout.Token)
                .ConfigureAwait(false);
            return response is { Status: "ok" }
                ? new DocEngineHealth(DocEngineStatus.Running, response.Version, MissingPackagesMessage(response.Missing), response.Capabilities ?? [])
                : new DocEngineHealth(DocEngineStatus.Unavailable, response?.Version, "DocEngine ответил с ошибкой.");
        }
        catch (HttpRequestException ex)
        {
            return new DocEngineHealth(DocEngineStatus.Unavailable, null, $"DocEngine не отвечает: {ex.Message}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new DocEngineHealth(DocEngineStatus.Unavailable, null, "DocEngine не ответил вовремя.");
        }
    }

    public async Task<ExtractionOutcome> ExtractAsync(
        Stream content,
        string fileName,
        FileKind kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var state = connection.Current;
        if (state.Status != DocEngineStatus.Running || state.BaseAddress is null)
        {
            return ExtractionOutcome.Unavailable(state.Message ?? "DocEngine не запущен.");
        }

        var query = $"v1/extract?filename={Uri.EscapeDataString(fileName)}&kind={kind.ToString().ToLowerInvariant()}";
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(state.BaseAddress, query));
        if (!string.IsNullOrEmpty(state.Token))
        {
            request.Headers.Add(TokenHeader, state.Token);
        }

        using var body = new StreamContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content = body;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(10, recognitionOptions.Value.TimeoutSeconds)));
        try
        {
            using var response = await httpClient.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.RequestEntityTooLarge)
            {
                var problem = await response.Content.ReadFromJsonAsync<ErrorResponse>(Json, timeout.Token).ConfigureAwait(false);
                return ExtractionOutcome.Rejected(problem?.Detail ?? "DocEngine не смог прочитать файл.");
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return ExtractionOutcome.Unavailable("DocEngine отклонил токен.");
            }

            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                // Например, не установлены пакеты распознавания: документ не виноват, он подождёт в очереди.
                return ExtractionOutcome.Unavailable(await ReadDetailAsync(response, timeout.Token).ConfigureAwait(false)
                    ?? "DocEngine временно недоступен.");
            }

            if (!response.IsSuccessStatusCode)
            {
                // 5xx: ошибка самого DocEngine на этом файле — не зацикливаемся на повторе.
                return ExtractionOutcome.Rejected($"Ошибка DocEngine ({(int)response.StatusCode}).");
            }

            var payload = await response.Content.ReadFromJsonAsync<ExtractResponse>(Json, timeout.Token).ConfigureAwait(false)
                ?? throw new JsonException("Пустой ответ DocEngine.");
            return ExtractionOutcome.Success(ToResult(payload));
        }
        catch (HttpRequestException ex)
        {
            return ExtractionOutcome.Unavailable($"DocEngine не отвечает: {ex.Message}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ExtractionOutcome.Rejected(
                $"Распознавание заняло больше {recognitionOptions.Value.TimeoutSeconds} с и остановлено.");
        }
        catch (JsonException ex)
        {
            return ExtractionOutcome.Rejected($"Непонятный ответ DocEngine: {ex.Message}");
        }
    }

    public async Task<RenderOutcome> RenderAsync(Stream content, RenderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(request);
        var state = connection.Current;
        if (state.Status != DocEngineStatus.Running || state.BaseAddress is null)
        {
            return RenderOutcome.Unavailable(state.Message ?? "DocEngine не запущен.");
        }

        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"v1/render?page={request.Page}&width={request.Width}&rotate={request.Rotation}");
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(state.BaseAddress, query));
        if (!string.IsNullOrEmpty(state.Token))
        {
            message.Headers.Add(TokenHeader, state.Token);
        }

        using var body = new StreamContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        message.Content = body;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RenderTimeout);
        try
        {
            using var response = await httpClient.SendAsync(message, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.RequestEntityTooLarge)
            {
                return RenderOutcome.Rejected(await ReadDetailAsync(response, timeout.Token).ConfigureAwait(false)
                    ?? "DocEngine не смог прочитать файл.");
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return RenderOutcome.Unavailable("DocEngine отклонил токен.");
            }

            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                return RenderOutcome.Unavailable(await ReadDetailAsync(response, timeout.Token).ConfigureAwait(false)
                    ?? "DocEngine временно недоступен.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return RenderOutcome.Rejected($"Ошибка DocEngine ({(int)response.StatusCode}).");
            }

            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (contentType is not ("image/png" or "image/jpeg"))
            {
                return RenderOutcome.Rejected($"DocEngine вернул неожиданный формат: {contentType ?? "без типа"}.");
            }

            var image = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            return RenderOutcome.Success(image, contentType);
        }
        catch (HttpRequestException ex)
        {
            return RenderOutcome.Unavailable($"DocEngine не отвечает: {ex.Message}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return RenderOutcome.Unavailable("DocEngine не успел подготовить страницу.");
        }
    }

    /// <summary>Текст ошибки DocEngine из поля detail; у ошибок валидации FastAPI это не строка.</summary>
    private static async Task<string?> ReadDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, cancellationToken).ConfigureAwait(false);
            return problem.ValueKind == JsonValueKind.Object
                   && problem.TryGetProperty("detail", out var detail)
                   && detail.ValueKind == JsonValueKind.String
                ? detail.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static RecognitionResult ToResult(ExtractResponse payload)
    {
        var fields = payload.Fields ?? new Dictionary<string, FieldPayload>();
        var evidence = new Dictionary<string, FieldEvidence>();

        string? Text(string name, string field)
        {
            if (!fields.TryGetValue(name, out var value) || value.Value.ValueKind == JsonValueKind.Undefined)
            {
                return null;
            }

            var text = value.Value.ValueKind == JsonValueKind.String
                ? value.Value.GetString()
                : value.Value.GetRawText();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            evidence[field] = new FieldEvidence(ParseSource(value.Source), ParseConfidence(value.Confidence));
            return text;
        }

        var date = Text("date", ReceiptField.Date) is { } d
                   && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate)
            ? parsedDate
            : (DateOnly?)null;
        var time = Text("time", ReceiptField.Time) is { } t
                   && TimeOnly.TryParseExact(t, ["HH:mm:ss", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime)
            ? parsedTime
            : (TimeOnly?)null;
        var amount = Text("total_kopecks", ReceiptField.Amount) is { } a
                     && long.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var kopecks)
            ? new Money(kopecks)
            : (Money?)null;
        var operation = Text("operation", ReceiptField.Operation) switch
        {
            "income" => SettlementType.Income,
            "income_return" => SettlementType.IncomeReturn,
            "expense" => SettlementType.Expense,
            "expense_return" => SettlementType.ExpenseReturn,
            _ => (SettlementType?)null,
        };

        var requisites = new ReceiptRequisites(
            date,
            time,
            amount,
            Text("seller", ReceiptField.Seller),
            Text("seller_inn", ReceiptField.SellerInn),
            Text("fn", ReceiptField.Fn),
            Text("fd", ReceiptField.Fd),
            Text("fp", ReceiptField.Fp),
            operation);

        // Поле, которое не удалось разобрать, не должно оставлять «висящий» источник.
        foreach (var (field, missing) in new[]
                 {
                     (ReceiptField.Date, date is null),
                     (ReceiptField.Time, time is null),
                     (ReceiptField.Amount, amount is null),
                     (ReceiptField.Operation, operation is null),
                 })
        {
            if (missing)
            {
                evidence.Remove(field);
            }
        }

        var type = payload.DocType switch
        {
            "fiscal_receipt" => ReceiptType.FiscalReceipt,
            "bank_transfer" => ReceiptType.BankTransfer,
            _ => ReceiptType.Other,
        };

        return new RecognitionResult(
            type,
            requisites,
            evidence,
            payload.FeeKopecks is > 0 ? new Money(payload.FeeKopecks.Value) : null,
            payload.NeedsReview || date is null || amount is null,
            payload.Warnings ?? [],
            payload.PageCount,
            payload.Text,
            DescribeEngine(payload.Sources));
    }

    private static string DescribeEngine(SourcesPayload? sources)
    {
        if (sources is null)
        {
            return "—";
        }

        var parts = new List<string>();
        if (sources.Qr is { Count: > 0 })
        {
            parts.Add("QR");
        }

        if (sources.PdfText)
        {
            parts.Add("текст PDF");
        }

        if (sources.Ocr is { } ocr)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"OCR {ocr.Engine} ({ocr.MeanScore:0.00})"));
        }

        if (sources.Filename)
        {
            parts.Add("имя файла");
        }

        return parts.Count == 0 ? "ничего не найдено" : string.Join(" + ", parts);
    }

    private static FieldSource ParseSource(string? source) => source switch
    {
        "qr" => FieldSource.Qr,
        "pdf_text" => FieldSource.PdfText,
        "ocr" => FieldSource.Ocr,
        _ => FieldSource.FileName,
    };

    private static FieldConfidence ParseConfidence(string? confidence) => confidence switch
    {
        "high" => FieldConfidence.High,
        "medium" => FieldConfidence.Medium,
        _ => FieldConfidence.Low,
    };

    internal static async Task<HealthResponse?> GetHealthResponseAsync(
        HttpClient client,
        Uri baseAddress,
        string? token,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseAddress, "health"));
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Add(TokenHeader, token);
        }

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<HealthResponse>(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// DocEngine запущен, но в его окружении нет пакетов распознавания: обычно после обновления проекта
    /// не запускали scripts\setup.ps1. Возвращает объяснение для экрана «Состояние системы» или <c>null</c>.
    /// </summary>
    internal static string? MissingPackagesMessage(IReadOnlyList<string>? missing) =>
        missing is { Count: > 0 }
            ? $"Не установлены компоненты распознавания: {string.Join(", ", missing)}. "
              + "Закройте приложение и выполните scripts\\setup.ps1 — документы распознаются после запуска."
            : null;

    internal sealed record HealthResponse(string Status, string? Version, IReadOnlyList<string>? Capabilities, IReadOnlyList<string>? Missing);

    internal sealed record ErrorResponse(string? Detail);

    internal sealed record FieldPayload(JsonElement Value, string? Source, string? Confidence);

    internal sealed record OcrPayload(string Engine, double MeanScore);

    internal sealed record SourcesPayload(IReadOnlyList<string>? Qr, bool PdfText, OcrPayload? Ocr, bool Filename);

    internal sealed record ExtractResponse(
        string? DocType,
        int PageCount,
        Dictionary<string, FieldPayload>? Fields,
        long? FeeKopecks,
        bool NeedsReview,
        IReadOnlyList<string>? Warnings,
        SourcesPayload? Sources,
        string? Text);
}
