using System.Reflection;
using ExpenseReport.Application.DocEngine;

namespace ExpenseReport.Application.Status;

public sealed class SystemStatusService(IDocEngineClient docEngine)
{
    private static readonly string AppVersion =
        typeof(SystemStatusService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public async Task<SystemStatus> GetAsync(CancellationToken cancellationToken)
    {
        var docEngineHealth = await docEngine.GetHealthAsync(cancellationToken).ConfigureAwait(false);
        return new SystemStatus("ok", AppVersion, docEngineHealth);
    }
}
