using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;
using static SonarrMcp.Tests.TestFixtures;

namespace SonarrMcp.Tests;

public sealed class MultiGetEpisodeFilesToolTests
{
    [Fact]
    public async Task MultiGetEpisodeFilesAsync_TooManyIds_ReturnsErrorStatingLimitAndCount()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new MultiGetEpisodeFilesTool(client);
        var ids = string.Join(",", Enumerable.Range(1, 101));

        var result = await tool.MultiGetEpisodeFilesAsync(seriesIdsJson: $"[{ids}]");

        Assert.Contains("\"Error\"", result);
        Assert.Contains("max 100", result);
        Assert.Contains("101", result);
    }

    [Fact]
    public async Task MultiGetEpisodeFilesAsync_IncludeMediaInfoFalse_UsesCompactShape()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFilesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(1, 1, 1, "a.mkv", 100, mediaInfo: new SonarrMediaInfo("h264", 1000, 24, "1080p", "AC3", 2.0, "eng", "00:20:00")),
        ]));
        var tool = new MultiGetEpisodeFilesTool(client);

        var result = await tool.MultiGetEpisodeFilesAsync(seriesIdsJson: "[1]", includeMediaInfo: false);

        Assert.DoesNotContain("videoCodec", result);
    }

    [Fact]
    public async Task MultiGetEpisodeFilesAsync_IncludeMediaInfoTrue_IncludesMediaFields()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFilesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(1, 1, 1, "a.mkv", 100, mediaInfo: new SonarrMediaInfo("h264", 1000, 24, "1080p", "AC3", 2.0, "eng", "00:20:00")),
        ]));
        var tool = new MultiGetEpisodeFilesTool(client);

        var result = await tool.MultiGetEpisodeFilesAsync(seriesIdsJson: "[1]");

        Assert.Contains("\"videoCodec\":\"h264\"", result);
    }

    [Fact]
    public async Task MultiGetEpisodeFilesAsync_Summarize_AggregatesPerSeasonInsteadOfListingFiles()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetSeriesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<SonarrSeries>.Ok(MakeSeries(1, "X-Files", runtime: 45)));

        var files = Enumerable.Range(1, 218)
            .Select(i => MakeFile(i, 1, 1, $"file{i}.mkv", 500_000_000,
                mediaInfo: new SonarrMediaInfo("h264", 2_000_000, 24, "1080p", "AC3", 2.0, "eng", "00:44:00")))
            .ToList();
        client.GetEpisodeFilesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(files));

        var episodes = Enumerable.Range(1, 218).Select(i => MakeEpisode(i, 1, 1, i, episodeFileId: i)).ToList();
        client.GetEpisodesAsync(1, null, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok(episodes));

        var tool = new MultiGetEpisodeFilesTool(client);

        var result = await tool.MultiGetEpisodeFilesAsync(seriesIdsJson: "[1]", summarize: true);

        Assert.Contains("\"fileCount\":218", result);
        Assert.Contains("\"orphanCount\":0", result);
        Assert.DoesNotContain("relativePath", result);
        Assert.True(result.Length < 2000, $"Expected a compact summarized payload, got {result.Length} chars.");
    }

    [Fact]
    public async Task MultiGetEpisodeFilesAsync_Summarize_MissingRunTimeFallsBackToNominalAndFlagsSource()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetSeriesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<SonarrSeries>.Ok(MakeSeries(1, "Old Show", runtime: 30)));
        client.GetEpisodeFilesAsync(1, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(1, 1, 1, "a.mkv", 100_000_000, mediaInfo: null),
        ]));
        client.GetEpisodesAsync(1, null, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok(
        [
            MakeEpisode(1, 1, 1, 1, episodeFileId: 1),
        ]));

        var tool = new MultiGetEpisodeFilesTool(client);

        var result = await tool.MultiGetEpisodeFilesAsync(seriesIdsJson: "[1]", summarize: true);

        Assert.Contains("\"bitrateSource\":\"nominal\"", result);
    }
}
