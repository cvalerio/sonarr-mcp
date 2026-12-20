# SonarrMCP

A production-grade [Model Context Protocol (MCP)](https://modelcontextprotocol.io) server for [Sonarr v3](https://sonarr.tv), built with .NET 10.

Expose your Sonarr instance as MCP tools so Claude (or any MCP client) can search, add, monitor, and manage TV series, seasons, and episodes via natural language.

The same operations are also available from a terminal with **`sonarr-cli`** (see [Command-line tool](#command-line-tool-sonarr-cli)), and a ready-made agent skill that drives the CLI lives in [`skills/sonarr-cli`](skills/sonarr-cli/SKILL.md) (install it for Claude Code, Cursor, Codex, Copilot, Gemini CLI or OpenCode with `sonarr-cli skill install`, see [Agent skill](#agent-skill)).

---

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- A running Sonarr v3 instance
- A Sonarr API key (Settings → General → Security)

---

## Build

```bash
# Debug build
dotnet build

# Self-contained single binary of the MCP server (linux-x64 / linux-arm64 / win-x64 / osx-arm64)
dotnet publish src/SonarrMcp -c Release -r linux-x64 --self-contained

# Self-contained single binary of the CLI
dotnet publish src/SonarrCli -c Release -r linux-x64 --self-contained
```

Output lands in `src/<project>/bin/Release/net10.0/<rid>/publish/`.

| Project | Output | What it is |
|---|---|---|
| `src/SonarrMcp.Core` | library | Sonarr client, models and the tool implementations shared by both executables |
| `src/SonarrMcp` | `SonarrMcp` | MCP server (stdio) |
| `src/SonarrCli` | `sonarr-cli` | Command-line tool |
| `tests/SonarrMcp.Tests`, `tests/SonarrCli.Tests` | — | xUnit tests for the client/tools and for the CLI |

Release builds (`v*` tags) publish, for each platform, a zip per binary (`SonarrMcp-<rid>.zip`, `sonarr-cli-<rid>.zip`) plus installers that let you choose the MCP server, the CLI, or both:

| Platform | Installer | How to choose |
|---|---|---|
| Windows | `SonarrMcp-win-x64-setup.exe` | "Select Components" page: *MCP server and command-line tool*, *MCP server only*, *Command-line tool only*, or custom. Re-running setup with a component unticked removes it (your `appsettings.json` is kept). |
| macOS | `SonarrMcp-osx-arm64.pkg` | "Customize" page: tick *SonarrMcp* and/or *sonarr-cli*. |
| Linux | `SonarrMcp-<rid>.deb`, `sonarr-cli-<rid>.deb` | Two packages (`sonarrmcp`, `sonarr-cli`); install one or both, e.g. `sudo apt install ./SonarrMcp-linux-x64.deb ./sonarr-cli-linux-x64.deb`. |

The release workflow can also be run by hand (Actions → Release → Run workflow, or `gh workflow run release.yml --ref main`): it builds every zip and installer as a workflow artifact without creating a release, so installers can be tested before tagging.

---

## Environment Variables

| Variable | Required | Default | Description |
|---|---|---|---|
| `SONARR__URL` | yes | — | Base URL of your Sonarr instance, e.g. `http://sonarr:8989` |
| `SONARR__APIKEY` | yes | — | API key from Sonarr → Settings → General → Security |
| `SONARR__TIMEOUTMS` | no | `15000` | Per-request timeout in milliseconds |

> **Note:** `__` (double underscore) is the .NET hierarchy separator. Property names are matched case-insensitively with no underscore substitution — `SONARR__APIKEY` maps to `ApiKey`, not `SONARR__API_KEY`.

---

## Claude Desktop Configuration

Add to `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "sonarr": {
      "command": "/path/to/SonarrMcp",
      "env": {
        "SONARR__URL": "http://sonarr:8989",
        "SONARR__APIKEY": "your-api-key-here"
      }
    }
  }
}
```

On Windows use the `.exe` binary and forward slashes or escaped backslashes.

---

## Claude Code Configuration

```bash
claude mcp add sonarr /path/to/SonarrMcp \
  -e SONARR__URL=http://sonarr:8989 \
  -e SONARR__APIKEY=your-api-key-here
```

---

## Docker Compose

Deploy alongside an existing Sonarr stack:

```yaml
services:
  sonarr:
    image: lscr.io/linuxserver/sonarr:latest
    container_name: sonarr
    environment:
      - PUID=1000
      - PGID=1000
      - TZ=Europe/London
    volumes:
      - /config/sonarr:/config
      - /data/tv:/tv
      - /data/downloads:/downloads
    ports:
      - 8989:8989
    restart: unless-stopped

  sonarr-mcp:
    image: mcr.microsoft.com/dotnet/runtime-deps:10.0
    container_name: sonarr-mcp
    command: /app/SonarrMcp
    volumes:
      - ./publish/linux-x64:/app:ro
    environment:
      - SONARR__URL=http://sonarr:8989
      - SONARR__APIKEY=your-api-key-here
      - SONARR__TIMEOUTMS=15000
    depends_on:
      - sonarr
    stdin_open: true
    restart: unless-stopped
```

Build the publish artifact first:
```bash
dotnet publish src/SonarrMcp -c Release -r linux-x64 --self-contained -o publish/linux-x64
```

---

## Command-line tool (`sonarr-cli`)

`sonarr-cli` runs exactly the same code as the MCP tools and prints the same JSON, so it works in scripts, cron jobs and for AI agents that prefer a shell over MCP.

### Configure

```bash
sonarr-cli config set --url http://sonarr:8989 --api-key your-api-key-here
sonarr-cli config show     # effective settings, API key masked
sonarr-cli status          # connectivity check
```

Settings are resolved in this order (highest first):

1. Global options `--url`, `--api-key`, `--timeout-ms` (accepted by every command)
2. Environment variables `SONARR__URL`, `SONARR__APIKEY`, `SONARR__TIMEOUTMS` (same as the MCP server)
3. The config file: `%APPDATA%\sonarr-cli\config.json` on Windows, `~/.config/sonarr-cli/config.json` on Linux/macOS, or the path in `SONARR_CLI_CONFIG` (`sonarr-cli config path` prints it). `config set` merges into the file and, on Linux/macOS, makes it readable by you only (`chmod 600`).

`config show`, `config path` and `config set` work without a valid configuration; every other command checks it first and fails with an error envelope (exit `1`) if the URL or API key is missing.

### Output and exit codes

- **stdout** is always a single JSON document (compact; add `--pretty` to indent). **stderr** gets logs (`--verbose` for debug) and prompts.
- Exit `0` = success, `1` = the operation failed (stdout holds `{"Error": "...", "Tool": "..."}`) or the configuration is invalid, `2` = invalid command-line usage (message on stderr, stdout empty), `130` = cancelled (Ctrl+C).
- Batch commands exit `0` even when some items failed; check each item's `error`/`success`.
- Options that take JSON (`--json`, `--args`) accept inline JSON, `@path/to/file.json`, or `-` for stdin. In PowerShell quote the file form: `'@file.json'`.

### Commands

| Command | MCP tool | Example |
|---|---|---|
| `status` | `sonarr_get_system_status` | `sonarr-cli status` |
| `search <query> [-l N]` | `sonarr_search_series` | `sonarr-cli search "Breaking Bad" -l 3` |
| `search-many <query>... [-l N]` / `--json` | `sonarr_multi_search_series` | `sonarr-cli search-many Lost Fargo "The Wire"` |
| `library [-f all\|missing\|downloaded\|monitored\|unmonitored] [-s text]` | `sonarr_get_library` | `sonarr-cli library -f missing -s star` |
| `series <seriesId>` | `sonarr_get_series_details` | `sonarr-cli series 12` |
| `series-many <seriesId>...` / `--json` | `sonarr_multi_get_series_details` | `sonarr-cli series-many 12 34 56` |
| `add <tvdbId>... [--quality-profile-id N] [--root-folder PATH] [--monitored true\|false] [--season-folder true\|false] [--search true\|false]` / `--json` | `sonarr_add_series` | `sonarr-cli add 81189 --search false` |
| `update <seriesId> [--monitored true\|false] [--quality-profile-id N]` | `sonarr_update_series` | `sonarr-cli update 12 --monitored false` |
| `update-many --json <json>` | `sonarr_update_series_batch` | `sonarr-cli update-many --json @updates.json` |
| `delete <seriesId> [--delete-files] [--add-exclusion]` | `sonarr_delete_series` | `sonarr-cli delete 12` |
| `seasons <seriesId>` | `sonarr_get_seasons` | `sonarr-cli seasons 12` |
| `season-monitor <seriesId> --season N... --monitored true\|false` / `--json` | `sonarr_update_season_monitoring` | `sonarr-cli season-monitor 12 --season 1 --season 2 --monitored false` |
| `episodes <seriesId> [--season N]` | `sonarr_get_episodes` | `sonarr-cli episodes 12 --season 3` |
| `episode <episodeId>` | `sonarr_get_episode_details` | `sonarr-cli episode 1001` |
| `monitor-episodes <episodeId>... --monitored true\|false` / `--json` | `sonarr_monitor_episodes` | `sonarr-cli monitor-episodes 1001 1002 --monitored false` |
| `wanted-missing` | `sonarr_get_wanted_missing` | `sonarr-cli wanted-missing` |
| `cutoff-unmet` | `sonarr_get_cutoff_unmet` | `sonarr-cli cutoff-unmet` |
| `episode-files <seriesId> [--no-media-info]` | `sonarr_get_episode_files` | `sonarr-cli episode-files 12` |
| `episode-files-many <seriesId>... [--summarize] [--no-media-info]` / `--json` | `sonarr_multi_get_episode_files` | `sonarr-cli episode-files-many 12 34 --summarize` |
| `orphan-files [seriesId...]` / `--json` | `sonarr_get_orphan_episode_files` | `sonarr-cli orphan-files` |
| `delete-episode-files <episodeFileId>... [--confirm] [--rescan-after]` / `--json` | `sonarr_delete_episode_file` | `sonarr-cli delete-episode-files 9141 9142` (dry run) |
| `queue [--no-series]` | `sonarr_get_queue` | `sonarr-cli queue` |
| `quality-profiles [--id N]` | `sonarr_get_quality_profiles` | `sonarr-cli quality-profiles` |
| `create-quality-profile <name> --clone-from N [--upgrade-allowed true\|false] [--cutoff ID] [--confirm]` | `sonarr_create_quality_profile` | `sonarr-cli create-quality-profile "HD Anime" --clone-from 4` (dry run) |
| `root-folders` | `sonarr_get_root_folders` | `sonarr-cli root-folders` |
| `unmapped <rootFolderId>` | `sonarr_get_unmapped_folders` | `sonarr-cli unmapped 1` |
| `delete-root-folder <rootFolderId> [--confirm]` | `sonarr_delete_root_folder` | `sonarr-cli delete-root-folder 3` (dry run) |
| `import --json <json>` | `sonarr_import_series` | `sonarr-cli import --json @imports.json` |
| `command <name> [--args <json>]` | `sonarr_command` | `sonarr-cli command SeriesSearch --args '{"seriesId":12}'` |
| `config show \| set \| path` | — | `sonarr-cli config show` |
| `skill install \| uninstall [-t ids] [--all]`, `skill list`, `skill show` | — | `sonarr-cli skill install -t claude,cursor` |

`sonarr-cli --help` and `sonarr-cli <command> --help` describe every option. The parameter semantics (limits, defaults, dry runs, safety notes) are the same as the MCP tools documented below. Boolean options such as `--monitored` take an explicit `true`/`false`; leaving one out means "don't change it".

> **Git Bash on Windows:** MSYS rewrites arguments that look like POSIX paths, such as `--root-folder /tv/Shows`, into Windows paths. Prefix the command with `MSYS_NO_PATHCONV=1`, or use PowerShell/cmd.

### Agent skill

[`skills/sonarr-cli/SKILL.md`](skills/sonarr-cli/SKILL.md) teaches an AI coding agent to manage your TV library through the CLI (workflows for adding shows, monitoring seasons and episodes, finding missing episodes, cleaning up duplicate files and importing folders, plus confirmation rules for destructive commands). The skill is embedded in the `sonarr-cli` binary, so whichever way you installed the CLI you can install the matching skill with:

```bash
sonarr-cli skill install
```

In a terminal it asks which tools to install it for (numbers separated by commas, `a` for all; pressing Enter picks the tools found on this machine). In scripts, or when an agent runs it, pass the choice instead: `--target claude,cursor` (repeatable, or `all`) or `--all`. Without either, and with no terminal to ask in, it exits with code 2.

| `--target` | Tool | Skill is written to |
|---|---|---|
| `claude` | Claude Code | `~/.claude/skills/sonarr-cli/SKILL.md` |
| `cursor` | Cursor | `~/.cursor/skills/sonarr-cli/SKILL.md` |
| `codex` | Codex CLI (also read by Gemini CLI, GitHub Copilot and OpenCode) | `~/.agents/skills/sonarr-cli/SKILL.md` |
| `copilot` | GitHub Copilot | `~/.copilot/skills/sonarr-cli/SKILL.md` |
| `gemini` | Gemini CLI | `~/.gemini/skills/sonarr-cli/SKILL.md` |
| `opencode` | OpenCode | `~/.config/opencode/skills/sonarr-cli/SKILL.md` (`$XDG_CONFIG_HOME` if set) |

`~` is your user profile folder (`%USERPROFILE%` on Windows); set `SONARR_CLI_HOME` to use another base folder (then `XDG_CONFIG_HOME` is ignored, so everything stays under it). Some tools read more than one of these folders, so installing for several of them can make the skill appear twice in one tool; pick the ones you use.

Other commands: `sonarr-cli skill list` (per tool: folder, whether the tool is detected, whether the skill is installed and up to date), `sonarr-cli skill uninstall` (same choices as install), `sonarr-cli skill show` (prints the embedded SKILL.md). After upgrading `sonarr-cli`, run `skill install` again to refresh the skill.

---

## Available Tools

### `sonarr_search_series`
Search for series by title via Sonarr (which queries TheTVDB). Returns both library series and new candidates.

**Example:** *"Search for Breaking Bad"*

| Parameter | Type | Default | Description |
|---|---|---|---|
| `query` | string | required | Series title to search |
| `limit` | int | `5` | Max results (1–20) |

---

### `sonarr_multi_search_series`
Search for multiple series in parallel. Accepts a JSON array of `{query, limit}` requests.

---

### `sonarr_get_library`
List series in the Sonarr library with optional status filtering and title search.

**Example:** *"Show me all unmonitored series"*, *"Find series with 'office' in the title"*

| Parameter | Type | Default | Description |
|---|---|---|---|
| `filter` | string | `all` | `all` \| `missing` \| `downloaded` \| `monitored` \| `unmonitored` |
| `search` | string | `null` | Case-insensitive title substring filter |

---

### `sonarr_add_series`
Add one or more series to Sonarr by TVDB ID. Fetches full series metadata automatically and uses sensible defaults for quality profile and root folder.

**Example:** *"Add Severance and The Bear to Sonarr"*

| Parameter | Type | Default | Description |
|---|---|---|---|
| `series` | array | required | Array of `{ tvdbId, qualityProfileId?, rootFolderPath?, monitored?, seasonFolder?, searchForMissingEpisodes? }` |

---

### `sonarr_get_series_details` / `sonarr_multi_get_series_details`
Get full details (including the `seasons[]` array) of one series by Sonarr ID, or many in parallel.

---

### `sonarr_delete_series`
Remove a series from the library. Optionally delete files from disk.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `seriesId` | int | required | Sonarr series ID |
| `deleteFiles` | bool | `false` | Also delete files from disk |
| `addImportListExclusion` | bool | `false` | Prevent future re-import |

---

### `sonarr_update_series` / `sonarr_update_series_batch`
Update monitored status or quality profile of one library series, or many in one call.

---

### `sonarr_get_seasons`
Get the season list for a series, including monitored state and episode/file statistics per season.

| Parameter | Type | Description |
|---|---|---|
| `seriesId` | int | Sonarr series ID |

---

### `sonarr_update_season_monitoring`
Set `monitored` true/false for one or more seasons of a series.

**Example:** *"Unmonitor season 1 of Severance"*

| Parameter | Type | Description |
|---|---|---|
| `seriesId` | int | Sonarr series ID |
| `updatesJson` | string | JSON array of `{seasonNumber, monitored}` |

---

### `sonarr_get_episodes`
List episodes for a series, optionally filtered to a single season.

| Parameter | Type | Description |
|---|---|---|
| `seriesId` | int | Sonarr series ID |
| `seasonNumber` | int? | Optional season filter |

---

### `sonarr_get_episode_details`
Get full details of a single episode by its Sonarr ID.

---

### `sonarr_monitor_episodes`
Bulk monitor or unmonitor a set of episodes.

| Parameter | Type | Description |
|---|---|---|
| `episodeIdsJson` | string | JSON array of episode IDs (max 200) |
| `monitored` | bool | Applied to all listed episodes |

---

### `sonarr_get_episode_files` / `sonarr_multi_get_episode_files`
List episode files on disk for a series, including path, size, quality, and (by default) flattened media info — video codec, bitrate, fps, resolution, audio codec/channels/languages, run time. Media info fields are always present in the JSON, even as `null`, when `includeMediaInfo=true` (older imports may not have it) — set `includeMediaInfo=false` to drop them and shrink the payload.

`sonarr_multi_get_episode_files` does the same for many series in parallel (e.g. a library-wide duplicate-file audit). Add `summarize=true` to get a compact per-season aggregate — file count, total bytes, average bitrate, codec/quality breakdown, orphan count — instead of the full file list, which is the only way to audit a whole library in one call without an enormous payload.

| Parameter (multi) | Type | Default | Description |
|---|---|---|---|
| `seriesIdsJson` | string | required | JSON array of series IDs (max 100) |
| `includeMediaInfo` | bool | `true` | Include flattened media info per file (ignored when `summarize=true`) |
| `summarize` | bool | `false` | Return a per-season aggregate instead of the file list |

---

### `sonarr_get_orphan_episode_files`
Find episode files on disk not referenced by any episode's `episodeFileId` — a deterministic way to locate duplicate/orphaned files that doesn't depend on parsing filenames (Sonarr renames on import strip most release-group tokens, which breaks name-based heuristics). Every episode points to exactly one file; if two files exist for the same episode, the unreferenced one is exactly what this tool finds.

When it can be determined from the orphan's filename (`SxxEyy`), the response also names the file actually linked to that same episode (`linkedFileForSameEpisode`); it's `null`, never guessed, when the association can't be determined.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `seriesIdsJson` | string? | `null` | JSON array of series IDs to scan; omit/`null` to scan the whole library |

---

### `sonarr_delete_episode_file`
Delete one or more episode files from disk. **Destructive and irreversible.** Defaults to a dry run (`confirm=false`) that resolves and reports what would be deleted; call again with `confirm=true` to actually delete. After the delete each file is re-read until Sonarr reports it gone: `deletedIds`/`deletedBytes` count only confirmed deletions, files still present land in `failed`, and files Sonarr could not be asked about land in `unverified`.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `episodeFileIdsJson` | string | required | JSON array of episode file IDs (max 200) |
| `confirm` | bool | `false` | Must be `true` to actually delete |
| `rescanAfter` | bool | `false` | Queue `RescanSeries` for each touched series, only once every file is confirmed gone (rescanning earlier can re-import files Sonarr is still deleting) |

---

### `sonarr_get_quality_profiles`
List quality profiles in a compact form: allowed qualities in profile order (groups expanded), the cutoff resolved to `{id, name}`, the custom formats with a non-zero score, and `seriesCount` (how many series use each profile).

| Parameter | Type | Default | Description |
|---|---|---|---|
| `profileId` | int | — | Optional profile ID; omit to list every profile |

---

### `sonarr_create_quality_profile`
Create a quality profile by cloning an existing one. The allowed-quality list is copied verbatim from `cloneFromId`; only the name, `upgradeAllowed` and (optionally) the cutoff differ. Defaults to a dry run. Name clashes, an unknown source profile, and a cutoff that is not a top-level allowed quality or group are rejected before anything is sent. There is deliberately no tool to update or delete a profile.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `name` | string | required | Name of the new profile (must be unique, case-insensitive) |
| `cloneFromId` | int | required | Profile to clone the quality list from |
| `upgradeAllowed` | bool | `true` | Whether Sonarr may upgrade files up to the cutoff |
| `cutoffQualityId` | int | source cutoff | ID of an allowed quality or quality group in the cloned profile |
| `confirm` | bool | `false` | Must be `true` to actually create it |

---

### `sonarr_get_queue`
Get the current download queue including active and pending items.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `includeSeries` | bool | `true` | Include series metadata in each queue record |

---

### `sonarr_get_system_status`
Get Sonarr version, system info, and any active health check warnings.

No parameters.

---

### `sonarr_get_root_folders` / `sonarr_get_unmapped_folders`
List configured root folders, or scan one for subdirectories not yet in the library (first step of the Library Import flow).

---

### `sonarr_delete_root_folder`
Remove a configured root folder from Sonarr. Only removes the mapping; does not delete anything on disk. Defaults to a dry run (`confirm=false`) that reports the folder it would remove.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `rootFolderId` | int | required | Sonarr root folder ID |
| `confirm` | bool | `false` | Must be `true` to actually remove it |

---

### `sonarr_import_series`
Import series from unmapped folders using TVDB lookup + the import endpoint. Fails with a conflict warning if the series is already in the library.

---

### `sonarr_command`
Send a command to Sonarr via `POST /api/v3/command` (e.g. `SeriesSearch`, `SeasonSearch`, `EpisodeSearch`, `RescanSeries`, `RefreshSeries`).

---

### `sonarr_get_cutoff_unmet`
Returns all episodes where the quality cutoff has not been met.

---

### `sonarr_get_wanted_missing`
Returns all monitored episodes that have aired but have no downloaded file.

---

## Architecture Notes

- **Transport:** stdio — compatible with Claude Desktop, Claude Code, and any MCP-capable client
- **Resilience:** Polly standard pipeline — 2 retries with exponential backoff, per-attempt timeout
- **Projects:** the Sonarr client, models and every tool live in `SonarrMcp.Core`; the MCP server and `sonarr-cli` are thin hosts over the same tool classes, so their JSON output is identical
- **Logging:** all logs go to **stderr** (stdout is reserved for the MCP protocol); this is set in code, so it holds whatever directory the client launches the server from
- **Startup check:** on start, the server calls Sonarr's `/api/v3/system/status`; failure is logged as a warning but does not abort startup
- **Season monitoring:** Sonarr has no dedicated per-season endpoint — `sonarr_update_season_monitoring` fetches the full series resource, mutates the matching entries in its `seasons[]` array, and PUTs the whole series back
