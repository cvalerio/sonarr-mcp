using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SonarrMcp;
using SonarrMcp.Services;
using SonarrMcp.Tools;

var builder = Host.CreateApplicationBuilder(args);

// ── Configuration + HTTP clients ───────────────────────────────────────────
// Host.CreateApplicationBuilder already adds environment variables.
// Bind from env vars using double-underscore hierarchy separator:
//   SONARR__URL, SONARR__APIKEY, SONARR__TIMEOUTMS
// Shared with the CLI: see SonarrMcp.Core/ServiceCollectionExtensions.cs.
builder.Services.AddSonarrClient(builder.Configuration);

// ── Background services ───────────────────────────────────────────────────
builder.Services.AddHostedService<SonarrHealthCheckService>();

// ── MCP server ────────────────────────────────────────────────────────────
// Tools live in SonarrMcp.Core so the CLI can reuse them.
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly(typeof(ToolHelpers).Assembly);

var app = builder.Build();
await app.RunAsync();
