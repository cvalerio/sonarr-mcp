using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>Request payload for a single series add operation.</summary>
public sealed record AddSeriesRequest(
    [property: Description("TVDB ID of the series to add.")]
    int TvdbId,
    [property: Description("Quality profile ID. Auto-detected from first profile if null.")]
    int? QualityProfileId = null,
    [property: Description("Root folder path. Auto-detected from first root folder if null.")]
    string? RootFolderPath = null,
    [property: Description("Whether to monitor the series for new episodes.")]
    bool Monitored = true,
    [property: Description("Whether Sonarr should create a subfolder per season.")]
    bool SeasonFolder = true,
    [property: Description("Trigger an immediate search for missing episodes after adding.")]
    bool SearchForMissingEpisodes = true);

/// <summary>MCP tool for adding series to the Sonarr library.</summary>
[McpServerToolType]
public sealed class AddSeriesTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Adds one or more series to Sonarr for monitoring and download.
    /// Accepts TVDB IDs and auto-detects quality profile and root folder if not specified.
    /// All adds are executed in parallel.
    /// </summary>
    [McpServerTool(Name = "sonarr_add_series")]
    [Description("Add one or more series to Sonarr for monitoring and download. Accepts TVDB IDs.")]
    public async Task<string> AddSeriesAsync(
        [Description("Array of series to add. Each requires a tvdbId; other fields are optional.")] AddSeriesRequest[] series,
        CancellationToken cancellationToken = default)
    {
        if (series is null || series.Length == 0)
            return ToolHelpers.ErrorJson("sonarr_add_series", "series array must not be empty.");

        // Fetch defaults once, in parallel
        var profilesTask = sonarr.GetQualityProfilesAsync(cancellationToken);
        var rootFoldersTask = sonarr.GetRootFoldersAsync(cancellationToken);
        await Task.WhenAll(profilesTask, rootFoldersTask).ConfigureAwait(false);

        var profiles = profilesTask.Result;
        var rootFolders = rootFoldersTask.Result;

        if (!profiles.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_add_series", $"Could not fetch quality profiles: {profiles.Error}");
        if (!rootFolders.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_add_series", $"Could not fetch root folders: {rootFolders.Error}");

        var defaultProfileId = profiles.Value?.FirstOrDefault()?.Id ?? 1;
        var availableRootFolders = rootFolders.Value ?? [];

        // Execute all adds in parallel
        var tasks = series.Select(req => AddSingleSeriesAsync(req, defaultProfileId, availableRootFolders, cancellationToken));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        return ToolHelpers.ToJson(results.ToList());
    }

    private async Task<AddSeriesResult> AddSingleSeriesAsync(
        AddSeriesRequest req, int defaultProfileId, List<SonarrRootFolder> rootFolders,
        CancellationToken ct)
    {
        // Sonarr requires the full series object from lookup before POST
        var lookupResult = await sonarr.LookupSeriesByTvdbIdAsync(req.TvdbId, ct).ConfigureAwait(false);
        if (!lookupResult.IsSuccess)
            return new AddSeriesResult(req.TvdbId, null, null, false, null, lookupResult.Error);

        var found = lookupResult.Value?.FirstOrDefault();
        if (found is null)
            return new AddSeriesResult(req.TvdbId, null, null, false, null, $"No series found for TVDB ID {req.TvdbId}.");

        var autoRootFolder = req.RootFolderPath ?? PickRootFolder(found.Title ?? string.Empty, rootFolders);

        // Compose the POST body Sonarr expects
        var body = new
        {
            tvdbId = found.TvdbId,
            title = found.Title,
            titleSlug = found.TitleSlug,
            images = found.Images ?? [],
            year = found.Year,
            seasons = found.Seasons ?? [],
            seriesType = found.SeriesType ?? "standard",
            qualityProfileId = req.QualityProfileId ?? defaultProfileId,
            rootFolderPath = autoRootFolder,
            seasonFolder = req.SeasonFolder,
            monitored = req.Monitored,
            addOptions = new { searchForMissingEpisodes = req.SearchForMissingEpisodes, monitor = "all" }
        };

        var addResult = await sonarr.AddSeriesAsync(body, ct).ConfigureAwait(false);
        if (!addResult.IsSuccess)
            return new AddSeriesResult(req.TvdbId, found.Title, found.Year, false, null, addResult.Error);

        return new AddSeriesResult(req.TvdbId, addResult.Value!.Title, addResult.Value.Year, true, addResult.Value.Id, null);
    }

    private static string PickRootFolder(string seriesTitle, List<SonarrRootFolder> rootFolders)
    {
        var fallback = rootFolders.FirstOrDefault()?.Path ?? "/tv";

        var sortTitle = GetSortTitle(seriesTitle);
        if (sortTitle.Length == 0) return fallback;

        var first = sortTitle[0];
        string[] suffixesToTry = char.IsDigit(first)
            ? ["/#", "/0-9"]
            : char.IsLetter(first) ? [$"/{char.ToUpperInvariant(first)}"] : [];

        foreach (var suffix in suffixesToTry)
        {
            var match = rootFolders.FirstOrDefault(f =>
                f.Path?.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == true);
            if (match is not null) return match.Path;
        }

        return fallback;
    }

    private static string GetSortTitle(string originalTitle)
    {
        var title = originalTitle.Trim();

        // Apostrophe-terminated articles: strip prefix up to and including the apostrophe
        string[] apostropheArticles = ["l'", "un'"];
        foreach (var article in apostropheArticles)
        {
            if (title.StartsWith(article, StringComparison.OrdinalIgnoreCase))
                return title[article.Length..].Trim();
        }

        // Space-separated articles: strip article + leading whitespace
        string[] spaceArticles = ["the", "an", "a", "il", "lo", "la", "gli", "le", "i", "uno", "una", "un"];
        foreach (var article in spaceArticles)
        {
            if (title.Length > article.Length &&
                title.StartsWith(article, StringComparison.OrdinalIgnoreCase) &&
                char.IsWhiteSpace(title[article.Length]))
            {
                return title[article.Length..].TrimStart();
            }
        }

        return title;
    }
}
