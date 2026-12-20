using System.Text.Json.Serialization;

namespace SonarrMcp.Models;

// ── Shared primitives ────────────────────────────────────────────────────────

/// <summary>Represents a Sonarr image (poster, fanart, banner, etc.).</summary>
public sealed record SonarrImage(
    [property: JsonPropertyName("coverType")] string CoverType,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("remoteUrl")] string? RemoteUrl);

/// <summary>Aggregate rating info from TheTVDB.</summary>
public sealed record SonarrRatings(
    [property: JsonPropertyName("votes")] int Votes,
    [property: JsonPropertyName("value")] double Value);

/// <summary>Episode file info attached to an episode.</summary>
public sealed record SonarrEpisodeFile(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("relativePath")] string? RelativePath,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("quality")] SonarrQualityWrapper? Quality,
    [property: JsonPropertyName("mediaInfo")] SonarrMediaInfo? MediaInfo = null);

/// <summary>Media info attached to an episode file — codec, bitrate, resolution, etc. Absent on some older imports.</summary>
public sealed record SonarrMediaInfo(
    [property: JsonPropertyName("videoCodec")] string? VideoCodec,
    [property: JsonPropertyName("videoBitrate")] long? VideoBitrate,
    [property: JsonPropertyName("videoFps")] double? VideoFps,
    [property: JsonPropertyName("resolution")] string? Resolution,
    [property: JsonPropertyName("audioCodec")] string? AudioCodec,
    [property: JsonPropertyName("audioChannels")] double? AudioChannels,
    [property: JsonPropertyName("audioLanguages")] string? AudioLanguages,
    [property: JsonPropertyName("runTime")] string? RunTime);

/// <summary>Quality wrapper (contains nested quality object).</summary>
public sealed record SonarrQualityWrapper(
    [property: JsonPropertyName("quality")] SonarrQualityInfo? Quality);

/// <summary>Quality profile info.</summary>
public sealed record SonarrQualityInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("resolution")] int? Resolution = null);

// ── Season / series statistics ───────────────────────────────────────────────

/// <summary>Per-season episode/file rollup, embedded on each entry in a series' seasons array.</summary>
public sealed record SonarrSeasonStatistics(
    [property: JsonPropertyName("episodeFileCount")] int EpisodeFileCount,
    [property: JsonPropertyName("episodeCount")] int EpisodeCount,
    [property: JsonPropertyName("totalEpisodeCount")] int TotalEpisodeCount,
    [property: JsonPropertyName("sizeOnDisk")] long SizeOnDisk,
    [property: JsonPropertyName("percentOfEpisodes")] double PercentOfEpisodes);

/// <summary>A single season entry embedded on a series resource.</summary>
public sealed record SonarrSeason(
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("statistics")] SonarrSeasonStatistics? Statistics = null);

/// <summary>Series-level episode/file rollup.</summary>
public sealed record SonarrSeriesStatistics(
    [property: JsonPropertyName("seasonCount")] int SeasonCount,
    [property: JsonPropertyName("episodeFileCount")] int EpisodeFileCount,
    [property: JsonPropertyName("episodeCount")] int EpisodeCount,
    [property: JsonPropertyName("totalEpisodeCount")] int TotalEpisodeCount,
    [property: JsonPropertyName("sizeOnDisk")] long SizeOnDisk,
    [property: JsonPropertyName("percentOfEpisodes")] double PercentOfEpisodes);

// ── Full series resource (returned by GET /api/v3/series and /api/v3/series/{id}) ─

