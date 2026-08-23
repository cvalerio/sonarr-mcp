using System.Text.Json;
using SonarrMcp.Models;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class ToolHelpersTests
{
    // ToolHelpers is internal to the SonarrMcp assembly; these tests exercise the same
    // SonarrJsonContext-based serialization path directly to guard against the
    // "type not registered in the source-gen context" failure mode.

    [Fact]
    public void ErrorResponse_RoundTrips_ThroughSonarrJsonContext()
    {
        var error = new ErrorResponse("something failed", "sonarr_get_library");

        var json = JsonSerializer.Serialize(error, typeof(ErrorResponse), SonarrJsonContext.Default);
        var roundTripped = (ErrorResponse?)JsonSerializer.Deserialize(json, typeof(ErrorResponse), SonarrJsonContext.Default);

        Assert.NotNull(roundTripped);
        Assert.Equal("something failed", roundTripped!.Error);
        Assert.Equal("sonarr_get_library", roundTripped.Tool);
    }

    [Fact]
    public void SuccessResponse_RoundTrips_ThroughSonarrJsonContext()
    {
        var success = new SuccessResponse(true);

        var json = JsonSerializer.Serialize(success, typeof(SuccessResponse), SonarrJsonContext.Default);

        Assert.Contains("\"Success\":true", json);
    }

    [Fact]
    public void SeriesSearchResult_List_RoundTrips_ThroughSonarrJsonContext()
    {
        var results = new List<SeriesSearchResult>
        {
            new(TvdbId: 81189, ImdbId: "tt0903747", Title: "Breaking Bad", Year: 2008,
                Overview: "A chemistry teacher...", Genres: ["Drama"], Network: "AMC",
                Status: "ended", SeriesType: "standard", SeasonCount: 5,
                InLibrary: false, Monitored: false, SeriesId: null)
        };

        var json = JsonSerializer.Serialize(results, typeof(List<SeriesSearchResult>), SonarrJsonContext.Default);
        var roundTripped = (List<SeriesSearchResult>?)JsonSerializer.Deserialize(
            json, typeof(List<SeriesSearchResult>), SonarrJsonContext.Default);

        Assert.NotNull(roundTripped);
        Assert.Single(roundTripped!);
        Assert.Equal("Breaking Bad", roundTripped[0].Title);
        Assert.Equal(81189, roundTripped[0].TvdbId);
    }
}
