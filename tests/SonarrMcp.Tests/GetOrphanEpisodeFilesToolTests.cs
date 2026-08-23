using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;
using static SonarrMcp.Tests.TestFixtures;

namespace SonarrMcp.Tests;

public sealed class GetOrphanEpisodeFilesToolTests
{
    [Fact]
    public async Task GetOrphanEpisodeFilesAsync_NullSeriesIds_ScansEntireLibrary()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Ok(
        [
            MakeSeries(69, "The Nevers"),
            MakeSeries(45, "Stargirl"),
        ]));

        client.GetEpisodeFilesAsync(69, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(1490, 69, 1, "The.Nevers.S01E07.mkv", 100),
            MakeFile(9141, 69, 1, "the.nevers.s01e01.1080p.web.h264-glhf.mkv", 200),
        ]));
        client.GetEpisodesAsync(69, null, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok(
        [
            MakeEpisode(1, 69, 1, 7, episodeFileId: 1490),
        ]));

        client.GetEpisodeFilesAsync(45, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(1165, 45, 2, "Stargirl.S02E01.mkv", 100),
        ]));
        client.GetEpisodesAsync(45, null, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok(
        [
            MakeEpisode(2, 45, 2, 1, episodeFileId: 1165),
        ]));

        var tool = new GetOrphanEpisodeFilesTool(client);

        var result = await tool.GetOrphanEpisodeFilesAsync(seriesIdsJson: null);

        Assert.Contains("\"seriesScanned\":2", result);
        Assert.Contains("\"totalFiles\":3", result);
        Assert.Contains("\"orphanCount\":1", result);
        Assert.Contains("9141", result);
        await client.Received(1).GetEpisodeFilesAsync(45, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOrphanEpisodeFilesAsync_ExplicitSeriesIds_OnlyScansThoseSeries()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Ok(
        [
            MakeSeries(69, "The Nevers"),
            MakeSeries(45, "Stargirl"),
        ]));
        client.GetEpisodeFilesAsync(69, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok([]));
        client.GetEpisodesAsync(69, null, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok([]));

        var tool = new GetOrphanEpisodeFilesTool(client);

        var result = await tool.GetOrphanEpisodeFilesAsync(seriesIdsJson: "[69]");

        Assert.Contains("\"seriesScanned\":1", result);
        await client.DidNotReceive().GetEpisodeFilesAsync(45, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOrphanEpisodeFilesAsync_NoOrphans_LinkedFileFieldStillPresentAsNull()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Ok(
        [
            MakeSeries(1, "Show"),
        ]));

        var orphanFile = MakeFile(9141, 1, 1, "unparsable-name.mkv", 100);
        client.GetEpisodeFilesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok([orphanFile]));
        client.GetEpisodesAsync(1, null, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok([]));

        var tool = new GetOrphanEpisodeFilesTool(client);

        var result = await tool.GetOrphanEpisodeFilesAsync(seriesIdsJson: "[1]");

        Assert.Contains("\"orphanCount\":1", result);
        Assert.Contains("\"linkedFileForSameEpisode\":null", result);
    }

    [Fact]
    public async Task GetOrphanEpisodeFilesAsync_InvalidJson_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new GetOrphanEpisodeFilesTool(client);

        var result = await tool.GetOrphanEpisodeFilesAsync(seriesIdsJson: "not json");

        Assert.Contains("\"Error\"", result);
        await client.DidNotReceive().GetLibraryAsync(Arg.Any<CancellationToken>());
    }
}
