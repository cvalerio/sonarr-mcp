using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving episodes where the quality cutoff has not been met.</summary>
[McpServerToolType]
public sealed class GetCutoffUnmetTool(ISonarrClient sonarr)
{
    /// <summary>Returns all monitored episodes in the library where the quality cutoff has not been met.</summary>
    [McpServerTool(Name = "sonarr_get_cutoff_unmet")]
    [Description("Returns all episodes in the Sonarr library where the quality cutoff has not been met (i.e. a file exists but at lower quality than the profile cutoff). Returns seriesId, seasonNumber, episodeNumber, qualityProfileId, and current file quality for each.")]
    public async Task<string> GetCutoffUnmetAsync(CancellationToken cancellationToken = default)
    {
        var result = await sonarr.GetCutoffUnmetAsync(cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_cutoff_unmet", result.Error!);

        var episodes = result.Value ?? [];
        var mapped = episodes.Select(e => new CutoffUnmetEpisode(
            SeriesId: e.SeriesId,
            SeriesTitle: e.Series?.Title,
            SeasonNumber: e.SeasonNumber,
            EpisodeNumber: e.EpisodeNumber,
            EpisodeTitle: e.Title,
            AirDate: e.AirDate,
            QualityProfileId: e.Series?.QualityProfileId ?? 0,
            Quality: e.EpisodeFile?.Quality?.Quality?.Name,
            Resolution: e.EpisodeFile?.Quality?.Quality?.Resolution)).ToList();

        return ToolHelpers.ToJson(mapped);
    }
}
