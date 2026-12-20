using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving episode files for multiple series in parallel.</summary>
[McpServerToolType]
public sealed class MultiGetEpisodeFilesTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _semaphore = new(10, 10);

    /// <summary>Get episode files on disk for multiple series in parallel, individually or as a per-season aggregate.</summary>
    [McpServerTool(Name = "sonarr_multi_get_episode_files")]
    [Description("Get episode files on disk for multiple series in parallel by their Sonarr IDs. Use instead of " +
                 "calling sonarr_get_episode_files repeatedly, e.g. for a library-wide duplicate-file audit. " +
                 "Set summarize=true to get a compact per-season aggregate (file count, bytes, codecs, average " +
                 "bitrate, orphan count) instead of the individual file list — the only way to audit a whole " +
                 "library in one call without an enormous payload.")]
    public async Task<string> MultiGetEpisodeFilesAsync(
        [Description("JSON array of Sonarr series IDs (integers), e.g. [12, 34, 56]. Max 100 IDs per call.")] string seriesIdsJson,
        [Description("Include flattened media info per file when summarize=false. Default true.")] bool includeMediaInfo = true,
        [Description("Return a per-season aggregate instead of individual files. Default false.")] bool summarize = false,
        CancellationToken cancellationToken = default)
    {
        List<int>? ids;
        try
        {
            ids = JsonSerializer.Deserialize(seriesIdsJson, SonarrJsonContext.Default.ListInt32);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_multi_get_episode_files", $"Invalid JSON: {ex.Message}");
        }

        if (ids is null || ids.Count == 0)
            return summarize
                ? ToolHelpers.ToJson(new List<SeriesFileSummary>())
                : ToolHelpers.ToJson(new List<MultiGetEpisodeFilesResult>());

        if (ids.Count > 100)
            return ToolHelpers.ErrorJson("sonarr_multi_get_episode_files", $"Too many IDs: max 100 per call, got {ids.Count}.");

        if (summarize)
            return await SummarizeAsync(ids, cancellationToken);

        return includeMediaInfo
            ? await GetDetailedAsync(ids, cancellationToken)
            : await GetBasicAsync(ids, cancellationToken);
    }

    private async Task<string> GetBasicAsync(List<int> ids, CancellationToken cancellationToken)
    {
        var tasks = ids.Select(async id =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var result = await sonarr.GetEpisodeFilesAsync(id, cancellationToken);
                return result.IsSuccess
                    ? new MultiGetEpisodeFilesResult(id, (result.Value ?? []).Select(EpisodeFileMapper.ToBasic).ToList(), null)
                    : new MultiGetEpisodeFilesResult(id, null, result.Error);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }

    private async Task<string> GetDetailedAsync(List<int> ids, CancellationToken cancellationToken)
    {
        var tasks = ids.Select(async id =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var result = await sonarr.GetEpisodeFilesAsync(id, cancellationToken);
                return result.IsSuccess
                    ? new MultiGetEpisodeFilesDetailedResult(id, (result.Value ?? []).Select(EpisodeFileMapper.ToDetailed).ToList(), null)
                    : new MultiGetEpisodeFilesDetailedResult(id, null, result.Error);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }

    private async Task<string> SummarizeAsync(List<int> ids, CancellationToken cancellationToken)
    {
        var tasks = ids.Select(async id =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var seriesTask = sonarr.GetSeriesAsync(id, cancellationToken);
                var filesTask = sonarr.GetEpisodeFilesAsync(id, cancellationToken);
                var episodesTask = sonarr.GetEpisodesAsync(id, null, cancellationToken);
                await Task.WhenAll(seriesTask, filesTask, episodesTask);

                var seriesResult = await seriesTask;
                if (!seriesResult.IsSuccess)
                    return new SeriesFileSummary(id, null, [], seriesResult.Error);

                var filesResult = await filesTask;
                if (!filesResult.IsSuccess)
                    return new SeriesFileSummary(id, seriesResult.Value!.Title, [], filesResult.Error);

                var episodesResult = await episodesTask;
                if (!episodesResult.IsSuccess)
                    return new SeriesFileSummary(id, seriesResult.Value!.Title, [], episodesResult.Error);

                var seasons = SummarizeSeasons(seriesResult.Value!, filesResult.Value ?? [], episodesResult.Value ?? []);
                return new SeriesFileSummary(id, seriesResult.Value!.Title, seasons, null);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }

    private static List<SeasonFileSummary> SummarizeSeasons(
        SonarrSeries series, List<SonarrEpisodeFile> files, List<SonarrEpisode> episodes)
    {
        var seasons = new List<SeasonFileSummary>();

        foreach (var seasonNumber in files.Select(f => f.SeasonNumber).Distinct().OrderBy(n => n))
        {
            var seasonFiles = files.Where(f => f.SeasonNumber == seasonNumber).ToList();
            var seasonEpisodes = episodes.Where(e => e.SeasonNumber == seasonNumber).ToList();

            var codecs = new Dictionary<string, int>();
            var qualities = new Dictionary<string, int>();
            long totalBytes = 0;
            double totalDurationSeconds = 0;
            var usedNominal = false;
            var usedMediaInfo = false;

            foreach (var file in seasonFiles)
            {
                totalBytes += file.Size;

                var codec = file.MediaInfo?.VideoCodec ?? "unknown";
                codecs[codec] = codecs.GetValueOrDefault(codec) + 1;

                var quality = file.Quality?.Quality?.Name ?? "unknown";
                qualities[quality] = qualities.GetValueOrDefault(quality) + 1;

                if (RunTimeParser.TryParseSeconds(file.MediaInfo?.RunTime, out var duration))
                {
                    totalDurationSeconds += duration;
                    usedMediaInfo = true;
                }
                else
                {
                    totalDurationSeconds += series.Runtime * 60;
                    usedNominal = true;
                }
            }

            var avgBitrateMbps = totalDurationSeconds > 0
                ? totalBytes * 8.0 / totalDurationSeconds / 1_000_000.0
                : (double?)null;

            var orphanCount = OrphanFileDetector.FindOrphans(seasonFiles, seasonEpisodes).Count;

            seasons.Add(new SeasonFileSummary(
                SeasonNumber: seasonNumber,
                FileCount: seasonFiles.Count,
                TotalBytes: totalBytes,
                AvgBitrateMbps: avgBitrateMbps,
                Codecs: codecs,
                Qualities: qualities,
                OrphanCount: orphanCount,
                BitrateSource: DescribeBitrateSource(usedMediaInfo, usedNominal)));
        }

        return seasons;
    }

    /// <summary>
    /// Says where the durations behind <c>avgBitrateMbps</c> came from, so a caller can tell a measured
    /// average from one extrapolated off the series' nominal runtime. Always populated for a season with
    /// files — an absent value used to be the signature of the mm:ss parsing bug.
    /// </summary>
    private static string? DescribeBitrateSource(bool usedMediaInfo, bool usedNominal) =>
        (usedMediaInfo, usedNominal) switch
        {
            (true, true) => "mixed",
            (true, false) => "mediainfo",
            (false, true) => "nominal",
            _ => null
        };
}
