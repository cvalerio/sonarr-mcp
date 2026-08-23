using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for removing series from the Sonarr library.</summary>
[McpServerToolType]
public sealed class DeleteSeriesTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Removes a series from the Sonarr library. Optionally deletes files from disk
    /// and/or adds the series to the import list exclusion list.
    /// </summary>
    [McpServerTool(Name = "sonarr_delete_series")]
    [Description("Remove a series from the Sonarr library. Optionally delete files from disk.")]
    public async Task<string> DeleteSeriesAsync(
        [Description("The Sonarr-assigned numeric ID of the series to delete.")] int seriesId,
        [Description("If true, also deletes the series files from disk (default: false).")] bool deleteFiles = false,
        [Description("If true, adds the series to the import list exclusion list so it won't be re-imported (default: false).")] bool addImportListExclusion = false,
        CancellationToken cancellationToken = default)
    {
        if (seriesId <= 0)
            return ToolHelpers.ErrorJson("sonarr_delete_series", "seriesId must be a positive integer.");

        var result = await sonarr.DeleteSeriesAsync(seriesId, deleteFiles, addImportListExclusion, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_delete_series", result.Error!);

        return ToolHelpers.ToJson(new SuccessResponse(true));
    }
}
