using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for sending commands to Sonarr.</summary>
[McpServerToolType]
public sealed class CommandTool(ISonarrClient sonarr)
{
    /// <summary>Sends a named command to Sonarr and returns the queued command response.</summary>
    [McpServerTool(Name = "sonarr_command")]
    [Description("Send a command to Sonarr via POST /api/v3/command. Use this to trigger immediate actions like SeriesSearch, SeasonSearch, EpisodeSearch, RescanSeries, RefreshSeries, etc.")]
    public async Task<string> SendCommandAsync(
        [Description("The Sonarr command name, e.g. \"SeriesSearch\"")] string commandName,
        [Description("Additional arguments as a JSON object string merged into the command body, e.g. \"{\\\"seriesId\\\": 123}\"")] string? commandArgs = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(commandName))
            return ToolHelpers.ErrorJson("sonarr_command", "commandName is required.");

        JsonElement? args = null;
        if (!string.IsNullOrWhiteSpace(commandArgs))
        {
            try
            {
                using var doc = JsonDocument.Parse(commandArgs);
                args = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                return ToolHelpers.ErrorJson("sonarr_command", "commandArgs must be a valid JSON object string.");
            }
        }

        var result = await sonarr.SendCommandAsync(commandName, args, cancellationToken);
        if (!result.IsSuccess)
            return ToolHelpers.ErrorJson("sonarr_command", result.Error!);

        return ToolHelpers.ToJson(result.Value!);
    }
}