/// <summary>Full Sonarr series resource.</summary>
public sealed record SonarrSeries(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("tvdbId")] int TvdbId,
    [property: JsonPropertyName("imdbId")] string? ImdbId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("titleSlug")] string? TitleSlug,
    [property: JsonPropertyName("sortTitle")] string? SortTitle,
    [property: JsonPropertyName("year")] int Year,
    [property: JsonPropertyName("overview")] string? Overview,
    [property: JsonPropertyName("genres")] List<string>? Genres,
    [property: JsonPropertyName("network")] string? Network,
    [property: JsonPropertyName("airTime")] string? AirTime,
    [property: JsonPropertyName("runtime")] int Runtime,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("ended")] bool Ended,
    [property: JsonPropertyName("seriesType")] string? SeriesType,
    [property: JsonPropertyName("seasonFolder")] bool SeasonFolder,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("qualityProfileId")] int QualityProfileId,
    [property: JsonPropertyName("rootFolderPath")] string? RootFolderPath,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("added")] DateTime? Added,
    [property: JsonPropertyName("images")] List<SonarrImage>? Images,
    [property: JsonPropertyName("seasons")] List<SonarrSeason>? Seasons,
    [property: JsonPropertyName("statistics")] SonarrSeriesStatistics? Statistics,
    [property: JsonPropertyName("ratings")] SonarrRatings? Ratings);

// ── Search result (GET /api/v3/series/lookup) ───────────────────────────────

/// <summary>Raw lookup result from Sonarr — identical shape to SonarrSeries for in-library items.</summary>
public sealed record SonarrLookupResult(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("tvdbId")] int TvdbId,
    [property: JsonPropertyName("imdbId")] string? ImdbId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("titleSlug")] string? TitleSlug,
    [property: JsonPropertyName("year")] int Year,
    [property: JsonPropertyName("overview")] string? Overview,
    [property: JsonPropertyName("genres")] List<string>? Genres,
    [property: JsonPropertyName("network")] string? Network,
    [property: JsonPropertyName("seriesType")] string? SeriesType,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("seasons")] List<SonarrSeason>? Seasons,
    [property: JsonPropertyName("images")] List<SonarrImage>? Images,
    [property: JsonPropertyName("ratings")] SonarrRatings? Ratings);

// ── Quality profile ──────────────────────────────────────────────────────────

/// <summary>
/// A Sonarr quality profile. Everything past <c>Name</c> is optional so the endpoints that only need
/// {id, name} (e.g. the profile list shown by sonarr_add_series) keep working unchanged.
/// </summary>
public sealed record SonarrQualityProfile(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("upgradeAllowed")] bool UpgradeAllowed = false,
    [property: JsonPropertyName("cutoff")] int Cutoff = 0,
    [property: JsonPropertyName("items")] List<SonarrQualityProfileItem>? Items = null,
    [property: JsonPropertyName("minFormatScore")] int MinFormatScore = 0,
    [property: JsonPropertyName("cutoffFormatScore")] int CutoffFormatScore = 0,
    [property: JsonPropertyName("minUpgradeFormatScore")] int MinUpgradeFormatScore = 0,
    [property: JsonPropertyName("formatItems")] List<SonarrQualityProfileFormatItem>? FormatItems = null);

/// <summary>
/// One entry in a quality profile's <c>items</c> array: either a single quality (<c>Id</c> 0,
/// <c>Quality</c> set) or a named group (<c>Id</c> greater than zero, <c>Items</c> holding the
/// grouped qualities). A profile's <c>cutoff</c> may point at either kind.
/// </summary>
public sealed record SonarrQualityProfileItem(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("quality")] SonarrQualityInfo? Quality,
    [property: JsonPropertyName("items")] List<SonarrQualityProfileItem>? Items,
    [property: JsonPropertyName("allowed")] bool Allowed);

/// <summary>One entry in a quality profile's <c>formatItems</c> array — a custom format and its score in that profile.</summary>
public sealed record SonarrQualityProfileFormatItem(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("format")] int Format,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("score")] int Score);

// ── Root folder ──────────────────────────────────────────────────────────────

/// <summary>An unmapped folder entry inside a root folder scan result.</summary>
public sealed record SonarrUnmappedFolderItem(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("relativePath")] string? RelativePath);

/// <summary>A configured root folder in Sonarr.</summary>
public sealed record SonarrRootFolder(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("freeSpace")] long FreeSpace,
    [property: JsonPropertyName("accessible")] bool Accessible = false,
    [property: JsonPropertyName("unmappedFolders")] List<SonarrUnmappedFolderItem>? UnmappedFolders = null);

