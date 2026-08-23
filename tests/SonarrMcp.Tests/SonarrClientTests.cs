using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SonarrMcp.Options;
using SonarrMcp.Services;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class SonarrClientTests
{
    private static SonarrClient CreateClient(FakeHttpMessageHandler handler, out IHttpClientFactory httpClientFactory)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8989") };

        httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient("SonarrSlow").Returns(_ =>
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8989") });

        var options = Microsoft.Extensions.Options.Options.Create(new SonarrOptions { Url = "http://localhost:8989", ApiKey = "test-key", TimeoutMs = 15_000 });

        return new SonarrClient(httpClient, httpClientFactory, options, NullLogger<SonarrClient>.Instance);
    }

    [Fact]
    public async Task GetLibraryAsync_SuccessfulResponse_DeserializesAgainstSonarrJsonContext()
    {
        const string json = """
            [
              { "id": 1, "tvdbId": 81189, "title": "Breaking Bad", "year": 2008, "monitored": true,
                "qualityProfileId": 4, "seasonFolder": true, "ended": true, "runtime": 45 }
            ]
            """;

        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.OK, json);
        var client = CreateClient(handler, out _);

        var result = await client.GetLibraryAsync();

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
        Assert.Equal("Breaking Bad", result.Value![0].Title);
        Assert.Equal(81189, result.Value![0].TvdbId);
    }

    [Fact]
    public async Task GetSeriesAsync_NotFound_MapsToSeriesNotFoundMessage()
    {
        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound, "");
        var client = CreateClient(handler, out _);

        var result = await client.GetSeriesAsync(999);

        Assert.False(result.IsSuccess);
        Assert.Contains("Series/resource not found in Sonarr.", result.Error);
    }

    [Fact]
    public async Task GetSeriesAsync_RequestTimesOut_MapsToTimeoutMessage()
    {
        var handler = FakeHttpMessageHandler.ThrowingWith(new TaskCanceledException());
        var client = CreateClient(handler, out _);

        var result = await client.GetSeriesAsync(1);

        Assert.False(result.IsSuccess);
        Assert.Contains("Request timed out after 15000ms", result.Error);
    }

    [Fact]
    public async Task GetCutoffUnmetAsync_TwoPageFixture_PaginatesAndFlattensAllRecords()
    {
        // The client hard-codes a page size of 500 in its query string and only stops
        // paging once a page comes back with fewer than 500 records (or the running
        // total reaches TotalRecords) — so a full first page is required to force a
        // second request.
        const int pageSize = 500;
        const int totalRecords = pageSize + 1;

        var page1 = BuildCutoffPage(page: 1, count: pageSize, totalRecords: totalRecords, idStart: 1);
        var page2 = BuildCutoffPage(page: 2, count: 1, totalRecords: totalRecords, idStart: pageSize + 1);

        var handler = FakeHttpMessageHandler.RespondingWithSequence(
            (HttpStatusCode.OK, page1),
            (HttpStatusCode.OK, page2));
        var client = CreateClient(handler, out _);

        var result = await client.GetCutoffUnmetAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(totalRecords, result.Value!.Count);
        Assert.Equal(1, result.Value![0].Id);
        Assert.Equal(totalRecords, result.Value![^1].Id);
    }

    [Fact]
    public async Task GetEpisodeFileAsync_SuccessfulResponse_DeserializesAgainstSonarrJsonContext()
    {
        const string json = """
            { "id": 9141, "seriesId": 1, "seasonNumber": 1, "relativePath": "S01E01.mkv", "size": 12345 }
            """;

        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.OK, json);
        var client = CreateClient(handler, out _);

        var result = await client.GetEpisodeFileAsync(9141);

        Assert.True(result.IsSuccess);
        Assert.Equal(9141, result.Value!.Id);
        Assert.Equal(12345, result.Value.Size);
    }

    [Fact]
    public async Task GetEpisodeFileAsync_NotFound_MapsToNotFoundMessage()
    {
        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound, "");
        var client = CreateClient(handler, out _);

        var result = await client.GetEpisodeFileAsync(999);

        Assert.False(result.IsSuccess);
        Assert.Contains("not found in Sonarr", result.Error);
    }

    [Fact]
    public async Task DeleteEpisodeFilesAsync_SuccessfulResponse_ReturnsOk()
    {
        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.OK, "");
        var client = CreateClient(handler, out _);

        var result = await client.DeleteEpisodeFilesAsync([9141, 9142]);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task DeleteEpisodeFilesAsync_ErrorResponse_ReturnsFailure()
    {
        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError, "boom");
        var client = CreateClient(handler, out _);

        var result = await client.DeleteEpisodeFilesAsync([9141]);

        Assert.False(result.IsSuccess);
        Assert.Contains("boom", result.Error);
    }

    [Fact]
    public async Task DeleteRootFolderAsync_SuccessfulResponse_ReturnsOk()
    {
        var handler = FakeHttpMessageHandler.RespondingWith(HttpStatusCode.OK, "");
        var client = CreateClient(handler, out _);

        var result = await client.DeleteRootFolderAsync(1);

        Assert.True(result.IsSuccess);
    }

    private static string BuildCutoffPage(int page, int count, int totalRecords, int idStart)
    {
        var records = Enumerable.Range(idStart, count)
            .Select(id => $$"""{ "id": {{id}}, "seriesId": 1, "seasonNumber": 1, "episodeNumber": {{id}}, "monitored": true, "hasFile": true, "episodeFileId": {{id}} }""");
        return $$"""
            { "page": {{page}}, "pageSize": 500, "totalRecords": {{totalRecords}},
              "records": [ {{string.Join(",", records)}} ] }
            """;
    }
}

/// <summary>Stubs <see cref="HttpClient"/> responses for testing <see cref="SonarrClient"/> without a real server.</summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();
    private readonly Exception? _exceptionToThrow;

    private FakeHttpMessageHandler(Exception exceptionToThrow) => _exceptionToThrow = exceptionToThrow;

    private FakeHttpMessageHandler(IEnumerable<(HttpStatusCode Status, string Body)> responses)
    {
        foreach (var (status, body) in responses)
            _responses.Enqueue(() => new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }

    public static FakeHttpMessageHandler RespondingWith(HttpStatusCode status, string body) =>
        new([(status, body)]);

    public static FakeHttpMessageHandler RespondingWithSequence(params (HttpStatusCode Status, string Body)[] responses) =>
        new(responses);

    public static FakeHttpMessageHandler ThrowingWith(Exception exception) =>
        new(exception);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_exceptionToThrow is not null)
            throw _exceptionToThrow;

        return Task.FromResult(_responses.Dequeue()());
    }
}
