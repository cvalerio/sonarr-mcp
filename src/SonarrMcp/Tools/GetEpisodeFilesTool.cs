using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for listing episode files on disk for a series.</summary>
[McpServerToolType]
public sealed class GetEpisodeFilesTool(ISonarrClient sonarr)
{
    /// <summary>Returns episode files on disk for a series, optionally with flattened media info.</summary>
    [McpServerTool(Name = "sonarr_get_episode_files")]
    [Description("List episode files on disk for a series, including path, size, quality, and (by default) " +
                 "flattened media info such as video codec and bitrate.")]
    public async Task<string> GetEpisodeFilesAsync(
        [Description("The Sonarr-assigned numeric ID of the series.")] int seriesId,
        [Description("Include flattened media info (videoCodec, videoBitrate, videoFps, resolution, audioCodec, audioChannels, audioLanguages, runTime) per file. Default true; set false to shrink the payload for series with many episodes.")] bool includeMediaInfo = true,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_episode_files", "seriesId must be a positive integer.");

        var result = await sonarr.GetEpisodeFilesAsync(seriesId, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_episode_files", result.Error!);

        var files = result.Value ?? [];

        return includeMediaInfo
            ? ToolHelpers.ToJson(files.Select(EpisodeFileMapper.ToDetailed).ToList())
            : ToolHelpers.ToJson(files.Select(EpisodeFileMapper.ToBasic).ToList());
    }
}
