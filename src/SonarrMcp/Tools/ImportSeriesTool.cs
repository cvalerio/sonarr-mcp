using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for importing unmapped folders into the Sonarr library.</summary>
[McpServerToolType]
public sealed class ImportSeriesTool(ISonarrClient sonarr)
{
    private static readonly SemaphoreSlim _importSemaphore = new(5, 5);

    /// <summary>Imports series from unmapped folders into Sonarr using TVDB lookup and the import endpoint.</summary>
    [McpServerTool(Name = "sonarr_import_series")]
    [Description("""
        Import series from unmapped folders into Sonarr. For each folder, looks up the best TVDB match and attempts the import.

        IMPORTANT: If a series already exists in Sonarr (lookup returns id > 0), the import will FAIL — Sonarr rejects it with a conflict error. In that case the tool returns a warning so the caller (user) can manually delete the existing entry first, then retry.

        This matches the exact UI behavior: the UI warns the user when a conflict exists and requires manual deletion before proceeding.
        """)]
    public async Task<string> ImportSeriesAsync(
        [Description("JSON array of import requests. Each element has: folderPath (string, required), folderName (string, required), qualityProfileId (int, optional), monitored (bool, optional, default true), seasonFolder (bool, optional, default true).")] string imports,
        CancellationToken cancellationToken = default)
    {
        List<ImportSeriesRequest>? requests;
        try
        {
            requests = JsonSerializer.Deserialize(imports, SonarrJsonContext.Default.ListImportSeriesRequest);
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson("sonarr_import_series", $"Invalid JSON: {ex.Message}");
        }

        if (requests is null || requests.Count == 0)
            return ToolHelpers.ToJson(new List<ImportSeriesResult>());

        var tasks = requests.Select(async req =>
        {
            if (string.IsNullOrWhiteSpace(req.FolderPath))
                return new ImportSeriesResult(req.FolderName ?? "", false, null, null, null, null, null, null, "folderPath is required.");
            if (string.IsNullOrWhiteSpace(req.FolderName))
                return new ImportSeriesResult(req.FolderPath, false, null, null, null, null, null, null, "folderName is required.");

            await _importSemaphore.WaitAsync(cancellationToken);
            try
            {
                return await ExecuteImportAsync(req, cancellationToken);
            }
            catch (Exception ex)
            {
                return new ImportSeriesResult(req.FolderName, false, null, null, null, null, null, null, ex.Message);
            }
            finally
            {
                _importSemaphore.Release();
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return ToolHelpers.ToJson(results.ToList());
    }

    private async Task<ImportSeriesResult> ExecuteImportAsync(ImportSeriesRequest req, CancellationToken ct)
    {
        // STEP 1: Lookup by folder name
        var lookupResult = await sonarr.LookupSeriesRawAsync(req.FolderName, ct);
        if (!lookupResult.IsSuccess)
            return new ImportSeriesResult(req.FolderName, false, null, null, null, null, null, null, lookupResult.Error);

        var elements = lookupResult.Value!;
        if (elements.Count == 0)
            return new ImportSeriesResult(req.FolderName, false, null, null, null, null, null, null, "No TVDB match found.");

        var first = elements[0];

        // STEP 2: Check for conflict — id > 0 means already in Sonarr
        var id = first.TryGetProperty("id", out var idProp) ? idProp.GetInt32() : 0;
        if (id > 0)
        {
            var existingTitle = first.TryGetProperty("title", out var titleProp) ? titleProp.GetString() : null;
            return new ImportSeriesResult(
                FolderName: req.FolderName,
                Success: false,
                SeriesId: null,
                Title: null,
                Path: null,
                Conflict: true,
                ExistingSeriesId: id,
                ExistingTitle: existingTitle,
                Error: $"Series already exists in Sonarr (id={id}). Delete it first, then retry.");
        }

        // STEP 3: Mutate the lookup object and import
        var seriesNode = JsonNode.Parse(first.GetRawText())!.AsObject();
        seriesNode["path"] = req.FolderPath;
        seriesNode["rootFolderPath"] = req.FolderPath;
        seriesNode["seasonFolder"] = req.SeasonFolder ?? true;
        seriesNode["monitored"] = req.Monitored ?? true;
        if (req.QualityProfileId.HasValue)
            seriesNode["qualityProfileId"] = req.QualityProfileId.Value;
        seriesNode["addOptions"] = new JsonObject
        {
            ["searchForMissingEpisodes"] = false,
            ["addMethod"] = "manual",
            ["monitor"] = "all"
        };

        var mutated = JsonDocument.Parse(seriesNode.ToJsonString()).RootElement.Clone();

        var importResult = await sonarr.ImportSeriesAsync([mutated], ct);
        if (!importResult.IsSuccess)
            return new ImportSeriesResult(req.FolderName, false, null, null, null, null, null, null, importResult.Error);

        var imported = importResult.Value!;
        if (imported.Count == 0)
            return new ImportSeriesResult(req.FolderName, false, null, null, null, null, null, null, "Import returned empty response.");

        var series = imported[0];
        return new ImportSeriesResult(
            FolderName: req.FolderName,
            Success: true,
            SeriesId: series.Id,
            Title: series.Title,
            Path: series.Path,
            Conflict: null,
            ExistingSeriesId: null,
            ExistingTitle: null,
            Error: null);
    }
}