// ── Episodes ──────────────────────────────────────────────────────────────────

/// <summary>Full Sonarr episode resource.</summary>
public sealed record SonarrEpisode(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("episodeNumber")] int EpisodeNumber,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("airDate")] string? AirDate,
    [property: JsonPropertyName("airDateUtc")] DateTime? AirDateUtc,
    [property: JsonPropertyName("overview")] string? Overview,
    [property: JsonPropertyName("hasFile")] bool HasFile,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("episodeFileId")] int EpisodeFileId,
    [property: JsonPropertyName("absoluteEpisodeNumber")] int? AbsoluteEpisodeNumber,
    [property: JsonPropertyName("episodeFile")] SonarrEpisodeFile? EpisodeFile,
    [property: JsonPropertyName("series")] SonarrSeries? Series);

// ── Queue ────────────────────────────────────────────────────────────────────

/// <summary>Wrapper returned by GET /api/v3/queue.</summary>
public sealed record SonarrQueueResponse(
    [property: JsonPropertyName("totalRecords")] int TotalRecords,
    [property: JsonPropertyName("records")] List<SonarrQueueRecord>? Records);

/// <summary>A single queue entry.</summary>
public sealed record SonarrQueueRecord(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int? SeriesId,
    [property: JsonPropertyName("episodeId")] int? EpisodeId,
    [property: JsonPropertyName("seasonNumber")] int? SeasonNumber,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("timeleft")] string? Timeleft,
    [property: JsonPropertyName("size")] double Size,
    [property: JsonPropertyName("sizeleft")] double Sizeleft,
    [property: JsonPropertyName("protocol")] string? Protocol,
    [property: JsonPropertyName("downloadClient")] string? DownloadClient,
    [property: JsonPropertyName("errorMessage")] string? ErrorMessage,
    [property: JsonPropertyName("series")] SonarrSeries? Series,
    [property: JsonPropertyName("episode")] SonarrEpisode? Episode);

// ── System status ────────────────────────────────────────────────────────────

/// <summary>Sonarr system status response.</summary>
public sealed record SonarrSystemStatus(
    [property: JsonPropertyName("version")] string? Version,
    [property: JsonPropertyName("buildTime")] DateTime? BuildTime,
    [property: JsonPropertyName("isDocker")] bool IsDocker,
    [property: JsonPropertyName("appData")] string? AppData,
    [property: JsonPropertyName("osName")] string? OsName,
    [property: JsonPropertyName("runtimeVersion")] string? RuntimeVersion);

/// <summary>A single health check item from /api/v3/health.</summary>
public sealed record SonarrHealthCheck(
    [property: JsonPropertyName("source")] string? Source,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("wikiUrl")] string? WikiUrl);

// ── Tool output DTOs ─────────────────────────────────────────────────────────

/// <summary>Flattened series search result returned to MCP clients.</summary>
public sealed record SeriesSearchResult(
    int TvdbId, string? ImdbId, string Title, int Year, string? Overview,
    List<string>? Genres, string? Network, string? Status, string? SeriesType,
    int SeasonCount, bool InLibrary, bool Monitored, int? SeriesId);

/// <summary>Library series summary returned to MCP clients.</summary>
public sealed record LibrarySeries(
    int SeriesId, int TvdbId, string? ImdbId, string Title, int Year,
    string? Network, string? Status, bool Monitored, int SeasonCount,
    int EpisodeFileCount, int EpisodeCount, long SizeOnDisk, string? Path,
    string? Overview, DateTime? Added);

/// <summary>Result of a single series add operation.</summary>
public sealed record AddSeriesResult(
    int TvdbId, string? Title, int? Year, bool Success, int? SeriesId, string? Error);

/// <summary>Queue item summary returned to MCP clients.</summary>
public sealed record QueueItem(
    int? SeriesId, int? EpisodeId, int? SeasonNumber, int? EpisodeNumber,
    string? Title, string? Status, string? Timeleft, double Size, double Sizeleft,
    string? Protocol, string? DownloadClient, string? ErrorMessage);

