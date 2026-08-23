using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving Sonarr system status and health checks.</summary>
[McpServerToolType]
public sealed class GetSystemStatusTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Returns Sonarr system information (version, OS, Docker flag) and any active health check warnings.
    /// </summary>
    [McpServerTool(Name = "sonarr_get_system_status")]
    [Description("Get Sonarr system status, version, and health checks.")]
    public async Task<string> GetSystemStatusAsync(CancellationToken cancellationToken = default)
    {
        var statusTask = sonarr.GetSystemStatusAsync(cancellationToken);
        var healthTask = sonarr.GetHealthAsync(cancellationToken);

        await Task.WhenAll(statusTask, healthTask).ConfigureAwait(false);

        if (!statusTask.Result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_system_status", statusTask.Result.Error!);

        var status = statusTask.Result.Value!;
        var health = healthTask.Result.IsSuccess ? healthTask.Result.Value : null;

        var response = new SystemStatusResponse(
            Version: status.Version,
            BuildTime: status.BuildTime,
            IsDocker: status.IsDocker,
            AppData: status.AppData,
            OsName: status.OsName,
            RuntimeVersion: status.RuntimeVersion,
            Health: health);

        return ToolHelpers.ToJson(response);
    }
}
