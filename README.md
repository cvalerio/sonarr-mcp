# SonarrMCP

A production-grade [Model Context Protocol (MCP)](https://modelcontextprotocol.io) server for [Sonarr v3](https://sonarr.tv), built with .NET 10.

Expose your Sonarr instance as MCP tools so Claude (or any MCP client) can search, add, monitor, and manage TV series, seasons, and episodes via natural language.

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

# Self-contained single binary for Linux x64
dotnet publish -c Release -r linux-x64 --self-contained

# Self-contained single binary for Windows x64
dotnet publish -c Release -r win-x64 --self-contained

# Self-contained single binary for macOS arm64 (Apple Silicon)
dotnet publish -c Release -r osx-arm64 --self-contained
```

Output lands in `bin/Release/net10.0/<rid>/publish/`.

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
dotnet publish -c Release -r linux-x64 --self-contained -o publish/linux-x64
```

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
- **Logging:** all logs go to **stderr** (stdout is reserved for the MCP protocol)
- **Startup check:** on start, the server calls Sonarr's `/api/v3/system/status`; failure is logged as a warning but does not abort startup
- **Season monitoring:** Sonarr has no dedicated per-season endpoint — `sonarr_update_season_monitoring` fetches the full series resource, mutates the matching entries in its `seasons[]` array, and PUTs the whole series back
