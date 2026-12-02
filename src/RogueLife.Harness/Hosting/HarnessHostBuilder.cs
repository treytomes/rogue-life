using RogueLife.Harness.Simulation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using System.Globalization;
using System.Security.Cryptography;

namespace RogueLife.Harness.Hosting;

internal static class HarnessHostBuilder
{
    private const string LogFileStem = "RogueLife-harness-.log";
    private const string OutputTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    public static IHost Build(HarnessOptions options)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        string? configFile = ResolveConfigFile(options.ConfigPath);
        string configDirectory = configFile == null
            ? AppContext.BaseDirectory
            : Path.GetDirectoryName(configFile)!;
        if (configFile != null)
        {
            builder.Configuration.AddYamlFile(configFile, optional: false, reloadOnChange: true);
        }

        var settings = ResolveSettings(options, builder.Configuration, configFile);
        var serilog = CreateLogger(builder.Configuration, settings.LogLevel, configDirectory);
        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(serilog, dispose: true);

        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<IRandom>(_ => new Pcg32Random(settings.Seed!.Value));
        builder.Services.AddSingleton<WorldGenerator>(_ => CreateGenerator(settings));
        builder.Services.AddSingleton(serviceProvider => new WorldSimulation(
            serviceProvider.GetRequiredService<WorldGenerator>(),
            serviceProvider.GetRequiredService<IRandom>(),
            settings.Seed!.Value,
            settings.WorldWidth,
            settings.WorldHeight,
            settings.TickDurationMinutes));
        builder.Services.AddSingleton<SimulationRunner>();

