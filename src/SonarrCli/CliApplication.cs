using System.CommandLine;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SonarrMcp;
using SonarrMcp.Tools;

namespace SonarrCli;

/// <summary>
/// Entry point of the CLI, structured so tests can run it in-process with captured output.
/// Every Sonarr command is a thin wrapper over the same tool class the MCP server uses.
/// </summary>
public static class CliApplication
{
    /// <summary>Runs the CLI and returns the process exit code (0 ok, 1 tool/config error, 2 usage error, 130 cancelled).</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="stdout">Writer for the JSON result (and help text).</param>
    /// <param name="stderr">Writer for progress messages and usage errors.</param>
    /// <param name="configureServices">Optional hook to override registrations (tests replace ISonarrClient).</param>
    /// <param name="ct">Cancellation token (Ctrl+C in the real process).</param>
    /// <param name="stdin">Reader used for <c>-</c> JSON inputs (defaults to Console.In).</param>
    /// <param name="environment">Environment snapshot (defaults to the process environment).</param>
    /// <param name="interactive">Whether commands may prompt on stderr and read the answer from stdin
    /// (defaults to true only when stdin is the real console and not redirected).</param>
    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        Action<IServiceCollection>? configureServices = null,
        CancellationToken ct = default,
        TextReader? stdin = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        bool? interactive = null)
    {
        var runner = new Runner(stdout, stderr, stdin ?? Console.In, configureServices,
            environment ?? CliConfig.ReadProcessEnvironment(),
            interactive ?? (stdin is null && !Console.IsInputRedirected));
        var root = runner.BuildRootCommand();
        var invocation = new InvocationConfiguration { Output = stdout, Error = stderr, EnableDefaultExceptionHandler = false };
        try
        {
            // ResponseFileTokenReplacer = null: "@file.json" is a JSON input, not a response file.
            var parse = root.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null });
            if (parse.Errors.Count > 0)
            {
                // Usage error: details on stderr only (stdout stays reserved for JSON), exit code 2.
                foreach (var error in parse.Errors)
                    await stderr.WriteLineAsync(error.Message);
                await stderr.WriteLineAsync("Use --help to see usage.");
                return 2;
            }

            return await parse.InvokeAsync(invocation, ct);
        }
        catch (OperationCanceledException)
        {
            await stderr.WriteLineAsync("Cancelled.");
            return 130;
        }
    }

    /// <summary>
    /// True when <paramref name="option"/> was given on the command line. An option that has a default
    /// (every <c>Option&lt;bool&gt;</c> does) still gets an implicit result when absent, so a null check on
    /// <c>GetResult</c> is not enough: "--monitored" omitted must not read as "--monitored false".
    /// </summary>
    internal static bool Given(ParseResult pr, Option option) => pr.GetResult(option) is { Implicit: false };

    /// <summary>
    /// Makes <paramref name="option"/> mandatory. <c>Required = true</c> does not work for options with a
    /// default value (every <c>Option&lt;bool&gt;</c>): the implicit default satisfies it.
    /// </summary>
    internal static void RequireExplicit(Command command, Option option) =>
        command.Validators.Add(result =>
        {
            if (result.GetResult(option) is not { Implicit: false })
                result.AddError($"Option '{option.Name}' is required.");
        });

    private sealed class Runner(
        TextWriter stdout, TextWriter stderr, TextReader stdin,
        Action<IServiceCollection>? configureServices, IReadOnlyDictionary<string, string?> env,
        bool interactive)
    {
        private static readonly JsonWriterOptions PrettyOptions = new()
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly Option<string> _url = new("--url")
        { Description = "Sonarr base URL, e.g. http://sonarr:8989 (overrides SONARR__URL and the config file).", Recursive = true };
        private readonly Option<string> _apiKey = new("--api-key")
        { Description = "Sonarr API key (overrides SONARR__APIKEY and the config file).", Recursive = true };
        private readonly Option<int> _timeoutMs = new("--timeout-ms")
        { Description = "Per-request timeout in milliseconds, 1000-300000 (default 15000).", Recursive = true };
        private readonly Option<bool> _pretty = new("--pretty")
        { Description = "Indent the JSON output.", Recursive = true };
        private readonly Option<bool> _verbose = new("--verbose")
        { Description = "Write debug logs to stderr.", Recursive = true };

        public RootCommand BuildRootCommand()
        {
            var root = new RootCommand(
                "Command-line client for Sonarr v3 (same operations as the SonarrMcp MCP server). Outputs JSON.");
            root.Options.Add(_url);
            root.Options.Add(_apiKey);
            root.Options.Add(_timeoutMs);
            root.Options.Add(_pretty);
            root.Options.Add(_verbose);

            Commands.Register(root, this);
            return root;
        }

        // ── Execution plumbing ────────────────────────────────────────────────

        public delegate Task<string> ToolCall(ParseResult pr, IServiceProvider sp, CancellationToken ct);

        /// <summary>Registers a command that calls a Sonarr tool: validates config, runs, prints JSON, maps exit code.</summary>
        public void AddTool(Command parent, Command cmd, ToolCall call)
        {
            cmd.SetAction((pr, ct) => ExecuteAsync(pr, cmd.Name, call, ct));
            parent.Subcommands.Add(cmd);
        }

        /// <summary>Registers a command that needs no Sonarr connection (config and skill subcommands).</summary>
        public void AddLocal(Command parent, Command cmd, Func<ParseResult, string> run)
        {
            var toolName = $"{parent.Name} {cmd.Name}";
            cmd.SetAction(pr =>
            {
                try { return Emit(pr, run(pr)); }
                catch (CliUsageException ex)
                {
                    // Usage problem found at run time: same contract as a parse error (stderr, empty stdout, 2).
                    stderr.WriteLine(ex.Message);
                    stderr.WriteLine("Use --help to see usage.");
                    return 2;
                }
                catch (CliInputException ex) { return Emit(pr, ToolHelpers.ErrorJson(toolName, ex.Message)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                { return Emit(pr, ToolHelpers.ErrorJson(toolName, ex.Message)); }
            });
            parent.Subcommands.Add(cmd);
        }

        public Task<string> ReadJsonAsync(string value, CancellationToken ct) => JsonInput.ReadAsync(value, stdin, ct);

        /// <summary>Writer for progress messages and prompts (never stdout).</summary>
        public TextWriter Stderr => stderr;

        /// <summary>Reader for interactive answers and <c>-</c> JSON inputs.</summary>
        public TextReader Stdin => stdin;

        /// <summary>Whether a command may prompt (stderr) and read the answer (stdin).</summary>
        public bool Interactive => interactive;

        public (string File, IConfigurationRoot Config) BuildConfig(ParseResult pr)
        {
            var file = CliConfig.GetConfigFilePath(env);
            var overrides = new Dictionary<string, string?>();
            if (Given(pr, _url)) overrides["Sonarr:Url"] = pr.GetValue(_url);
            if (Given(pr, _apiKey)) overrides["Sonarr:ApiKey"] = pr.GetValue(_apiKey);
            if (Given(pr, _timeoutMs)) overrides["Sonarr:TimeoutMs"] = pr.GetValue(_timeoutMs).ToString();
            return (file, CliConfig.Build(file, env, overrides));
        }

        /// <summary>The values given explicitly on the command line for url/api-key/timeout (used by config set).</summary>
        public (string? Url, string? ApiKey, int? TimeoutMs) GetCliOverrides(ParseResult pr) => (
            Given(pr, _url) ? pr.GetValue(_url) : null,
            Given(pr, _apiKey) ? pr.GetValue(_apiKey) : null,
            Given(pr, _timeoutMs) ? pr.GetValue(_timeoutMs) : null);

        public IReadOnlyDictionary<string, string?> Environment => env;

        private async Task<int> ExecuteAsync(ParseResult pr, string commandName, ToolCall call, CancellationToken ct)
        {
            var (_, config) = BuildConfig(pr);
            var configError = CliConfig.Validate(config, out _);
            if (configError is not null)
                return Emit(pr, ToolHelpers.ErrorJson(commandName, configError));

            var services = new ServiceCollection();
            var verbose = pr.GetValue(_verbose);
            services.AddLogging(b =>
            {
                b.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace)
                    .SetMinimumLevel(verbose ? LogLevel.Debug : LogLevel.Warning);
                if (!verbose)
                {
                    // Connection failures are already reported in the JSON error envelope; keep stderr quiet.
                    b.AddFilter("Polly", LogLevel.None);
                    b.AddFilter("System.Net.Http", LogLevel.None);
                    b.AddFilter("Microsoft.Extensions.Http", LogLevel.None);
                    b.AddFilter("SonarrMcp.Services.SonarrClient", LogLevel.None);
                }
            });
            services.AddSonarrClient(config, validateOnStart: false);
            configureServices?.Invoke(services);

            await using var provider = services.BuildServiceProvider();
            try
            {
                var json = await call(pr, provider, ct);
                return Emit(pr, json);
            }
            catch (CliInputException ex)
            {
                return Emit(pr, ToolHelpers.ErrorJson(commandName, ex.Message));
            }
            catch (JsonException ex)
            {
                return Emit(pr, ToolHelpers.ErrorJson(commandName, $"Invalid JSON: {ex.Message}"));
            }
        }

        /// <summary>Writes the JSON (optionally indented) to stdout; returns 1 when it is an error envelope.</summary>
        private int Emit(ParseResult pr, string json)
        {
            var isError = false;
            var output = json;
            try
            {
                using var doc = JsonDocument.Parse(json);
                isError = IsErrorEnvelope(doc.RootElement);
                if (pr.GetValue(_pretty))
                {
                    using var ms = new MemoryStream();
                    using (var writer = new Utf8JsonWriter(ms, PrettyOptions))
                        doc.RootElement.WriteTo(writer);
                    output = System.Text.Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            catch (JsonException)
            {
                // Not JSON (should not happen): pass through unchanged.
            }

            stdout.WriteLine(output);
            return isError ? 1 : 0;
        }

        /// <summary>
        /// True when the root object has a string "error" property, matched case-insensitively:
        /// <see cref="ToolHelpers.ErrorJson"/> serializes PascalCase ({"Error":..,"Tool":..}) while
        /// some tool results carry a camelCase "error".
        /// </summary>
        private static bool IsErrorEnvelope(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object) return false;
            foreach (var p in root.EnumerateObject())
                if (p.Name.Equals("error", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                    return true;
            return false;
        }
    }

    /// <summary>Definition of every CLI command.</summary>
    private static class Commands
    {
        private static T Tool<T>(IServiceProvider sp) where T : class => ActivatorUtilities.CreateInstance<T>(sp);

        private static string IdsJson(int[] ids) => JsonSerializer.Serialize(ids, CliJsonContext.Default.Int32Array);

        /// <summary>
        /// Returns the JSON ID array for a bulk command: either the positional IDs or the --json input,
        /// never both. With <paramref name="allowNone"/> and neither given, returns null.
        /// </summary>
        private static async Task<string?> IdsOrJsonAsync(
            Runner r, ParseResult pr, Argument<int[]> ids, Option<string> json, string what, CancellationToken ct,
            bool allowNone = false)
        {
            var positional = pr.GetValue(ids) ?? [];
            var jsonOpt = pr.GetValue(json);
            if (jsonOpt is not null)
            {
                if (positional.Length > 0) throw new CliInputException($"Use either positional {what} or --json, not both.");
                return await r.ReadJsonAsync(jsonOpt, ct);
            }
            if (positional.Length == 0)
            {
                if (allowNone) return null;
                throw new CliInputException($"Provide at least one {what.TrimEnd('s')} or --json.");
            }
            return IdsJson(positional);
        }

        private static Argument<int> SeriesIdArgument() => new("seriesId") { Description = "Sonarr-assigned numeric series ID." };

        private static Argument<int[]> IdsArgument(string name, string description) =>
            new(name) { Description = description, Arity = ArgumentArity.ZeroOrMore };

        private static Option<string> JsonOption(string description) => new("--json")
        { Description = description + " Inline JSON, @file.json or - for stdin." };

        private static Option<string> JsonRequired(string description) => new("--json")
        { Description = description + " Inline JSON, @file.json or - for stdin.", Required = true };

        private static Option<int> LimitOption() => new("--limit", "-l")
        { Description = "Maximum number of results (1-20).", DefaultValueFactory = _ => 5 };

        private static int? OptionalInt(ParseResult pr, Option<int> option) =>
            Given(pr, option) ? pr.GetValue(option) : null;

        private static bool? OptionalBool(ParseResult pr, Option<bool> option) =>
            Given(pr, option) ? pr.GetValue(option) : null;

        public static void Register(RootCommand root, Runner r)
        {
            RegisterSeries(root, r);
            RegisterSeasonsAndEpisodes(root, r);
            RegisterFiles(root, r);
            RegisterSystem(root, r);
            RegisterConfig(root, r);
            RegisterSkill(root, r);
        }

        // ── Series ───────────────────────────────────────────────────────────

        private static void RegisterSeries(RootCommand root, Runner r)
        {
            // search
            var searchQuery = new Argument<string>("query") { Description = "Series title to search for." };
            var searchLimit = LimitOption();
            var search = new Command("search", "Search series by title (TVDB via Sonarr). Returns series not yet in the library and those already added.");
            search.Arguments.Add(searchQuery);
            search.Options.Add(searchLimit);
            r.AddTool(root, search, (pr, sp, ct) =>
                Tool<SearchSeriesTool>(sp).SearchSeriesAsync(pr.GetValue(searchQuery)!, pr.GetValue(searchLimit), ct));

            // search-many
            var manyQueries = new Argument<string[]>("query")
            { Description = "One or more series titles (quote titles that contain spaces). Omit when using --json.", Arity = ArgumentArity.ZeroOrMore };
            var manyLimit = LimitOption();
            manyLimit.Description = "Maximum results per query (1-20, default 5).";
            var manyJson = JsonOption("JSON array of {query, limit?} instead of positional queries.");
            var searchMany = new Command("search-many", "Search several series in parallel (max 50 queries).");
            searchMany.Arguments.Add(manyQueries);
            searchMany.Options.Add(manyLimit);
            searchMany.Options.Add(manyJson);
            r.AddTool(root, searchMany, async (pr, sp, ct) =>
            {
                var queries = pr.GetValue(manyQueries) ?? [];
                var jsonOpt = pr.GetValue(manyJson);
                string json;
                if (jsonOpt is not null)
                {
                    if (queries.Length > 0) throw new CliInputException("Use either positional queries or --json, not both.");
                    json = await r.ReadJsonAsync(jsonOpt, ct);
                }
                else
                {
                    if (queries.Length == 0) throw new CliInputException("Provide at least one query or --json.");
                    var limit = pr.GetValue(manyLimit);
                    json = JsonSerializer.Serialize(
                        queries.Select(q => new SearchRequestItem(q, limit)).ToList(), CliJsonContext.Default.ListSearchRequestItem);
                }
                return await Tool<SearchSeriesTool>(sp).MultiSearchSeriesAsync(json, ct);
            });

            // library
            var filter = new Option<string>("--filter", "-f")
            { Description = "Filter: all | missing | downloaded | monitored | unmonitored.", DefaultValueFactory = _ => "all" };
            filter.AcceptOnlyFromAmong("all", "missing", "downloaded", "monitored", "unmonitored");
            var librarySearch = new Option<string>("--search", "-s")
            { Description = "Case-insensitive substring filter applied to series titles." };
            var library = new Command("library", "List series in the Sonarr library, optionally filtered.");
            library.Options.Add(filter);
            library.Options.Add(librarySearch);
            r.AddTool(root, library, (pr, sp, ct) =>
                Tool<GetLibraryTool>(sp).GetLibraryAsync(pr.GetValue(filter)!, pr.GetValue(librarySearch), ct));

            // series
            var seriesId = SeriesIdArgument();
            var series = new Command("series", "Get full details of one library series (seasons, statistics, path) by its Sonarr ID.");
            series.Arguments.Add(seriesId);
            r.AddTool(root, series, (pr, sp, ct) =>
                Tool<GetSeriesDetailsTool>(sp).GetSeriesDetailsAsync(pr.GetValue(seriesId), ct));

            // series-many
            var manySeriesIds = IdsArgument("seriesId", "One or more Sonarr series IDs (max 100). Omit when using --json.");
            var manySeriesJson = JsonOption("JSON array of series IDs, e.g. [12, 34].");
            var seriesMany = new Command("series-many", "Get full details of several library series in parallel.");
            seriesMany.Arguments.Add(manySeriesIds);
            seriesMany.Options.Add(manySeriesJson);
            r.AddTool(root, seriesMany, async (pr, sp, ct) =>
                await Tool<MultiGetSeriesDetailsTool>(sp).MultiGetDetailsAsync(
                    (await IdsOrJsonAsync(r, pr, manySeriesIds, manySeriesJson, "series IDs", ct))!, ct));

            // add
            var tvdbIds = IdsArgument("tvdbId", "One or more TVDB IDs to add. Omit when using --json.");
            var qualityProfile = new Option<int>("--quality-profile-id")
            { Description = "Quality profile ID (default: the first profile in Sonarr)." };
            var rootFolder = new Option<string>("--root-folder")
            { Description = "Root folder path (default: the first root folder in Sonarr)." };
            var addMonitored = new Option<bool>("--monitored")
            { Description = "Monitor the added series: true or false (default true).", DefaultValueFactory = _ => true };
            var addSeasonFolder = new Option<bool>("--season-folder")
            { Description = "Create a subfolder per season: true or false (default true).", DefaultValueFactory = _ => true };
            var addSearch = new Option<bool>("--search")
            { Description = "Search for missing episodes right after adding: true or false (default true).", DefaultValueFactory = _ => true };
            var addJson = JsonOption("JSON array of {tvdbId, qualityProfileId?, rootFolderPath?, monitored?, seasonFolder?, searchForMissingEpisodes?} instead of positional IDs and options.");
            var add = new Command("add", "Add one or more series to Sonarr by TVDB ID.");
            add.Arguments.Add(tvdbIds);
            add.Options.Add(qualityProfile);
            add.Options.Add(rootFolder);
            add.Options.Add(addMonitored);
            add.Options.Add(addSeasonFolder);
            add.Options.Add(addSearch);
            add.Options.Add(addJson);
            r.AddTool(root, add, async (pr, sp, ct) =>
            {
                var ids = pr.GetValue(tvdbIds) ?? [];
                var jsonOpt = pr.GetValue(addJson);
                AddSeriesRequest[] requests;
                if (jsonOpt is not null)
                {
                    if (ids.Length > 0) throw new CliInputException("Use either positional TVDB IDs or --json, not both.");
                    var text = await r.ReadJsonAsync(jsonOpt, ct);
                    requests = JsonSerializer.Deserialize(text, CliJsonContext.Default.AddSeriesRequestArray)
                        ?? throw new CliInputException("--json must be a JSON array of add requests.");
                }
                else
                {
                    if (ids.Length == 0) throw new CliInputException("Provide at least one TVDB ID or --json.");
                    var profile = OptionalInt(pr, qualityProfile);
                    var folder = pr.GetValue(rootFolder);
                    var monitored = pr.GetValue(addMonitored);
                    var seasonFolder = pr.GetValue(addSeasonFolder);
                    var searchAfter = pr.GetValue(addSearch);
                    requests = ids.Select(id => new AddSeriesRequest(id, profile, folder, monitored, seasonFolder, searchAfter)).ToArray();
                }
                return await Tool<AddSeriesTool>(sp).AddSeriesAsync(requests, ct);
            });

            // update
            var updateId = SeriesIdArgument();
            var updateMonitored = new Option<bool>("--monitored") { Description = "Set monitored status: true or false." };
            var updateProfile = new Option<int>("--quality-profile-id") { Description = "Quality profile ID to assign." };
            var update = new Command("update", "Update monitored status and/or quality profile of a library series (at least one option required).");
            update.Arguments.Add(updateId);
            update.Options.Add(updateMonitored);
            update.Options.Add(updateProfile);
            r.AddTool(root, update, (pr, sp, ct) =>
                Tool<UpdateSeriesTool>(sp).UpdateSeriesAsync(
                    pr.GetValue(updateId), OptionalBool(pr, updateMonitored), OptionalInt(pr, updateProfile), ct));

            // update-many
            var updateJson = JsonRequired("JSON array of {seriesId, monitored?, qualityProfileId?}.");
            var updateMany = new Command("update-many", "Update monitored status / quality profile for many series in parallel (max 100).");
            updateMany.Options.Add(updateJson);
            r.AddTool(root, updateMany, async (pr, sp, ct) =>
                await Tool<UpdateSeriesBatchTool>(sp).UpdateSeriesBatchAsync(await r.ReadJsonAsync(pr.GetValue(updateJson)!, ct), ct));

            // delete
            var deleteId = SeriesIdArgument();
            var deleteFiles = new Option<bool>("--delete-files") { Description = "Also delete the series folder and episode files from disk." };
            var addExclusion = new Option<bool>("--add-exclusion") { Description = "Add the series to the import list exclusion list." };
            var delete = new Command("delete", "Remove a series from the Sonarr library (immediately; there is no dry run).");
            delete.Arguments.Add(deleteId);
            delete.Options.Add(deleteFiles);
            delete.Options.Add(addExclusion);
            r.AddTool(root, delete, (pr, sp, ct) =>
                Tool<DeleteSeriesTool>(sp).DeleteSeriesAsync(
                    pr.GetValue(deleteId), pr.GetValue(deleteFiles), pr.GetValue(addExclusion), ct));
        }

        // ── Seasons and episodes ─────────────────────────────────────────────

        private static void RegisterSeasonsAndEpisodes(RootCommand root, Runner r)
        {
            // seasons
            var seasonsSeries = SeriesIdArgument();
            var seasons = new Command("seasons", "List the seasons of a series with monitored status and episode/file statistics.");
            seasons.Arguments.Add(seasonsSeries);
            r.AddTool(root, seasons, (pr, sp, ct) =>
                Tool<GetSeasonsTool>(sp).GetSeasonsAsync(pr.GetValue(seasonsSeries), ct));

            // season-monitor
            var monitorSeries = SeriesIdArgument();
            var seasonNumbers = new Option<int[]>("--season")
            { Description = "Season number to change (repeatable: --season 1 --season 2). Use with --monitored.", AllowMultipleArgumentsPerToken = true };
            var seasonMonitored = new Option<bool>("--monitored") { Description = "Monitored status for the --season values: true or false." };
            var seasonJson = JsonOption("JSON array of {seasonNumber, monitored} instead of --season/--monitored.");
            var seasonMonitor = new Command("season-monitor", "Set the monitored flag of one or more seasons of a series.");
            seasonMonitor.Arguments.Add(monitorSeries);
            seasonMonitor.Options.Add(seasonNumbers);
            seasonMonitor.Options.Add(seasonMonitored);
            seasonMonitor.Options.Add(seasonJson);
            r.AddTool(root, seasonMonitor, async (pr, sp, ct) =>
            {
                var numbers = pr.GetValue(seasonNumbers) ?? [];
                var jsonOpt = pr.GetValue(seasonJson);
                string json;
                if (jsonOpt is not null)
                {
                    if (numbers.Length > 0 || Given(pr, seasonMonitored))
                        throw new CliInputException("Use either --season/--monitored or --json, not both.");
                    json = await r.ReadJsonAsync(jsonOpt, ct);
                }
                else
                {
                    if (numbers.Length == 0 || !Given(pr, seasonMonitored))
                        throw new CliInputException("Provide --season (one or more) together with --monitored true|false, or --json.");
                    var monitored = pr.GetValue(seasonMonitored);
                    json = JsonSerializer.Serialize(
                        numbers.Select(n => new SeasonMonitorItem(n, monitored)).ToList(), CliJsonContext.Default.ListSeasonMonitorItem);
                }
                return await Tool<UpdateSeasonMonitoringTool>(sp).UpdateSeasonMonitoringAsync(pr.GetValue(monitorSeries), json, ct);
            });

            // episodes
            var episodesSeries = SeriesIdArgument();
            var episodesSeason = new Option<int>("--season") { Description = "Only list episodes of this season number." };
            var episodes = new Command("episodes", "List the episodes of a series (optionally one season) with file and monitored status.");
            episodes.Arguments.Add(episodesSeries);
            episodes.Options.Add(episodesSeason);
            r.AddTool(root, episodes, (pr, sp, ct) =>
                Tool<GetEpisodesTool>(sp).GetEpisodesAsync(pr.GetValue(episodesSeries), OptionalInt(pr, episodesSeason), ct));

            // episode
            var episodeId = new Argument<int>("episodeId") { Description = "Sonarr-assigned numeric episode ID." };
            var episode = new Command("episode", "Get full details of one episode, including its file when downloaded.");
            episode.Arguments.Add(episodeId);
            r.AddTool(root, episode, (pr, sp, ct) =>
                Tool<GetEpisodeDetailsTool>(sp).GetEpisodeDetailsAsync(pr.GetValue(episodeId), ct));

            // monitor-episodes
            var monitorIds = IdsArgument("episodeId", "One or more Sonarr episode IDs (max 200). Omit when using --json.");
            var monitorJson = JsonOption("JSON array of episode IDs, e.g. [1001, 1002].");
            var monitorValue = new Option<bool>("--monitored")
            { Description = "Required: true to monitor, false to unmonitor the listed episodes." };
            var monitorEpisodes = new Command("monitor-episodes", "Monitor or unmonitor episodes in bulk.");
            monitorEpisodes.Arguments.Add(monitorIds);
            monitorEpisodes.Options.Add(monitorValue);
            monitorEpisodes.Options.Add(monitorJson);
            RequireExplicit(monitorEpisodes, monitorValue);
            r.AddTool(root, monitorEpisodes, async (pr, sp, ct) =>
                await Tool<MonitorEpisodesTool>(sp).MonitorEpisodesAsync(
                    (await IdsOrJsonAsync(r, pr, monitorIds, monitorJson, "episode IDs", ct))!, pr.GetValue(monitorValue), ct));

            // cutoff-unmet
            r.AddTool(root, new Command("cutoff-unmet", "List episodes whose quality cutoff has not been met."),
                (pr, sp, ct) => Tool<GetCutoffUnmetTool>(sp).GetCutoffUnmetAsync(ct));

            // wanted-missing
            r.AddTool(root, new Command("wanted-missing", "List monitored episodes that have aired but have no file."),
                (pr, sp, ct) => Tool<GetWantedMissingTool>(sp).GetWantedMissingAsync(ct));
        }

        // ── Episode files ────────────────────────────────────────────────────

        private static void RegisterFiles(RootCommand root, Runner r)
        {
            // episode-files
            var filesSeries = SeriesIdArgument();
            var noMediaInfo = new Option<bool>("--no-media-info") { Description = "Omit the flattened media info fields (smaller output)." };
            var episodeFiles = new Command("episode-files", "List the episode files on disk for a series (path, size, quality, media info).");
            episodeFiles.Arguments.Add(filesSeries);
            episodeFiles.Options.Add(noMediaInfo);
            r.AddTool(root, episodeFiles, (pr, sp, ct) =>
                Tool<GetEpisodeFilesTool>(sp).GetEpisodeFilesAsync(pr.GetValue(filesSeries), !pr.GetValue(noMediaInfo), ct));

            // episode-files-many
            var manyFilesIds = IdsArgument("seriesId", "One or more Sonarr series IDs (max 100). Omit when using --json.");
            var manyFilesJson = JsonOption("JSON array of series IDs, e.g. [12, 34].");
            var manyNoMediaInfo = new Option<bool>("--no-media-info") { Description = "Omit the flattened media info fields (ignored with --summarize)." };
            var summarize = new Option<bool>("--summarize") { Description = "Return a compact per-season aggregate instead of the file list." };
            var episodeFilesMany = new Command("episode-files-many", "List episode files for several series in parallel (e.g. a library-wide audit).");
            episodeFilesMany.Arguments.Add(manyFilesIds);
            episodeFilesMany.Options.Add(manyFilesJson);
            episodeFilesMany.Options.Add(manyNoMediaInfo);
            episodeFilesMany.Options.Add(summarize);
            r.AddTool(root, episodeFilesMany, async (pr, sp, ct) =>
                await Tool<MultiGetEpisodeFilesTool>(sp).MultiGetEpisodeFilesAsync(
                    (await IdsOrJsonAsync(r, pr, manyFilesIds, manyFilesJson, "series IDs", ct))!,
                    !pr.GetValue(manyNoMediaInfo), pr.GetValue(summarize), ct));

            // orphan-files
            var orphanIds = IdsArgument("seriesId", "Series IDs to scan. Omit (and omit --json) to scan the whole library.");
            var orphanJson = JsonOption("JSON array of series IDs to scan.");
            var orphanFiles = new Command("orphan-files", "Find episode files no episode points at (duplicates left behind by upgrades or re-imports).");
            orphanFiles.Arguments.Add(orphanIds);
            orphanFiles.Options.Add(orphanJson);
            r.AddTool(root, orphanFiles, async (pr, sp, ct) =>
                await Tool<GetOrphanEpisodeFilesTool>(sp).GetOrphanEpisodeFilesAsync(
                    await IdsOrJsonAsync(r, pr, orphanIds, orphanJson, "series IDs", ct, allowNone: true), ct));

            // delete-episode-files
            var deleteFileIds = IdsArgument("episodeFileId", "One or more episode file IDs (max 200). Omit when using --json.");
            var deleteFilesJson = JsonOption("JSON array of episode file IDs, e.g. [9141, 9142].");
            var confirm = new Option<bool>("--confirm") { Description = "Actually delete the files. Without it the command is a dry run." };
            var rescanAfter = new Option<bool>("--rescan-after")
            { Description = "Queue RescanSeries for every touched series once every file is confirmed gone." };
            var deleteEpisodeFiles = new Command("delete-episode-files",
                "Delete episode files from disk (irreversible). Dry run unless --confirm is given.");
            deleteEpisodeFiles.Arguments.Add(deleteFileIds);
            deleteEpisodeFiles.Options.Add(deleteFilesJson);
            deleteEpisodeFiles.Options.Add(confirm);
            deleteEpisodeFiles.Options.Add(rescanAfter);
            r.AddTool(root, deleteEpisodeFiles, async (pr, sp, ct) =>
                await Tool<DeleteEpisodeFileTool>(sp).DeleteEpisodeFileAsync(
                    (await IdsOrJsonAsync(r, pr, deleteFileIds, deleteFilesJson, "episode file IDs", ct))!,
                    pr.GetValue(confirm), pr.GetValue(rescanAfter), ct));
        }

        // ── System, queue, profiles, root folders, commands ──────────────────

        private static void RegisterSystem(RootCommand root, Runner r)
        {
            // status
            r.AddTool(root, new Command("status", "Show Sonarr system status, version and health checks."),
                (pr, sp, ct) => Tool<GetSystemStatusTool>(sp).GetSystemStatusAsync(ct));

            // queue
            var noSeries = new Option<bool>("--no-series") { Description = "Do not include series details in each queue record." };
            var queue = new Command("queue", "Show the current download queue.");
            queue.Options.Add(noSeries);
            r.AddTool(root, queue, (pr, sp, ct) =>
                Tool<GetQueueTool>(sp).GetQueueAsync(!pr.GetValue(noSeries), ct));

            // quality-profiles
            var profileId = new Option<int>("--id") { Description = "Only show this quality profile ID." };
            var qualityProfiles = new Command("quality-profiles", "List quality profiles: allowed qualities, cutoff, scored custom formats and series count.");
            qualityProfiles.Options.Add(profileId);
            r.AddTool(root, qualityProfiles, (pr, sp, ct) =>
                Tool<GetQualityProfilesTool>(sp).GetQualityProfilesAsync(OptionalInt(pr, profileId), ct));

            // create-quality-profile
            var profileName = new Argument<string>("name") { Description = "Name of the new profile (must not collide with an existing one)." };
            var cloneFrom = new Option<int>("--clone-from") { Description = "ID of the profile to clone the quality list from.", Required = true };
            var upgradeAllowed = new Option<bool>("--upgrade-allowed")
            { Description = "Whether Sonarr may upgrade files up to the cutoff: true or false (default true).", DefaultValueFactory = _ => true };
            var cutoff = new Option<int>("--cutoff")
            { Description = "Cutoff: ID of an allowed quality or quality group of the cloned profile (default: the source cutoff)." };
            var createConfirm = new Option<bool>("--confirm") { Description = "Actually create the profile. Without it the command is a dry run." };
            var createProfile = new Command("create-quality-profile", "Create a quality profile by cloning an existing one. Dry run unless --confirm is given.");
            createProfile.Arguments.Add(profileName);
            createProfile.Options.Add(cloneFrom);
            createProfile.Options.Add(upgradeAllowed);
            createProfile.Options.Add(cutoff);
            createProfile.Options.Add(createConfirm);
            r.AddTool(root, createProfile, (pr, sp, ct) =>
                Tool<CreateQualityProfileTool>(sp).CreateQualityProfileAsync(
                    pr.GetValue(profileName)!, pr.GetValue(cloneFrom), pr.GetValue(upgradeAllowed),
                    OptionalInt(pr, cutoff), pr.GetValue(createConfirm), ct));

            // root-folders
            r.AddTool(root, new Command("root-folders", "List root folders with IDs, paths, free space and unmapped folder counts."),
                (pr, sp, ct) => Tool<GetRootFoldersTool>(sp).GetRootFoldersAsync(ct));

            // unmapped
            var rootFolderId = new Argument<int>("rootFolderId") { Description = "Numeric ID of the root folder to scan (see 'root-folders')." };
            var unmapped = new Command("unmapped", "Scan a root folder for subdirectories not yet associated to any series (can take minutes).");
            unmapped.Arguments.Add(rootFolderId);
            r.AddTool(root, unmapped, (pr, sp, ct) =>
                Tool<GetUnmappedFoldersTool>(sp).GetUnmappedFoldersAsync(pr.GetValue(rootFolderId), ct));

            // delete-root-folder
            var deleteRootId = new Argument<int>("rootFolderId") { Description = "Numeric ID of the root folder (see 'root-folders')." };
            var deleteRootConfirm = new Option<bool>("--confirm") { Description = "Actually remove it. Without it the command is a dry run." };
            var deleteRoot = new Command("delete-root-folder",
                "Remove a root folder mapping from Sonarr (nothing on disk is deleted). Dry run unless --confirm is given.");
            deleteRoot.Arguments.Add(deleteRootId);
            deleteRoot.Options.Add(deleteRootConfirm);
            r.AddTool(root, deleteRoot, (pr, sp, ct) =>
                Tool<DeleteRootFolderTool>(sp).DeleteRootFolderAsync(pr.GetValue(deleteRootId), pr.GetValue(deleteRootConfirm), ct));

            // import
            var importJson = JsonRequired("JSON array of {folderPath, folderName, qualityProfileId?, monitored?, seasonFolder?}.");
            var import = new Command("import", "Import existing folders on disk as library series.");
            import.Options.Add(importJson);
            r.AddTool(root, import, async (pr, sp, ct) =>
                await Tool<ImportSeriesTool>(sp).ImportSeriesAsync(await r.ReadJsonAsync(pr.GetValue(importJson)!, ct), ct));

            // command
            var commandName = new Argument<string>("name")
            { Description = "Sonarr command name, e.g. SeriesSearch, SeasonSearch, EpisodeSearch, RescanSeries, RefreshSeries." };
            var commandArgs = new Option<string>("--args")
            { Description = "JSON object merged into the command body, e.g. '{\"seriesId\":12}'. Inline JSON, @file.json or - for stdin." };
            var command = new Command("command", "Send a command to Sonarr (POST /api/v3/command).");
            command.Arguments.Add(commandName);
            command.Options.Add(commandArgs);
            r.AddTool(root, command, async (pr, sp, ct) =>
            {
                var argsOpt = pr.GetValue(commandArgs);
                var argsJson = argsOpt is null ? null : await r.ReadJsonAsync(argsOpt, ct);
                return await Tool<CommandTool>(sp).SendCommandAsync(pr.GetValue(commandName)!, argsJson, ct);
            });
        }

        // ── Skill ────────────────────────────────────────────────────────────

        private static void RegisterSkill(RootCommand root, Runner r)
        {
            var skill = new Command("skill",
                "Install the sonarr-cli Agent Skill (SKILL.md, shipped inside this binary) for Claude Code, Cursor, Codex, GitHub Copilot, Gemini CLI or OpenCode. Does not need a Sonarr configuration.");
            root.Subcommands.Add(skill);

            Option<string[]> TargetOption() => new("--target", "-t")
            {
                Description = "Tool(s) to use: claude, cursor, codex, copilot, gemini, opencode or all. Repeatable or comma-separated. Without --target/--all the command asks interactively.",
                AllowMultipleArgumentsPerToken = true
            };
            Option<bool> AllOption() => new("--all") { Description = "Use every supported tool (same as --target all)." };

            List<SkillTarget> Choose(ParseResult pr, Option<string[]> target, Option<bool> all, string verb,
                Func<SkillTarget, bool> isDefault)
            {
                var targets = SkillInstaller.GetTargets(r.Environment);
                if (pr.GetValue(all)) return [.. targets];
                var ids = pr.GetValue(target);
                if (ids is { Length: > 0 }) return SkillInstaller.Resolve(targets, ids);
                if (!r.Interactive)
                    throw new CliUsageException(
                        $"Not running in a terminal: choose with --target <{string.Join("|", targets.Select(t => t.Id))}> (comma-separated) or --all.");
                return SkillInstaller.Prompt(targets, r.Stdin, r.Stderr, verb, [.. targets.Where(isDefault)]);
            }

            string Run(List<SkillTarget> chosen, Func<SkillTarget, string> action)
            {
                var results = new List<SkillTargetResult>();
                foreach (var t in chosen)
                {
                    try { results.Add(new(t.Id, t.Name, t.SkillFile, action(t))); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { results.Add(new(t.Id, t.Name, t.SkillFile, "failed", ex.Message)); }
                }
                var failed = results.Where(x => x.Status == "failed").Select(x => x.Target).ToList();
                return JsonSerializer.Serialize(new SkillCommandResult(SkillInstaller.SkillName, results,
                    failed.Count > 0 ? $"Failed for: {string.Join(", ", failed)}" : null), CliJsonContext.Default.SkillCommandResult);
            }

            var installTarget = TargetOption();
            var installAll = AllOption();
            var install = new Command("install",
                "Write <skills dir>/sonarr-cli/SKILL.md for the chosen tools (overwrites an older copy). Asks which tools when run in a terminal without --target/--all. Example: skill install --target claude,cursor")
            { installTarget, installAll };
            r.AddLocal(skill, install, pr => Run(Choose(pr, installTarget, installAll, "Install", t => t.Detected), SkillInstaller.Install));

            var uninstallTarget = TargetOption();
            var uninstallAll = AllOption();
            var uninstall = new Command("uninstall",
                "Remove the sonarr-cli skill from the chosen tools. Asks which tools when run in a terminal without --target/--all.")
            { uninstallTarget, uninstallAll };
            r.AddLocal(skill, uninstall, pr => Run(Choose(pr, uninstallTarget, uninstallAll, "Uninstall", t => File.Exists(t.SkillFile)), SkillInstaller.Uninstall));

            r.AddLocal(skill, new Command("list",
                "List the supported tools with their skills directory, whether the tool is detected on this machine and whether the skill is installed and up to date."),
                pr => JsonSerializer.Serialize(new SkillListResult(SkillInstaller.SkillName,
                    [.. SkillInstaller.GetTargets(r.Environment).Select(t => new SkillTargetInfo(
                        t.Id, t.Name, t.SkillsDir, t.Detected, File.Exists(t.SkillFile), SkillInstaller.IsUpToDate(t)))]),
                    CliJsonContext.Default.SkillListResult));

            r.AddLocal(skill, new Command("show", "Print the SKILL.md shipped with this binary as JSON {\"skill\", \"content\"}."),
                pr => JsonSerializer.Serialize(new SkillContentInfo(SkillInstaller.SkillName, SkillInstaller.SkillContent),
                    CliJsonContext.Default.SkillContentInfo));
        }

        // ── Config ───────────────────────────────────────────────────────────

        private static void RegisterConfig(RootCommand root, Runner r)
        {
            var config = new Command("config",
                $"Show or edit the CLI configuration file (location: ${CliConfig.ConfigPathVariable} or <user config dir>/sonarr-cli/config.json). Does not need a valid configuration.");
            root.Subcommands.Add(config);

            string Show(ParseResult pr)
            {
                var (file, cfg) = r.BuildConfig(pr);
                CliConfig.Validate(cfg, out var options); // errors are fine here: report what is configured
                return JsonSerializer.Serialize(new ConfigInfo(
                    string.IsNullOrEmpty(options.Url) ? null : options.Url,
                    CliConfig.MaskApiKey(options.ApiKey),
                    options.TimeoutMs, file, File.Exists(file)), CliJsonContext.Default.ConfigInfo);
            }

            r.AddLocal(config, new Command("show",
                "Print the effective Url, masked ApiKey, TimeoutMs and config file path (precedence: --url/--api-key/--timeout-ms > SONARR__* env vars > config file)."), Show);

            r.AddLocal(config, new Command("path", "Print the config file path as JSON {\"path\": ...}."),
                pr => JsonSerializer.Serialize(
                    new ConfigPathInfo(CliConfig.GetConfigFilePath(r.Environment)), CliJsonContext.Default.ConfigPathInfo));

            r.AddLocal(config, new Command("set",
                "Save the global --url, --api-key and/or --timeout-ms values into the config file (merged with existing content), then print 'config show'. Example: config set --url http://sonarr:8989 --api-key KEY"),
                pr =>
                {
                    var (url, apiKey, timeout) = r.GetCliOverrides(pr);
                    if (url is null && apiKey is null && timeout is null)
                        throw new CliInputException("Provide at least one of --url, --api-key, --timeout-ms.");
                    if (timeout is < 1000 or > 300_000)
                        throw new CliInputException("--timeout-ms must be between 1000 and 300000.");
                    CliConfig.Merge(CliConfig.GetConfigFilePath(r.Environment), url, apiKey, timeout);
                    return Show(pr);
                });
        }
    }
}
