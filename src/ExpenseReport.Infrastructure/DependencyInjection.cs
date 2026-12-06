using ExpenseReport.Application.Abstractions;
using ExpenseReport.Application.DocEngine;
using ExpenseReport.Application.Documents;
using ExpenseReport.Application.Import;
using ExpenseReport.Application.Periods;
using ExpenseReport.Application.Recognition;
using ExpenseReport.Infrastructure.Catalog;
using ExpenseReport.Infrastructure.DocEngine;
using ExpenseReport.Infrastructure.Persistence;
using ExpenseReport.Infrastructure.Recognition;
using ExpenseReport.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseReport.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton(TimeProvider.System);

        services.Configure<CatalogOptions>(configuration.GetSection(CatalogOptions.SectionName));
        services.AddSingleton<ICatalogProvider, JsonCatalogProvider>();

        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<ImportOptions>(configuration.GetSection(ImportOptions.SectionName));
        services.AddSingleton<StoragePaths>();
        services.AddSingleton<IDocumentStorage, FileSystemDocumentStorage>();
        services.AddSingleton<IPreviewCache, FileSystemPreviewCache>();
        services.AddDbContext<AppDbContext>((provider, options) =>
            options.UseSqlite($"Data Source={provider.GetRequiredService<StoragePaths>().DatabaseFile}"));
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        services.AddScoped<DocumentCleanup>();
        services.AddScoped<PeriodService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<DocumentPreviewService>();
        services.AddScoped<ImportService>();

        services.Configure<DocEngineOptions>(configuration.GetSection(DocEngineOptions.SectionName));
        services.AddSingleton<DocEngineConnection>();
        services.AddHttpClient(DocEngineClient.ProbeClientName, client => client.Timeout = TimeSpan.FromSeconds(2));
        // Таймауты задаются на каждый запрос: проверка — секунды, распознавание — минуты.
        services.AddHttpClient<IDocEngineClient, DocEngineClient>(client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHostedService<DocEngineProcessHost>();

        services.Configure<RecognitionOptions>(configuration.GetSection(RecognitionOptions.SectionName));
        services.AddSingleton<RecognitionQueue>();
        services.AddSingleton<IRecognitionQueue>(provider => provider.GetRequiredService<RecognitionQueue>());
        services.AddSingleton<ContentLocks>();
        services.AddScoped<RecognitionService>();
        services.AddHostedService<RecognitionWorker>();

        return services;
    }
}