/// <summary>Combined system status + health response.</summary>
public sealed record SystemStatusResponse(
    string? Version, DateTime? BuildTime, bool IsDocker, string? AppData,
    string? OsName, string? RuntimeVersion, List<SonarrHealthCheck>? Health);

/// <summary>Generic error envelope returned when a tool call fails.</summary>
public sealed record ErrorResponse(string Error, string Tool);

/// <summary>Generic success envelope returned by fire-and-forget tool calls (delete, monitor toggles, etc.).</summary>
public sealed record SuccessResponse(bool Success);

// ── Command ───────────────────────────────────────────────────────────────────

/// <summary>Response from POST /api/v3/command.</summary>
public sealed record SonarrCommandResponse(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("commandName")] string? CommandName,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("queued")] DateTime? Queued,
    [property: JsonPropertyName("started")] DateTime? Started,
    [property: JsonPropertyName("trigger")] string? Trigger,
    [property: JsonPropertyName("message")] string? Message);

// ── Wanted / cutoff unmet / missing ──────────────────────────────────────────

/// <summary>Paged response from GET /api/v3/wanted/cutoff. Records are episode-shaped (each embeds its parent series).</summary>
public sealed record SonarrWantedCutoffResponse(
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("pageSize")] int PageSize,
    [property: JsonPropertyName("totalRecords")] int TotalRecords,
    [property: JsonPropertyName("records")] List<SonarrEpisode>? Records);

/// <summary>Paged response from GET /api/v3/wanted/missing. Records are episode-shaped (each embeds its parent series).</summary>
public sealed record SonarrWantedMissingResponse(
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("pageSize")] int PageSize,
    [property: JsonPropertyName("totalRecords")] int TotalRecords,
    [property: JsonPropertyName("records")] List<SonarrEpisode>? Records);

/// <summary>Cutoff-unmet episode summary returned to MCP clients.</summary>
public sealed record CutoffUnmetEpisode(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seriesTitle")] string? SeriesTitle,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("episodeNumber")] int EpisodeNumber,
    [property: JsonPropertyName("episodeTitle")] string? EpisodeTitle,
    [property: JsonPropertyName("airDate")] string? AirDate,
    [property: JsonPropertyName("qualityProfileId")] int QualityProfileId,
    [property: JsonPropertyName("quality")] string? Quality,
    [property: JsonPropertyName("resolution")] int? Resolution);

/// <summary>Missing episode summary returned to MCP clients.</summary>
public sealed record WantedMissingEpisode(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seriesTitle")] string? SeriesTitle,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("episodeNumber")] int EpisodeNumber,
    [property: JsonPropertyName("episodeTitle")] string? EpisodeTitle,
    [property: JsonPropertyName("airDate")] string? AirDate,
    [property: JsonPropertyName("monitored")] bool Monitored);

// ── Multi-update DTOs ────────────────────────────────────────────────────────

/// <summary>Single entry in a sonarr_update_series_batch request array.</summary>
public sealed record MultiUpdateRequest(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("monitored")] bool? Monitored,
    [property: JsonPropertyName("qualityProfileId")] int? QualityProfileId);

/// <summary>Result for one entry in a sonarr_update_series_batch response array.</summary>
public sealed record MultiUpdateResult(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("series")] SonarrSeries? Series);

// ── Multi-search DTOs ─────────────────────────────────────────────────────────

/// <summary>Single entry in a sonarr_multi_search_series request array.</summary>
public sealed record MultiSearchRequest(
    [property: JsonPropertyName("query")] string? Query,
    [property: JsonPropertyName("limit")] int Limit = 5);

/// <summary>Result for one entry in a sonarr_multi_search_series response array.</summary>
public sealed record MultiSearchResult(
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("results")] List<SeriesSearchResult> Results,
    [property: JsonPropertyName("error")] string? Error);

