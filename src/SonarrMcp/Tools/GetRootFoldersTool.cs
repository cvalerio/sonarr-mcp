using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for listing all configured root folders in Sonarr.</summary>
[McpServerToolType]
public sealed class GetRootFoldersTool(ISonarrClient sonarr)
{
    /// <summary>Lists all configured root folders with their IDs, paths, free space and unmapped folder counts.</summary>
    [McpServerTool(Name = "sonarr_get_root_folders")]
    [Description("List all configured root folders with their IDs, paths, free space and count of unmapped folders.")]
    public async Task<string> GetRootFoldersAsync(CancellationToken cancellationToken = default)
    {
        var result = await sonarr.GetRootFoldersAsync(cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_root_folders", result.Error!);

        var folders = (result.Value ?? []).Select(f => new RootFolderInfo(
            Id: f.Id,
            Path: f.Path,
            FreeSpace: f.FreeSpace,
            UnmappedFolderCount: f.UnmappedFolders?.Count ?? 0,
            Accessible: f.Accessible)).ToList();

        return ToolHelpers.ToJson(folders);
    }
}
