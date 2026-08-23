using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class DeleteRootFolderToolTests
{
    private static SonarrRootFolder MakeFolder(int id, string path, bool accessible = true) =>
        new(Id: id, Path: path, FreeSpace: 1000, Accessible: accessible, UnmappedFolders: null);

    [Fact]
    public async Task DeleteRootFolderAsync_InvalidId_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new DeleteRootFolderTool(client);

        var result = await tool.DeleteRootFolderAsync(rootFolderId: 0);

        Assert.Contains("\"Error\"", result);
        await client.DidNotReceive().GetRootFoldersAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteRootFolderAsync_DefaultConfirmFalse_ReportsWithoutDeleting()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetRootFoldersAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrRootFolder>>.Ok([MakeFolder(2, "/tv/TempVideos", accessible: false)]));
        var tool = new DeleteRootFolderTool(client);

        var result = await tool.DeleteRootFolderAsync(rootFolderId: 2);

        Assert.Contains("\"dryRun\":true", result);
        Assert.Contains("\"found\":true", result);
        Assert.Contains("\"deleted\":false", result);
        await client.DidNotReceive().DeleteRootFolderAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteRootFolderAsync_NotFound_ReportsFoundFalseWithoutDeleting()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetRootFoldersAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrRootFolder>>.Ok([MakeFolder(1, "/tv")]));
        var tool = new DeleteRootFolderTool(client);

        var result = await tool.DeleteRootFolderAsync(rootFolderId: 999, confirm: true);

        Assert.Contains("\"found\":false", result);
        await client.DidNotReceive().DeleteRootFolderAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteRootFolderAsync_ConfirmTrue_DeletesAndReportsSuccess()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetRootFoldersAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrRootFolder>>.Ok([MakeFolder(2, "/tv/TempVideos", accessible: false)]));
        client.DeleteRootFolderAsync(2, Arg.Any<CancellationToken>()).Returns(Result<bool>.Ok(true));
        var tool = new DeleteRootFolderTool(client);

        var result = await tool.DeleteRootFolderAsync(rootFolderId: 2, confirm: true);

        Assert.Contains("\"dryRun\":false", result);
        Assert.Contains("\"deleted\":true", result);
        await client.Received(1).DeleteRootFolderAsync(2, Arg.Any<CancellationToken>());
    }
}
