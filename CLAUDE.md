# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A production-grade Model Context Protocol (MCP) server for Sonarr v3, built with .NET 10. It exposes Sonarr's HTTP API as MCP tools (stdio transport) so an MCP client (Claude Desktop, Claude Code, etc.) can search, add, monitor, and manage TV series, seasons, and episodes via natural language. It is a sibling project to RadarrMCP, built the same way with the domain swapped from movies to series/seasons/episodes.

## Commands

```bash
# Build
dotnet build SonarrMCP.sln

# Run tests
dotnet test SonarrMCP.sln

# Run a single test
dotnet test SonarrMCP.sln --filter "FullyQualifiedName~ClassName.MethodName"

# Self-contained single-binary publish (linux-x64 / win-x64 / osx-arm64)
dotnet publish -c Release -r linux-x64 --self-contained
```

CI (`.github/workflows/ci.yml`) runs `dotnet restore`, `dotnet build -c Release`, `dotnet test -c Release` on push/PR to `main`.

Running the server locally requires `SONARR__URL` and `SONARR__APIKEY` env vars (see below) pointed at a real or test Sonarr instance — there's no mock mode.

## Architecture

**Request flow:** MCP client → `[McpServerTool]` method in `Tools/*.cs` → `ISonarrClient` (injected) → `SonarrClient` (typed `HttpClient`) → Sonarr v3 HTTP API.

- **`Program.cs`** — composition root. Uses `Host.CreateApplicationBuilder`. Registers `SonarrOptions` (bound from config + validated on start), two named `HttpClient`s (default with Polly resilience, `"SonarrSlow"` with a 5-minute timeout for the unmapped-folder scan endpoint), the `SonarrHealthCheckService` hosted service, and the MCP server (`AddMcpServer().WithStdioServerTransport().WithToolsFromAssembly()` — every `[McpServerToolType]` class in the assembly is auto-discovered, no manual tool registration).
- **`Tools/`** — one class per MCP tool surface, `[McpServerToolType]` + `[McpServerTool(Name = "sonarr_...")]`. Tools validate their own inputs, call `ISonarrClient`, and return a **JSON string** (never throw to the client) via `ToolHelpers.ToJson` / `ToolHelpers.ErrorJson`. Tools that fan out to multiple Sonarr calls (search, import, multi-get, multi-update) bound concurrency with a `static readonly SemaphoreSlim` and cap batch size (e.g. max 50 in `MultiSearchSeriesAsync`).
- **`Services/ISonarrClient.cs` / `SonarrClient.cs`** — the only class that talks HTTP to Sonarr. Every method returns `Result<T>` (`Services/SonarrClient.cs`, discriminated success/error record) — **exceptions never propagate out of `SonarrClient`**; they're caught and converted to a `Result.Fail` with a user-facing message via `HandleException`/`FormatHttpError`. When adding a new Sonarr endpoint, follow this pattern rather than throwing.
- **`Models/SonarrModels.cs`** — all DTOs: both Sonarr API wire models (`SonarrSeries`, `SonarrEpisode`, `SonarrSeason`, `SonarrLookupResult`, etc.) and MCP tool response/request shapes (`SeriesSearchResult`, `MultiUpdateRequest`, `ErrorResponse`, `SuccessResponse`, etc.).
- **`Models/SonarrJsonContext.cs`** — a single `JsonSerializerContext` (source-generated, `System.Text.Json`) listing every serializable type. **Any new model used in a tool request/response or in `SonarrClient` must be added here** (as both the bare type and `List<T>` if applicable) or serialization will fail at runtime with no compile-time warning. This includes anonymous types passed through `ToolHelpers.ToJson` — use a named record instead (see `SuccessResponse`), since anonymous types can never be registered in a source-gen context.
- **`Options/SonarrOptions.cs`** — `Url`, `ApiKey`, `TimeoutMs`, validated via data annotations at startup (`ValidateOnStart`).

