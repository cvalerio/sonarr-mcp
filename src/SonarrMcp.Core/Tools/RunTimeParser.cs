using System.Globalization;

namespace SonarrMcp.Tools;

/// <summary>
/// Parses the <c>runTime</c> string Sonarr puts on an episode file's mediaInfo.
/// Sonarr formats it as <c>mm:ss</c> or <c>hh:mm:ss</c>; <see cref="TimeSpan.Parse(string)"/> reads the
/// two-part form as <c>hh:mm</c> instead, so a 23-minute episode is read as 23 hours and any bitrate
/// derived from it comes out roughly 60x too low.
/// </summary>
internal static class RunTimeParser
{
    /// <summary>
    /// Converts a Sonarr <c>mm:ss</c> / <c>hh:mm:ss</c> runtime to seconds.
    /// Returns false for anything missing, malformed, or zero-length, so callers fall back to a
    /// nominal duration rather than dividing by a bogus one.
    /// </summary>
    internal static bool TryParseSeconds(string? runTime, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(runTime)) return false;

        var parts = runTime.Split(':');
        if (parts.Length is < 2 or > 3) return false;

        double hours = 0;
        var offset = 0;
        if (parts.Length == 3)
        {
            if (!TryParseComponent(parts[0], out hours)) return false;
            offset = 1;
        }

        if (!TryParseComponent(parts[offset], out var minutes)) return false;
        if (!TryParseComponent(parts[offset + 1], out var secs)) return false;

        seconds = (hours * 3600) + (minutes * 60) + secs;
        return seconds > 0;
    }

    private static bool TryParseComponent(string value, out double parsed) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && parsed >= 0;
}
