using SonarrMcp.Tools;
using Xunit;
using static SonarrMcp.Tests.TestFixtures;

namespace SonarrMcp.Tests;

public sealed class OrphanFileDetectorTests
{
    [Fact]
    public void FindOrphans_FileNotReferencedByAnyEpisode_IsOrphan()
    {
        var files = new List<SonarrMcp.Models.SonarrEpisodeFile>
        {
            MakeFile(1490, 69, 1, "The.Nevers.S01E07.mkv", 100),   // linked below
            MakeFile(9141, 69, 1, "the.nevers.s01e01.1080p.web.h264-glhf.mkv", 200), // orphan
        };
        var episodes = new List<SonarrMcp.Models.SonarrEpisode>
        {
            MakeEpisode(1, 69, 1, 7, episodeFileId: 1490),
        };

        var orphans = OrphanFileDetector.FindOrphans(files, episodes);

        Assert.Single(orphans);
        Assert.Equal(9141, orphans[0].Id);
    }

    [Fact]
    public void FindOrphans_AllFilesLinked_ReturnsEmpty()
    {
        var files = new List<SonarrMcp.Models.SonarrEpisodeFile>
        {
            MakeFile(1, 1, 1, "a.mkv", 100),
            MakeFile(2, 1, 1, "b.mkv", 100),
        };
        var episodes = new List<SonarrMcp.Models.SonarrEpisode>
        {
            MakeEpisode(1, 1, 1, 1, episodeFileId: 1),
            MakeEpisode(2, 1, 1, 2, episodeFileId: 2),
        };

        Assert.Empty(OrphanFileDetector.FindOrphans(files, episodes));
    }

    [Fact]
    public void FindOrphans_TheNeversScenario_FindsExactlySixOrphans()
    {
        // Mirrors the real-world case this tool was built for: 6 renamed duplicate files
        // (9141-9146, glhf/ggez release group, lowercase "the.nevers." naming) sit alongside
        // 6 originally-imported files (1490-1495, BTN release group) for episodes 1-6 and 7-12
        // respectively. Only episodes 7-12 ended up linked; 1-6's duplicates are orphans because
        // Sonarr already had a different file id linked for those episode numbers via a prior
        // import that isn't in this fixture (episodes 1-6 point to file ids in the 90000 range,
        // none of which match 9141-9146).
        var files = new List<SonarrMcp.Models.SonarrEpisodeFile>();
        for (var i = 0; i < 6; i++)
            files.Add(MakeFile(1490 + i, 69, 1, $"The.Nevers.S01E{i + 7:D2}.1080p.WEBRip.AAC2.H.264-BTN.mkv", 2_500_000_000));
        for (var i = 0; i < 6; i++)
            files.Add(MakeFile(9141 + i, 69, 1, $"the.nevers.s01e{i + 1:D2}.1080p.web.h264-glhf.mkv", 4_700_000_000));

        var episodes = new List<SonarrMcp.Models.SonarrEpisode>();
        for (var i = 0; i < 6; i++)
            episodes.Add(MakeEpisode(100 + i, 69, 1, i + 7, episodeFileId: 1490 + i));
        for (var i = 0; i < 6; i++)
            episodes.Add(MakeEpisode(200 + i, 69, 1, i + 1, episodeFileId: 90000 + i)); // linked to a different file id

        var orphans = OrphanFileDetector.FindOrphans(files, episodes);

        Assert.Equal(6, orphans.Count);
        Assert.All(orphans, o => Assert.InRange(o.Id, 9141, 9146));
    }

    [Fact]
    public void FindLinkedFileForSameEpisode_ParsesSxxEyyAndFindsLinkedFile()
    {
        var orphan = MakeFile(9141, 69, 1, "the.nevers.s01e01.1080p.web.h264-glhf.mkv", 200);
        var linkedFile = MakeFile(9131, 69, 1, "The Nevers S01E01 ...-NTb.mkv", 190);
        var episodes = new List<SonarrMcp.Models.SonarrEpisode>
        {
            MakeEpisode(1, 69, 1, 1, episodeFileId: 9131),
        };

        var result = OrphanFileDetector.FindLinkedFileForSameEpisode(orphan, episodes, [orphan, linkedFile]);

        Assert.NotNull(result);
        Assert.Equal(9131, result!.Id);
    }

    [Fact]
    public void FindLinkedFileForSameEpisode_UnparsableFilename_ReturnsNull()
    {
        var orphan = MakeFile(9141, 69, 1, "some-weird-name-with-no-episode-tag.mkv", 200);
        var episodes = new List<SonarrMcp.Models.SonarrEpisode> { MakeEpisode(1, 69, 1, 1, episodeFileId: 9131) };

        var result = OrphanFileDetector.FindLinkedFileForSameEpisode(orphan, episodes, [orphan]);

        Assert.Null(result);
    }

    [Fact]
    public void FindLinkedFileForSameEpisode_EpisodeHasNoLinkedFile_ReturnsNull()
    {
        var orphan = MakeFile(9141, 69, 1, "the.nevers.s01e01.1080p.web.h264-glhf.mkv", 200);
        var episodes = new List<SonarrMcp.Models.SonarrEpisode> { MakeEpisode(1, 69, 1, 1, episodeFileId: 0) };

        var result = OrphanFileDetector.FindLinkedFileForSameEpisode(orphan, episodes, [orphan]);

        Assert.Null(result);
    }
}
