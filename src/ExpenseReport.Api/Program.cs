using System.Text.Json;
using System.Text.Json.Serialization;
using ExpenseReport.Api.Endpoints;
using ExpenseReport.Api.Errors;
using ExpenseReport.Api.Security;
using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.Import;
using ExpenseReport.Application.Status;
using ExpenseReport.Infrastructure;
using ExpenseReport.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<SystemStatusService>();

// Архив с чеками за месяц может весить сотни мегабайт: лимит формы берём из настроек импорта.
builder.Services.AddOptions<FormOptions>()
    .Configure<IOptions<ImportOptions>>((form, import) => form.MultipartBodyLengthLimit = import.Value.MaxUploadBytes);

var app = builder.Build();

// Справочник категорий проверяем сразу: с ошибкой в catalog.json приложение не должно стартовать.
app.Services.GetRequiredService<ICatalogProvider>().GetCatalog();
await app.Services.InitializeStorageAsync();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Собранный интерфейс (src/web → wwwroot) отдаётся с того же адреса, что и API.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseClientHeaderCheck();

var api = app.MapGroup("/api");
api.MapSystemEndpoints();
api.MapCatalogEndpoints();
api.MapPeriodEndpoints();
api.MapDocumentEndpoints();

app.MapFallback("/api/{**path}", () => Results.Problem(
    statusCode: StatusCodes.Status404NotFound,
    title: "Метод API не найден."));
app.MapFallbackToFile("index.html");

await app.RunAsync();

/// <summary>Точка входа; объявлена публичной для интеграционных тестов.</summary>
public partial class Program;