**Config:** bound from env vars using the .NET double-underscore hierarchy separator — `SONARR__URL`, `SONARR__APIKEY`, `SONARR__TIMEOUTMS` (default 15000ms). No underscore-to-underscore substitution: `SONARR__APIKEY` → `ApiKey`, not `SONARR__API_KEY`. This naming is used consistently everywhere in this repo (Program.cs, appsettings.json, README, all three installer scripts) — do not introduce `SONARR__API_KEY` anywhere.

**Logging:** all logs go to **stderr** — stdout is reserved exclusively for the MCP stdio protocol. Never write to stdout directly.

**Resilience:** the default `HttpClient` uses `AddStandardResilienceHandler` (Polly) — 2 retries, exponential backoff, per-attempt timeout from `SonarrOptions.TimeoutMs`, total timeout = 3× per-attempt. The `"SonarrSlow"` named client (used only for `GetRootFolderAsync`'s unmapped-folder scan) bypasses this with a flat 5-minute timeout since that Sonarr endpoint can take minutes to enumerate a large folder.

**Startup health check:** `SonarrHealthCheckService` pings `/api/v3/system/status` on start and logs a warning on failure — it does **not** abort startup. Sonarr being unreachable at boot is not fatal; individual tool calls will surface the connection error to the client when invoked.

**Season monitoring has no dedicated endpoint.** Sonarr represents seasons as a `seasons[]` array embedded on the series resource, each entry `{seasonNumber, monitored, statistics}`. `sonarr_update_season_monitoring` (`Tools/UpdateSeasonMonitoringTool.cs`) works by GETting the full series, mutating the matching entries in that array, and PUTting the whole series resource back — the same GET-then-PUT pattern `sonarr_update_series` uses for series-level fields.

**Episode monitoring is bulk-only.** Sonarr has no per-episode PUT for the `monitored` flag — `sonarr_monitor_episodes` calls `PUT /api/v3/episode/monitor` with a body of `{episodeIds: [...], monitored: bool}`, so even a single-episode toggle goes through the array form (`SonarrClient.MonitorEpisodesAsync`).

**Wanted/cutoff records are episode-shaped, not series-shaped.** Unlike Radarr's cutoff-unmet (movie records), Sonarr's `/wanted/cutoff` and `/wanted/missing` each return paged `SonarrEpisode` records with the parent `series` embedded — `SonarrWantedCutoffResponse` and `SonarrWantedMissingResponse` both wrap `List<SonarrEpisode>`. `SonarrClient.GetCutoffUnmetAsync`/`GetWantedMissingAsync` each run their own internal pagination loop (500/page) rather than sharing one generic helper, since they hit different endpoints with the same paging shape.

## Adding a new tool

1. Add the Sonarr HTTP call to `ISonarrClient` + `SonarrClient` (returning `Result<T>`, following the existing `GetAsync`/`PostAsync`/`PutAsync`/`DeleteAsync` private helpers).
2. Add any new request/response DTOs to `Models/SonarrModels.cs`.
3. Register those DTOs in `Models/SonarrJsonContext.cs` (`[JsonSerializable]`, both bare and `List<T>` forms as needed).
4. Add a new `Tools/XyzTool.cs` (or a method on an existing tool class) with `[McpServerToolType]` / `[McpServerTool(Name = "sonarr_...")]`, validate inputs, call `ISonarrClient`, return JSON via `ToolHelpers`.
5. Update the tool table in `README.md`.

## Notes

- `TreatWarningsAsErrors` is enabled — a build with warnings will fail.
- `tests/SonarrMcp.Tests` has a starter suite (`SonarrClientTests`, `ToolHelpersTests`, `SearchSeriesToolTests`) covering the `Result<T>`/error-mapping pattern, pagination, `SonarrJsonContext` round-tripping, and tool-level input validation — unlike RadarrMCP, this project does not ship its test project empty. Extend these rather than leaving new client methods or tools untested.
- Target framework is `net10.0`; the main project publishes as `PublishSingleFile` + `SelfContained` with `DebugType=none` (no `.pdb` in release output).
- Sonarr's default port is **8989** (vs Radarr's 7878) — used in README examples, Docker Compose, and installer messages.
