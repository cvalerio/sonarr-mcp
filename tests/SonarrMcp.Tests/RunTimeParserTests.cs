using SonarrMcp.Tools;
using Xunit;

namespace SonarrMcp.Tests;

public sealed class RunTimeParserTests
{
    [Theory]
    [InlineData("23:14", 23 * 60 + 14)]
    [InlineData("1:02:03", 3600 + 2 * 60 + 3)]
    [InlineData("00:45:00", 45 * 60)]
    public void TryParseSeconds_ReadsMinutesSecondsAndHoursMinutesSeconds(string input, double expected)
    {
        Assert.True(RunTimeParser.TryParseSeconds(input, out var seconds));
        Assert.Equal(expected, seconds, precision: 3);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("12")]
    [InlineData("1:2:3:4")]
    [InlineData("00:00")]
    public void TryParseSeconds_RejectsMissingMalformedOrZero(string? input)
    {
        Assert.False(RunTimeParser.TryParseSeconds(input, out _));
    }
}
