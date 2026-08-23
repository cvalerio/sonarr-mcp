using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for removing a configured root folder from Sonarr.</summary>
[McpServerToolType]
public sealed class DeleteRootFolderTool(ISonarrClient sonarr)
{
    /// <summary>Removes a root folder mapping from Sonarr's configuration. Does not touch files on disk.</summary>
    [McpServerTool(Name = "sonarr_delete_root_folder")]
    [Description("Remove a configured root folder from Sonarr. Only removes the mapping in Sonarr's configuration; does not delete anything on disk.")]
    public async Task<string> DeleteRootFolderAsync(
        [Description("The Sonarr-assigned numeric ID of the root folder to remove.")] int rootFolderId,
        CancellationToken cancellationToken = default)
    {
        if (rootFolderId <= 0)
            return ToolHelpers.ErrorJson("sonarr_delete_root_folder", "rootFolderId must be a positive integer.");

        var result = await sonarr.DeleteRootFolderAsync(rootFolderId, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_delete_root_folder", result.Error!);

        return ToolHelpers.ToJson(new SuccessResponse(true));
    }
}
