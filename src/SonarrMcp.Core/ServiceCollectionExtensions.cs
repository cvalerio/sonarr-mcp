using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using SonarrMcp.Options;
using SonarrMcp.Services;

namespace SonarrMcp;

/// <summary>DI registration shared by every host (MCP server, CLI) that talks to Sonarr.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SonarrOptions"/> (bound from the "Sonarr" section and validated),
    /// the typed <see cref="ISonarrClient"/> with the Polly resilience pipeline, and the
    /// "SonarrSlow" named client used by the unmapped-folder scan.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configuration root containing the "Sonarr" section.</param>
    /// <param name="validateOnStart">True to validate options when the host starts (long-running hosts).</param>
    public static IServiceCollection AddSonarrClient(
        this IServiceCollection services, IConfiguration configuration, bool validateOnStart = true)
    {
        var options = services
            .AddOptions<SonarrOptions>()
            .Bind(configuration.GetSection("Sonarr"))
            .ValidateDataAnnotations();
        if (validateOnStart)
            options.ValidateOnStart();

        // Read timeout from config at setup time — IOptions<T> is not yet resolvable here.
        var timeoutMs = int.TryParse(configuration["Sonarr:TimeoutMs"], out var ms) ? ms : 15_000;
        var perAttempt = TimeSpan.FromMilliseconds(timeoutMs);

        services
            .AddHttpClient<ISonarrClient, SonarrClient>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<SonarrOptions>>().Value;
                client.BaseAddress = new Uri(opts.Url.TrimEnd('/'));
                client.DefaultRequestHeaders.Add("X-Api-Key", opts.ApiKey);
                client.Timeout = Timeout.InfiniteTimeSpan; // Polly manages per-request timeout
            })
            .AddStandardResilienceHandler(o =>
            {
                o.AttemptTimeout.Timeout = perAttempt;
                o.TotalRequestTimeout.Timeout = perAttempt * 3;
                o.Retry.MaxRetryAttempts = 2;
                o.Retry.Delay = TimeSpan.FromSeconds(1);
                o.Retry.BackoffType = DelayBackoffType.Exponential;
            });

        // Slow client for endpoints that can take minutes (e.g. root folder unmapped scan).
        services.AddHttpClient("SonarrSlow", (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<SonarrOptions>>().Value;
            client.BaseAddress = new Uri(opts.Url.TrimEnd('/'));
            client.DefaultRequestHeaders.Add("X-Api-Key", opts.ApiKey);
            client.Timeout = TimeSpan.FromMinutes(5);
        });

        return services;
    }
}
