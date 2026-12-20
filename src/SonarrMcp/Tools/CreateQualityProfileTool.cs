using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrMcp.Tools;

/// <summary>MCP tool for creating a quality profile by cloning an existing one.</summary>
[McpServerToolType]
public sealed class CreateQualityProfileTool(ISonarrClient sonarr)
{
    private const string ToolName = "sonarr_create_quality_profile";

    /// <summary>
    /// Creates a quality profile by cloning an existing one: the source profile's JSON is taken as-is,
    /// its id dropped, and only name / upgradeAllowed / cutoff replaced. The <c>items</c> array is never
    /// rebuilt by hand — it carries nested quality groups, and a malformed one is accepted by Sonarr and
    /// yields a profile that behaves unpredictably. The constraints Sonarr would reject with a bare 400
    /// (duplicate name, cutoff outside the allowed qualities, unknown source profile) are checked first.
    /// </summary>
    [McpServerTool(Name = "sonarr_create_quality_profile")]
    [Description("Create a quality profile by cloning an existing one. The allowed-quality list is copied " +
                 "verbatim from cloneFromId; only the name, upgradeAllowed and (optionally) the cutoff differ. " +
                 "Set confirm=true to actually create it; with confirm=false (default) the tool reports what it " +
                 "would create without touching Sonarr. Assign the new profile to series with " +
                 "sonarr_update_series_batch. There is deliberately no tool to update or delete a profile.")]
    public async Task<string> CreateQualityProfileAsync(
        [Description("Name for the new profile. Must not collide with an existing profile name.")] string name,
        [Description("ID of an existing profile to clone the quality list from.")] int cloneFromId,
        [Description("Whether Sonarr may upgrade existing files up to the cutoff. Default true.")] bool upgradeAllowed = true,
        [Description("Optional cutoff: the ID of an allowed quality or quality group in the cloned profile. " +
                     "Omit to keep the source profile's cutoff.")] int? cutoffQualityId = null,
        [Description("Must be true to actually create the profile. Default false = dry run.")] bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        var profileName = (name ?? string.Empty).Trim();
        if (profileName.Length == 0)
            return ToolHelpers.ErrorJson(ToolName, "name must be a non-empty string.");

        if (cloneFromId <= 0)
            return ToolHelpers.ErrorJson(ToolName, "cloneFromId must be a positive integer.");

        var existingResult = await sonarr.GetQualityProfilesAsync(cancellationToken);
        if (!existingResult.IsSuccess)
            return ToolHelpers.ErrorJson(ToolName, existingResult.Error!);

        var existing = existingResult.Value ?? [];

        var clash = existing.FirstOrDefault(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase));
        if (clash is not null)
            return ToolHelpers.ErrorJson(ToolName,
                $"Quality profile name '{profileName}' is already in use by profile {clash.Id}. Choose a different name.");

        if (!existing.Any(p => p.Id == cloneFromId))
            return ToolHelpers.ErrorJson(ToolName,
                $"cloneFromId {cloneFromId} does not exist. Available profiles: {Describe(existing)}.");

        var rawResult = await sonarr.GetQualityProfileRawAsync(cloneFromId, cancellationToken);
        if (!rawResult.IsSuccess)
            return ToolHelpers.ErrorJson(ToolName, $"Could not read profile {cloneFromId}: {rawResult.Error}");

        SonarrQualityProfile? source;
        JsonObject? body;
        try
        {
            source = rawResult.Value.Deserialize(SonarrJsonContext.Default.SonarrQualityProfile);
            body = JsonNode.Parse(rawResult.Value.GetRawText()) as JsonObject;
        }
        catch (JsonException ex)
        {
            return ToolHelpers.ErrorJson(ToolName, $"Could not parse profile {cloneFromId}: {ex.Message}");
        }

        if (source is null || body is null)
            return ToolHelpers.ErrorJson(ToolName, $"Profile {cloneFromId} was returned in an unexpected shape.");

        var candidates = QualityProfileMapper.CutoffCandidates(source.Items);
        if (cutoffQualityId.HasValue && !candidates.Any(c => c.Id == cutoffQualityId.Value))
        {
            return ToolHelpers.ErrorJson(ToolName,
                $"cutoffQualityId {cutoffQualityId.Value} is not an allowed quality in the resulting profile. " +
                $"Allowed cutoff IDs: {Describe(candidates)}.");
        }

        var cutoff = cutoffQualityId ?? source.Cutoff;
        var cutoffRef = QualityProfileMapper.ResolveCutoff(source.Items, cutoff);
        var allowed = QualityProfileMapper.AllowedQualities(source.Items);

        if (!confirm)
        {
            var plan = new CreateQualityProfilePlan(
                Name: profileName,
                ClonedFrom: new QualityRef(source.Id, source.Name),
                UpgradeAllowed: upgradeAllowed,
                Cutoff: cutoffRef,
                AllowedQualities: allowed.Select(q => q.Name ?? $"quality {q.Id}").ToList());

            return ToolHelpers.ToJson(new CreateQualityProfileResult(
                DryRun: true, WouldCreate: plan, Created: null,
                Message: "Dry run: no profile created. Call again with confirm=true to proceed."));
        }

        body.Remove("id");
        body["name"] = profileName;
        body["upgradeAllowed"] = upgradeAllowed;
        body["cutoff"] = cutoff;

        var createResult = await sonarr.CreateQualityProfileAsync(body, cancellationToken);
        if (!createResult.IsSuccess)
            return ToolHelpers.ErrorJson(ToolName, createResult.Error!);

        // A profile that was just created cannot have series on it yet, so the count is 0 by
        // construction — no need to pull the whole library to say so.
        var created = QualityProfileMapper.ToInfo(createResult.Value!, seriesCount: 0);
        return ToolHelpers.ToJson(new CreateQualityProfileResult(
            DryRun: false, WouldCreate: null, Created: created,
            Message: $"Created quality profile {created.Id} '{created.Name}'. " +
                     "Assign it to series with sonarr_update_series_batch."));
    }

    private static string Describe(IEnumerable<SonarrQualityProfile> profiles) =>
        string.Join(", ", profiles.Select(p => $"{p.Id} ({p.Name})"));

    private static string Describe(IEnumerable<QualityRef> refs) =>
        string.Join(", ", refs.Select(r => $"{r.Id} ({r.Name ?? "unnamed"})"));
}
