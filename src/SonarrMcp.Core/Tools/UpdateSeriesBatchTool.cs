using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for updating multiple series in the Sonarr library in one call.</summary>
[McpServerToolType]
public sealed class UpdateSeriesBatchTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _updateSemaphore = new(10, 10);

    /// <summary>
    /// Updates monitored status or quality profile for multiple series in parallel.
    /// </summary>
    [McpServerTool(Name = "sonarr_update_series_batch")]
    [Description("Update monitored status or quality profile for multiple series in parallel. Use instead of calling sonarr_update_series repeatedly. Accepts a JSON array of update requests.")]
    public async Task<string> UpdateSeriesBatchAsync(
        [Description("JSON array of update requests. Each element has: seriesId (int, required), monitored (bool, optional), qualityProfileId (int, optional). At least one of monitored or qualityProfileId must be set per entry.")] string updatesJson,
        CancellationToken cancellationToken = default)
    {
        List<MultiUpdateRequest>? requests;
        try
        {
            requests = JsonSerializer.Deserialize(updatesJson, SonarrJsonContext.Default.ListMultiUpdateRequest);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_update_series_batch", $"Invalid JSON: {ex.Message}");
        }

        if (requests is null || requests.Count == 0)
            return ToolHelpers.ToJson(new List<MultiUpdateResult>());

        if (requests.Count > 50)
            requests = requests.Take(50).ToList();

        var tasks = requests.Select(async req =>
        {
            if (req.SeriesId <= 0)
                return new MultiUpdateResult(req.SeriesId, false, "seriesId must be a positive integer.", null);

            if (req.Monitored is null && req.QualityProfileId is null)
                return new MultiUpdateResult(req.SeriesId, false, "At least one of monitored or qualityProfileId must be provided.", null);

            await _updateSemaphore.WaitAsync(cancellationToken);
            try
            {
                return await ExecuteUpdateAsync(req, cancellationToken);
            }
            catch (Exception ex)
            {
                return new MultiUpdateResult(req.SeriesId, false, ex.Message, null);
            }
            finally
            {
                _updateSemaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }

    private async Task<MultiUpdateResult> ExecuteUpdateAsync(MultiUpdateRequest req, CancellationToken cancellationToken)
    {
        var getResult = await sonarr.GetSeriesAsync(req.SeriesId, cancellationToken);
        if (!getResult.IsSuccess)
            return new MultiUpdateResult(req.SeriesId, false, getResult.Error!, null);

        var current = getResult.Value!;
        var updated = current with
        {
            Monitored = req.Monitored ?? current.Monitored,
            QualityProfileId = req.QualityProfileId ?? current.QualityProfileId
        };

        var putResult = await sonarr.UpdateSeriesAsync(req.SeriesId, updated, cancellationToken);
        return putResult.IsSuccess
            ? new MultiUpdateResult(req.SeriesId, true, null, putResult.Value!)
            : new MultiUpdateResult(req.SeriesId, false, putResult.Error!, null);
    }
}
