using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for bulk monitoring/unmonitoring episodes.</summary>
[McpServerToolType]
public sealed class MonitorEpisodesTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Bulk monitors or unmonitors a set of episodes via Sonarr's PUT /episode/monitor endpoint —
    /// the idiomatic (and only) way to change episode monitoring; there is no single-episode PUT.
    /// </summary>
    [McpServerTool(Name = "sonarr_monitor_episodes")]
    [Description("Bulk monitor or unmonitor a set of episodes by ID. Accepts a JSON array of episode IDs and a single monitored flag applied to all of them.")]
    public async Task<string> MonitorEpisodesAsync(
        [Description("JSON array of Sonarr episode IDs (integers), e.g. [1001, 1002, 1003]. Max 200 per call.")] string episodeIdsJson,
        [Description("true to monitor, false to unmonitor all listed episodes.")] bool monitored,
        CancellationToken cancellationToken = default)
    {
        List<int>? ids;
        try
        {
            ids = JsonSerializer.Deserialize(episodeIdsJson, SonarrJsonContext.Default.ListInt32);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_monitor_episodes", $"Invalid JSON: {ex.Message}");
        }

        if (ids is null || ids.Count == 0)
            return ToolHelpers.ErrorJson("sonarr_monitor_episodes", "episodeIdsJson must contain at least one episode ID.");

        if (ids.Count > 200)
            return ToolHelpers.ErrorJson("sonarr_monitor_episodes", "Too many episode IDs: max 200 per call.");

        var result = await sonarr.MonitorEpisodesAsync(ids, monitored, cancellationToken);

        return ToolHelpers.ToJson(new MonitorEpisodesResult(
            EpisodeIds: ids,
            Monitored: monitored,
            Success: result.IsSuccess,
            Error: result.IsSuccess ? null : result.Error));
    }
}
