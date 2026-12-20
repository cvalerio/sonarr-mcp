# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A production-grade Model Context Protocol (MCP) server for Sonarr v3, built with .NET 10. It exposes Sonarr's HTTP API as MCP tools (stdio transport) so an MCP client (Claude Desktop, Claude Code, etc.) can search, add, monitor, and manage TV series, seasons, and episodes via natural language. It is a sibling project to RadarrMCP, built the same way with the domain swapped from movies to series/seasons/episodes.

The same operations are also exposed as a command-line tool, `sonarr-cli`, plus an agent skill that drives it. Projects:

| Project | Kind | What it holds |
|---|---|---|
| `src/SonarrMcp.Core` | class library (`RootNamespace` `SonarrMcp`) | `Models/`, `Options/`, `Services/ISonarrClient.cs` + `SonarrClient.cs`, every tool in `Tools/`, and `ServiceCollectionExtensions.AddSonarrClient` |
| `src/SonarrMcp` | exe `SonarrMcp` | MCP host only: `Program.cs`, `Services/SonarrHealthCheckService.cs`, `appsettings.json` |
| `src/SonarrCli` | exe `sonarr-cli` | System.CommandLine host over the same tool classes; `SkillInstaller` for the embedded skill |
| `tests/SonarrMcp.Tests` | xUnit | client and tool tests (reference Core) |
| `tests/SonarrCli.Tests` | xUnit | in-process CLI tests via `CliHarness` |

`skills/sonarr-cli/SKILL.md` is the agent skill; it is embedded into `sonarr-cli` as a resource.

## Commands

```bash
# Build
dotnet build SonarrMCP.sln

# Run tests
dotnet test SonarrMCP.sln

# Run a single test
dotnet test SonarrMCP.sln --filter "FullyQualifiedName~ClassName.MethodName"

# Self-contained single-binary publish, per executable (linux-x64 / linux-arm64 / win-x64 / osx-arm64)
dotnet publish src/SonarrMcp -c Release -r linux-x64 --self-contained
dotnet publish src/SonarrCli -c Release -r linux-x64 --self-contained

# Run the CLI from source
dotnet run --project src/SonarrCli -- status --url http://localhost:8989 --api-key KEY
```

CI (`.github/workflows/ci.yml`) runs `dotnet restore`, `dotnet build -c Release`, `dotnet test -c Release` on push/PR to `main`. The release workflow (`.github/workflows/release.yml`) runs on `v*` tags and by hand (`gh workflow run release.yml --ref main`, which builds every zip and installer as artifacts without creating a release). It writes the package version to `PKG_VERSION`. **Never name that variable `VERSION`**: MSBuild reads environment variables as properties, so it would override `$(Version)` and break `dotnet restore` with an unhelpful "RestoreTask returned false" error.

Running the server locally requires `SONARR__URL` and `SONARR__APIKEY` env vars (see below) pointed at a real or test Sonarr instance — there's no mock mode.

## Architecture

**Request flow:** MCP client → `[McpServerTool]` method in `Tools/*.cs` → `ISonarrClient` (injected) → `SonarrClient` (typed `HttpClient`) → Sonarr v3 HTTP API. The CLI takes the same path from its own command handlers: `sonarr-cli <command>` → the same tool method → the same JSON string, printed unchanged.

Paths below are relative to `src/SonarrMcp.Core/` unless they name another project.

