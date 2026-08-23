using SonarrMcp.Models;

namespace SonarrMcp.Tools;

/// <summary>Shared mapping from SonarrEpisodeFile to the MCP output shapes used by the episode-file tools.</summary>
internal static class EpisodeFileMapper
{
    /// <summary>Maps to the compact shape (no media info).</summary>
    internal static EpisodeFileInfo ToBasic(SonarrEpisodeFile f) => new(
        Id: f.Id,
        SeriesId: f.SeriesId,
        SeasonNumber: f.SeasonNumber,
        RelativePath: f.RelativePath,
        Path: f.Path,
        Size: f.Size,
        Quality: f.Quality?.Quality?.Name);

    /// <summary>Maps to the shape with flattened media info fields (always present, even if null).</summary>
    internal static EpisodeFileInfoDetailed ToDetailed(SonarrEpisodeFile f) => new(
        Id: f.Id,
        SeriesId: f.SeriesId,
        SeasonNumber: f.SeasonNumber,
        RelativePath: f.RelativePath,
        Path: f.Path,
        Size: f.Size,
        Quality: f.Quality?.Quality?.Name,
        VideoCodec: f.MediaInfo?.VideoCodec,
        VideoBitrate: f.MediaInfo?.VideoBitrate,
        VideoFps: f.MediaInfo?.VideoFps,
        Resolution: f.MediaInfo?.Resolution,
        AudioCodec: f.MediaInfo?.AudioCodec,
        AudioChannels: f.MediaInfo?.AudioChannels,
        AudioLanguages: f.MediaInfo?.AudioLanguages,
        RunTime: f.MediaInfo?.RunTime);
}
