namespace RogueLife.Harness.Simulation;

internal sealed record EnsembleReplicateResult(
    ulong Seed,
    int InitialPopulation,
    int LivingPopulation,
    long Births,
    double AlgaeBiomass,
    double CumulativeAlgaeIntake,
    DeathCauseMetrics DeathsByCause,
    ReproductionEventState ReproductionEvents,
    long? ExtinctionTick,
    string InitialStateHash,
    string StateHash);

internal sealed record EnsembleGroupStatistics(
    double MeanLivingPopulation,
    double SampleStandardDeviationLivingPopulation,
    double MeanBirths,
    double SampleStandardDeviationBirths,
    double MeanAlgaeBiomass,
    double SampleStandardDeviationAlgaeBiomass,
    int ExtinctRuns,
    double? MeanExtinctionTick);

internal sealed record EnsembleGroupSummary(
    int? InitialPopulationSetting,
    int ReplicateCount,
    EnsembleGroupStatistics Statistics,
    EnsembleReplicateResult[] Replicates);

internal sealed record EnsembleRunSummary(
    string RunMode,
    string Variation,
    int RulesVersion,
    string Generator,
    string Scenario,
    int WorldWidth,
    int WorldHeight,
    int RequestedTicks,
    string RandomAlgorithm,
    string? CodeRevision,
    bool? WorkingTreeDirty,
    RunManifestParameters ModelParameters,
    ulong[] Seeds,
    EnsembleGroupSummary[] Groups);
