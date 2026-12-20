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

    /// <summary>Number of times a deleted file is re-read before giving up on confirming it is gone.</summary>
    private const int VerifyAttempts = 6;

    /// <summary>Delay between deletion-verification rounds.</summary>
    private const int VerifyDelayMs = 400;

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
                 "without touching anything. deletedIds/deletedBytes report only what Sonarr confirmed " +
                 "gone on re-read, not what was requested.")]
    public async Task<string> DeleteEpisodeFileAsync(
        [Description("JSON array of Sonarr episode file IDs, e.g. [9141, 9142]. Max 200 per call.")] string episodeFileIdsJson,
        [Description("Must be true to perform the deletion. Default false = dry run.")] bool confirm = false,
        [Description("If true, queue a RescanSeries command for every series touched by the deletion, once " +
                     "every file is confirmed gone. Default false: rescanning too early makes Sonarr " +
                     "re-import the files it is still finishing deleting.")] bool rescanAfter = false,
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

        // A 2xx on the bulk delete only means Sonarr accepted the request. Re-read each file until it
        // is really gone: that gives the byte total actually freed rather than the one intended, and it
        // is what makes the rescan below safe to queue.
        var (gone, stillPresent, unverified) = await VerifyDeletedAsync(resolved.Select(f => f.Id).ToList(), cancellationToken);
        var deletedBytes = resolved.Where(f => gone.Contains(f.Id)).Sum(f => f.Size);
        var unconfirmed = stillPresent.Count + unverified.Count;

        List<int>? rescanned = null;
        string? message = null;
        if (rescanAfter)
        {
            if (unconfirmed == 0)
            {
                var seriesIds = resolved.Where(f => gone.Contains(f.Id)).Select(f => f.SeriesId).Distinct().ToList();
                rescanned = await RescanSeriesAsync(seriesIds, cancellationToken);
            }
            else
            {
                message = $"Rescan skipped: {unconfirmed} file(s) were still present after the delete; " +
                          "rescanning now risks re-importing them. Re-check, then rescan manually with sonarr_command.";
            }
        }

        return ToolHelpers.ToJson(new DeleteEpisodeFileResult(
            DryRun: false,
            WouldDelete: null,
            DeletedIds: gone,
            NotFound: notFound,
            TotalBytes: null,
            DeletedBytes: deletedBytes,
            Failed: stillPresent.Count > 0 ? stillPresent : null,
            RescannedSeriesIds: rescanned,
            Error: null,
            Message: message,
            Unverified: unverified.Count > 0 ? unverified : null));
    }

    /// <summary>
    /// Polls Sonarr until every deleted file 404s, or the attempts run out. Returns the IDs confirmed
    /// gone, those still present, and those Sonarr could not be asked about (transport/server errors,
    /// which must not be mistaken for a successful deletion).
    /// </summary>
    private async Task<(List<int> Gone, List<int> StillPresent, List<int> Unverified)> VerifyDeletedAsync(
        List<int> ids, CancellationToken cancellationToken)
    {
        var gone = new List<int>();
        var pending = ids;
        var errored = new HashSet<int>();

        for (var attempt = 0; attempt < VerifyAttempts && pending.Count > 0; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(VerifyDelayMs, cancellationToken);

            var checks = await Task.WhenAll(pending.Select(async id =>
            {
                await _semaphore.WaitAsync(cancellationToken);
                try
                {
                    var result = await sonarr.EpisodeFileExistsAsync(id, cancellationToken);
                    return (id, exists: result.Value, failed: !result.IsSuccess);
                }
                finally
                {
                    _semaphore.Release();
                }
            }));

            var next = new List<int>();
            foreach (var (id, exists, failed) in checks)
            {
                if (failed) { errored.Add(id); next.Add(id); }
                else if (exists) { errored.Remove(id); next.Add(id); }
                else { errored.Remove(id); gone.Add(id); }
            }
            pending = next;
        }

        // Report in the order the caller asked, not the order the rounds happened to confirm.
        var confirmed = gone.ToHashSet();
        return (ids.Where(confirmed.Contains).ToList(),
                pending.Where(id => !errored.Contains(id)).ToList(),
                pending.Where(errored.Contains).ToList());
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
