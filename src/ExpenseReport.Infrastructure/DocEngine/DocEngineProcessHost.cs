using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using ExpenseReport.Application.DocEngine;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ExpenseReport.Infrastructure.DocEngine;

/// <summary>
/// Запускает DocEngine (Python) как дочерний процесс, ждёт его готовности и выключает при остановке приложения.
/// DocEngine слушает только 127.0.0.1 на свободном порту и принимает запросы только с одноразовым токеном.
/// Он сам завершается, если пропал родительский процесс, поэтому «зависших» процессов не остаётся.
/// </summary>
internal sealed partial class DocEngineProcessHost(
    IOptions<DocEngineOptions> options,
    DocEngineConnection connection,
    IHttpClientFactory httpClientFactory,
    IHostEnvironment environment,
    ILogger<DocEngineProcessHost> logger) : BackgroundService
{
    private Process? _process;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        switch (settings.Mode)
        {
            case DocEngineMode.Disabled:
                connection.Update(new DocEngineState(
                    DocEngineStatus.Disabled, null, null, "Сервис обработки документов отключён в настройках."));
                return;

            case DocEngineMode.External:
                UseExternal(settings);
                return;

            default:
                await RunManagedAsync(settings, stoppingToken).ConfigureAwait(false);
                return;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        StopProcess();
    }

    public override void Dispose()
    {
        StopProcess();
        base.Dispose();
    }

    private void UseExternal(DocEngineOptions settings)
    {
        if (!Uri.TryCreate(settings.Url, UriKind.Absolute, out var url))
        {
            connection.Update(new DocEngineState(
                DocEngineStatus.Unavailable, null, null, "Для режима External не задан DocEngine:Url."));
            return;
        }

        var baseAddress = url.AbsoluteUri.EndsWith('/') ? url : new Uri(url.AbsoluteUri + "/");
        connection.Update(new DocEngineState(DocEngineStatus.Running, baseAddress, settings.Token, null));
    }

    private async Task RunManagedAsync(DocEngineOptions settings, CancellationToken stoppingToken)
    {
        var root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, settings.Root));
        var python = ResolvePython(root, settings.PythonPath);
        if (!File.Exists(python))
        {
            Fail($"Не найден Python для DocEngine: {python}. Выполните scripts/setup.ps1.");
            return;
        }

        var port = GetFreeLoopbackPort();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var baseAddress = new Uri($"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/");

        connection.Update(new DocEngineState(
            DocEngineStatus.Starting, null, null, "Сервис обработки документов запускается…"));

        var startInfo = new ProcessStartInfo(python)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
                 {
                     "-m", "docengine",
                     "--host", "127.0.0.1",
                     "--port", port.ToString(CultureInfo.InvariantCulture),
                     "--parent-pid", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["DOCENGINE_TOKEN"] = token;
        startInfo.Environment["PYTHONUNBUFFERED"] = "1";
        startInfo.Environment["PYTHONIOENCODING"] = "utf-8";

        var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => LogOutput(e.Data);
        process.ErrorDataReceived += (_, e) => LogOutput(e.Data);

        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            Fail($"Не удалось запустить DocEngine: {ex.Message}");
            return;
        }

        _process = process;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        LogStarted(logger, process.Id, port);

        try
        {
            var timeout = TimeSpan.FromSeconds(Math.Max(5, settings.StartupTimeoutSeconds));
            if (!await WaitUntilHealthyAsync(process, baseAddress, token, timeout, stoppingToken).ConfigureAwait(false))
            {
                var reason = process.HasExited
                    ? $"DocEngine завершился при запуске с кодом {process.ExitCode}."
                    : $"DocEngine не ответил за {timeout.TotalSeconds:0} с.";
                Fail(reason + " Подробности — в логе приложения.");
                StopProcess();
                return;
            }

            connection.Update(new DocEngineState(DocEngineStatus.Running, baseAddress, token, null));
            LogReady(logger, baseAddress);

            await process.WaitForExitAsync(stoppingToken).ConfigureAwait(false);
            Fail($"DocEngine неожиданно завершился с кодом {process.ExitCode}.");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Приложение останавливается: процесс выключит StopAsync.
        }
    }

    private async Task<bool> WaitUntilHealthyAsync(
        Process process,
        Uri baseAddress,
        string token,
        TimeSpan timeout,
        CancellationToken stoppingToken)
    {
        using var client = httpClientFactory.CreateClient(DocEngineClient.ProbeClientName);
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline && !process.HasExited)
        {
            try
            {
                var health = await DocEngineClient.GetHealthResponseAsync(client, baseAddress, token, stoppingToken)
                    .ConfigureAwait(false);
                if (health is { Status: "ok" })
                {
                    return true;
                }
            }
            catch (HttpRequestException)
            {
                // Ещё не слушает порт — ждём.
            }
            catch (TaskCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // Таймаут одного запроса — пробуем снова.
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken).ConfigureAwait(false);
        }

        return false;
    }

    private void Fail(string message)
    {
        connection.Update(new DocEngineState(DocEngineStatus.Unavailable, null, null, message));
        LogFailure(logger, message);
    }

    private void StopProcess()
    {
        var process = Interlocked.Exchange(ref _process, null);
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(TimeSpan.FromSeconds(5));
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс уже завершился.
        }
        finally
        {
            process.Dispose();
        }
    }

    private void LogOutput(string? line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            LogDocEngineOutput(logger, line);
        }
    }

    private static string ResolvePython(string root, string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return Path.GetFullPath(Path.Combine(root, configuredPath));
        }

        return OperatingSystem.IsWindows()
            ? Path.Combine(root, ".venv", "Scripts", "python.exe")
            : Path.Combine(root, ".venv", "bin", "python");
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "DocEngine запущен: PID {ProcessId}, порт {Port}")]
    private static partial void LogStarted(ILogger logger, int processId, int port);

    [LoggerMessage(Level = LogLevel.Information, Message = "DocEngine готов: {BaseAddress}")]
    private static partial void LogReady(ILogger logger, Uri baseAddress);

    [LoggerMessage(Level = LogLevel.Error, Message = "DocEngine недоступен: {Reason}")]
    private static partial void LogFailure(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "[docengine] {Line}")]
    private static partial void LogDocEngineOutput(ILogger logger, string line);
}
