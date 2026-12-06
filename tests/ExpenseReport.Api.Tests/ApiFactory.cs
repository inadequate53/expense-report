using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseReport.Api.Tests;

/// <summary>Приложение для тестов: без DocEngine, с отдельной временной папкой данных.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public string DataRoot { get; } = Path.Combine(Path.GetTempPath(), "expense-report-tests", Guid.NewGuid().ToString("N"));

    /// <summary>Клиент как у интерфейса: с заголовком, без которого API не принимает изменения.</summary>
    public HttpClient CreateApiClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Requested-With", "ExpenseReport");
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
        builder.UseSetting("DocEngine:Mode", "Disabled");
        builder.UseSetting("Storage:Root", DataRoot);
        ConfigureTest(builder);
        builder.ConfigureTestServices(ConfigureTestServices);
    }

    protected virtual void ConfigureTest(IWebHostBuilder builder)
    {
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || !Directory.Exists(DataRoot))
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        try
        {
            foreach (var file in Directory.EnumerateFiles(DataRoot, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(DataRoot, recursive: true);
        }
        catch (IOException)
        {
            // Временная папка останется — это не повод ронять тесты.
        }
    }
}
