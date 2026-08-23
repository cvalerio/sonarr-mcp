using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for retrieving full details of a single episode.</summary>
[McpServerToolType]
public sealed class GetEpisodeDetailsTool(ISonarrClient sonarr)
{
    /// <summary>Returns full details of a specific episode by its Sonarr ID.</summary>
    [McpServerTool(Name = "sonarr_get_episode_details")]
    [Description("Get full details of a specific episode by its Sonarr-assigned episode ID.")]
    public async Task<string> GetEpisodeDetailsAsync(
        [Description("The Sonarr-assigned numeric ID of the episode.")] int episodeId,
        CancellationToken cancellationToken = default)
    {
        if (episodeId <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_episode_details", "episodeId must be a positive integer.");

        var result = await sonarr.GetEpisodeAsync(episodeId, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_get_episode_details", result.Error!);

        return ToolHelpers.ToJson(result.Value!);
    }
}
