using NSubstitute;
using SonarrMcp.Services;
using SonarrMcp.Tools;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class SearchSeriesToolTests
{
    [Fact]
    public async Task SearchSeriesAsync_EmptyQuery_ReturnsErrorWithoutCallingClient()
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new SearchSeriesTool(client);

        var result = await tool.SearchSeriesAsync(query: "  ", limit: 5);

        Assert.Contains("\"Error\"", result);
        Assert.Contains("query must not be empty", result);
        await client.DidNotReceive().LookupSeriesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task SearchSeriesAsync_LimitOutOfRange_ReturnsErrorWithoutCallingClient(int limit)
    {
        var client = Substitute.For<ISonarrClient>();
        var tool = new SearchSeriesTool(client);

        var result = await tool.SearchSeriesAsync(query: "Breaking Bad", limit: limit);

        Assert.Contains("\"Error\"", result);
        Assert.Contains("limit must be between 1 and 20", result);
        await client.DidNotReceive().LookupSeriesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
