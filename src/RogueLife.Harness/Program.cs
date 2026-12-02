using System.CommandLine;
using RogueLife.Harness.Hosting;
using RogueLife.Harness.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace RogueLife.Harness;

internal static class Program
{
    public static int Main(string[] args)
    {
        Option<int?> ticksOption = new("--ticks", "-t")
        {
            Description = "Number of simulation ticks to run. Overrides Harness:Ticks in appsettings.yaml.",
        };
        Option<int?> tickDurationOption = new("--tick-duration-minutes")
        {
            Description = "World-time minutes advanced by each model tick (1-60). Overrides Harness:TickDurationMinutes.",
        };
        Option<ulong?> seedOption = new("--seed", "-s")
        {
            Description = "Simulation RNG seed. Overrides Simulation:Seed in appsettings.yaml.",
        };
        Option<string?> generatorOption = new("--generator", "-g")
        {
            Description = "World generator to use: cavern or spacious. Overrides Harness:Generator.",
        };
        Option<string?> configOption = new("--config", "-c")
        {
            Description = "Path to an appsettings.yaml file instead of the repository-root default.",
        };
        Option<string?> logLevelOption = new("--log-level")
        {
            Description = "Logging minimum level override (Verbose, Debug, Information, Warning, Error, Fatal).",
        };
        Option<bool> verifyReplayOption = new("--verify-replay")
        {
            Description = "Run the same seeded scenario a second time and require an identical state hash.",
        };
        Option<bool> verifySaveLoadOption = new("--verify-save-load")
        {
            Description = "Verify that a saved and restored checkpoint continues to the same final state.",
        };
        Option<string?> metricsPathOption = new("--metrics-path")
        {
            Description = "Write periodic population metrics as JSON Lines to this file.",
        };
        Option<int?> metricsIntervalOption = new("--metrics-interval-ticks")
        {
            Description = "Ticks between metrics records. Defaults to one simulated day (1440 ticks).",
        };
        Option<string?> scenarioOption = new("--scenario")
        {
            Description = "Population scenario: baseline, sparse, or dense. Defaults to baseline.",
        };
        Option<int?> initialPopulationOption = new("--initial-population")
        {
            Description = "Fixed initial population from 0 to 1000000. Overrides the population selected by --scenario.",
        };
        Option<int?> worldWidthOption = new("--width")
        {
            Description = "World width in cells (3-2048). Overrides Harness:WorldWidth.",
        };
        Option<int?> worldHeightOption = new("--height")
        {
            Description = "World height in cells (3-2048). Overrides Harness:WorldHeight.",
        };
        Option<string?> snapshotDirectoryOption = new("--snapshot-directory")
        {
            Description = "Write periodic saved-state snapshots into this directory.",
        };
        Option<int?> snapshotIntervalOption = new("--snapshot-interval-ticks")
        {
            Description = "Ticks between saved-state snapshots; defaults to one simulated day.",
        };
        Option<string?> ensembleSeedsOption = new("--ensemble-seeds")
        {
            Description = "Comma-separated distinct seeds for an intentionally varied ensemble, for example 1,2,3.",
        };
        Option<string?> populationSweepOption = new("--population-sweep")
        {
            Description = "Comma-separated initial populations to compare; requires --ensemble-seeds.",
        };

        RootCommand root = new("Headless RogueLife simulation runner.")
        {
            ticksOption,
            tickDurationOption,
            seedOption,
            generatorOption,
            configOption,
            logLevelOption,
            verifyReplayOption,
            verifySaveLoadOption,
            metricsPathOption,
            metricsIntervalOption,
            scenarioOption,
            initialPopulationOption,
            worldWidthOption,
            worldHeightOption,
            snapshotDirectoryOption,
            snapshotIntervalOption,
            ensembleSeedsOption,
            populationSweepOption,
        };

        root.SetAction(parseResult =>
        {
            var options = new HarnessOptions(
                parseResult.GetValue(ticksOption),
                parseResult.GetValue(seedOption),
                parseResult.GetValue(generatorOption),
                parseResult.GetValue(configOption),
                parseResult.GetValue(logLevelOption),
                parseResult.GetValue(verifyReplayOption),
                parseResult.GetValue(verifySaveLoadOption),
                parseResult.GetValue(metricsPathOption),
                parseResult.GetValue(metricsIntervalOption),
                parseResult.GetValue(scenarioOption),
                parseResult.GetValue(initialPopulationOption),
                parseResult.GetValue(worldWidthOption),
                parseResult.GetValue(worldHeightOption),
                parseResult.GetValue(snapshotDirectoryOption),
                parseResult.GetValue(snapshotIntervalOption),
                parseResult.GetValue(ensembleSeedsOption),
                parseResult.GetValue(populationSweepOption),
                parseResult.GetValue(tickDurationOption));

            using IHost host = HarnessHostBuilder.Build(options);
            host.Start();

            try
            {
                return host.Services.GetRequiredService<SimulationRunner>().Run();
            }
            finally
            {
                host.StopAsync().GetAwaiter().GetResult();
            }
        });

        return root.Parse(args).Invoke();
    }
}
