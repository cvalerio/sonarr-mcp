using SonarrMcp.Models;

namespace SonarrMcp.Tests;

/// <summary>Minimal factory helpers for the large positional-record Sonarr models, used across test files.</summary>
internal static class TestFixtures
{
    internal static SonarrSeries MakeSeries(int id, string title, int runtime = 60) => new(
        Id: id, TvdbId: id, ImdbId: null, Title: title, TitleSlug: null, SortTitle: null,
        Year: 2020, Overview: null, Genres: null, Network: null, AirTime: null, Runtime: runtime,
        Status: null, Ended: false, SeriesType: null, SeasonFolder: true, Monitored: true, QualityProfileId: 1,
        RootFolderPath: null, Path: null, Added: null, Images: null, Seasons: null, Statistics: null, Ratings: null);

    internal static SonarrEpisode MakeEpisode(int id, int seriesId, int seasonNumber, int episodeNumber, int episodeFileId) => new(
        Id: id, SeriesId: seriesId, SeasonNumber: seasonNumber, EpisodeNumber: episodeNumber, Title: null,
        AirDate: null, AirDateUtc: null, Overview: null, HasFile: episodeFileId > 0, Monitored: true,
        EpisodeFileId: episodeFileId, AbsoluteEpisodeNumber: null, EpisodeFile: null, Series: null);

    internal static SonarrEpisodeFile MakeFile(
        int id, int seriesId, int seasonNumber, string relativePath, long size,
        string quality = "WEBDL-1080p", SonarrMediaInfo? mediaInfo = null) => new(
        Id: id, SeriesId: seriesId, SeasonNumber: seasonNumber, RelativePath: relativePath, Path: relativePath,
        Size: size, Quality: new SonarrQualityWrapper(new SonarrQualityInfo(1, quality)), MediaInfo: mediaInfo);
}
