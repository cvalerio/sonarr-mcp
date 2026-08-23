using System.ComponentModel.DataAnnotations;

namespace SonarrMcp.Options;

/// <summary>Configuration options for the Sonarr API connection.</summary>
public sealed class SonarrOptions
{
    /// <summary>Base URL of the Sonarr instance, e.g. http://sonarr:8989</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "SONARR__URL is required.")]
    public string Url { get; set; } = string.Empty;

    /// <summary>Sonarr API key from Settings → General → Security.</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "SONARR__APIKEY is required.")]
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Per-request timeout in milliseconds. Defaults to 15000.</summary>
    [Range(1000, 300_000)]
    public int TimeoutMs { get; set; } = 15_000;
}
