using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SonarrMcp;
using SonarrMcp.Services;
using SonarrMcp.Tools;

var builder = Host.CreateApplicationBuilder(args);

// ── Logging ────────────────────────────────────────────────────────────────
// stdout is reserved for the MCP stdio protocol: send every console log to stderr.
// Set in code, not only in appsettings.json, because that file is resolved from the
// current working directory and MCP clients may launch the server from anywhere.
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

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
