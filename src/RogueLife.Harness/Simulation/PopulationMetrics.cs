namespace RogueLife.Harness.Simulation;

internal sealed record MetricDistribution(
    double Minimum,
    double Mean,
    double Maximum,
    double[] BinUpperBounds,
    int[] BinCounts);

internal sealed record DeathCauseMetrics(
    long OldAge,
    long Dehydration,
    long Starvation,
    long Other);

internal sealed record PopulationMetrics(
    int RulesVersion,
    string Generator,
    string Scenario,
    int? InitialPopulationSetting,
    int InitialPopulation,
    int WorldWidth,
    int WorldHeight,
    ulong? RunSeed,
    long Tick,
    long WorldTimeMinutes,
    int TotalOinks,
    int LivingOinks,
    int DeadOinks,
    int LivingBabies,
    int LivingMatureOinks,
    int LivingFemales,
    int LivingMales,
    int PregnantFemales,
    long? ExtinctionTick,
    long? ExtinctionWorldTimeMinutes,
    int OvercrowdedOinks,
    int MaximumLocalOinkDensity,
    int OccupiedAlgaeCells,
    double AverageLivingHunger,
    double AverageLivingThirst,
    double AlgaeBiomass,
    MetricDistribution TemperatureDistribution,
    MetricDistribution HumidityDistribution,
    DeathCauseMetrics DeathsByCause,
    double CumulativeAlgaeIntake,
    double CumulativeWaterIntake,
    ReproductionEventState ReproductionEvents);
