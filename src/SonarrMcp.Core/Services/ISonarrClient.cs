using System.Text.Json;
using System.Text.Json.Nodes;
using SonarrMcp.Models;

namespace SonarrMcp.Services;

/// <summary>
/// Abstraction over the Sonarr v3 HTTP API, enabling testability via substitution.
/// </summary>
public interface ISonarrClient
{
    // ── Health ────────────────────────────────────────────────────────────────

    /// <summary>Returns Sonarr system status. Used as a startup health check.</summary>
    Task<Result<SonarrSystemStatus>> GetSystemStatusAsync(CancellationToken ct = default);

    /// <summary>Returns all active health check warnings/errors.</summary>
    Task<Result<List<SonarrHealthCheck>>> GetHealthAsync(CancellationToken ct = default);

    // ── Series lookup / library ──────────────────────────────────────────────

    /// <summary>Searches TheTVDB via Sonarr for series matching the given term.</summary>
    Task<Result<List<SonarrLookupResult>>> LookupSeriesAsync(string term, CancellationToken ct = default);

    /// <summary>Searches for a single series by TVDB ID via the lookup endpoint.</summary>
    Task<Result<List<SonarrLookupResult>>> LookupSeriesByTvdbIdAsync(int tvdbId, CancellationToken ct = default);

    /// <summary>Returns all series in the library.</summary>
    Task<Result<List<SonarrSeries>>> GetLibraryAsync(CancellationToken ct = default);

    /// <summary>Returns full details of a single series by its Sonarr ID.</summary>
    Task<Result<SonarrSeries>> GetSeriesAsync(int seriesId, CancellationToken ct = default);

    // ── Add / update / delete ─────────────────────────────────────────────────

    /// <summary>Adds a series to the Sonarr library.</summary>
    Task<Result<SonarrSeries>> AddSeriesAsync(object body, CancellationToken ct = default);

    /// <summary>Updates an existing series (full resource PUT). Also used to mutate season-level monitoring.</summary>
    Task<Result<SonarrSeries>> UpdateSeriesAsync(int seriesId, SonarrSeries body, CancellationToken ct = default);

    /// <summary>Deletes a series from the library, optionally removing its files.</summary>
    Task<Result<bool>> DeleteSeriesAsync(int seriesId, bool deleteFiles, bool addImportListExclusion, CancellationToken ct = default);

    // ── Episodes ──────────────────────────────────────────────────────────────

    /// <summary>Returns episodes for a series, optionally filtered to a single season.</summary>
    Task<Result<List<SonarrEpisode>>> GetEpisodesAsync(int seriesId, int? seasonNumber, CancellationToken ct = default);

    /// <summary>Returns full details of a single episode by its Sonarr ID.</summary>
    Task<Result<SonarrEpisode>> GetEpisodeAsync(int episodeId, CancellationToken ct = default);

    /// <summary>Bulk monitors or unmonitors a set of episodes via PUT /episode/monitor.</summary>
    Task<Result<bool>> MonitorEpisodesAsync(IEnumerable<int> episodeIds, bool monitored, CancellationToken ct = default);

    /// <summary>Returns episode files on disk for a series.</summary>
    Task<Result<List<SonarrEpisodeFile>>> GetEpisodeFilesAsync(int seriesId, CancellationToken ct = default);

    /// <summary>Returns a single episode file by its Sonarr ID.</summary>
    Task<Result<SonarrEpisodeFile>> GetEpisodeFileAsync(int episodeFileId, CancellationToken ct = default);

    /// <summary>Deletes one or more episode files from disk via DELETE /episodefile/bulk.</summary>
    Task<Result<bool>> DeleteEpisodeFilesAsync(IEnumerable<int> episodeFileIds, CancellationToken ct = default);

    /// <summary>
    /// Returns whether an episode file record still exists: true on 200, false on 404. Used to confirm a
    /// deletion actually landed before acting on it — unlike <see cref="GetEpisodeFileAsync"/>, a transport
    /// or server error is reported as a failed result rather than being indistinguishable from "gone".
    /// </summary>
    Task<Result<bool>> EpisodeFileExistsAsync(int episodeFileId, CancellationToken ct = default);

    // ── Queue ─────────────────────────────────────────────────────────────────

    /// <summary>Returns the current download queue.</summary>
    Task<Result<SonarrQueueResponse>> GetQueueAsync(bool includeSeries, CancellationToken ct = default);

    // ── Profiles / root folders ───────────────────────────────────────────────

    /// <summary>Returns all configured quality profiles.</summary>
    Task<Result<List<SonarrQualityProfile>>> GetQualityProfilesAsync(CancellationToken ct = default);

    /// <summary>Returns a single quality profile by its Sonarr ID.</summary>
    Task<Result<SonarrQualityProfile>> GetQualityProfileAsync(int profileId, CancellationToken ct = default);

    /// <summary>
    /// Returns a single quality profile as raw JSON. Used when cloning a profile: the nested
    /// <c>items</c> array must be round-tripped verbatim, since a hand-rebuilt one is accepted by
    /// Sonarr but produces a profile that behaves unpredictably.
    /// </summary>
    Task<Result<JsonElement>> GetQualityProfileRawAsync(int profileId, CancellationToken ct = default);

    /// <summary>Creates a quality profile from a complete profile body (an existing profile's JSON minus its id).</summary>
    Task<Result<SonarrQualityProfile>> CreateQualityProfileAsync(JsonObject body, CancellationToken ct = default);

    /// <summary>Returns all configured root folders.</summary>
    Task<Result<List<SonarrRootFolder>>> GetRootFoldersAsync(CancellationToken ct = default);

    /// <summary>Returns a single root folder with its full unmapped-folder scan. Uses a 5-minute timeout.</summary>
    Task<Result<SonarrRootFolder>> GetRootFolderAsync(int rootFolderId, CancellationToken ct = default);

    /// <summary>Removes a configured root folder mapping. Does not touch files on disk.</summary>
    Task<Result<bool>> DeleteRootFolderAsync(int rootFolderId, CancellationToken ct = default);

    // ── Library import ────────────────────────────────────────────────────────

    /// <summary>Looks up series by folder name and returns the raw JSON elements (all fields preserved).</summary>
    Task<Result<List<JsonElement>>> LookupSeriesRawAsync(string term, CancellationToken ct = default);

    /// <summary>Imports an array of mutated lookup objects into the Sonarr library.</summary>
    Task<Result<List<SonarrSeries>>> ImportSeriesAsync(IEnumerable<JsonElement> series, CancellationToken ct = default);

    // ── Commands ──────────────────────────────────────────────────────────────

    /// <summary>Sends a command to Sonarr via POST /api/v3/command.</summary>
    Task<Result<SonarrCommandResponse>> SendCommandAsync(string commandName, JsonElement? commandArgs = null, CancellationToken ct = default);

    // ── Wanted / cutoff unmet / missing ───────────────────────────────────────

    /// <summary>Returns all monitored episodes where the quality cutoff has not been met, fetching all pages.</summary>
    Task<Result<List<SonarrEpisode>>> GetCutoffUnmetAsync(CancellationToken ct = default);

    /// <summary>Returns all monitored episodes with no downloaded file, fetching all pages.</summary>
    Task<Result<List<SonarrEpisode>>> GetWantedMissingAsync(CancellationToken ct = default);
}
