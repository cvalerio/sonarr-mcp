using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for browsing the Sonarr series library.</summary>
[McpServerToolType]
public sealed class GetLibraryTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Returns series in the Sonarr library with optional status filtering and title search.
    /// </summary>
    [McpServerTool(Name = "sonarr_get_library")]
    [Description("Get series in the Sonarr library with optional filtering.")]
    public async Task<string> GetLibraryAsync(
        [Description("Filter: all | missing | downloaded | monitored | unmonitored (default: all).")] string filter = "all",
        [Description("Optional case-insensitive substring filter applied to series titles.")] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var allowedFilters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "all", "missing", "downloaded", "monitored", "unmonitored" };

        if (!allowedFilters.Contains(filter))
            return ToolHelpers.ErrorJson("sonarr_get_library",
                $"filter must be one of: {string.Join(", ", allowedFilters)}.");

        var result = await sonarr.GetLibraryAsync(cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_library", result.Error!);

        var series = result.Value ?? [];

        IEnumerable<SonarrSeries> filtered = filter.ToLowerInvariant() switch
        {
            "missing"     => series.Where(s => s.Monitored && (s.Statistics?.EpisodeFileCount ?? 0) < (s.Statistics?.EpisodeCount ?? 0)),
            "downloaded"  => series.Where(s => (s.Statistics?.EpisodeFileCount ?? 0) > 0),
            "monitored"   => series.Where(s => s.Monitored),
            "unmonitored" => series.Where(s => !s.Monitored),
            _             => series
        };

        if (!string.IsNullOrWhiteSpace(search))
            filtered = filtered.Where(s => s.Title.Contains(search, StringComparison.OrdinalIgnoreCase));

        var mapped = filtered.Select(s => new LibrarySeries(
            SeriesId: s.Id,
            TvdbId: s.TvdbId,
            ImdbId: s.ImdbId,
            Title: s.Title,
            Year: s.Year,
            Network: s.Network,
            Status: s.Status,
            Monitored: s.Monitored,
            SeasonCount: s.Seasons?.Count ?? 0,
            EpisodeFileCount: s.Statistics?.EpisodeFileCount ?? 0,
            EpisodeCount: s.Statistics?.EpisodeCount ?? 0,
            SizeOnDisk: s.Statistics?.SizeOnDisk ?? 0,
            Path: s.Path,
            Overview: s.Overview,
            Added: s.Added)).ToList();

        return ToolHelpers.ToJson(mapped);
    }
}
