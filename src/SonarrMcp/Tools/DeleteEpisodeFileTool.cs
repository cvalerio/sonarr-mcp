using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for deleting episode files from disk.</summary>
[McpServerToolType]
public sealed class DeleteEpisodeFileTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _semaphore = new(10, 10);

    /// <summary>
    /// Deletes one or more episode files from disk via Sonarr's bulk delete endpoint.
    /// IDs are resolved to their file metadata before deletion so the dry run and the
    /// post-deletion report can describe what was (or would be) removed, and so the
    /// touched series are known for the optional rescan.
    /// </summary>
    [McpServerTool(Name = "sonarr_delete_episode_file")]
    [Description("Delete one or more episode files from disk. Destructive and irreversible: the files " +
                 "are removed from the filesystem, not just unlinked from Sonarr. Set confirm=true to " +
                 "actually delete; with confirm=false (default) the tool returns what it WOULD delete " +
                 "without touching anything.")]
    public async Task<string> DeleteEpisodeFileAsync(
        [Description("JSON array of Sonarr episode file IDs, e.g. [9141, 9142]. Max 200 per call.")] string episodeFileIdsJson,
        [Description("Must be true to perform the deletion. Default false = dry run.")] bool confirm = false,
        [Description("If true, queue a RescanSeries command for every series touched by the deletion. Default true.")] bool rescanAfter = true,
        CancellationToken cancellationToken = default)
    {
        List<int>? ids;
        try
        {
            ids = JsonSerializer.Deserialize(episodeFileIdsJson, SonarrJsonContext.Default.ListInt32);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_delete_episode_file", $"Invalid JSON: {ex.Message}");
        }

        if (ids is null || ids.Count == 0)
            return ToolHelpers.ErrorJson("sonarr_delete_episode_file", "episodeFileIdsJson must contain at least one episode file ID.");

        if (ids.Count > 200)
            return ToolHelpers.ErrorJson("sonarr_delete_episode_file", $"Too many episode file IDs: max 200 per call, got {ids.Count}.");

        var (resolved, notFound) = await ResolveFilesAsync(ids, cancellationToken);

        if (!confirm)
        {
            var wouldDelete = resolved.Select(ToDeleteInfo).ToList();
            return ToolHelpers.ToJson(new DeleteEpisodeFileResult(
                DryRun: true,
                WouldDelete: wouldDelete,
                DeletedIds: null,
                NotFound: notFound,
                TotalBytes: resolved.Sum(f => f.Size),
                DeletedBytes: null,
                Failed: null,
                RescannedSeriesIds: null,
                Error: null,
                Message: "Dry run: no files deleted. Call again with confirm=true to proceed."));
        }

        if (resolved.Count == 0)
        {
            return ToolHelpers.ToJson(new DeleteEpisodeFileResult(
                DryRun: false, WouldDelete: null, DeletedIds: [], NotFound: notFound,
                TotalBytes: null, DeletedBytes: 0, Failed: null, RescannedSeriesIds: null, Error: null,
                Message: "No matching episode files found; nothing to delete."));
        }

        var deleteResult = await sonarr.DeleteEpisodeFilesAsync(resolved.Select(f => f.Id), cancellationToken);
        if (!deleteResult.IsSuccess)
        {
            return ToolHelpers.ToJson(new DeleteEpisodeFileResult(
                DryRun: false, WouldDelete: null, DeletedIds: [], NotFound: notFound,
                TotalBytes: null, DeletedBytes: 0, Failed: resolved.Select(f => f.Id).ToList(),
                RescannedSeriesIds: null, Error: deleteResult.Error, Message: null));
        }

        List<int>? rescanned = null;
        if (rescanAfter)
        {
            var seriesIds = resolved.Select(f => f.SeriesId).Distinct().ToList();
            rescanned = await RescanSeriesAsync(seriesIds, cancellationToken);
        }

        return ToolHelpers.ToJson(new DeleteEpisodeFileResult(
            DryRun: false,
            WouldDelete: null,
            DeletedIds: resolved.Select(f => f.Id).ToList(),
            NotFound: notFound,
            TotalBytes: null,
            DeletedBytes: resolved.Sum(f => f.Size),
            Failed: null,
            RescannedSeriesIds: rescanned,
            Error: null,
            Message: null));
    }

    private async Task<(List<SonarrEpisodeFile> Resolved, List<int> NotFound)> ResolveFilesAsync(
        List<int> ids, CancellationToken cancellationToken)
    {
        var tasks = ids.Select(async id =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var result = await sonarr.GetEpisodeFileAsync(id, cancellationToken);
                return (id, file: result.IsSuccess ? result.Value : null);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var resolved = new List<SonarrEpisodeFile>();
        var notFound = new List<int>();
        foreach (var (id, file) in await Task.WhenAll(tasks))
        {
            if (file is null) notFound.Add(id);
            else resolved.Add(file);
        }
        return (resolved, notFound);
    }

    private async Task<List<int>> RescanSeriesAsync(List<int> seriesIds, CancellationToken cancellationToken)
    {
        var tasks = seriesIds.Select(async seriesId =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var args = JsonSerializer.SerializeToElement(new { seriesId });
                var result = await sonarr.SendCommandAsync("RescanSeries", args, cancellationToken);
                return (seriesId, ok: result.IsSuccess);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return results.Where(r => r.ok).Select(r => r.seriesId).ToList();
    }

    private static EpisodeFileDeleteInfo ToDeleteInfo(SonarrEpisodeFile f) => new(
        Id: f.Id,
        SeriesId: f.SeriesId,
        SeasonNumber: f.SeasonNumber,
        RelativePath: f.RelativePath,
        Size: f.Size,
        Quality: f.Quality?.Quality?.Name);
}
