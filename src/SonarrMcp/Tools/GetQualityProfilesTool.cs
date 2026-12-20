using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for listing Sonarr's quality profiles in a compact, readable form.</summary>
[McpServerToolType]
public sealed class GetQualityProfilesTool(ISonarrClient sonarr)
{
    /// <summary>
    /// Lists quality profiles. Sonarr's own resource is far too verbose to hand to a client — every known
    /// quality with its nested groups plus one row per custom format — so this returns only the allowed
    /// qualities, the cutoff resolved to a name, the custom formats scored non-zero, and the number of
    /// series on each profile (the figure that says whether changing a profile is local or library-wide).
    /// </summary>
    [McpServerTool(Name = "sonarr_get_quality_profiles")]
    [Description("List quality profiles in a compact form: allowed qualities in profile order (groups " +
                 "expanded), the cutoff resolved to {id, name} rather than a bare number, the custom formats " +
                 "scored non-zero, and seriesCount — how many series use each profile. Pass profileId to get " +
                 "just one. Always returns an array.")]
    public async Task<string> GetQualityProfilesAsync(
        [Description("Optional Sonarr quality profile ID. Omit to list every profile.")] int? profileId = null,
        CancellationToken cancellationToken = default)
    {
        if (profileId is <= 0)
            return ToolHelpers.ErrorJson("sonarr_get_quality_profiles", "profileId must be a positive integer.");

        var libraryTask = sonarr.GetLibraryAsync(cancellationToken);

        List<SonarrQualityProfile> profiles;
        if (profileId.HasValue)
        {
            var single = await sonarr.GetQualityProfileAsync(profileId.Value, cancellationToken);
            if (!single.IsSuccess)
            {
                await libraryTask;
                return ToolHelpers.ErrorJson("sonarr_get_quality_profiles",
                    $"Quality profile {profileId.Value} could not be read: {single.Error}");
            }
            profiles = [single.Value!];
        }
        else
        {
            var all = await sonarr.GetQualityProfilesAsync(cancellationToken);
            if (!all.IsSuccess)
            {
                await libraryTask;
                return ToolHelpers.ErrorJson("sonarr_get_quality_profiles", all.Error!);
            }
            profiles = all.Value ?? [];
        }

        // A failed library read leaves seriesCount null (serialized, not omitted) rather than a
        // misleading 0 — the profiles themselves are still worth returning.
        var libraryResult = await libraryTask;
        var countsByProfile = libraryResult.IsSuccess
            ? (libraryResult.Value ?? [])
                .GroupBy(s => s.QualityProfileId)
                .ToDictionary(g => g.Key, g => g.Count())
            : null;

        var infos = profiles
            .Select(p => QualityProfileMapper.ToInfo(
                p, countsByProfile is null ? null : countsByProfile.GetValueOrDefault(p.Id)))
            .ToList();

        return ToolHelpers.ToJson(infos);
    }
}
