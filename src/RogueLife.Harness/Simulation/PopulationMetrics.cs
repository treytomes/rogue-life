namespace RogueLife.Harness.Simulation;

internal sealed record PopulationMetrics(
    int RulesVersion,
    string Generator,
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
    int OvercrowdedOinks,
    int MaximumLocalOinkDensity,
    double AverageLivingHunger,
    double AverageLivingThirst,
    double AlgaeBiomass,
    ReproductionEventState ReproductionEvents);
