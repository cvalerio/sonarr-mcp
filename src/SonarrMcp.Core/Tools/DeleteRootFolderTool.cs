using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for removing a configured root folder from Sonarr.</summary>
[McpServerToolType]
public sealed class DeleteRootFolderTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Removes a root folder mapping from Sonarr's configuration. Does not touch files on disk —
    /// still defaults to a dry run for consistency with the other delete tool in this MCP and to
    /// let a caller confirm the folder/id it resolved before acting on it.
    /// </summary>
    [McpServerTool(Name = "sonarr_delete_root_folder")]
    [Description("Remove a configured root folder from Sonarr. Only removes the mapping in Sonarr's " +
                 "configuration; does not delete anything on disk. Set confirm=true to actually remove it; " +
                 "with confirm=false (default) the tool reports the folder it would remove without touching anything.")]
    public async Task<string> DeleteRootFolderAsync(
        [Description("The Sonarr-assigned numeric ID of the root folder to remove.")] int rootFolderId,
        [Description("Must be true to actually remove the root folder. Default false = dry run.")] bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        if (rootFolderId <= 0)
            return ToolHelpers.ErrorJson("sonarr_delete_root_folder", "rootFolderId must be a positive integer.");

        var foldersResult = await sonarr.GetRootFoldersAsync(cancellationToken);
        if (!foldersResult.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_delete_root_folder", foldersResult.Error!);

        var folder = (foldersResult.Value ?? []).FirstOrDefault(f => f.Id == rootFolderId);
        if (folder is null)
        {
            return ToolHelpers.ToJson(new DeleteRootFolderResult(
                DryRun: !confirm, Found: false, Id: rootFolderId, Path: null, Accessible: null,
                Deleted: false, Error: null, Message: $"Root folder {rootFolderId} not found."));
        }

        if (!confirm)
        {
            return ToolHelpers.ToJson(new DeleteRootFolderResult(
                DryRun: true, Found: true, Id: folder.Id, Path: folder.Path, Accessible: folder.Accessible,
                Deleted: false, Error: null, Message: "Dry run: not removed. Call again with confirm=true to proceed."));
        }

        var deleteResult = await sonarr.DeleteRootFolderAsync(rootFolderId, cancellationToken);
        return ToolHelpers.ToJson(new DeleteRootFolderResult(
            DryRun: false, Found: true, Id: folder.Id, Path: folder.Path, Accessible: folder.Accessible,
            Deleted: deleteResult.IsSuccess, Error: deleteResult.IsSuccess ? null : deleteResult.Error, Message: null));
    }
}
