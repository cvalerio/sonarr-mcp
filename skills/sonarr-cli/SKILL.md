---
name: sonarr-cli
description: Manage a Sonarr v3 TV series library from the shell with the `sonarr-cli` command — search TVDB, add series, list/filter the library, inspect seasons, episodes and episode files, monitor or unmonitor series/seasons/episodes, check the download queue, find missing or below-cutoff episodes, trigger searches/rescans, import unmapped folders, manage quality profiles, clean up duplicate files, delete series. Use whenever the user asks about their TV shows, series, seasons or episodes, Sonarr, "add this show", "is X in my library", "which episodes am I missing", "what's downloading", "stop monitoring season 1", or similar, and the sonarr-cli binary is available (prefer it over hand-written curl calls to the Sonarr API).
---

# sonarr-cli

`sonarr-cli` is a command-line client for Sonarr v3. It runs exactly the same operations as the SonarrMcp MCP
server (same code, same JSON output), so anything the `sonarr_*` MCP tools can do, this CLI can do from a shell.

## Before the first command

1. Check it is installed: `sonarr-cli --version` (or `sonarr-cli.exe` on Windows). If it is not on PATH, look for a
   build in the SonarrMCP repo (`dotnet run --project <repo>/src/SonarrCli -- <args>`) or tell the user to install it
   from the SonarrMCP releases.
2. Check the connection: `sonarr-cli status`. If it exits 1 with an error about the URL or API key, the CLI is not
   configured. Ask the user for their Sonarr URL and API key (Sonarr → Settings → General → Security) and let **them**
   run `sonarr-cli config set --url http://host:8989 --api-key <key>` — never invent, print or echo an API key yourself.
   `sonarr-cli config show` shows the effective configuration with the key masked.

Configuration precedence: `--url/--api-key/--timeout-ms` flags > env vars `SONARR__URL`, `SONARR__APIKEY`,
`SONARR__TIMEOUTMS` > the config file (`sonarr-cli config path`).

## Output contract

- stdout is always **one JSON document**. Add `--pretty` for indented output when you want to read it yourself.
- stderr carries logs only (`--verbose` for debug logs).
- Exit code `0` success · `1` the operation failed (stdout holds an error envelope `{"Error": "...", "Tool": "..."}`,
  or a config problem) · `2` wrong command-line usage (message on stderr; read `sonarr-cli <command> --help`) ·
  `130` cancelled.
- Property names follow the MCP tools. PascalCase: the summaries returned by `search`, `search-many` (inside
  `results`), `library` (`TvdbId`, `SeriesId`, `InLibrary`, `EpisodeFileCount`), `add` results, `queue`, `status`
  and the `{"Error", "Tool"}` / `{"Success"}` envelopes. Everything else is camelCase: raw Sonarr objects
  (`series`, `episode`) and the season, episode, episode-file, profile, root-folder and import results.
- Batch commands (`search-many`, `series-many`, `add`, `update-many`, `season-monitor`, `episode-files-many`,
  `import`) exit 0 even if single items failed: check each item's `error` / `success` field.
- Library and episode listings can be large. Narrow them with `library --filter/--search`, `episodes --season N`,
  `episode-files --no-media-info` or `episode-files-many --summarize` instead of dumping everything.

## Commands

| Command | What it does |
|---|---|
| `status` | Sonarr version, OS, health warnings |
| `search <query> [-l N]` | Search TVDB by title (1–20 results, default 5); shows `InLibrary` / `SeriesId` for series already added |
| `search-many <q1> <q2>... [-l N]` or `--json '[{"query":"Lost","limit":3}]'` | Several searches in parallel (max 50) |
| `library [-f all\|missing\|downloaded\|monitored\|unmonitored] [-s text]` | List library series, optional status filter and title substring |
| `series <seriesId>` | Full details of one series (seasons, statistics, path) |
| `series-many <id> <id>...` or `--json '[1,2]'` | Full details of up to 100 series in parallel |
| `add <tvdbId>... [--quality-profile-id N] [--root-folder PATH] [--monitored true\|false] [--season-folder true\|false] [--search true\|false]` or `--json '[{"tvdbId":81189,...}]'` | Add series by TVDB ID. Defaults: first quality profile, first root folder, monitored, season folders, **search for missing episodes starts immediately** (`--search false` to only add) |
| `update <seriesId> [--monitored true\|false] [--quality-profile-id N]` | Change monitoring / quality profile of one series |
| `update-many --json '[{"seriesId":1,"monitored":false}]'` | Same for up to 100 series in parallel |
| `delete <seriesId> [--delete-files] [--add-exclusion]` | Remove a series immediately (no dry run; `--delete-files` also deletes it from disk) |
| `seasons <seriesId>` | Seasons with monitored flag and episode/file counts |
| `season-monitor <seriesId> --season N [--season M...] --monitored true\|false` or `--json '[{"seasonNumber":1,"monitored":false}]'` | Monitor / unmonitor whole seasons |
| `episodes <seriesId> [--season N]` | Episodes with `episodeId`, air date, `hasFile`, `monitored` |
| `episode <episodeId>` | Full details of one episode, including its file |
| `monitor-episodes <episodeId>... --monitored true\|false` or `--json '[1001,1002]'` | Monitor / unmonitor single episodes (max 200) |
| `wanted-missing` | Monitored, aired episodes with no file |
| `cutoff-unmet` | Episodes whose file is below the quality-profile cutoff |
| `episode-files <seriesId> [--no-media-info]` | Files on disk for a series: path, size, quality, codecs, bitrate, runtime |
| `episode-files-many <id>... [--summarize] [--no-media-info]` | Same for up to 100 series; `--summarize` gives a compact per-season aggregate |
| `orphan-files [seriesId...]` | Files no episode points at (duplicates left by upgrades); no IDs = whole library |
| `delete-episode-files <episodeFileId>... [--confirm] [--rescan-after]` | Delete files from disk. **Dry run unless `--confirm`**; only files confirmed gone are reported deleted |
| `queue [--no-series]` | Current download queue |
| `quality-profiles [--id N]` | Profiles with allowed qualities, cutoff, scored custom formats, series count |
| `create-quality-profile <name> --clone-from N [--upgrade-allowed true\|false] [--cutoff ID] [--confirm]` | Clone a profile under a new name. Dry run unless `--confirm` |
| `root-folders` | Root folders with IDs, paths, free space, unmapped-folder count |
| `unmapped <rootFolderId>` | Folders on disk not yet linked to a series (can take minutes on big folders) |
| `delete-root-folder <rootFolderId> [--confirm]` | Remove a root folder mapping (nothing on disk is deleted). Dry run unless `--confirm` |
| `import --json '[{"folderPath":"...","folderName":"..."}]'` | Import unmapped folders into the library |
| `command <Name> [--args '{"seriesId":12}']` | Run a Sonarr command, e.g. `SeriesSearch`, `SeasonSearch`, `EpisodeSearch`, `RefreshSeries`, `RescanSeries`, `RssSync` |
| `config show \| set \| path` | Inspect / write the CLI configuration |
| `skill list \| install \| uninstall \| show` | Manage this skill's own installation for Claude Code, Cursor, Codex, Copilot, Gemini CLI, OpenCode. When you run it, always pass `--target <ids>` or `--all` (without them it would prompt, and exits 2 when there is no terminal) |

