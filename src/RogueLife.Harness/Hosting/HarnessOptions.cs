namespace RogueLife.Harness.Hosting;

internal sealed record HarnessOptions(
    int? Ticks,
    ulong? Seed,
    string? Generator,
    string? ConfigPath,
    string? LogLevel,
    bool VerifyReplay,
    bool VerifySaveLoad,
    string? MetricsPath,
    int? MetricsIntervalTicks,
    string? Scenario,
    int? InitialPopulation,
    int? WorldWidth,
    int? WorldHeight,
    string? SnapshotDirectory,
    int? SnapshotIntervalTicks,
    string? EnsembleSeeds,
    string? PopulationSweep,
    int? TickDurationMinutes);

internal enum SeedSource
{
    Unspecified,
    CommandLine,
    Configuration,
    Random,
    Ensemble,
}

internal sealed record HarnessStartupSettings(
    int Ticks,
    ulong? Seed,
    SeedSource SeedSource,
    string Generator,
    string LogLevel,
    string? ConfigurationFile,
    bool VerifyReplay,
    bool VerifySaveLoad,
    string? MetricsPath,
    int MetricsIntervalTicks,
    string Scenario,
    int? InitialPopulation,
    int WorldWidth,
    int WorldHeight,
    int TickDurationMinutes,
    string? SnapshotDirectory,
    int SnapshotIntervalTicks,
    ulong[]? EnsembleSeeds,
    int[]? PopulationSweep);

