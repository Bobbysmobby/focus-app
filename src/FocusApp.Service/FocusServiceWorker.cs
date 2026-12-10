using FocusApp.Core.Policy;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FocusApp.Service;

/// <summary>
/// Placeholder for later stages. Stage 1 colour control lives in the per-user agent.
/// This process will later own protected config, app blocking, sessions, and the 24-hour unlock.
/// </summary>
public sealed class FocusServiceWorker : BackgroundService
{
    private readonly ILogger<FocusServiceWorker> _logger;

    public FocusServiceWorker(ILogger<FocusServiceWorker> logger) => _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Focus service skeleton is running. Stage 1 does not block apps or sites. Policy schema version {Version}.",
            PolicyDocument.CurrentSchemaVersion);
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
