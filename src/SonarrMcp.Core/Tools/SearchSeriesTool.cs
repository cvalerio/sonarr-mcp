using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for searching series via Sonarr's TVDB integration.</summary>
[McpServerToolType]
public sealed class SearchSeriesTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _searchSemaphore = new(10, 10);

    /// <summary>
    /// Searches for series by title via Sonarr (which queries TheTVDB).
    /// Returns both series already in the library and new candidates.
    /// </summary>
    [McpServerTool(Name = "sonarr_search_series")]
    [Description("Search for series by title (searches TheTVDB via Sonarr). Returns series not yet in library and those already added.")]
    public async Task<string> SearchSeriesAsync(
        [Description("Series title to search for.")] string query,
        [Description("Maximum number of results to return (1-20, default 5).")] int limit = 5,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return ToolHelpers.ErrorJson("sonarr_search_series", "query must not be empty.");

        if (limit < 1 || limit > 20)
            return ToolHelpers.ErrorJson("sonarr_search_series", "limit must be between 1 and 20.");

        var (items, error) = await ExecuteSearchAsync(query, limit, cancellationToken);
        return error is not null
            ? ToolHelpers.ErrorJson("sonarr_search_series", error)
            : ToolHelpers.ToJson(items);
    }

    /// <summary>Search for multiple series in parallel.</summary>
    [McpServerTool(Name = "sonarr_multi_search_series")]
    [Description("Search for multiple series in parallel. Use instead of calling sonarr_search_series repeatedly. Accepts a JSON array of search requests.")]
    public async Task<string> MultiSearchSeriesAsync(
        [Description("JSON array of search requests. Each element has: query (string, required) and limit (int, optional, default 5, max 20).")] string searchesJson,
        CancellationToken cancellationToken = default)
    {
        List<MultiSearchRequest>? requests;
        try
        {
            requests = JsonSerializer.Deserialize(searchesJson, SonarrJsonContext.Default.ListMultiSearchRequest);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_multi_search_series", $"Invalid JSON: {ex.Message}");
        }

        if (requests is null || requests.Count == 0)
            return ToolHelpers.ToJson(new List<MultiSearchResult>());

        if (requests.Count > 50)
            requests = requests.Take(50).ToList();

        var tasks = requests.Select(async req =>
        {
            if (string.IsNullOrWhiteSpace(req.Query))
                return new MultiSearchResult(req.Query ?? "", [], "query is empty, skipped");

            var limit = Math.Clamp(req.Limit, 1, 20);
            await _searchSemaphore.WaitAsync(cancellationToken);
            try
            {
                var (results, error) = await ExecuteSearchAsync(req.Query, limit, cancellationToken);
                return new MultiSearchResult(req.Query, results, error);
            }
            catch (Exception ex)
            {
                return new MultiSearchResult(req.Query, [], ex.Message);
            }
            finally
            {
                _searchSemaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }

    private async Task<(List<SeriesSearchResult> Results, string? Error)> ExecuteSearchAsync(
        string query, int limit, CancellationToken cancellationToken)
    {
        var result = await sonarr.LookupSeriesAsync(query, cancellationToken);
        if (!result.IsSuccess)
            return ([], result.Error!);

        var items = (result.Value ?? [])
            .Take(limit)
            .Select(r => new SeriesSearchResult(
                TvdbId: r.TvdbId,
                ImdbId: r.ImdbId,
                Title: r.Title,
                Year: r.Year,
                Overview: r.Overview,
                Genres: r.Genres,
                Network: r.Network,
                Status: r.Status,
                SeriesType: r.SeriesType,
                SeasonCount: r.Seasons?.Count ?? 0,
                InLibrary: r.Id > 0,
                Monitored: r.Monitored,
                SeriesId: r.Id > 0 ? r.Id : null))
            .ToList();

        return (items, null);
    }
}
