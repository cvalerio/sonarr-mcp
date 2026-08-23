using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving full details of multiple library series in parallel.</summary>
[McpServerToolType]
public sealed class MultiGetSeriesDetailsTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _semaphore = new(10, 10);

    /// <summary>Get full details of multiple series in parallel by their Sonarr IDs.</summary>
    [McpServerTool(Name = "sonarr_multi_get_series_details")]
    [Description("Get full details of multiple series in parallel by their Sonarr IDs. Use instead of calling sonarr_get_series_details repeatedly.")]
    public async Task<string> MultiGetDetailsAsync(
        [Description("JSON array of Sonarr series IDs (integers), e.g. [12, 34, 56]. Max 100 IDs per call.")] string seriesIdsJson,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await ExecuteAsync(seriesIdsJson, cancellationToken);
        }
        catch (Exception ex)
        {
            var safeInput = (seriesIdsJson ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            return $"{{\"error\":\"Exception: {ex.GetType().Name}: {ex.Message.Replace("\\", "\\\\").Replace("\"", "\\\"")}\",\"input\":\"{safeInput}\"}}";
        }
    }

    private async Task<string> ExecuteAsync(string seriesIdsJson, CancellationToken cancellationToken)
    {
        List<int>? ids;
        try
        {
            ids = JsonSerializer.Deserialize(seriesIdsJson, SonarrJsonContext.Default.ListInt32);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_multi_get_series_details", $"Invalid JSON: {ex.Message}");
        }

        if (ids is null || ids.Count == 0)
            return ToolHelpers.ToJson(new List<MultiGetDetailsResult>());

        if (ids.Count > 100)
            return ToolHelpers.ErrorJson("sonarr_multi_get_series_details", "Too many IDs: max 100 per call");

        var tasks = ids.Select(async id =>
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                var result = await sonarr.GetSeriesAsync(id, cancellationToken);
                return result.IsSuccess
                    ? new MultiGetDetailsResult(id, result.Value!, null)
                    : new MultiGetDetailsResult(id, null, result.Error!);
            }
            catch (Exception ex)
            {
                return new MultiGetDetailsResult(id, null, ex.Message);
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
