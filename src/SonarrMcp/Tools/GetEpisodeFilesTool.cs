using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for listing episode files on disk for a series.</summary>
[McpServerToolType]
public sealed class GetEpisodeFilesTool(ISonarrClient sonarr)
{
    /// <summary>Returns episode files on disk for a series.</summary>
    [McpServerTool(Name = "sonarr_get_episode_files")]
    [Description("List episode files on disk for a series, including path, size, and quality.")]
    public async Task<string> GetEpisodeFilesAsync(
        [Description("The Sonarr-assigned numeric ID of the series.")] int seriesId,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_episode_files", "seriesId must be a positive integer.");

        var result = await sonarr.GetEpisodeFilesAsync(seriesId, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_episode_files", result.Error!);

        var files = (result.Value ?? [])
            .Select(f => new EpisodeFileInfo(
                Id: f.Id,
                SeriesId: f.SeriesId,
                SeasonNumber: f.SeasonNumber,
                RelativePath: f.RelativePath,
                Path: f.Path,
                Size: f.Size,
                Quality: f.Quality?.Quality?.Name))
            .ToList();

        return ToolHelpers.ToJson(files);
    }
}
