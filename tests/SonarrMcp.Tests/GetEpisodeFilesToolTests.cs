using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;
using static SonarrMcp.Tests.TestFixtures;

namespace SonarrMcp.Tests;

public sealed class GetEpisodeFilesToolTests
{
    [Fact]
    public async Task GetEpisodeFilesAsync_DefaultIncludeMediaInfo_ReturnsPopulatedFields()
    {
        var client = Substitute.For<ISonarrClient>();
        var mediaInfo = new SonarrMediaInfo("h264", 11_500_000, 23.976, "1920x1080", "AC3", 6.0, "eng", "00:42:12");
        client.GetEpisodeFilesAsync(69, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(9141, 69, 1, "the.nevers.s01e01.mkv", 100, mediaInfo: mediaInfo),
        ]));
        var tool = new GetEpisodeFilesTool(client);

        var result = await tool.GetEpisodeFilesAsync(69);

        Assert.Contains("\"videoCodec\":\"h264\"", result);
        Assert.Contains("\"videoBitrate\":11500000", result);
    }

    [Fact]
    public async Task GetEpisodeFilesAsync_MissingMediaInfo_KeysStillPresentAsNull()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFilesAsync(69, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(9141, 69, 1, "old-import.mkv", 100, mediaInfo: null),
        ]));
        var tool = new GetEpisodeFilesTool(client);

        var result = await tool.GetEpisodeFilesAsync(69);

        Assert.Contains("\"videoCodec\":null", result);
        Assert.Contains("\"runTime\":null", result);
    }

    [Fact]
    public async Task GetEpisodeFilesAsync_IncludeMediaInfoFalse_OmitsMediaKeysEntirely()
    {
        var client = Substitute.For<ISonarrClient>();
        var mediaInfo = new SonarrMediaInfo("h264", 11_500_000, 23.976, "1920x1080", "AC3", 6.0, "eng", "00:42:12");
        client.GetEpisodeFilesAsync(69, Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok(
        [
            MakeFile(9141, 69, 1, "the.nevers.s01e01.mkv", 100, mediaInfo: mediaInfo),
        ]));
        var tool = new GetEpisodeFilesTool(client);

        var result = await tool.GetEpisodeFilesAsync(69, includeMediaInfo: false);

        Assert.DoesNotContain("videoCodec", result);
        Assert.DoesNotContain("runTime", result);
    }
}
