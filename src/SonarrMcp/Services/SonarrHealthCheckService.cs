using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SonarrMcp.Services;

/// <summary>
/// Hosted service that performs a startup connectivity check against the Sonarr API.
/// Failure is non-fatal — it logs a warning and allows the MCP server to start.
/// Individual tools will surface errors when Sonarr is unreachable.
/// </summary>
public sealed class SonarrHealthCheckService : IHostedService
{
    private readonly ISonarrClient _client;
    private readonly ILogger<SonarrHealthCheckService> _logger;

    /// <summary>Initializes a new instance of <see cref="SonarrHealthCheckService"/>.</summary>
    public SonarrHealthCheckService(ISonarrClient client, ILogger<SonarrHealthCheckService> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Performing Sonarr startup health check...");
        var result = await _client.GetSystemStatusAsync(cancellationToken).ConfigureAwait(false);

        if (result.IsSuccess)
        {
            _logger.LogInformation(
                "Sonarr reachable — version {Version}, docker={IsDocker}",
                result.Value?.Version, result.Value?.IsDocker);
        }
        else
        {
            _logger.LogWarning(
                "Sonarr startup health check failed: {Error}. " +
                "The MCP server will start anyway; tools will return errors until Sonarr is reachable.",
                result.Error);
        }
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
