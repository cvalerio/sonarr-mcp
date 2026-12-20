using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SonarrMcp.Models;
using SonarrMcp.Options;

namespace SonarrMcp.Services;

/// <summary>
/// Typed HTTP client for the Sonarr v3 API.
/// All methods return <see cref="Result{T}"/> — exceptions are never propagated.
/// </summary>
public sealed class SonarrClient : ISonarrClient
{
    private readonly HttpClient _http;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SonarrOptions _options;
    private readonly ILogger<SonarrClient> _logger;

    private static readonly JsonSerializerOptions DeserializeOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        TypeInfoResolver = SonarrJsonContext.Default
    };

    /// <summary>Initializes a new instance of <see cref="SonarrClient"/>.</summary>
    public SonarrClient(HttpClient http, IHttpClientFactory httpClientFactory, IOptions<SonarrOptions> options, ILogger<SonarrClient> logger)
    {
        _http = http;
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    // ── Health ────────────────────────────────────────────────────────────────

    /// <summary>Returns Sonarr system status. Used as a startup health check.</summary>
    public Task<Result<SonarrSystemStatus>> GetSystemStatusAsync(CancellationToken ct = default)
        => GetAsync<SonarrSystemStatus>("/api/v3/system/status", ct);

    /// <summary>Returns all active health check warnings/errors.</summary>
    public Task<Result<List<SonarrHealthCheck>>> GetHealthAsync(CancellationToken ct = default)
        => GetAsync<List<SonarrHealthCheck>>("/api/v3/health", ct);

    // ── Series lookup / library ──────────────────────────────────────────────

    /// <summary>Searches TheTVDB via Sonarr for series matching the given term.</summary>
    public Task<Result<List<SonarrLookupResult>>> LookupSeriesAsync(string term, CancellationToken ct = default)
        => GetAsync<List<SonarrLookupResult>>($"/api/v3/series/lookup?term={Uri.EscapeDataString(term)}", ct);

    /// <summary>Searches for a single series by TVDB ID via the lookup endpoint.</summary>
    public Task<Result<List<SonarrLookupResult>>> LookupSeriesByTvdbIdAsync(int tvdbId, CancellationToken ct = default)
        => GetAsync<List<SonarrLookupResult>>($"/api/v3/series/lookup?term=tvdb:{tvdbId}", ct);

    /// <summary>Returns all series in the library.</summary>
    public Task<Result<List<SonarrSeries>>> GetLibraryAsync(CancellationToken ct = default)
        => GetAsync<List<SonarrSeries>>("/api/v3/series", ct);

    /// <summary>Returns full details of a single series by its Sonarr ID.</summary>
    public Task<Result<SonarrSeries>> GetSeriesAsync(int seriesId, CancellationToken ct = default)
        => GetAsync<SonarrSeries>($"/api/v3/series/{seriesId}", ct);

    // ── Add / update / delete ─────────────────────────────────────────────────

    /// <summary>Adds a series to the Sonarr library.</summary>
    public Task<Result<SonarrSeries>> AddSeriesAsync(object body, CancellationToken ct = default)
        => PostAsync<SonarrSeries>("/api/v3/series", body, ct);

    /// <summary>Updates an existing series (full resource PUT). Also used to mutate season-level monitoring.</summary>
    public Task<Result<SonarrSeries>> UpdateSeriesAsync(int seriesId, SonarrSeries body, CancellationToken ct = default)
        => PutAsync($"/api/v3/series/{seriesId}", body, ct);

    /// <summary>Deletes a series from the library, optionally removing its files.</summary>
    public Task<Result<bool>> DeleteSeriesAsync(int seriesId, bool deleteFiles, bool addImportListExclusion, CancellationToken ct = default)
        => DeleteAsync($"/api/v3/series/{seriesId}?deleteFiles={deleteFiles}&addImportListExclusion={addImportListExclusion}", ct);

    // ── Episodes ──────────────────────────────────────────────────────────────

    /// <summary>Returns episodes for a series, optionally filtered to a single season.</summary>
    public Task<Result<List<SonarrEpisode>>> GetEpisodesAsync(int seriesId, int? seasonNumber, CancellationToken ct = default)
    {
        var path = seasonNumber.HasValue
            ? $"/api/v3/episode?seriesId={seriesId}&seasonNumber={seasonNumber.Value}"
            : $"/api/v3/episode?seriesId={seriesId}";
        return GetAsync<List<SonarrEpisode>>(path, ct);
    }

    /// <summary>Returns full details of a single episode by its Sonarr ID.</summary>
    public Task<Result<SonarrEpisode>> GetEpisodeAsync(int episodeId, CancellationToken ct = default)
        => GetAsync<SonarrEpisode>($"/api/v3/episode/{episodeId}", ct);

    /// <summary>Bulk monitors or unmonitors a set of episodes via PUT /episode/monitor.</summary>
    public async Task<Result<bool>> MonitorEpisodesAsync(IEnumerable<int> episodeIds, bool monitored, CancellationToken ct = default)
    {
        const string path = "/api/v3/episode/monitor";
        try
        {
            var body = new { episodeIds = episodeIds.ToList(), monitored };
            var json = JsonSerializer.Serialize(body);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = content };
            var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return Result<bool>.Ok(true);
            var errorBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Result<bool>.Fail(FormatHttpError(response.StatusCode, errorBody, path));
        }
        catch (Exception ex)
        {
            return HandleException<bool>(ex, path);
        }
    }

    /// <summary>Returns episode files on disk for a series.</summary>
    public Task<Result<List<SonarrEpisodeFile>>> GetEpisodeFilesAsync(int seriesId, CancellationToken ct = default)
        => GetAsync<List<SonarrEpisodeFile>>($"/api/v3/episodefile?seriesId={seriesId}", ct);

    /// <summary>Returns a single episode file by its Sonarr ID.</summary>
    public Task<Result<SonarrEpisodeFile>> GetEpisodeFileAsync(int episodeFileId, CancellationToken ct = default)
        => GetAsync<SonarrEpisodeFile>($"/api/v3/episodefile/{episodeFileId}", ct);

    /// <summary>Deletes one or more episode files from disk via DELETE /episodefile/bulk.</summary>
    public async Task<Result<bool>> DeleteEpisodeFilesAsync(IEnumerable<int> episodeFileIds, CancellationToken ct = default)
    {
        const string path = "/api/v3/episodefile/bulk";
        try
        {
            var body = new { episodeFileIds = episodeFileIds.ToList() };
            var json = JsonSerializer.Serialize(body);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Delete, path) { Content = content };
            var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return Result<bool>.Ok(true);
            var errorBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Result<bool>.Fail(FormatHttpError(response.StatusCode, errorBody, path));
        }
        catch (Exception ex)
        {
            return HandleException<bool>(ex, path);
        }
    }

    /// <summary>
    /// Returns whether an episode file record still exists: true on 200, false on 404. A transport or
    /// server error is reported as a failed result rather than as "gone".
    /// </summary>
    public async Task<Result<bool>> EpisodeFileExistsAsync(int episodeFileId, CancellationToken ct = default)
    {
        var path = $"/api/v3/episodefile/{episodeFileId}";
        try
        {
            using var response = await _http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) return Result<bool>.Ok(false);
            if (response.IsSuccessStatusCode) return Result<bool>.Ok(true);
            var errorBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Result<bool>.Fail(FormatHttpError(response.StatusCode, errorBody, path));
        }
        catch (Exception ex)
        {
            return HandleException<bool>(ex, path);
        }
    }

    // ── Queue ─────────────────────────────────────────────────────────────────

    /// <summary>Returns the current download queue.</summary>
    public Task<Result<SonarrQueueResponse>> GetQueueAsync(bool includeSeries, CancellationToken ct = default)
        => GetAsync<SonarrQueueResponse>($"/api/v3/queue?includeSeries={includeSeries}&pageSize=100", ct);

    // ── Profiles / root folders ───────────────────────────────────────────────

    /// <summary>Returns all configured quality profiles.</summary>
    public Task<Result<List<SonarrQualityProfile>>> GetQualityProfilesAsync(CancellationToken ct = default)
        => GetAsync<List<SonarrQualityProfile>>("/api/v3/qualityprofile", ct);

    /// <summary>Returns a single quality profile by its Sonarr ID.</summary>
    public Task<Result<SonarrQualityProfile>> GetQualityProfileAsync(int profileId, CancellationToken ct = default)
        => GetAsync<SonarrQualityProfile>($"/api/v3/qualityprofile/{profileId}", ct);

    /// <summary>Returns a single quality profile as raw JSON, preserving every field for a clone-then-POST.</summary>
    public async Task<Result<JsonElement>> GetQualityProfileRawAsync(int profileId, CancellationToken ct = default)
    {
        var path = $"/api/v3/qualityprofile/{profileId}";
        try
        {
            var response = await _http.GetAsync(path, ct).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return Result<JsonElement>.Fail(FormatHttpError(response.StatusCode, body, path));

            using var doc = JsonDocument.Parse(body);
            return Result<JsonElement>.Ok(doc.RootElement.Clone());
        }
        catch (Exception ex)
        {
            return HandleException<JsonElement>(ex, path);
        }
    }

    /// <summary>Creates a quality profile from a complete profile body (an existing profile's JSON minus its id).</summary>
    public async Task<Result<SonarrQualityProfile>> CreateQualityProfileAsync(JsonObject body, CancellationToken ct = default)
    {
        const string path = "/api/v3/qualityprofile";
        try
        {
            using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(path, content, ct).ConfigureAwait(false);
            return await ParseResponseAsync<SonarrQualityProfile>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<SonarrQualityProfile>(ex, path);
        }
    }

    /// <summary>Returns all configured root folders.</summary>
    public Task<Result<List<SonarrRootFolder>>> GetRootFoldersAsync(CancellationToken ct = default)
        => GetAsync<List<SonarrRootFolder>>("/api/v3/rootfolder", ct);

    /// <summary>Returns a single root folder with its full unmapped-folder scan. Uses a 5-minute timeout.</summary>
    public async Task<Result<SonarrRootFolder>> GetRootFolderAsync(int rootFolderId, CancellationToken ct = default)
    {
        var path = $"/api/v3/rootFolder/{rootFolderId}?timeout=false";
        try
        {
            using var slowClient = _httpClientFactory.CreateClient("SonarrSlow");
            var response = await slowClient.GetAsync(path, ct).ConfigureAwait(false);
            return await ParseResponseAsync<SonarrRootFolder>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<SonarrRootFolder>(ex, path);
        }
    }

    /// <summary>Removes a configured root folder mapping. Does not touch files on disk.</summary>
    public Task<Result<bool>> DeleteRootFolderAsync(int rootFolderId, CancellationToken ct = default)
        => DeleteAsync($"/api/v3/rootfolder/{rootFolderId}", ct);

    // ── Library import ────────────────────────────────────────────────────────

    /// <summary>Looks up series by folder name and returns the raw JSON elements (all fields preserved).</summary>
    public async Task<Result<List<JsonElement>>> LookupSeriesRawAsync(string term, CancellationToken ct = default)
    {
        var path = $"/api/v3/series/lookup?term={Uri.EscapeDataString(term)}";
        try
        {
            var response = await _http.GetAsync(path, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return Result<List<JsonElement>>.Fail(FormatHttpError(response.StatusCode, body, path));
            }
            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var elements = doc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
            return Result<List<JsonElement>>.Ok(elements);
        }
        catch (Exception ex)
        {
            return HandleException<List<JsonElement>>(ex, path);
        }
    }

    /// <summary>Imports an array of mutated lookup objects into the Sonarr library.</summary>
    public async Task<Result<List<SonarrSeries>>> ImportSeriesAsync(IEnumerable<JsonElement> series, CancellationToken ct = default)
    {
        const string path = "/api/v3/series/import";
        try
        {
            var json = JsonSerializer.Serialize(series);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(path, content, ct).ConfigureAwait(false);
            return await ParseResponseAsync<List<SonarrSeries>>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<List<SonarrSeries>>(ex, path);
        }
    }

    // ── Commands ──────────────────────────────────────────────────────────────

    /// <summary>Sends a command to Sonarr via POST /api/v3/command.</summary>
    public async Task<Result<SonarrCommandResponse>> SendCommandAsync(string commandName, JsonElement? commandArgs = null, CancellationToken ct = default)
    {
        const string path = "/api/v3/command";
        try
        {
            var bodyObj = new JsonObject { ["name"] = commandName };
            if (commandArgs.HasValue && commandArgs.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in commandArgs.Value.EnumerateObject())
                    bodyObj[prop.Name] = JsonNode.Parse(prop.Value.GetRawText());
            }
            using var content = new StringContent(bodyObj.ToJsonString(), Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(path, content, ct).ConfigureAwait(false);
            return await ParseResponseAsync<SonarrCommandResponse>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<SonarrCommandResponse>(ex, path);
        }
    }

    // ── Wanted / cutoff unmet / missing ───────────────────────────────────────

    /// <summary>Returns all monitored episodes where the quality cutoff has not been met, fetching all pages.</summary>
    public async Task<Result<List<SonarrEpisode>>> GetCutoffUnmetAsync(CancellationToken ct = default)
    {
        const int pageSize = 500;
        var allRecords = new List<SonarrEpisode>();
        int page = 1;

        while (true)
        {
            var path = $"/api/v3/wanted/cutoff?pageSize={pageSize}&page={page}&monitored=true";
            var result = await GetAsync<SonarrWantedCutoffResponse>(path, ct).ConfigureAwait(false);
            if (!result.IsSuccess) return Result<List<SonarrEpisode>>.Fail(result.Error!);

            var records = result.Value!.Records ?? [];
            allRecords.AddRange(records);

            if (allRecords.Count >= result.Value.TotalRecords || records.Count < pageSize)
                break;

            page++;
        }

        return Result<List<SonarrEpisode>>.Ok(allRecords);
    }

    /// <summary>Returns all monitored episodes with no downloaded file, fetching all pages.</summary>
    public async Task<Result<List<SonarrEpisode>>> GetWantedMissingAsync(CancellationToken ct = default)
    {
        const int pageSize = 500;
        var allRecords = new List<SonarrEpisode>();
        int page = 1;

        while (true)
        {
            var path = $"/api/v3/wanted/missing?pageSize={pageSize}&page={page}&monitored=true";
            var result = await GetAsync<SonarrWantedMissingResponse>(path, ct).ConfigureAwait(false);
            if (!result.IsSuccess) return Result<List<SonarrEpisode>>.Fail(result.Error!);

            var records = result.Value!.Records ?? [];
            allRecords.AddRange(records);

            if (allRecords.Count >= result.Value.TotalRecords || records.Count < pageSize)
                break;

            page++;
        }

        return Result<List<SonarrEpisode>>.Ok(allRecords);
    }

    // ── Private HTTP helpers ──────────────────────────────────────────────────

    private async Task<Result<T>> GetAsync<T>(string path, CancellationToken ct)
    {
        try
        {
            var response = await _http.GetAsync(path, ct).ConfigureAwait(false);
            return await ParseResponseAsync<T>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<T>(ex, path);
        }
    }

    private async Task<Result<T>> PostAsync<T>(string path, object body, CancellationToken ct)
    {
        try
        {
            var json = JsonSerializer.Serialize(body);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(path, content, ct).ConfigureAwait(false);
            return await ParseResponseAsync<T>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<T>(ex, path);
        }
    }

    private async Task<Result<T>> PutAsync<T>(string path, T body, CancellationToken ct)
    {
        try
        {
            var json = JsonSerializer.Serialize(body, DeserializeOptions);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = content };
            var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            return await ParseResponseAsync<T>(response, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return HandleException<T>(ex, path);
        }
    }

    private async Task<Result<bool>> DeleteAsync(string path, CancellationToken ct)
    {
        try
        {
            var response = await _http.DeleteAsync(path, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return Result<bool>.Ok(true);
            var errorBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Result<bool>.Fail(FormatHttpError(response.StatusCode, errorBody, path));
        }
        catch (Exception ex)
        {
            return HandleException<bool>(ex, path);
        }
    }

    private async Task<Result<T>> ParseResponseAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            var value = await response.Content.ReadFromJsonAsync<T>(DeserializeOptions, ct).ConfigureAwait(false);
            return value is not null
                ? Result<T>.Ok(value)
                : Result<T>.Fail("Sonarr returned an empty response.");
        }

        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var message = FormatHttpError(response.StatusCode, body, response.RequestMessage?.RequestUri?.PathAndQuery ?? string.Empty);
        _logger.LogWarning("Sonarr API error {StatusCode} on {Path}: {Body}", (int)response.StatusCode, response.RequestMessage?.RequestUri?.PathAndQuery, body);
        return Result<T>.Fail(message);
    }

    private string FormatHttpError(HttpStatusCode statusCode, string body, string path) =>
        statusCode switch
        {
            HttpStatusCode.Unauthorized => "Authentication failed. Check SONARR__APIKEY.",
            HttpStatusCode.NotFound => "Series/resource not found in Sonarr.",
            HttpStatusCode.Conflict => "Series already exists in library.",
            HttpStatusCode.UnprocessableEntity => $"Invalid request: {body}",
            _ => $"Sonarr API error {(int)statusCode}: {body}"
        };

    private Result<T> HandleException<T>(Exception ex, string path)
    {
        var message = ex switch
        {
            TaskCanceledException or TimeoutException =>
                $"Request timed out after {_options.TimeoutMs}ms. Is Sonarr reachable?",
            HttpRequestException =>
                $"Cannot connect to Sonarr at {_options.Url}. Check SONARR_URL.",
            _ => $"Unexpected error calling Sonarr: {ex.Message}"
        };
        _logger.LogWarning(ex, "SonarrClient error on {Path}", path);
        return Result<T>.Fail(message);
    }
}

/// <summary>Discriminated union result type wrapping a success value or an error message.</summary>
/// <typeparam name="T">The success value type.</typeparam>
public sealed record Result<T>
{
    /// <summary>The success value, present when <see cref="IsSuccess"/> is true.</summary>
    public T? Value { get; private init; }

    /// <summary>The error message, present when <see cref="IsSuccess"/> is false.</summary>
    public string? Error { get; private init; }

    /// <summary>True when the operation succeeded and <see cref="Value"/> is populated.</summary>
    public bool IsSuccess { get; private init; }

    private Result() { }

    /// <summary>Creates a successful result with the given value.</summary>
    public static Result<T> Ok(T value) => new() { Value = value, IsSuccess = true };

    /// <summary>Creates a failed result with the given error message.</summary>
    public static Result<T> Fail(string error) => new() { Error = error, IsSuccess = false };
}