- **`ServiceCollectionExtensions.AddSonarrClient(config, validateOnStart)`** — every piece of client registration, shared by both hosts: `SonarrOptions` (bound from the `Sonarr` section, data-annotation validated), the typed `HttpClient` with Polly resilience, and the `"SonarrSlow"` named client with a 5-minute timeout for the unmapped-folder scan endpoint. Add new named clients here, not in a host.
- **`src/SonarrMcp/Program.cs`** — MCP composition root. Uses `Host.CreateApplicationBuilder`, forces console logs to stderr in code, calls `AddSonarrClient`, registers the `SonarrHealthCheckService` hosted service and the MCP server: `AddMcpServer().WithStdioServerTransport().WithToolsFromAssembly(typeof(ToolHelpers).Assembly)`. The explicit assembly matters: the tools live in Core, and without it no tool is discovered. Every `[McpServerToolType]` class in Core is picked up; there is no manual tool registration.
- **`src/SonarrCli/`** — `Program.cs` only calls `CliApplication.RunAsync(args, stdout, stderr, configureServices?, ct, stdin?, environment?, interactive?)`, so tests run the CLI in process. Each Sonarr command builds a service provider (`AddSonarrClient(config, validateOnStart: false)`), creates the Core tool with `ActivatorUtilities.CreateInstance<T>`, calls it and prints its JSON (`--pretty` re-indents). Exit codes: `0` ok, `1` the JSON is an error envelope (root object with a string `error` property, case-insensitive, because `ErrorResponse` serializes PascalCase `{"Error","Tool"}`) or the config is invalid, `2` usage error (stderr only; `CliUsageException` for ones found at run time), `130` cancelled. Config precedence: flags > `SONARR__*` env vars > config file (`$SONARR_CLI_CONFIG` or `ApplicationData/sonarr-cli/config.json`). The environment is read through an injectable snapshot (`CliConfig.ReadProcessEnvironment`), never directly. JSON options accept inline JSON, `@file` or `-` (stdin); `ResponseFileTokenReplacer = null` keeps System.CommandLine from treating `@file` as a response file. CLI-local result types are registered in `CliJsonContext` (camelCase). **System.CommandLine pitfall:** an omitted option that has a default (every `Option<bool>`) still gets an *implicit* parse result, so `GetResult(opt) is not null` is always true and `Required = true` never fires. Use `CliApplication.Given(pr, opt)` to test whether an option was given and `RequireExplicit(command, opt)` to make one mandatory.
- **`Tools/`** — one class per MCP tool surface, `[McpServerToolType]` + `[McpServerTool(Name = "sonarr_...")]`. Tools validate their own inputs, call `ISonarrClient`, and return a **JSON string** (never throw to the client) via `ToolHelpers.ToJson` / `ToolHelpers.ErrorJson`. Tools that fan out to multiple Sonarr calls (search, import, multi-get, multi-update) bound concurrency with a `static readonly SemaphoreSlim` and cap batch size (e.g. max 50 in `MultiSearchSeriesAsync`).
- **`Services/ISonarrClient.cs` / `SonarrClient.cs`** — the only class that talks HTTP to Sonarr. Every method returns `Result<T>` (`Services/SonarrClient.cs`, discriminated success/error record) — **exceptions never propagate out of `SonarrClient`**; they're caught and converted to a `Result.Fail` with a user-facing message via `HandleException`/`FormatHttpError`. When adding a new Sonarr endpoint, follow this pattern rather than throwing.
- **`Models/SonarrModels.cs`** — all DTOs: both Sonarr API wire models (`SonarrSeries`, `SonarrEpisode`, `SonarrSeason`, `SonarrLookupResult`, etc.) and MCP tool response/request shapes (`SeriesSearchResult`, `MultiUpdateRequest`, `ErrorResponse`, `SuccessResponse`, etc.).
- **`Models/SonarrJsonContext.cs`** — a single `JsonSerializerContext` (source-generated, `System.Text.Json`) listing every serializable type. **Any new model used in a tool request/response or in `SonarrClient` must be added here** (as both the bare type and `List<T>` if applicable) or serialization will fail at runtime with no compile-time warning. This includes anonymous types passed through `ToolHelpers.ToJson` — use a named record instead (see `SuccessResponse`), since anonymous types can never be registered in a source-gen context.
- **`Options/SonarrOptions.cs`** — `Url`, `ApiKey`, `TimeoutMs`, validated via data annotations at startup (`ValidateOnStart`).

**Config:** bound from env vars using the .NET double-underscore hierarchy separator — `SONARR__URL`, `SONARR__APIKEY`, `SONARR__TIMEOUTMS` (default 15000ms). No underscore-to-underscore substitution: `SONARR__APIKEY` → `ApiKey`, not `SONARR__API_KEY`. This naming is used consistently everywhere in this repo (appsettings.json, `SonarrOptions` validation messages, the 401 error message in `SonarrClient`, the CLI, README, SKILL.md and every installer script) — do not introduce `SONARR__API_KEY` or `SONARR_API_KEY` anywhere. The CLI-only variables are `SONARR_CLI_CONFIG` (config file path) and `SONARR_CLI_HOME` (base folder for skill installs).

**Logging:** all logs go to **stderr** — stdout is reserved exclusively for the MCP stdio protocol (and, in the CLI, for the single JSON result). Never write to stdout directly. The MCP host sets `LogToStandardErrorThreshold` in code, because `appsettings.json` is resolved from the working directory and MCP clients launch the server from anywhere. The CLI hides Polly/`System.Net.Http`/`Microsoft.Extensions.Http`/`SonarrClient` logs unless `--verbose`, since failures are already in the error envelope.