// ── Multi-get-details DTOs ────────────────────────────────────────────────────

/// <summary>Result for one entry in a sonarr_multi_get_series_details response array.</summary>
public sealed record MultiGetDetailsResult(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("result")] SonarrSeries? Result,
    [property: JsonPropertyName("error")] string? Error);

// ── Quality profile DTOs ─────────────────────────────────────────────────────

/// <summary>An {id, name} reference to a quality — or to a quality group, which a cutoff may also point at.</summary>
public sealed record QualityRef(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string? Name);

/// <summary>A custom format and the score it carries inside a profile.</summary>
public sealed record CustomFormatScore(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("score")] int Score);

/// <summary>
/// Compact quality profile shape returned to MCP clients. Sonarr's own resource lists every known
/// quality (allowed or not) with its nested groups plus one row per custom format, which is far too
/// verbose to be useful — this keeps only what a caller acts on.
/// </summary>
public sealed record QualityProfileInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("upgradeAllowed")] bool UpgradeAllowed,
    [property: JsonPropertyName("cutoff"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] QualityRef? Cutoff,
    [property: JsonPropertyName("allowedQualities")] List<QualityRef> AllowedQualities,
    [property: JsonPropertyName("minFormatScore")] int MinFormatScore,
    [property: JsonPropertyName("cutoffFormatScore")] int CutoffFormatScore,
    [property: JsonPropertyName("minUpgradeFormatScore")] int MinUpgradeFormatScore,
    [property: JsonPropertyName("customFormatsWithScore")] List<CustomFormatScore> CustomFormatsWithScore,
    [property: JsonPropertyName("seriesCount"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? SeriesCount);

/// <summary>What sonarr_create_quality_profile would create, reported on a dry run.</summary>
public sealed record CreateQualityProfilePlan(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("clonedFrom")] QualityRef ClonedFrom,
    [property: JsonPropertyName("upgradeAllowed")] bool UpgradeAllowed,
    [property: JsonPropertyName("cutoff"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] QualityRef? Cutoff,
    [property: JsonPropertyName("allowedQualities")] List<string> AllowedQualities);

/// <summary>Result of a sonarr_create_quality_profile call, dry run or actual creation.</summary>
public sealed record CreateQualityProfileResult(
    [property: JsonPropertyName("dryRun")] bool DryRun,
    [property: JsonPropertyName("wouldCreate")] CreateQualityProfilePlan? WouldCreate,
    [property: JsonPropertyName("created")] QualityProfileInfo? Created,
    [property: JsonPropertyName("message")] string? Message);

// ── Root folder / library import DTOs ────────────────────────────────────────

/// <summary>Flattened root folder summary returned to MCP clients.</summary>
public sealed record RootFolderInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("freeSpace")] long FreeSpace,
    [property: JsonPropertyName("unmappedFolderCount")] int UnmappedFolderCount,
    [property: JsonPropertyName("accessible")] bool Accessible);

/// <summary>Result of a sonarr_delete_root_folder call, dry run or actual deletion.</summary>
public sealed record DeleteRootFolderResult(
    [property: JsonPropertyName("dryRun")] bool DryRun,
    [property: JsonPropertyName("found")] bool Found,
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("accessible")] bool? Accessible,
    [property: JsonPropertyName("deleted")] bool Deleted,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("message")] string? Message);

/// <summary>Single unmapped folder entry returned to MCP clients.</summary>
public sealed record UnmappedFolderInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("relativePath")] string? RelativePath);

/// <summary>Result of sonarr_get_unmapped_folders for a single root folder.</summary>
public sealed record UnmappedFoldersResult(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("unmappedFolders")] List<UnmappedFolderInfo> UnmappedFolders);

/// <summary>Single entry in a sonarr_import_series request array.</summary>
public sealed record ImportSeriesRequest(
    [property: JsonPropertyName("folderPath")] string FolderPath,
    [property: JsonPropertyName("folderName")] string FolderName,
    [property: JsonPropertyName("qualityProfileId")] int? QualityProfileId,
    [property: JsonPropertyName("monitored")] bool? Monitored,
    [property: JsonPropertyName("seasonFolder")] bool? SeasonFolder);

