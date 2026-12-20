using System.Text.Json;
using System.Text.Json.Nodes;
using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class QualityProfileToolsTests
{
    private const string SourceProfileJson = """
        {
          "id": 4,
          "name": "HD-1080p",
          "upgradeAllowed": true,
          "cutoff": 1001,
          "items": [
            { "id": 0, "quality": { "id": 1, "name": "SDTV" }, "items": [], "allowed": false },
            { "id": 0, "quality": { "id": 7, "name": "Bluray-1080p" }, "items": [], "allowed": true },
            { "id": 1001, "name": "WEB 1080p", "items": [
                { "id": 0, "quality": { "id": 3, "name": "WEBDL-1080p" }, "items": [], "allowed": true },
                { "id": 0, "quality": { "id": 15, "name": "WEBRip-1080p" }, "items": [], "allowed": true }
              ], "allowed": true }
          ],
          "minFormatScore": 0,
          "cutoffFormatScore": 0,
          "minUpgradeFormatScore": 1,
          "formatItems": [
            { "id": 0, "format": 5, "name": "x265", "score": 10 },
            { "id": 0, "format": 6, "name": "Ignored", "score": 0 }
          ]
        }
        """;

    private static SonarrQualityProfile SourceProfile() =>
        JsonSerializer.Deserialize(SourceProfileJson, SonarrJsonContext.Default.SonarrQualityProfile)!;

    private static ISonarrClient ClientWithSource()
    {
        var client = Substitute.For<ISonarrClient>();
        client.GetQualityProfilesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrQualityProfile>>.Ok([SourceProfile()]));
        using var doc = JsonDocument.Parse(SourceProfileJson);
        client.GetQualityProfileRawAsync(4, Arg.Any<CancellationToken>())
            .Returns(Result<JsonElement>.Ok(doc.RootElement.Clone()));
        return client;
    }

    [Fact]
    public void Mapper_ExpandsGroupsAndDropsDisallowedQualities()
    {
        var allowed = QualityProfileMapper.AllowedQualities(SourceProfile().Items);

        Assert.Equal(["Bluray-1080p", "WEBDL-1080p", "WEBRip-1080p"], allowed.Select(q => q.Name));
    }

    [Fact]
    public void Mapper_CutoffCandidatesAreTopLevelItemsOnly()
    {
        var candidates = QualityProfileMapper.CutoffCandidates(SourceProfile().Items);

        Assert.Equal([7, 1001], candidates.Select(c => c.Id));
    }

    [Fact]
    public void Mapper_ResolvesGroupCutoffAndKeepsOnlyScoredFormats()
    {
        var info = QualityProfileMapper.ToInfo(SourceProfile(), seriesCount: 3);

        Assert.Equal(new QualityRef(1001, "WEB 1080p"), info.Cutoff);
        Assert.Single(info.CustomFormatsWithScore);
        Assert.Equal("x265", info.CustomFormatsWithScore[0].Name);
    }

    [Fact]
    public async Task GetQualityProfiles_InvalidId_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new GetQualityProfilesTool(client);

        var result = await tool.GetQualityProfilesAsync(profileId: 0);

        Assert.Contains("\"error\"", result, StringComparison.OrdinalIgnoreCase);
        await client.DidNotReceive().GetLibraryAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateQualityProfile_EmptyName_ReturnsError()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new CreateQualityProfileTool(client);

        var result = await tool.CreateQualityProfileAsync(name: "  ", cloneFromId: 4);

        Assert.Contains("name must be a non-empty string", result);
        await client.DidNotReceive().GetQualityProfilesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateQualityProfile_NameClash_ReturnsErrorCaseInsensitively()
    {
        var tool = new CreateQualityProfileTool(ClientWithSource());

        var result = await tool.CreateQualityProfileAsync(name: "hd-1080P", cloneFromId: 4);

        Assert.Contains("already in use by profile 4", result);
    }

    [Fact]
    public async Task CreateQualityProfile_UnknownSource_ListsAvailableProfiles()
    {
        var tool = new CreateQualityProfileTool(ClientWithSource());

        var result = await tool.CreateQualityProfileAsync(name: "New", cloneFromId: 99);

        Assert.Contains("cloneFromId 99 does not exist", result);
        Assert.Contains("4 (HD-1080p)", result);
    }

    [Fact]
    public async Task CreateQualityProfile_CutoffNestedInGroup_IsRejected()
    {
        var tool = new CreateQualityProfileTool(ClientWithSource());

        var result = await tool.CreateQualityProfileAsync(name: "New", cloneFromId: 4, cutoffQualityId: 3);

        Assert.Contains("cutoffQualityId 3 is not an allowed quality", result);
    }

    [Fact]
    public async Task CreateQualityProfile_DryRun_DescribesPlanWithoutCreating()
    {
        var client = ClientWithSource();
        var tool = new CreateQualityProfileTool(client);

        var result = await tool.CreateQualityProfileAsync(name: "New", cloneFromId: 4, cutoffQualityId: 7);

        Assert.Contains("\"dryRun\":true", result);
        Assert.Contains("\"name\":\"Bluray-1080p\"", result);
        await client.DidNotReceive().CreateQualityProfileAsync(Arg.Any<JsonObject>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateQualityProfile_Confirm_PostsCloneWithoutIdAndWithOverrides()
    {
        var client = ClientWithSource();
        JsonObject? posted = null;
        client.CreateQualityProfileAsync(Arg.Do<JsonObject>(b => posted = b), Arg.Any<CancellationToken>())
            .Returns(Result<SonarrQualityProfile>.Ok(SourceProfile() with { Id = 9, Name = "New" }));
        var tool = new CreateQualityProfileTool(client);

        var result = await tool.CreateQualityProfileAsync(
            name: "New", cloneFromId: 4, upgradeAllowed: false, cutoffQualityId: 7, confirm: true);

        Assert.Contains("\"dryRun\":false", result);
        Assert.Contains("\"seriesCount\":0", result);
        Assert.NotNull(posted);
        Assert.False(posted!.ContainsKey("id"));
        Assert.Equal("New", (string?)posted["name"]);
        Assert.False((bool)posted["upgradeAllowed"]!);
        Assert.Equal(7, (int)posted["cutoff"]!);
        Assert.Equal(3, posted["items"]!.AsArray().Count);
    }
}