        return builder.Build();
    }

    private static HarnessStartupSettings ResolveSettings(HarnessOptions options, IConfiguration configuration, string? configFile)
    {
        int ticks = options.Ticks ?? ParseInt(configuration["Harness:Ticks"], defaultValue: 1, "Harness:Ticks");
        int tickDurationMinutes = options.TickDurationMinutes
            ?? ParseInt(configuration["Harness:TickDurationMinutes"], defaultValue: 1, "Harness:TickDurationMinutes");
        if (tickDurationMinutes is < 1 or > 60)
        {
            throw new ArgumentOutOfRangeException(nameof(options), tickDurationMinutes,
                "Tick duration must be from 1 through 60 minutes.");
        }
        int metricsIntervalTicks = options.MetricsIntervalTicks
            ?? ParseInt(configuration["Harness:MetricsIntervalTicks"], defaultValue: 1440, "Harness:MetricsIntervalTicks");
        if (metricsIntervalTicks < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), metricsIntervalTicks, "Metrics interval must be at least one tick.");
        }

        int snapshotIntervalTicks = options.SnapshotIntervalTicks
            ?? ParseInt(configuration["Harness:SnapshotIntervalTicks"], defaultValue: 1440, "Harness:SnapshotIntervalTicks");
        if (snapshotIntervalTicks < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), snapshotIntervalTicks,
                "Snapshot interval must be at least one tick.");
        }

        if (ticks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), ticks, "Ticks cannot be negative.");
        }

        ulong? seed = options.Seed;
        SeedSource seedSource = seed.HasValue ? SeedSource.CommandLine : SeedSource.Unspecified;
        if (!seed.HasValue && configuration["Simulation:Seed"] is string configuredSeed)
        {
            if (!ulong.TryParse(configuredSeed, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsedSeed))
            {
                throw new FormatException("Simulation:Seed must be an unsigned integer.");
            }

            seed = parsedSeed;
            seedSource = SeedSource.Configuration;
        }

        if (!seed.HasValue)
        {
            seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));
            seedSource = SeedSource.Random;
        }

        string generator = (options.Generator ?? configuration["Harness:Generator"] ?? "cavern").Trim().ToLowerInvariant();
        if (generator is not ("cavern" or "spacious"))
        {
            throw new FormatException("Harness:Generator must be 'cavern' or 'spacious'.");
        }

        string scenario = (options.Scenario ?? configuration["Harness:Scenario"] ?? "baseline").Trim().ToLowerInvariant();
        if (scenario is not ("baseline" or "sparse" or "dense"))
        {
            throw new FormatException("Harness:Scenario must be 'baseline', 'sparse', or 'dense'.");
        }

        int? populationOverride = options.InitialPopulation;
        if (!populationOverride.HasValue && configuration["Harness:InitialPopulation"] is string configuredPopulation)
        {
            if (!int.TryParse(configuredPopulation, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPopulation))
            {
                throw new FormatException("Harness:InitialPopulation must be a non-negative integer.");
            }

            populationOverride = parsedPopulation;
        }

        if (populationOverride < 0 || populationOverride > 1_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(options), populationOverride,
                "Initial population must be between zero and one million.");
        }

        int? initialPopulation = populationOverride ?? scenario switch
        {
            "sparse" => 10,
            "dense" => 200,
            _ => null,
        };

        int worldWidth = options.WorldWidth
            ?? ParseInt(configuration["Harness:WorldWidth"], WorldSettings.WorldWidth, "Harness:WorldWidth");
        int worldHeight = options.WorldHeight
            ?? ParseInt(configuration["Harness:WorldHeight"], WorldSettings.WorldHeight, "Harness:WorldHeight");
        if (worldWidth is < 3 or > 2048 || worldHeight is < 3 or > 2048)
        {
            throw new ArgumentOutOfRangeException(nameof(options),
                "World width and height must each be from 3 through 2048 cells.");
        }

        string? snapshotDirectory = options.SnapshotDirectory;
        if (string.IsNullOrWhiteSpace(snapshotDirectory))
        {
            snapshotDirectory = configuration["Harness:SnapshotDirectory"];
        }
        if (!string.IsNullOrWhiteSpace(snapshotDirectory))
        {
            snapshotDirectory = Path.GetFullPath(snapshotDirectory);
        }

        string? ensembleSeedsSetting = options.EnsembleSeeds ?? configuration["Harness:EnsembleSeeds"];
        ulong[]? ensembleSeeds = ParseSeedList(ensembleSeedsSetting);
        string? populationSweepSetting = options.PopulationSweep ?? configuration["Harness:PopulationSweep"];
        int[]? populationSweep = ParsePopulationList(populationSweepSetting);
        if (populationSweep is not null && ensembleSeeds is null)
        {
            throw new FormatException("Harness:PopulationSweep requires Harness:EnsembleSeeds or --ensemble-seeds.");
        }
        if (ensembleSeeds is not null && options.Seed.HasValue)
        {
            throw new FormatException("Use either --seed or --ensemble-seeds, not both.");
        }
        if (populationSweep is not null && populationOverride.HasValue)
        {
            throw new FormatException("Use either --initial-population or --population-sweep, not both.");
        }
        if (ensembleSeeds is not null)
        {
            seed = ensembleSeeds[0];
            seedSource = SeedSource.Ensemble;
        }

        string logLevel = options.LogLevel ?? configuration["Serilog:MinimumLevel"] ?? "Information";
        return new HarnessStartupSettings(ticks, seed, seedSource, generator, logLevel, configFile,
            options.VerifyReplay, options.VerifySaveLoad, options.MetricsPath, metricsIntervalTicks,
            scenario, initialPopulation, worldWidth, worldHeight, tickDurationMinutes, snapshotDirectory, snapshotIntervalTicks,
            ensembleSeeds, populationSweep);
    }

    internal static WorldGenerator CreateGenerator(HarnessStartupSettings settings) => settings.Generator switch
    {
        "cavern" => new CavernGenerator(settings.InitialPopulation),
        "spacious" => new SpaciousCavernGenerator(settings.InitialPopulation),
        _ => throw new InvalidOperationException($"Unsupported world generator '{settings.Generator}'."),
    };

    private static ulong[]? ParseSeedList(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting)) return null;
        ulong[] seeds = setting.Split(',').Select(value =>
        {
            if (!ulong.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
                throw new FormatException("Ensemble seeds must be comma-separated unsigned integers.");
            return seed;
        }).ToArray();
        if (seeds.Length < 2 || seeds.Distinct().Count() != seeds.Length)
            throw new FormatException("An ensemble requires at least two distinct seeds.");
        return seeds;
    }

    private static int[]? ParsePopulationList(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting)) return null;
        int[] populations = setting.Split(',').Select(value =>
        {
            if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int population)
                || population < 0 || population > 1_000_000)
                throw new FormatException("Population sweep values must be integers from zero to one million.");
            return population;
        }).ToArray();
        if (populations.Length < 2 || populations.Distinct().Count() != populations.Length)
            throw new FormatException("A population sweep requires at least two distinct values.");
        return populations;
    }

    private static int ParseInt(string? value, int defaultValue, string key)
    {
        if (value == null)
        {
            return defaultValue;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            throw new FormatException($"{key} must be an integer.");
        }

        return parsed;
    }

    private static string? ResolveConfigFile(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            string fullPath = Path.GetFullPath(overridePath);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"Configuration file not found: {fullPath}", fullPath);
            }

            return fullPath;
        }

        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, "appsettings.yaml");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static Serilog.ILogger CreateLogger(IConfiguration configuration, string minimumLevelSetting, string configDirectory)
    {
        if (!Enum.TryParse(minimumLevelSetting, ignoreCase: true, out LogEventLevel minimumLevel)
            || !Enum.IsDefined(minimumLevel))
        {
            throw new FormatException($"Invalid Serilog minimum level '{minimumLevelSetting}'.");
        }

        string logDirectorySetting = configuration["Serilog:LogDirectory"] ?? "logs";
        string logDirectory = Path.IsPathRooted(logDirectorySetting)
            ? logDirectorySetting
            : Path.Combine(configDirectory, logDirectorySetting);
        Directory.CreateDirectory(logDirectory);

        int retentionLimit = ParseInt(configuration["Serilog:RetainedFileCountLimit"], 14, "Serilog:RetainedFileCountLimit");
        if (retentionLimit < 1)
        {
            throw new FormatException("Serilog:RetainedFileCountLimit must be a positive integer.");
        }

        return new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .WriteTo.Console(
                standardErrorFromLevel: LogEventLevel.Verbose,
                outputTemplate: OutputTemplate)
            .WriteTo.File(
                Path.Combine(logDirectory, LogFileStem),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: retentionLimit,
                outputTemplate: OutputTemplate)
            .CreateLogger();
    }
}


