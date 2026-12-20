using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SonarrCli;
using SonarrMcp.Models;
using SonarrMcp.Services;

namespace SonarrCli.Tests;

/// <summary>Runs the CLI in-process against a substituted ISonarrClient with captured output.</summary>
internal sealed class CliHarness : IDisposable
{
    public const string TestUrl = "http://sonarr.test";
    public const string TestApiKey = "0123456789abcdef0123456789abcdef";

    public ISonarrClient Sonarr { get; } = Substitute.For<ISonarrClient>();

    /// <summary>Scratch directory for this test: holds the config file and any input files.</summary>
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "sonarr-cli-tests", Guid.NewGuid().ToString("N"));

    public string ConfigFile => Path.Combine(Root, "config.json");

    /// <summary>Fake home directory used for skill installs (SONARR_CLI_HOME).</summary>
    public string Home => Path.Combine(Root, "home");

    /// <summary>Extra environment variables for the next runs (e.g. SONARR__URL).</summary>
    public Dictionary<string, string?> Environment { get; } = new(StringComparer.OrdinalIgnoreCase);

    public record RunResult(int ExitCode, string Stdout, string Stderr);

    /// <summary>Runs with --url/--api-key supplied (use <paramref name="withConfig"/>=false to omit them).</summary>
    public async Task<RunResult> RunAsync(string[] args, bool withConfig = true, string? stdin = null, bool interactive = false)
    {
        var all = withConfig ? args.Concat(["--url", TestUrl, "--api-key", TestApiKey]).ToArray() : args;
        var env = new Dictionary<string, string?>(Environment, StringComparer.OrdinalIgnoreCase)
        {
            [CliConfig.ConfigPathVariable] = ConfigFile,
            [SkillInstaller.HomeVariable] = Home
        };
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = await CliApplication.RunAsync(
            all, stdout, stderr,
            services => services.AddSingleton(Sonarr),
            stdin: new StringReader(stdin ?? ""),
            environment: env,
            interactive: interactive);
        return new RunResult(code, stdout.ToString(), stderr.ToString());
    }

    /// <summary>Writes a file under <see cref="Root"/> and returns its full path.</summary>
    public string WriteFile(string name, string content)
    {
        Directory.CreateDirectory(Root);
        var path = Path.Combine(Root, name);
        File.WriteAllText(path, content);
        return path;
    }

    public static SonarrSeries Series(int id, string title = "Series", bool monitored = true, List<SonarrSeason>? seasons = null) => new(
        Id: id, TvdbId: id * 100, ImdbId: null, Title: title, TitleSlug: null, SortTitle: null,
        Year: 2020, Overview: null, Genres: null, Network: null, AirTime: null, Runtime: 45,
        Status: null, Ended: false, SeriesType: null, SeasonFolder: true, Monitored: monitored, QualityProfileId: 1,
        RootFolderPath: null, Path: $"/tv/{title}", Added: null, Images: null, Seasons: seasons, Statistics: null, Ratings: null);

    public static SonarrLookupResult Lookup(int tvdbId, string title) => new(
        Id: 0, TvdbId: tvdbId, ImdbId: null, Title: title, TitleSlug: null, Year: 2008, Overview: null,
        Genres: null, Network: null, SeriesType: null, Status: null, Monitored: false, Seasons: null,
        Images: null, Ratings: null);

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}