/// <summary>Result for one entry in a sonarr_import_series response array.</summary>
public sealed record ImportSeriesResult(
    [property: JsonPropertyName("folderName")] string FolderName,
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("seriesId")] int? SeriesId,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("conflict")] bool? Conflict,
    [property: JsonPropertyName("existingSeriesId")] int? ExistingSeriesId,
    [property: JsonPropertyName("existingTitle")] string? ExistingTitle,
    [property: JsonPropertyName("error")] string? Error);

// ── Season DTOs ───────────────────────────────────────────────────────────────

/// <summary>Flattened season summary returned to MCP clients.</summary>
public sealed record SeasonInfo(
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("episodeFileCount")] int EpisodeFileCount,
    [property: JsonPropertyName("episodeCount")] int EpisodeCount,
    [property: JsonPropertyName("totalEpisodeCount")] int TotalEpisodeCount,
    [property: JsonPropertyName("sizeOnDisk")] long SizeOnDisk,
    [property: JsonPropertyName("percentOfEpisodes")] double PercentOfEpisodes);

/// <summary>Single entry in a sonarr_update_season_monitoring request array.</summary>
public sealed record UpdateSeasonMonitoringRequest(
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("monitored")] bool Monitored);

/// <summary>Result for one entry in a sonarr_update_season_monitoring response array.</summary>
public sealed record UpdateSeasonMonitoringResult(
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("error")] string? Error);

// ── Episode DTOs ──────────────────────────────────────────────────────────────

/// <summary>Flattened episode summary returned to MCP clients.</summary>
public sealed record EpisodeInfo(
    [property: JsonPropertyName("episodeId")] int EpisodeId,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("episodeNumber")] int EpisodeNumber,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("airDate")] string? AirDate,
    [property: JsonPropertyName("hasFile")] bool HasFile,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("overview")] string? Overview);

/// <summary>Result of a sonarr_monitor_episodes bulk operation.</summary>
public sealed record MonitorEpisodesResult(
    [property: JsonPropertyName("episodeIds")] List<int> EpisodeIds,
    [property: JsonPropertyName("monitored")] bool Monitored,
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("error")] string? Error);

/// <summary>Flattened episode file summary returned to MCP clients (no media info; smaller payload).</summary>
public sealed record EpisodeFileInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("relativePath")] string? RelativePath,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("quality")] string? Quality);

