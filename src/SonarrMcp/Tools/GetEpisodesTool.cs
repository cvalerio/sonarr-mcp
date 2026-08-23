using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for listing episodes of a series.</summary>
[McpServerToolType]
public sealed class GetEpisodesTool(ISonarrClient sonarr)
{
    /// <summary>Returns episodes for a series, optionally filtered to a single season.</summary>
    [McpServerTool(Name = "sonarr_get_episodes")]
    [Description("List episodes for a series, optionally filtered to a single season.")]
    public async Task<string> GetEpisodesAsync(
        [Description("The Sonarr-assigned numeric ID of the series.")] int seriesId,
        [Description("Optional season number to filter to. Omit to return all seasons.")] int? seasonNumber = null,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_episodes", "seriesId must be a positive integer.");

        var result = await sonarr.GetEpisodesAsync(seriesId, seasonNumber, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_episodes", result.Error!);

        var episodes = (result.Value ?? [])
            .OrderBy(e => e.SeasonNumber).ThenBy(e => e.EpisodeNumber)
            .Select(e => new EpisodeInfo(
                EpisodeId: e.Id,
                SeriesId: e.SeriesId,
                SeasonNumber: e.SeasonNumber,
                EpisodeNumber: e.EpisodeNumber,
                Title: e.Title,
                AirDate: e.AirDate,
                HasFile: e.HasFile,
                Monitored: e.Monitored,
                Overview: e.Overview))
            .ToList();

        return ToolHelpers.ToJson(episodes);
    }
}
