using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for toggling season-level monitoring on a series.</summary>
[McpServerToolType]
public sealed class UpdateSeasonMonitoringTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Toggles the monitored flag on one or more seasons of a series. Sonarr has no dedicated
    /// per-season endpoint for this — it requires fetching the full series, mutating the matching
    /// entries in its seasons array, and PUTting the whole series resource back.
    /// </summary>
    [McpServerTool(Name = "sonarr_update_season_monitoring")]
    [Description("Set monitored=true/false for one or more seasons of a series. Accepts a JSON array of {seasonNumber, monitored} updates.")]
    public async Task<string> UpdateSeasonMonitoringAsync(
        [Description("The Sonarr-assigned numeric ID of the series.")] int seriesId,
        [Description("JSON array of season updates. Each element has: seasonNumber (int, required), monitored (bool, required).")] string updatesJson,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_update_season_monitoring", "seriesId must be a positive integer.");

        List<UpdateSeasonMonitoringRequest>? requests;
        try
        {
            requests = JsonSerializer.Deserialize(updatesJson, SonarrJsonContext.Default.ListUpdateSeasonMonitoringRequest);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_update_season_monitoring", $"Invalid JSON: {ex.Message}");
        }

        if (requests is null || requests.Count == 0)
            return ToolHelpers.ToJson(new List<UpdateSeasonMonitoringResult>());

        var getResult = await sonarr.GetSeriesAsync(seriesId, cancellationToken);
        if (!getResult.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_update_season_monitoring", getResult.Error!);

        var current = getResult.Value!;
        var seasons = current.Seasons ?? [];
        var seasonNumbers = seasons.Select(s => s.SeasonNumber).ToHashSet();

        var results = new List<UpdateSeasonMonitoringResult>();
        var mutated = new List<SonarrSeason>(seasons);

        foreach (var req in requests)
        {
            if (!seasonNumbers.Contains(req.SeasonNumber))
            {
                results.Add(new UpdateSeasonMonitoringResult(req.SeasonNumber, false, $"Season {req.SeasonNumber} not found on series {seriesId}."));
                continue;
            }

            var index = mutated.FindIndex(s => s.SeasonNumber == req.SeasonNumber);
            mutated[index] = mutated[index] with { Monitored = req.Monitored };
            results.Add(new UpdateSeasonMonitoringResult(req.SeasonNumber, true, null));
        }

        var updated = current with { Seasons = mutated };
        var putResult = await sonarr.UpdateSeriesAsync(seriesId, updated, cancellationToken);
        if (!putResult.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_update_season_monitoring", putResult.Error!);

        return ToolHelpers.ToJson(results);
    }
}
