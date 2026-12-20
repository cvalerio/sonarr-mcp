using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class DeleteEpisodeFileToolTests
{
    [Fact]
    public async Task DeleteEpisodeFileAsync_InvalidJson_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "not json");

        Assert.Contains("\"Error\"", result);
        await client.DidNotReceive().GetEpisodeFileAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_EmptyArray_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[]");

        Assert.Contains("\"Error\"", result);
        await client.DidNotReceive().GetEpisodeFileAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_TooManyIds_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new DeleteEpisodeFileTool(client);
        var ids = string.Join(",", Enumerable.Range(1, 201));

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: $"[{ids}]");

        Assert.Contains("\"Error\"", result);
        Assert.Contains("max 200", result);
        await client.DidNotReceive().GetEpisodeFileAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_DefaultConfirmFalse_ResolvesFilesButDoesNotDelete()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 1, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]");

        Assert.Contains("\"dryRun\":true", result);
        Assert.Contains("9141", result);
        await client.DidNotReceive().DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_UnresolvableId_ReportedAsNotFoundInDryRun()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(999, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Fail("not found"));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[999]");

        Assert.Contains("\"dryRun\":true", result);
        Assert.Contains("\"notFound\":[999]", result);
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_ConfirmTrue_DeletesAndRescansTouchedSeries()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 7, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        client.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));
        client.EpisodeFileExistsAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(false));
        client.SendCommandAsync("RescanSeries", Arg.Any<System.Text.Json.JsonElement?>(), Arg.Any<CancellationToken>())
            .Returns(Result<SonarrCommandResponse>.Ok(new SonarrCommandResponse(1, "RescanSeries", "RescanSeries", "queued", null, null, null, null)));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]", confirm: true, rescanAfter: true);

        Assert.Contains("\"dryRun\":false", result);
        Assert.Contains("\"deletedIds\":[9141]", result);
        Assert.Contains("\"rescannedSeriesIds\":[7]", result);
        await client.Received(1).DeleteEpisodeFilesAsync(
            Arg.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { 9141 })), Arg.Any<CancellationToken>());
        await client.Received(1).SendCommandAsync("RescanSeries", Arg.Any<System.Text.Json.JsonElement?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_ConfirmTrueRescanAfterFalse_DeletesWithoutRescan()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 7, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        client.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));
        client.EpisodeFileExistsAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(false));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]", confirm: true, rescanAfter: false);

        Assert.Contains("\"deletedIds\":[9141]", result);
        await client.DidNotReceive().SendCommandAsync(Arg.Any<string>(), Arg.Any<System.Text.Json.JsonElement?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_DryRun_ReportsTotalBytesNotDeletedBytes()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 1, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]");

        Assert.Contains("\"totalBytes\":12345", result);
        Assert.DoesNotContain("deletedBytes", result);
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_ConfirmTrue_ReportsDeletedBytesNotTotalBytes()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 1, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        client.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));
        client.EpisodeFileExistsAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(false));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]", confirm: true, rescanAfter: false);

        Assert.Contains("\"deletedBytes\":12345", result);
        Assert.DoesNotContain("totalBytes", result);
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_ConfirmTrueOnNonexistentId_ReturnsNotFoundWithoutThrowing()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(999, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Fail("not found"));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[999]", confirm: true);

        Assert.Contains("\"notFound\":[999]", result);
        Assert.Contains("\"deletedIds\":[]", result);
        await client.DidNotReceive().DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_BulkDeleteFails_ReportsFailedIds()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 1, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        client.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Fail("Sonarr API error 500: boom"));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]", confirm: true);

        Assert.Contains("\"failed\":[9141]", result);
        Assert.Contains("\"deletedIds\":[]", result);
        await client.DidNotReceive().SendCommandAsync(Arg.Any<string>(), Arg.Any<System.Text.Json.JsonElement?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_FileStillPresent_ReportsFailedAndSkipsRescan()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 7, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        client.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));
        client.EpisodeFileExistsAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]", confirm: true, rescanAfter: true);

        Assert.Contains("\"deletedIds\":[]", result);
        Assert.Contains("\"deletedBytes\":0", result);
        Assert.Contains("\"failed\":[9141]", result);
        Assert.Contains("Rescan skipped", result);
        await client.DidNotReceive().SendCommandAsync(Arg.Any<string>(), Arg.Any<System.Text.Json.JsonElement?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFileAsync_VerificationErrors_ReportsUnverifiedNotDeleted()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 7, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        client.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));
        client.EpisodeFileExistsAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Fail("Connection refused"));
        var tool = new DeleteEpisodeFileTool(client);

        var result = await tool.DeleteEpisodeFileAsync(episodeFileIdsJson: "[9141]", confirm: true);

        Assert.Contains("\"deletedIds\":[]", result);
        Assert.Contains("\"unverified\":[9141]", result);
        Assert.DoesNotContain("\"failed\"", result);
    }
}
