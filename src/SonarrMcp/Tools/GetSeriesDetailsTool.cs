using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving full details of a single library series.</summary>
[McpServerToolType]
public sealed class GetSeriesDetailsTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Returns full details of a specific series in the Sonarr library by its Sonarr ID, including its seasons array.
    /// </summary>
    [McpServerTool(Name = "sonarr_get_series_details")]
    [Description("Get full details of a specific series in the Sonarr library by its Sonarr ID, including its seasons array.")]
    public async Task<string> GetSeriesDetailsAsync(
        [Description("The Sonarr-assigned numeric ID of the series.")] int seriesId,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_series_details", "seriesId must be a positive integer.");

        var result = await sonarr.GetSeriesAsync(seriesId, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_series_details", result.Error!);

        return ToolHelpers.ToJson(result.Value!);
    }
}
