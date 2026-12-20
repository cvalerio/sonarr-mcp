using System.Text.Json;
using NSubstitute;
using SonarrMcp.Models;
using SonarrMcp.Services;
using Xunit;

namespace SonarrCli.Tests;

public class CliTests : IDisposable
{
    private readonly CliHarness _cli = new();
    private ISonarrClient Sonarr => _cli.Sonarr;

    public void Dispose() => _cli.Dispose();

    private void LookupReturns(params SonarrLookupResult[] results)
    {
        Sonarr.LookupSeriesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrLookupResult>>.Ok(results.ToList()));
        Sonarr.GetLibraryAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrSeries>>.Ok([]));
    }

    private void SeriesRoundTrips(int id, List<SonarrSeason>? seasons = null)
    {
        Sonarr.GetSeriesAsync(id, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrSeries>.Ok(CliHarness.Series(id, seasons: seasons)));
        Sonarr.UpdateSeriesAsync(id, Arg.Any<SonarrSeries>(), Arg.Any<CancellationToken>())
            .Returns(ci => Result<SonarrSeries>.Ok(ci.ArgAt<SonarrSeries>(1)));
    }

    private static string ErrorOf(string stdout)
    {
        using var doc = JsonDocument.Parse(stdout);
        return doc.RootElement.GetProperty("Error").GetString()!;
    }

    // ── Output contract ──────────────────────────────────────────────────────

    [Fact]
    public async Task Search_PassesQueryAndLimit_AndPrintsToolJsonOnOneLine()
    {
        LookupReturns(CliHarness.Lookup(1, "Lost"), CliHarness.Lookup(2, "Lost Girl"), CliHarness.Lookup(3, "Lost in Space"));

        var r = await _cli.RunAsync(["search", "lost", "--limit", "2"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).LookupSeriesAsync("lost", Arg.Any<CancellationToken>());
        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Equal(2, doc.RootElement.GetArrayLength());
        Assert.Equal("Lost", doc.RootElement[0].GetProperty("Title").GetString());
        Assert.DoesNotContain('\n', r.Stdout.TrimEnd());
        Assert.Equal("", r.Stderr);
    }

    [Fact]
    public async Task Search_DefaultLimitIsFive()
    {
        LookupReturns(Enumerable.Range(1, 8).Select(i => CliHarness.Lookup(i, $"S{i}")).ToArray());

        var r = await _cli.RunAsync(["search", "s"]);

        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Equal(5, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task ToolErrorEnvelope_ExitsWithOne()
    {
        Sonarr.LookupSeriesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrLookupResult>>.Fail("boom"));
        Sonarr.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Ok([]));

        var r = await _cli.RunAsync(["search", "lost"]);

        Assert.Equal(1, r.ExitCode);
        Assert.Contains("boom", ErrorOf(r.Stdout));
    }

    [Fact]
    public async Task ToolValidationError_ExitsWithOne()
    {
        var r = await _cli.RunAsync(["search", "lost", "--limit", "99"]);

        Assert.Equal(1, r.ExitCode);
        Assert.Contains("limit must be between 1 and 20", r.Stdout);
    }

    [Fact]
    public async Task ParseError_ExitsWithTwo_AndKeepsStdoutClean()
    {
        var missingArg = await _cli.RunAsync(["search"]);
        Assert.Equal(2, missingArg.ExitCode);
        Assert.Equal("", missingArg.Stdout);
        Assert.NotEqual("", missingArg.Stderr);

        var unknown = await _cli.RunAsync(["frobnicate"]);
        Assert.Equal(2, unknown.ExitCode);
        Assert.Equal("", unknown.Stdout);

        var badInt = await _cli.RunAsync(["series", "abc"]);
        Assert.Equal(2, badInt.ExitCode);

        var badFilter = await _cli.RunAsync(["library", "--filter", "nope"]);
        Assert.Equal(2, badFilter.ExitCode);
    }

    [Fact]
    public async Task Help_PrintsToStdoutAndExitsZero()
    {
        var r = await _cli.RunAsync(["--help"], withConfig: false);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains("Command-line client for Sonarr v3", r.Stdout);
    }

    public static TheoryData<string> AllCommands =>
    [
        "status", "search", "search-many", "library", "series", "series-many", "add", "update", "update-many",
        "delete", "seasons", "season-monitor", "episodes", "episode", "monitor-episodes", "cutoff-unmet",
        "wanted-missing", "episode-files", "episode-files-many", "orphan-files", "delete-episode-files", "queue",
        "quality-profiles", "create-quality-profile", "root-folders", "unmapped", "delete-root-folder", "import",
        "command", "config", "skill"
    ];

    [Theory]
    [MemberData(nameof(AllCommands))]
    public async Task EveryCommand_IsRegisteredAndHasHelp(string command)
    {
        var r = await _cli.RunAsync([command, "--help"], withConfig: false);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains(command, r.Stdout);
    }

    [Fact]
    public async Task Pretty_IndentsOutput()
    {
        LookupReturns(CliHarness.Lookup(1, "Lost"));

        var r = await _cli.RunAsync(["search", "lost", "--pretty"]);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains("\n  ", r.Stdout);
        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Equal(1, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Pretty_KeepsNonAsciiReadable()
    {
        LookupReturns(CliHarness.Lookup(1, "Café & Ünïcode"));

        var r = await _cli.RunAsync(["search", "cafe", "--pretty"]);

        Assert.Contains("Café & Ünïcode", r.Stdout);
    }

    [Fact]
    public async Task Cancellation_ExitsWith130()
    {
        Sonarr.GetSystemStatusAsync(Arg.Any<CancellationToken>())
            .Returns<Task<Result<SonarrSystemStatus>>>(_ => throw new OperationCanceledException());
        Sonarr.GetHealthAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrHealthCheck>>.Ok([]));

        var r = await _cli.RunAsync(["status"]);

        Assert.Equal(130, r.ExitCode);
        Assert.Equal("", r.Stdout);
    }

    // ── JSON input forms ─────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateMany_AcceptsInlineJson()
    {
        SeriesRoundTrips(5);

        var r = await _cli.RunAsync(["update-many", "--json", """[{"seriesId":5,"monitored":false}]"""]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(5, Arg.Is<SonarrSeries>(s => !s.Monitored), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateMany_ReadsJsonFromFile()
    {
        var file = _cli.WriteFile("updates.json", """[{"seriesId":6,"qualityProfileId":4}]""");
        SeriesRoundTrips(6);

        var r = await _cli.RunAsync(["update-many", "--json", "@" + file]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(6, Arg.Is<SonarrSeries>(s => s.QualityProfileId == 4), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateMany_ReadsJsonFromStdin()
    {
        SeriesRoundTrips(7);

        var r = await _cli.RunAsync(["update-many", "--json", "-"], stdin: """[{"seriesId":7,"monitored":false}]""");

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(7, Arg.Any<SonarrSeries>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MissingJsonFile_IsErrorEnvelope()
    {
        var r = await _cli.RunAsync(["update-many", "--json", "@does-not-exist.json"]);

        Assert.Equal(1, r.ExitCode);
        Assert.Contains("not found", ErrorOf(r.Stdout));
    }

    [Fact]
    public async Task MalformedJsonInput_IsErrorEnvelope()
    {
        var r = await _cli.RunAsync(["add", "--json", "[{not json"]);

        Assert.Equal(1, r.ExitCode);
        Assert.Contains("Invalid JSON", ErrorOf(r.Stdout));
    }

    [Fact]
    public async Task UpdateMany_RequiresJson()
    {
        var r = await _cli.RunAsync(["update-many"]);

        Assert.Equal(2, r.ExitCode);
    }

    [Fact]
    public async Task PositionalIdsAndJsonTogether_IsError()
    {
        var r = await _cli.RunAsync(["series-many", "1", "--json", "[2]"]);

        Assert.Equal(1, r.ExitCode);
        Assert.Contains("not both", ErrorOf(r.Stdout));
    }

    // ── Command → tool mapping ───────────────────────────────────────────────

    [Fact]
    public async Task Status_CallsStatusAndHealth()
    {
        Sonarr.GetSystemStatusAsync(Arg.Any<CancellationToken>())
            .Returns(Result<SonarrSystemStatus>.Ok(new SonarrSystemStatus("4.0.0", null, false, null, null, null)));
        Sonarr.GetHealthAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrHealthCheck>>.Ok([]));

        var r = await _cli.RunAsync(["status"]);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains("4.0.0", r.Stdout);
    }

    [Fact]
    public async Task SearchMany_BuildsRequestsFromPositionalQueries()
    {
        LookupReturns(CliHarness.Lookup(1, "X"));

        var r = await _cli.RunAsync(["search-many", "lost", "the wire", "-l", "1"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).LookupSeriesAsync("lost", Arg.Any<CancellationToken>());
        await Sonarr.Received(1).LookupSeriesAsync("the wire", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchMany_WithoutInput_IsError()
    {
        var r = await _cli.RunAsync(["search-many"]);

        Assert.Equal(1, r.ExitCode);
    }

    [Fact]
    public async Task Library_PassesFilterAndSearch()
    {
        Sonarr.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Ok(
            [CliHarness.Series(1, "Lost", monitored: true), CliHarness.Series(2, "Lost Girl", monitored: false), CliHarness.Series(3, "Fargo")]));

        var r = await _cli.RunAsync(["library", "-f", "monitored", "-s", "lost"]);

        Assert.Equal(0, r.ExitCode);
        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Equal(1, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Series_And_SeriesMany_FetchEveryId()
    {
        Sonarr.GetSeriesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci => Result<SonarrSeries>.Ok(CliHarness.Series(ci.ArgAt<int>(0))));

        var one = await _cli.RunAsync(["series", "4"]);
        var many = await _cli.RunAsync(["series-many", "1", "2", "3"]);
        var json = await _cli.RunAsync(["series-many", "--json", "[8,9]"]);

        Assert.Equal(0, one.ExitCode);
        Assert.Equal(0, many.ExitCode);
        Assert.Equal(0, json.ExitCode);
        await Sonarr.Received(6).GetSeriesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetSeriesAsync(9, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_AppliesOptionsToEveryId()
    {
        Sonarr.GetQualityProfilesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrQualityProfile>>.Ok([new SonarrQualityProfile(1, "Any")]));
        Sonarr.GetRootFoldersAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrRootFolder>>.Ok([new SonarrRootFolder(1, "/tv", 0)]));
        Sonarr.LookupSeriesByTvdbIdAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrLookupResult>>.Fail("not found"));

        var r = await _cli.RunAsync(["add", "10", "20", "--quality-profile-id", "7", "--monitored", "false"]);

        await Sonarr.Received(1).LookupSeriesByTvdbIdAsync(10, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).LookupSeriesByTvdbIdAsync(20, Arg.Any<CancellationToken>());
        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
    }

    [Fact]
    public async Task Add_AcceptsCamelCaseJson()
    {
        Sonarr.GetQualityProfilesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrQualityProfile>>.Ok([new SonarrQualityProfile(1, "Any")]));
        Sonarr.GetRootFoldersAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrRootFolder>>.Ok([new SonarrRootFolder(1, "/tv", 0)]));
        Sonarr.LookupSeriesByTvdbIdAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrLookupResult>>.Fail("not found"));

        await _cli.RunAsync(["add", "--json", """[{"tvdbId":81189,"seasonFolder":false}]"""]);

        await Sonarr.Received(1).LookupSeriesByTvdbIdAsync(81189, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithoutIdsOrJson_IsError()
    {
        var r = await _cli.RunAsync(["add"]);

        Assert.Equal(1, r.ExitCode);
    }

    [Fact]
    public async Task Update_BoolOptionTakesExplicitValue()
    {
        SeriesRoundTrips(9);

        var r = await _cli.RunAsync(["update", "9", "--monitored", "false"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(9, Arg.Is<SonarrSeries>(s => !s.Monitored), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_OmittedBoolOption_LeavesMonitoredUnchanged()
    {
        // Option<bool> has an implicit default of false; omitting --monitored must not unmonitor the series.
        SeriesRoundTrips(9);

        var r = await _cli.RunAsync(["update", "9", "--quality-profile-id", "4"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(9,
            Arg.Is<SonarrSeries>(s => s.Monitored && s.QualityProfileId == 4), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_WithoutChanges_IsToolError()
    {
        var r = await _cli.RunAsync(["update", "9"]);

        Assert.Equal(1, r.ExitCode);
        await Sonarr.DidNotReceive().UpdateSeriesAsync(Arg.Any<int>(), Arg.Any<SonarrSeries>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_MapsFlags()
    {
        Sonarr.DeleteSeriesAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));

        var r = await _cli.RunAsync(["delete", "3", "--delete-files"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).DeleteSeriesAsync(3, true, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeasonMonitor_BuildsUpdatesFromSeasonOptions()
    {
        SeriesRoundTrips(3, [new SonarrSeason(1, true), new SonarrSeason(2, true), new SonarrSeason(3, true)]);

        var r = await _cli.RunAsync(["season-monitor", "3", "--season", "1", "--season", "2", "--monitored", "false"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(3, Arg.Is<SonarrSeries>(s =>
            !s.Seasons![0].Monitored && !s.Seasons[1].Monitored && s.Seasons[2].Monitored), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeasonMonitor_AcceptsJson()
    {
        SeriesRoundTrips(3, [new SonarrSeason(1, false)]);

        var r = await _cli.RunAsync(["season-monitor", "3", "--json", """[{"seasonNumber":1,"monitored":true}]"""]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).UpdateSeriesAsync(3, Arg.Is<SonarrSeries>(s => s.Seasons![0].Monitored), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeasonMonitor_WithoutMonitored_IsError()
    {
        var r = await _cli.RunAsync(["season-monitor", "3", "--season", "1"]);

        Assert.Equal(1, r.ExitCode);
        await Sonarr.DidNotReceive().GetSeriesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Seasons_Episodes_Episode_MapArguments()
    {
        Sonarr.GetSeriesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Result<SonarrSeries>.Fail("x"));
        Sonarr.GetEpisodesAsync(Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Fail("x"));
        Sonarr.GetEpisodeAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Result<SonarrEpisode>.Fail("x"));

        await _cli.RunAsync(["seasons", "11"]);
        await _cli.RunAsync(["episodes", "12", "--season", "2"]);
        await _cli.RunAsync(["episodes", "13"]);
        await _cli.RunAsync(["episode", "77"]);

        await Sonarr.Received(1).GetSeriesAsync(11, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetEpisodesAsync(12, 2, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetEpisodesAsync(13, null, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetEpisodeAsync(77, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MonitorEpisodes_PassesIdsAndValue()
    {
        Sonarr.MonitorEpisodesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<bool>.Ok(true));

        var r = await _cli.RunAsync(["monitor-episodes", "1001", "1002", "--monitored", "false"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).MonitorEpisodesAsync(
            Arg.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { 1001, 1002 })), false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MonitorEpisodes_RequiresMonitored()
    {
        var r = await _cli.RunAsync(["monitor-episodes", "1001"]);

        Assert.Equal(2, r.ExitCode);
    }

    [Fact]
    public async Task Wanted_Commands_CallTheirEndpoints()
    {
        Sonarr.GetCutoffUnmetAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok([]));
        Sonarr.GetWantedMissingAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok([]));

        Assert.Equal(0, (await _cli.RunAsync(["cutoff-unmet"])).ExitCode);
        Assert.Equal(0, (await _cli.RunAsync(["wanted-missing"])).ExitCode);

        await Sonarr.Received(1).GetCutoffUnmetAsync(Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetWantedMissingAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EpisodeFiles_Commands_MapArguments()
    {
        Sonarr.GetEpisodeFilesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisodeFile>>.Ok([]));
        Sonarr.GetEpisodesAsync(Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(Result<List<SonarrEpisode>>.Ok([]));
        Sonarr.GetSeriesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci => Result<SonarrSeries>.Ok(CliHarness.Series(ci.ArgAt<int>(0))));

        Assert.Equal(0, (await _cli.RunAsync(["episode-files", "3", "--no-media-info"])).ExitCode);
        Assert.Equal(0, (await _cli.RunAsync(["episode-files-many", "4", "5", "--summarize"])).ExitCode);

        await Sonarr.Received(1).GetEpisodeFilesAsync(3, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetEpisodeFilesAsync(4, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetEpisodeFilesAsync(5, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OrphanFiles_WithoutIds_ScansWholeLibrary()
    {
        Sonarr.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Fail("library down"));

        var r = await _cli.RunAsync(["orphan-files"]);

        Assert.Equal(1, r.ExitCode);
        await Sonarr.Received(1).GetLibraryAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFiles_IsDryRunWithoutConfirm()
    {
        Sonarr.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 1, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));

        var r = await _cli.RunAsync(["delete-episode-files", "9141"]);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains("\"dryRun\":true", r.Stdout);
        await Sonarr.DidNotReceive().DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteEpisodeFiles_ConfirmDeletes()
    {
        Sonarr.GetEpisodeFileAsync(9141, Arg.Any<CancellationToken>())
            .Returns(Result<SonarrEpisodeFile>.Ok(new SonarrEpisodeFile(9141, 1, 1, "S01E01.mkv", "/tv/S01E01.mkv", 12345, null)));
        Sonarr.DeleteEpisodeFilesAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>()).Returns(Result<bool>.Ok(true));
        Sonarr.EpisodeFileExistsAsync(9141, Arg.Any<CancellationToken>()).Returns(Result<bool>.Ok(false));

        var r = await _cli.RunAsync(["delete-episode-files", "--json", "[9141]", "--confirm"]);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains("\"deletedIds\":[9141]", r.Stdout);
    }

    [Fact]
    public async Task Queue_NoSeriesFlag()
    {
        Sonarr.GetQueueAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result<SonarrQueueResponse>.Fail("x"));

        await _cli.RunAsync(["queue"]);
        await _cli.RunAsync(["queue", "--no-series"]);

        await Sonarr.Received(1).GetQueueAsync(true, Arg.Any<CancellationToken>());
        await Sonarr.Received(1).GetQueueAsync(false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task QualityProfiles_PassesId()
    {
        Sonarr.GetLibraryAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrSeries>>.Ok([]));
        Sonarr.GetQualityProfileAsync(4, Arg.Any<CancellationToken>()).Returns(Result<SonarrQualityProfile>.Ok(new SonarrQualityProfile(4, "HD")));

        var r = await _cli.RunAsync(["quality-profiles", "--id", "4"]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).GetQualityProfileAsync(4, Arg.Any<CancellationToken>());
        await Sonarr.DidNotReceive().GetQualityProfilesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateQualityProfile_RequiresCloneFrom_AndDefaultsToDryRun()
    {
        Assert.Equal(2, (await _cli.RunAsync(["create-quality-profile", "New"])).ExitCode);

        Sonarr.GetQualityProfilesAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrQualityProfile>>.Ok([new SonarrQualityProfile(4, "HD")]));
        Sonarr.GetQualityProfileRawAsync(4, Arg.Any<CancellationToken>())
            .Returns(Result<JsonElement>.Ok(JsonDocument.Parse("""{"id":4,"name":"HD","cutoff":0,"items":[]}""").RootElement.Clone()));

        var r = await _cli.RunAsync(["create-quality-profile", "New", "--clone-from", "4"]);

        Assert.Equal(0, r.ExitCode);
        Assert.Contains("\"dryRun\":true", r.Stdout);
        await Sonarr.DidNotReceive().CreateQualityProfileAsync(Arg.Any<System.Text.Json.Nodes.JsonObject>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RootFolder_Commands_MapArguments()
    {
        Sonarr.GetRootFoldersAsync(Arg.Any<CancellationToken>())
            .Returns(Result<List<SonarrRootFolder>>.Ok([new SonarrRootFolder(1, "/tv", 0)]));
        Sonarr.GetRootFolderAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Result<SonarrRootFolder>.Fail("x"));

        Assert.Equal(0, (await _cli.RunAsync(["root-folders"])).ExitCode);
        await _cli.RunAsync(["unmapped", "1"]);
        var dryRun = await _cli.RunAsync(["delete-root-folder", "1"]);

        await Sonarr.Received(1).GetRootFolderAsync(1, Arg.Any<CancellationToken>());
        Assert.Equal(0, dryRun.ExitCode);
        await Sonarr.DidNotReceive().DeleteRootFolderAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_ReadsJson()
    {
        Sonarr.LookupSeriesRawAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result<List<JsonElement>>.Fail("x"));

        await _cli.RunAsync(["import", "--json", """[{"folderPath":"/tv/Lost","folderName":"Lost"}]"""]);

        await Sonarr.Received(1).LookupSeriesRawAsync("Lost", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Command_PassesNameAndArgs()
    {
        Sonarr.SendCommandAsync(Arg.Any<string>(), Arg.Any<JsonElement?>(), Arg.Any<CancellationToken>())
            .Returns(Result<SonarrCommandResponse>.Ok(new SonarrCommandResponse(1, "RescanSeries", "RescanSeries", "queued", null, null, null, null)));

        var r = await _cli.RunAsync(["command", "RescanSeries", "--args", """{"seriesId":3}"""]);

        Assert.Equal(0, r.ExitCode);
        await Sonarr.Received(1).SendCommandAsync("RescanSeries",
            Arg.Is<JsonElement?>(e => e.HasValue && e.Value.GetProperty("seriesId").GetInt32() == 3), Arg.Any<CancellationToken>());
    }

    // ── Configuration ────────────────────────────────────────────────────────

    [Fact]
    public async Task MissingConfig_ExitsOneWithErrorEnvelope()
    {
        var r = await _cli.RunAsync(["status"], withConfig: false);

        Assert.Equal(1, r.ExitCode);
        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Contains("SONARR__URL", doc.RootElement.GetProperty("Error").GetString());
        Assert.Equal("status", doc.RootElement.GetProperty("Tool").GetString());
        await Sonarr.DidNotReceiveWithAnyArgs().GetSystemStatusAsync(default);
    }

    [Fact]
    public async Task InvalidTimeout_IsConfigError()
    {
        var r = await _cli.RunAsync(["status", "--timeout-ms", "5"]);

        Assert.Equal(1, r.ExitCode);
        await Sonarr.DidNotReceiveWithAnyArgs().GetSystemStatusAsync(default);
    }

    [Fact]
    public async Task ConfigSetThenShow_UsesFileAndMasksApiKey()
    {
        var set = await _cli.RunAsync(
            ["config", "set", "--url", "http://sonarr:8989", "--api-key", "abcdef0123456789abcdef0123456789", "--timeout-ms", "20000"],
            withConfig: false);

        Assert.Equal(0, set.ExitCode);
        Assert.True(File.Exists(_cli.ConfigFile));

        var show = await _cli.RunAsync(["config", "show"], withConfig: false);

        Assert.Equal(0, show.ExitCode);
        using var doc = JsonDocument.Parse(show.Stdout);
        Assert.Equal("http://sonarr:8989", doc.RootElement.GetProperty("url").GetString());
        Assert.Equal("abcd…", doc.RootElement.GetProperty("apiKey").GetString());
        Assert.Equal(20000, doc.RootElement.GetProperty("timeoutMs").GetInt32());
        Assert.Equal(_cli.ConfigFile, doc.RootElement.GetProperty("configFile").GetString());
        Assert.True(doc.RootElement.GetProperty("configFileExists").GetBoolean());
        Assert.DoesNotContain("0123456789", show.Stdout);

        // The saved file is enough to run a Sonarr command (no flags).
        Sonarr.GetSystemStatusAsync(Arg.Any<CancellationToken>()).Returns(Result<SonarrSystemStatus>.Fail("x"));
        Sonarr.GetHealthAsync(Arg.Any<CancellationToken>()).Returns(Result<List<SonarrHealthCheck>>.Fail("x"));
        var status = await _cli.RunAsync(["status"], withConfig: false);
        Assert.DoesNotContain("SONARR__URL", status.Stdout);
        await Sonarr.Received(1).GetSystemStatusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfigShow_MasksShortKeysCompletely()
    {
        await _cli.RunAsync(["config", "set", "--api-key", "short"], withConfig: false);

        var show = await _cli.RunAsync(["config", "show"], withConfig: false);

        using var doc = JsonDocument.Parse(show.Stdout);
        Assert.Equal("…", doc.RootElement.GetProperty("apiKey").GetString());
    }

    [Fact]
    public async Task ConfigSet_MergesWithExistingFile()
    {
        await _cli.RunAsync(["config", "set", "--url", "http://one"], withConfig: false);
        await _cli.RunAsync(["config", "set", "--api-key", "secretsecretsecret"], withConfig: false);

        var show = await _cli.RunAsync(["config", "show"], withConfig: false);

        using var doc = JsonDocument.Parse(show.Stdout);
        Assert.Equal("http://one", doc.RootElement.GetProperty("url").GetString());
        Assert.Equal("secr…", doc.RootElement.GetProperty("apiKey").GetString());
        var saved = File.ReadAllText(_cli.ConfigFile);
        Assert.Contains("\"Sonarr\"", saved);
        Assert.Contains("secretsecretsecret", saved);
    }

    [Fact]
    public async Task ConfigSet_WithoutValues_IsError()
    {
        var r = await _cli.RunAsync(["config", "set"], withConfig: false);

        Assert.Equal(1, r.ExitCode);
        Assert.Equal("config set", JsonDocument.Parse(r.Stdout).RootElement.GetProperty("Tool").GetString());
    }

    [Fact]
    public async Task ConfigSet_RejectsOutOfRangeTimeout()
    {
        var r = await _cli.RunAsync(["config", "set", "--timeout-ms", "10"], withConfig: false);

        Assert.Equal(1, r.ExitCode);
        Assert.False(File.Exists(_cli.ConfigFile));
    }

    [Fact]
    public async Task ConfigPath_PrintsPath()
    {
        var r = await _cli.RunAsync(["config", "path"], withConfig: false);

        Assert.Equal(0, r.ExitCode);
        using var doc = JsonDocument.Parse(r.Stdout);
        Assert.Equal(_cli.ConfigFile, doc.RootElement.GetProperty("path").GetString());
    }

    [Fact]
    public async Task ConfigPrecedence_FlagsBeatEnvBeatFile()
    {
        await _cli.RunAsync(["config", "set", "--url", "http://from-file", "--api-key", "filekeyfilekey", "--timeout-ms", "11000"], withConfig: false);
        _cli.Environment["SONARR__URL"] = "http://from-env";
        _cli.Environment["SONARR__TIMEOUTMS"] = "12000";

        var envOverFile = await _cli.RunAsync(["config", "show"], withConfig: false);
        using (var doc = JsonDocument.Parse(envOverFile.Stdout))
        {
            Assert.Equal("http://from-env", doc.RootElement.GetProperty("url").GetString());
            Assert.Equal(12000, doc.RootElement.GetProperty("timeoutMs").GetInt32());
            Assert.Equal("file…", doc.RootElement.GetProperty("apiKey").GetString());
        }

        var flagsOverEnv = await _cli.RunAsync(["config", "show", "--url", "http://from-flag", "--timeout-ms", "13000"], withConfig: false);
        using (var doc = JsonDocument.Parse(flagsOverEnv.Stdout))
        {
            Assert.Equal("http://from-flag", doc.RootElement.GetProperty("url").GetString());
            Assert.Equal(13000, doc.RootElement.GetProperty("timeoutMs").GetInt32());
        }
    }

    [Fact]
    public async Task ConfigCommands_WorkWithoutValidConfiguration()
    {
        var show = await _cli.RunAsync(["config", "show"], withConfig: false);

        Assert.Equal(0, show.ExitCode);
        using var doc = JsonDocument.Parse(show.Stdout);
        Assert.False(doc.RootElement.TryGetProperty("url", out _));
        Assert.False(doc.RootElement.GetProperty("configFileExists").GetBoolean());
    }
}
