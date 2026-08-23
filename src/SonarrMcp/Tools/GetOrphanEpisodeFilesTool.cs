using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for finding episode files not referenced by any episode — deterministic duplicate detection.</summary>
[McpServerToolType]
public sealed class GetOrphanEpisodeFilesTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _semaphore = new(10, 10);

    /// <summary>
    /// Cross-references each series' episode files against its episodes' episodeFileId to find
    /// files no episode points to. This is exact — unlike filename parsing, it doesn't depend on
    /// release-group naming surviving a Sonarr rename.
    /// </summary>
    [McpServerTool(Name = "sonarr_get_orphan_episode_files")]
    [Description("Find episode files on disk not referenced by any episode's episodeFileId — a deterministic " +
                 "way to locate duplicate/orphaned files that doesn't rely on parsing filenames. Pass null (or " +
                 "omit) seriesIdsJson to scan the entire library.")]
    public async Task<string> GetOrphanEpisodeFilesAsync(
        [Description("JSON array of Sonarr series IDs to scan, e.g. [69, 45]. Omit or pass null to scan the whole library.")] string? seriesIdsJson = null,
        CancellationToken cancellationToken = default)
    {
        List<int>? requestedIds = null;
        if (seriesIdsJson is not null)
        {
            try
            {
                requestedIds = JsonSerializer.Deserialize(seriesIdsJson, SonarrJsonContext.Default.ListInt32);
            }
            catch (JsonException ex)
            {
                return ToolHelpers.ErrorJson("sonarr_get_orphan_episode_files", $"Invalid JSON: {ex.Message}");
            }
        }

        var libraryResult = await sonarr.GetLibraryAsync(cancellationToken);
        if (!libraryResult.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_orphan_episode_files", libraryResult.Error!);

        var library = libraryResult.Value ?? [];
        var targets = requestedIds is null
            ? library
            : library.Where(s => requestedIds.Contains(s.Id)).ToList();

        var tasks = targets.Select(async series =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var filesTask = sonarr.GetEpisodeFilesAsync(series.Id, cancellationToken);
                var episodesTask = sonarr.GetEpisodesAsync(series.Id, null, cancellationToken);
                await Task.WhenAll(filesTask, episodesTask);

                var filesResult = await filesTask;
                var episodesResult = await episodesTask;
                if (!filesResult.IsSuccess || !episodesResult.IsSuccess)
                    return ((SonarrSeries Series, List<SonarrEpisodeFile> Files, List<SonarrEpisode> Episodes)?)null;

                return (series, filesResult.Value ?? [], episodesResult.Value ?? []);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var perSeries = (await Task.WhenAll(tasks)).Where(r => r is not null).Select(r => r!.Value).ToList();

        var orphans = new List<OrphanEpisodeFileInfo>();
        var totalFiles = 0;

        foreach (var (series, files, episodes) in perSeries)
        {
            totalFiles += files.Count;

            foreach (var orphan in OrphanFileDetector.FindOrphans(files, episodes))
            {
                var linked = OrphanFileDetector.FindLinkedFileForSameEpisode(orphan, episodes, files);

                orphans.Add(new OrphanEpisodeFileInfo(
                    Id: orphan.Id,
                    SeriesId: series.Id,
                    SeriesTitle: series.Title,
                    SeasonNumber: orphan.SeasonNumber,
                    RelativePath: orphan.RelativePath,
                    Size: orphan.Size,
                    Quality: orphan.Quality?.Quality?.Name,
                    VideoCodec: orphan.MediaInfo?.VideoCodec,
                    VideoBitrate: orphan.MediaInfo?.VideoBitrate,
                    LinkedFileForSameEpisode: linked is null ? null : new LinkedFileInfo(
                        Id: linked.Id,
                        RelativePath: linked.RelativePath,
                        Size: linked.Size,
                        Quality: linked.Quality?.Quality?.Name)));
            }
        }

        return ToolHelpers.ToJson(new OrphanEpisodeFilesResult(
            SeriesScanned: perSeries.Count,
            TotalFiles: totalFiles,
            OrphanCount: orphans.Count,
            OrphanBytes: orphans.Sum(o => o.Size),
            Orphans: orphans));
    }
}
