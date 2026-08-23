using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for listing a series' seasons and their monitoring/file statistics.</summary>
[McpServerToolType]
public sealed class GetSeasonsTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Returns the flattened season list (with monitoring state and episode/file statistics) for a series.
    /// There is no dedicated Sonarr endpoint for this — it is read off the series resource's seasons array.
    /// </summary>
    [McpServerTool(Name = "sonarr_get_seasons")]
    [Description("Get the season list for a series, including monitored state and episode/file statistics per season.")]
    public async Task<string> GetSeasonsAsync(
        [Description("The Sonarr-assigned numeric ID of the series.")] int seriesId,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_seasons", "seriesId must be a positive integer.");

        var result = await sonarr.GetSeriesAsync(seriesId, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_seasons", result.Error!);

        var seasons = (result.Value!.Seasons ?? [])
            .OrderBy(s => s.SeasonNumber)
            .Select(s => new SeasonInfo(
                SeasonNumber: s.SeasonNumber,
                Monitored: s.Monitored,
                EpisodeFileCount: s.Statistics?.EpisodeFileCount ?? 0,
                EpisodeCount: s.Statistics?.EpisodeCount ?? 0,
                TotalEpisodeCount: s.Statistics?.TotalEpisodeCount ?? 0,
                SizeOnDisk: s.Statistics?.SizeOnDisk ?? 0,
                PercentOfEpisodes: s.Statistics?.PercentOfEpisodes ?? 0))
            .ToList();

        return ToolHelpers.ToJson(seasons);
    }
}
