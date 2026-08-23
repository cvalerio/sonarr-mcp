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

    /// <summary>Get episode files on disk for multiple series in parallel by their Sonarr IDs.</summary>
    [McpServerTool(Name = "sonarr_multi_get_episode_files")]
    [Description("Get episode files on disk for multiple series in parallel by their Sonarr IDs. Use instead of " +
                 "calling sonarr_get_episode_files repeatedly, e.g. for a library-wide duplicate-file audit.")]
    public async Task<string> MultiGetEpisodeFilesAsync(
        [Description("JSON array of Sonarr series IDs (integers), e.g. [12, 34, 56]. Max 100 IDs per call.")] string seriesIdsJson,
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
            return ToolHelpers.ToJson(new List<MultiGetEpisodeFilesResult>());

        if (ids.Count > 100)
            return ToolHelpers.ErrorJson("sonarr_multi_get_episode_files", "Too many IDs: max 100 per call.");

        var tasks = ids.Select(async id =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var result = await sonarr.GetEpisodeFilesAsync(id, cancellationToken);
                if (!result.IsSuccess)
                    return new MultiGetEpisodeFilesResult(id, null, result.Error);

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

                return new MultiGetEpisodeFilesResult(id, files, null);
            }
            finally
            {
                _semaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }
}
