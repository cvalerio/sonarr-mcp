using SonarrMcp.Models;

namespace SonarrMcp.Tools;

/// <summary>
/// Shared mapping from Sonarr's verbose quality profile resource to the compact MCP output shape used
/// by the quality profile tools.
/// </summary>
internal static class QualityProfileMapper
{
    /// <summary>Maps a full Sonarr profile to the compact shape. <paramref name="seriesCount"/> is null when unknown.</summary>
    internal static QualityProfileInfo ToInfo(SonarrQualityProfile profile, int? seriesCount) => new(
        Id: profile.Id,
        Name: profile.Name,
        UpgradeAllowed: profile.UpgradeAllowed,
        Cutoff: ResolveCutoff(profile.Items, profile.Cutoff),
        AllowedQualities: AllowedQualities(profile.Items),
        MinFormatScore: profile.MinFormatScore,
        CutoffFormatScore: profile.CutoffFormatScore,
        MinUpgradeFormatScore: profile.MinUpgradeFormatScore,
        CustomFormatsWithScore: ScoredCustomFormats(profile.FormatItems),
        SeriesCount: seriesCount);

    /// <summary>
    /// The allowed qualities in profile order, with groups expanded into the qualities they contain.
    /// Qualities the profile does not allow are dropped.
    /// </summary>
    internal static List<QualityRef> AllowedQualities(List<SonarrQualityProfileItem>? items)
    {
        var allowed = new List<QualityRef>();

        foreach (var item in items ?? [])
        {
            if (!item.Allowed) continue;

            if (item.Items is { Count: > 0 })
            {
                foreach (var grouped in item.Items)
                {
                    if (grouped.Quality is not null)
                        allowed.Add(new QualityRef(grouped.Quality.Id, grouped.Quality.Name));
                }
            }
            else if (item.Quality is not null)
            {
                allowed.Add(new QualityRef(item.Quality.Id, item.Quality.Name));
            }
        }

        return allowed;
    }

    /// <summary>
    /// The entries a profile's cutoff may legally point at: Sonarr matches the cutoff against the
    /// top-level items only — a group by its group ID, an ungrouped quality by its quality ID —
    /// never against a quality nested inside a group.
    /// </summary>
    internal static List<QualityRef> CutoffCandidates(List<SonarrQualityProfileItem>? items)
    {
        var candidates = new List<QualityRef>();

        foreach (var item in items ?? [])
        {
            if (!item.Allowed) continue;

            if (item.Id > 0)
                candidates.Add(new QualityRef(item.Id, item.Name));
            else if (item.Quality is not null)
                candidates.Add(new QualityRef(item.Quality.Id, item.Quality.Name));
        }

        return candidates;
    }

    /// <summary>
    /// Resolves a numeric cutoff to {id, name}. A bare number is unreadable, and it may name either a
    /// single quality or a quality group. Returns the ID with a null name if nothing matches.
    /// </summary>
    internal static QualityRef ResolveCutoff(List<SonarrQualityProfileItem>? items, int cutoff)
    {
        foreach (var item in items ?? [])
        {
            if (item.Id > 0 && item.Id == cutoff)
                return new QualityRef(cutoff, item.Name);

            if (item.Quality?.Id == cutoff)
                return new QualityRef(cutoff, item.Quality.Name);

            foreach (var grouped in item.Items ?? [])
            {
                if (grouped.Quality?.Id == cutoff)
                    return new QualityRef(cutoff, grouped.Quality.Name);
            }
        }

        return new QualityRef(cutoff, null);
    }

    /// <summary>The custom formats that actually influence this profile — i.e. those scored non-zero.</summary>
    internal static List<CustomFormatScore> ScoredCustomFormats(List<SonarrQualityProfileFormatItem>? formatItems) =>
        (formatItems ?? [])
            .Where(f => f.Score != 0)
            .Select(f => new CustomFormatScore(f.Format > 0 ? f.Format : f.Id, f.Name, f.Score))
            .ToList();
}
