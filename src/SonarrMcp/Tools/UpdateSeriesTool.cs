using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for updating series settings in the Sonarr library.</summary>
[McpServerToolType]
public sealed class UpdateSeriesTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Updates the monitored status or quality profile of a series already in the library.
    /// At least one of <paramref name="monitored"/> or <paramref name="qualityProfileId"/> must be provided.
    /// </summary>
    [McpServerTool(Name = "sonarr_update_series")]
    [Description("Update monitored status or quality profile of a series already in the library.")]
    public async Task<string> UpdateSeriesAsync(
        [Description("The Sonarr-assigned numeric ID of the series to update.")] int seriesId,
        [Description("Set to true to monitor, false to unmonitor. Omit to leave unchanged.")] bool? monitored = null,
        [Description("Quality profile ID to assign. Omit to leave unchanged.")] int? qualityProfileId = null,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_update_series", "seriesId must be a positive integer.");

        if (monitored is null && qualityProfileId is null)
            return ToolHelpers.ErrorJson("sonarr_update_series",
                "At least one of monitored or qualityProfileId must be provided.");

        // Fetch current state
        var getResult = await sonarr.GetSeriesAsync(seriesId, cancellationToken);
        if (!getResult.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_update_series", getResult.Error!);

        var current = getResult.Value!;

        // Apply mutations — records are immutable so we use `with`
        var updated = current with
        {
            Monitored = monitored ?? current.Monitored,
            QualityProfileId = qualityProfileId ?? current.QualityProfileId
        };

        var putResult = await sonarr.UpdateSeriesAsync(seriesId, updated, cancellationToken);
        if (!putResult.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_update_series", putResult.Error!);

        return ToolHelpers.ToJson(putResult.Value!);
    }
}
