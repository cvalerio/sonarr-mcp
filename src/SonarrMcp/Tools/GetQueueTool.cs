using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for inspecting the Sonarr download queue.</summary>
[McpServerToolType]
public sealed class GetQueueTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Returns the current Sonarr download queue including active downloads and pending items.
    /// </summary>
    [McpServerTool(Name = "sonarr_get_queue")]
    [Description("Get current download queue (active downloads and pending items).")]
    public async Task<string> GetQueueAsync(
        [Description("Whether to include series details in each queue record (default: true).")] bool includeSeries = true,
        CancellationToken cancellationToken = default)
    {
        var result = await sonarr.GetQueueAsync(includeSeries, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_queue", result.Error!);

        var records = result.Value?.Records ?? [];

        var items = records.Select(r => new QueueItem(
            SeriesId: r.SeriesId,
            EpisodeId: r.EpisodeId,
            SeasonNumber: r.SeasonNumber ?? r.Episode?.SeasonNumber,
            EpisodeNumber: r.Episode?.EpisodeNumber,
            Title: r.Series?.Title ?? r.Title,
            Status: r.Status,
            Timeleft: r.Timeleft,
            Size: r.Size,
            Sizeleft: r.Sizeleft,
            Protocol: r.Protocol,
            DownloadClient: r.DownloadClient,
            ErrorMessage: r.ErrorMessage)).ToList();

        return ToolHelpers.ToJson(items);
    }
}
