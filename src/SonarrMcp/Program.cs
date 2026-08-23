using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using SonarrMcp.Options;
using SonarrMcp.Services;

var builder = Host.CreateApplicationBuilder(args);

// ── Configuration ──────────────────────────────────────────────────────────
// Host.CreateApplicationBuilder already adds environment variables.
// Bind from env vars using double-underscore hierarchy separator:
//   SONARR__URL, SONARR__APIKEY, SONARR__TIMEOUTMS

builder.Services
    .AddOptions<SonarrOptions>()
    .Bind(builder.Configuration.GetSection("Sonarr"))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// ── HTTP client ────────────────────────────────────────────────────────────
// Read timeout from config at setup time — IOptions<T> is not yet resolvable here.
var timeoutMs = int.TryParse(builder.Configuration["Sonarr:TimeoutMs"], out var ms) ? ms : 15_000;
var perAttempt = TimeSpan.FromMilliseconds(timeoutMs);

builder.Services
    .AddHttpClient<ISonarrClient, SonarrClient>((sp, client) =>
    {
        var opts = sp.GetRequiredService<IOptions<SonarrOptions>>().Value;
        client.BaseAddress = new Uri(opts.Url.TrimEnd('/'));
        client.DefaultRequestHeaders.Add("X-Api-Key", opts.ApiKey);
        client.Timeout = Timeout.InfiniteTimeSpan; // Polly manages per-request timeout
    })
    .AddStandardResilienceHandler(options =>
    {
        options.AttemptTimeout.Timeout = perAttempt;
        options.TotalRequestTimeout.Timeout = perAttempt * 3;
        options.Retry.MaxRetryAttempts = 2;
        options.Retry.Delay = TimeSpan.FromSeconds(1);
        options.Retry.BackoffType = DelayBackoffType.Exponential;
    });

// Slow client for endpoints that can take minutes (e.g. root folder unmapped scan).
builder.Services.AddHttpClient("SonarrSlow", (sp, client) =>
{
    var opts = sp.GetRequiredService<IOptions<SonarrOptions>>().Value;
    client.BaseAddress = new Uri(opts.Url.TrimEnd('/'));
    client.DefaultRequestHeaders.Add("X-Api-Key", opts.ApiKey);
    client.Timeout = TimeSpan.FromMinutes(5);
});

// ── Background services ───────────────────────────────────────────────────
builder.Services.AddHostedService<SonarrHealthCheckService>();

// ── MCP server ────────────────────────────────────────────────────────────
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

var app = builder.Build();
await app.RunAsync();