**Resilience:** the default `HttpClient` uses `AddStandardResilienceHandler` (Polly) — 2 retries, exponential backoff, per-attempt timeout from `SonarrOptions.TimeoutMs`, total timeout = 3× per-attempt. The `"SonarrSlow"` named client (used only for `GetRootFolderAsync`'s unmapped-folder scan) bypasses this with a flat 5-minute timeout since that Sonarr endpoint can take minutes to enumerate a large folder.

**Startup health check:** `SonarrHealthCheckService` pings `/api/v3/system/status` on start and logs a warning on failure — it does **not** abort startup. Sonarr being unreachable at boot is not fatal; individual tool calls will surface the connection error to the client when invoked.

**Season monitoring has no dedicated endpoint.** Sonarr represents seasons as a `seasons[]` array embedded on the series resource, each entry `{seasonNumber, monitored, statistics}`. `sonarr_update_season_monitoring` (`Tools/UpdateSeasonMonitoringTool.cs`) works by GETting the full series, mutating the matching entries in that array, and PUTting the whole series resource back — the same GET-then-PUT pattern `sonarr_update_series` uses for series-level fields.

**Episode monitoring is bulk-only.** Sonarr has no per-episode PUT for the `monitored` flag — `sonarr_monitor_episodes` calls `PUT /api/v3/episode/monitor` with a body of `{episodeIds: [...], monitored: bool}`, so even a single-episode toggle goes through the array form (`SonarrClient.MonitorEpisodesAsync`).

**Wanted/cutoff records are episode-shaped, not series-shaped.** Unlike Radarr's cutoff-unmet (movie records), Sonarr's `/wanted/cutoff` and `/wanted/missing` each return paged `SonarrEpisode` records with the parent `series` embedded — `SonarrWantedCutoffResponse` and `SonarrWantedMissingResponse` both wrap `List<SonarrEpisode>`. `SonarrClient.GetCutoffUnmetAsync`/`GetWantedMissingAsync` each run their own internal pagination loop (500/page) rather than sharing one generic helper, since they hit different endpoints with the same paging shape.

## Adding a new tool

All paths in steps 1–4 are under `src/SonarrMcp.Core/`.

1. Add the Sonarr HTTP call to `ISonarrClient` + `SonarrClient` (returning `Result<T>`, following the existing `GetAsync`/`PostAsync`/`PutAsync`/`DeleteAsync` private helpers).
2. Add any new request/response DTOs to `Models/SonarrModels.cs`.
3. Register those DTOs in `Models/SonarrJsonContext.cs` (`[JsonSerializable]`, both bare and `List<T>` forms as needed).
4. Add a new `Tools/XyzTool.cs` (or a method on an existing tool class) with `[McpServerToolType]` / `[McpServerTool(Name = "sonarr_...")]`, validate inputs, call `ISonarrClient`, return JSON via `ToolHelpers`. Add tests in `tests/SonarrMcp.Tests`.
5. Add the matching CLI command in `src/SonarrCli/CliApplication.cs` (short kebab-case name, every tool parameter mapped to an argument or option, `--json` for bulk inputs), add it to `CliTests.AllCommands`, and add a test in `tests/SonarrCli.Tests` checking that the command reaches the right client call. Any CLI-local type it serializes goes in `CliJsonContext`.
6. Update `README.md` (the tool section under "Available Tools" and the CLI command table) and the command table in `skills/sonarr-cli/SKILL.md`.

## Notes

- `TreatWarningsAsErrors` is enabled — a build with warnings will fail.
- `tests/SonarrMcp.Tests` has a starter suite (`SonarrClientTests`, `ToolHelpersTests`, `SearchSeriesToolTests`) covering the `Result<T>`/error-mapping pattern, pagination, `SonarrJsonContext` round-tripping, and tool-level input validation — unlike RadarrMCP, this project does not ship its test project empty. Extend these rather than leaving new client methods or tools untested. `tests/SonarrCli.Tests` runs the CLI in process through `CliHarness` (substituted `ISonarrClient`, temp config file, fake home, captured stdout/stderr, forced `interactive`).
- Target framework is `net10.0`; both executables (`SonarrMcp`, `sonarr-cli`) publish as `PublishSingleFile` + `SelfContained` with `DebugType=none` and no XML doc files, and Core emits no `.pdb` in Release, so a publish folder holds only the binary (plus `appsettings.json` for the MCP server).
- Core's `InternalsVisibleTo` covers `SonarrMcp`, `sonarr-cli`, `SonarrMcp.Tests` and `SonarrCli.Tests`; `ToolHelpers` is internal. The CLI has its own `InternalsVisibleTo` for `SonarrCli.Tests`.
- `skills/sonarr-cli/SKILL.md` is embedded into `sonarr-cli` (`LogicalName` `sonarr-cli.SKILL.md`) and installed by `sonarr-cli skill install`. Editing the skill needs no code change; `SkillCommandTests.EmbeddedSkill_MatchesRepositoryFile` checks the embedded copy matches the file. Skill target folders live in `SkillInstaller.GetTargets`; tests point `SONARR_CLI_HOME` at a temp folder.
- Installers (`installer/`) offer the MCP server, the CLI or both: Inno Setup components on Windows, a `productbuild` distribution with two component pkgs on macOS, and two `.deb` packages (`sonarrmcp`, `sonarr-cli`) on Linux.
- Sonarr's default port is **8989** (vs Radarr's 7878) — used in README examples, Docker Compose, and installer messages.