/// <summary>
/// Flattened episode file summary with media info fields. The media fields are always present in
/// the serialized JSON, even when null (e.g. older imports with no mediaInfo on the source file) —
/// callers should not have to distinguish "field omitted" from "field unknown".
/// </summary>
public sealed record EpisodeFileInfoDetailed(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("relativePath")] string? RelativePath,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("quality")] string? Quality,
    [property: JsonPropertyName("videoCodec"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? VideoCodec,
    [property: JsonPropertyName("videoBitrate"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] long? VideoBitrate,
    [property: JsonPropertyName("videoFps"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? VideoFps,
    [property: JsonPropertyName("resolution"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Resolution,
    [property: JsonPropertyName("audioCodec"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? AudioCodec,
    [property: JsonPropertyName("audioChannels"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? AudioChannels,
    [property: JsonPropertyName("audioLanguages"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? AudioLanguages,
    [property: JsonPropertyName("runTime"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? RunTime);

/// <summary>Result for one entry in a sonarr_multi_get_episode_files response array (includeMediaInfo=false).</summary>
public sealed record MultiGetEpisodeFilesResult(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("files")] List<EpisodeFileInfo>? Files,
    [property: JsonPropertyName("error")] string? Error);

/// <summary>Result for one entry in a sonarr_multi_get_episode_files response array (includeMediaInfo=true).</summary>
public sealed record MultiGetEpisodeFilesDetailedResult(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("files")] List<EpisodeFileInfoDetailed>? Files,
    [property: JsonPropertyName("error")] string? Error);

/// <summary>Per-season file aggregate returned by sonarr_multi_get_episode_files when summarize=true.</summary>
public sealed record SeasonFileSummary(
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("fileCount")] int FileCount,
    [property: JsonPropertyName("totalBytes")] long TotalBytes,
    [property: JsonPropertyName("avgBitrateMbps")] double? AvgBitrateMbps,
    [property: JsonPropertyName("codecs")] Dictionary<string, int> Codecs,
    [property: JsonPropertyName("qualities")] Dictionary<string, int> Qualities,
    [property: JsonPropertyName("orphanCount")] int OrphanCount,
    [property: JsonPropertyName("bitrateSource")] string? BitrateSource);

/// <summary>Per-series entry returned by sonarr_multi_get_episode_files when summarize=true.</summary>
public sealed record SeriesFileSummary(
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seriesTitle")] string? SeriesTitle,
    [property: JsonPropertyName("seasons")] List<SeasonFileSummary> Seasons,
    [property: JsonPropertyName("error")] string? Error);

/// <summary>An episode file resolved as a delete candidate (dry run or post-deletion report).</summary>
public sealed record EpisodeFileDeleteInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("relativePath")] string? RelativePath,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("quality")] string? Quality);

/// <summary>
/// Result of a sonarr_delete_episode_file call, dry run or actual deletion. After a real deletion
/// <c>DeletedIds</c>/<c>DeletedBytes</c> count only the files Sonarr confirmed gone on re-read;
/// anything still present lands in <c>Failed</c>, anything Sonarr could not be asked about in
/// <c>Unverified</c>.
/// </summary>
public sealed record DeleteEpisodeFileResult(
    [property: JsonPropertyName("dryRun")] bool DryRun,
    [property: JsonPropertyName("wouldDelete")] List<EpisodeFileDeleteInfo>? WouldDelete,
    [property: JsonPropertyName("deletedIds")] List<int>? DeletedIds,
    [property: JsonPropertyName("notFound")] List<int> NotFound,
    [property: JsonPropertyName("totalBytes")] long? TotalBytes,
    [property: JsonPropertyName("deletedBytes")] long? DeletedBytes,
    [property: JsonPropertyName("failed")] List<int>? Failed,
    [property: JsonPropertyName("rescannedSeriesIds")] List<int>? RescannedSeriesIds,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("unverified")] List<int>? Unverified = null);

// ── Orphan episode file detection ────────────────────────────────────────────

/// <summary>Minimal info about the file actually linked to the same episode as an orphan.</summary>
public sealed record LinkedFileInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("relativePath")] string? RelativePath,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("quality")] string? Quality);

/// <summary>An episode file not referenced by any episode's episodeFileId — i.e. an orphan/duplicate on disk.</summary>
public sealed record OrphanEpisodeFileInfo(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("seriesId")] int SeriesId,
    [property: JsonPropertyName("seriesTitle")] string? SeriesTitle,
    [property: JsonPropertyName("seasonNumber")] int SeasonNumber,
    [property: JsonPropertyName("relativePath")] string? RelativePath,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("quality")] string? Quality,
    [property: JsonPropertyName("videoCodec")] string? VideoCodec,
    [property: JsonPropertyName("videoBitrate")] long? VideoBitrate,
    [property: JsonPropertyName("linkedFileForSameEpisode"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] LinkedFileInfo? LinkedFileForSameEpisode);

/// <summary>Result of sonarr_get_orphan_episode_files.</summary>
public sealed record OrphanEpisodeFilesResult(
    [property: JsonPropertyName("seriesScanned")] int SeriesScanned,
    [property: JsonPropertyName("totalFiles")] int TotalFiles,
    [property: JsonPropertyName("orphanCount")] int OrphanCount,
    [property: JsonPropertyName("orphanBytes")] long OrphanBytes,
    [property: JsonPropertyName("orphans")] List<OrphanEpisodeFileInfo> Orphans);
