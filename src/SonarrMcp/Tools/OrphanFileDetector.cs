using System.Text.RegularExpressions;
using SonarrMcp.Models;

namespace SonarrMcp.Tools;

/// <summary>
/// Deterministic orphan-file detection shared by sonarr_get_orphan_episode_files and the
/// summarize mode of sonarr_multi_get_episode_files. An orphan is a file on disk that no
/// episode's episodeFileId points to — cross-referencing IDs, not parsing filenames.
/// </summary>
internal static class OrphanFileDetector
{
    private static readonly Regex SeasonEpisodeRegex = new(@"[Ss](\d{1,2})[Ee](\d{1,3})", RegexOptions.Compiled);

    /// <summary>Returns the episode files not referenced by any episode's episodeFileId.</summary>
    internal static List<SonarrEpisodeFile> FindOrphans(List<SonarrEpisodeFile> files, List<SonarrEpisode> episodes)
    {
        var linkedIds = new HashSet<int>(episodes.Where(e => e.EpisodeFileId > 0).Select(e => e.EpisodeFileId));
        return files.Where(f => !linkedIds.Contains(f.Id)).ToList();
    }

    /// <summary>
    /// Best-effort enrichment only: parses SxxEyy from the orphan's filename to guess which
    /// episode it belongs to, then returns the file actually linked to that episode (if any).
    /// Returns null whenever the association can't be determined — never guesses at a result.
    /// </summary>
    internal static SonarrEpisodeFile? FindLinkedFileForSameEpisode(
        SonarrEpisodeFile orphan, List<SonarrEpisode> episodes, List<SonarrEpisodeFile> allFiles)
    {
        if (orphan.RelativePath is null) return null;

        var match = SeasonEpisodeRegex.Match(orphan.RelativePath);
        if (!match.Success) return null;

        if (!int.TryParse(match.Groups[2].Value, out var episodeNumber)) return null;

        var episode = episodes.FirstOrDefault(e =>
            e.SeasonNumber == orphan.SeasonNumber && e.EpisodeNumber == episodeNumber);

        if (episode is null || episode.EpisodeFileId <= 0) return null;

        return allFiles.FirstOrDefault(f => f.Id == episode.EpisodeFileId);
    }
}
