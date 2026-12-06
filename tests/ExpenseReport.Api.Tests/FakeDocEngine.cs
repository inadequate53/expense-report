using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ExpenseReport.Application.DocEngine;
using ExpenseReport.Domain.Common;
using ExpenseReport.Domain.Documents;
using ExpenseReport.Domain.Recognition;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseReport.Api.Tests;

/// <summary>
/// DocEngine для тестов: «распознаёт» маркеры в содержимом файла.
/// «sum=123450 date=2026-07-15» — успешный чек с QR; «broken» — файл не читается;
/// «later» — DocEngine недоступен, пока не выставлен <see cref="Available"/>.
/// </summary>
public sealed partial class FakeDocEngine : IDocEngineClient
{
    private readonly ConcurrentDictionary<string, int> _calls = new();

    private volatile bool _available = true;

    /// <summary>Пока <c>false</c>, файлы с маркером «later» не принимаются — как будто DocEngine перезапускается.</summary>
    public bool Available
    {
        get => _available;
        set => _available = value;
    }

    public int CallsFor(string fileName) => _calls.GetValueOrDefault(fileName);

    public int TotalCalls => _calls.Values.Sum();

    private int _renderCalls;

    /// <summary>Сколько раз просили нарисовать страницу — чтобы проверять кэш.</summary>
    public int RenderCalls => _renderCalls;

    public RenderRequest? LastRender { get; private set; }

    /// <summary>Прозрачная картинка 1×1.</summary>
    public static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    public async Task<RenderOutcome> RenderAsync(Stream content, RenderRequest request, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(cancellationToken);
        if (text.Contains("later", StringComparison.Ordinal) && !Available)
        {
            return RenderOutcome.Unavailable("DocEngine перезапускается.");
        }

        Interlocked.Increment(ref _renderCalls);
        LastRender = request;
        return text.Contains("broken", StringComparison.Ordinal)
            ? RenderOutcome.Rejected("PDF защищён паролем.")
            : RenderOutcome.Success(Pixel, "image/png");
    }

    public Task<DocEngineHealth> GetHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new DocEngineHealth(DocEngineStatus.Running, "test", null, ["qr", "pdf_text", "ocr"]));

    public async Task<ExtractionOutcome> ExtractAsync(
        Stream content,
        string fileName,
        FileKind kind,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(cancellationToken);
        if (text.Contains("later", StringComparison.Ordinal) && !Available)
        {
            return ExtractionOutcome.Unavailable("DocEngine перезапускается.");
        }

        _calls.AddOrUpdate(fileName, 1, (_, count) => count + 1);
        if (text.Contains("broken", StringComparison.Ordinal))
        {
            return ExtractionOutcome.Rejected("PDF защищён паролем.");
        }

        var sum = SumPattern().Match(text);
        var date = DatePattern().Match(text);
        var evidence = new Dictionary<string, FieldEvidence>
        {
            [ReceiptField.Seller] = new(FieldSource.Ocr, FieldConfidence.Medium),
            [ReceiptField.SellerInn] = new(FieldSource.Ocr, FieldConfidence.Medium),
        };
        if (sum.Success)
        {
            evidence[ReceiptField.Amount] = new(FieldSource.Qr, FieldConfidence.High);
        }

        if (date.Success)
        {
            evidence[ReceiptField.Date] = new(FieldSource.Qr, FieldConfidence.High);
        }

        var isReturn = text.Contains("return", StringComparison.Ordinal);
        if (isReturn)
        {
            evidence[ReceiptField.Operation] = new(FieldSource.Qr, FieldConfidence.High);
        }

        var requisites = new ReceiptRequisites(
            date.Success ? DateOnly.ParseExact(date.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            null,
            sum.Success ? new Money(long.Parse(sum.Groups[1].Value, CultureInfo.InvariantCulture)) : null,
            "ООО \"Канцлер\"",
            "7707083893",
            null,
            null,
            null,
            isReturn ? SettlementType.IncomeReturn : null);

        return ExtractionOutcome.Success(new RecognitionResult(
            ReceiptType.FiscalReceipt,
            requisites,
            evidence,
            null,
            !sum.Success || !date.Success || isReturn,
            sum.Success ? [] : ["Не найдены: сумма."],
            1,
            $"Текст {fileName}",
            "QR + OCR fake"));
    }

    [GeneratedRegex(@"sum=(\d+)")]
    private static partial Regex SumPattern();

    [GeneratedRegex(@"date=(\d{4}-\d{2}-\d{2})")]
    private static partial Regex DatePattern();
}

/// <summary>Приложение с «запущенным» DocEngine и фоновым распознаванием через <see cref="FakeDocEngine"/>.</summary>
public sealed class RecognitionApiFactory : ApiFactory
{
    public FakeDocEngine DocEngine { get; } = new();

    protected override void ConfigureTest(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseSetting("DocEngine:Mode", "External");
        builder.UseSetting("DocEngine:Url", "http://127.0.0.1:9/");
    }

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IDocEngineClient>(DocEngine);
}