Options that take JSON (`--json`, `--args`) accept inline JSON, `@path/to/file.json`, or `-` to read stdin.
Shell tips:
- **PowerShell**: quote the file form, `'@file.json'` (a bare `@` starts a splat), and prefer `@file` over inline
  JSON, whose quoting is fragile.
- **Git Bash / MSYS on Windows**: arguments that look like POSIX paths (`/tv/Show`, e.g. in `--root-folder`) are
  rewritten into Windows paths. Prefix the command with `MSYS_NO_PATHCONV=1`.

Always run `sonarr-cli <command> --help` when unsure of an option name — the help text is authoritative.

## Common workflows

**"Add show X"**
1. `sonarr-cli search "X" -l 5` → pick the right result by title + year + network (ask the user if ambiguous).
2. If `InLibrary` is true, say so and stop (report its `SeriesId`).
3. `sonarr-cli add <TvdbId>` — by default it uses the first quality profile and root folder, monitors the series and
   starts searching for missing episodes right away. Pass `--search false` if the user only wants it added, and
   `--quality-profile-id` / `--root-folder` if they care which (`quality-profiles`, `root-folders`).
4. Check each result's `Success` / `Error` / `SeriesId`. To re-trigger a search later:
   `sonarr-cli command SeriesSearch --args '{"seriesId":<SeriesId>}'`.

**"Is X in my library / which episodes do I have?"** → `sonarr-cli library -s "X"` for the `SeriesId`, then
`seasons <id>` for per-season counts or `episodes <id> --season N` for `hasFile` per episode.

**"Which episodes am I missing?"** → `sonarr-cli wanted-missing` (whole library), or `episodes <id>` and filter on
`hasFile: false`. To fetch them: `command EpisodeSearch --args '{"episodeIds":[...]}'`, or `SeasonSearch` with
`{"seriesId":N,"seasonNumber":S}` for a whole season.

**"Only follow the new season" / "stop monitoring X"** → `season-monitor <id> --season 1 --season 2 --monitored false`
for old seasons, `update <id> --monitored false` for the whole series, `monitor-episodes <ids> --monitored false` for
single episodes.

**"What's downloading?"** → `sonarr-cli queue`.

**"Upgrade episodes below cutoff"** → `sonarr-cli cutoff-unmet`, then `command EpisodeSearch` with those episode IDs.

**Duplicate / leftover files** → `sonarr-cli orphan-files [ids]` → show the user the list (path, size,
`linkedFileForSameEpisode`) → `delete-episode-files <ids>` (dry run) → only after the user confirms, run it again
with `--confirm`.

**Library import** → `root-folders` → `unmapped <id>` → build the import JSON from the returned `name`/`path`
(`folderName`/`folderPath`) → `import --json @file`. Items with `conflict: true` already exist in Sonarr: report
`existingSeriesId` / `existingTitle` to the user and let them decide whether to delete the existing entry first.

## Safety rules

- **Confirm with the user before** `delete` (it acts immediately; with `--delete-files` it is irreversible),
  `delete-episode-files --confirm`, `delete-root-folder --confirm`, `create-quality-profile --confirm`, `import`,
  and bulk changes (`update-many`, `season-monitor`, `monitor-episodes`) touching many items. Show the dry-run output
  first where a command has one. Read-only commands (`status`, `search*`, `library`, `series*`, `seasons`,
  `episodes`, `episode`, `episode-files*`, `orphan-files`, `wanted-missing`, `cutoff-unmet`, `queue`,
  `quality-profiles`, `root-folders`, `unmapped`, `config show/path`) need no confirmation.
- Never print the API key; use `config show` (masked) to check configuration.
- Don't loop single-item commands over many series or episodes: use the batch forms (`search-many`, `series-many`,
  `update-many`, `episode-files-many`, multi-ID `add` / `monitor-episodes` / `delete-episode-files`).
