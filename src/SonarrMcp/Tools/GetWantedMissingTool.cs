using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving monitored episodes that have no downloaded file.</summary>
[McpServerToolType]
public sealed class GetWantedMissingTool(ISonarrClient sonarr)
{
    /// <summary>Returns all monitored episodes in the library that have no downloaded file.</summary>
    [McpServerTool(Name = "sonarr_get_wanted_missing")]
    [Description("Returns all monitored episodes in the Sonarr library that are missing (aired but no file downloaded). Returns seriesId, seasonNumber, episodeNumber, and air date for each.")]
    public async Task<string> GetWantedMissingAsync(CancellationToken cancellationToken = default)
    {
        var result = await sonarr.GetWantedMissingAsync(cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_wanted_missing", result.Error!);

        var episodes = result.Value ?? [];
        var mapped = episodes.Select(e => new WantedMissingEpisode(
            SeriesId: e.SeriesId,
            SeriesTitle: e.Series?.Title,
            SeasonNumber: e.SeasonNumber,
            EpisodeNumber: e.EpisodeNumber,
            EpisodeTitle: e.Title,
            AirDate: e.AirDate,
            Monitored: e.Monitored)).ToList();

        return ToolHelpers.ToJson(mapped);
    }
}
