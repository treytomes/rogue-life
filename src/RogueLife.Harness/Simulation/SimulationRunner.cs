using RogueLife.Harness.Hosting;
using Microsoft.Extensions.Logging;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;

namespace RogueLife.Harness.Simulation;

internal sealed class SimulationRunner(
    WorldSimulation simulation,
    HarnessStartupSettings settings,
    ILogger<SimulationRunner> logger)
{
    private long? _extinctionTick;
    private long? _extinctionWorldTimeMinutes;
    private readonly int _initialPopulation = simulation.Entities.Count();
    private readonly HashSet<long> _observedDeaths = new();
    private long _oldAgeDeaths;
    private long _dehydrationDeaths;
    private long _starvationDeaths;
    private long _otherDeaths;
    private double _cumulativeAlgaeIntake;
    private double _cumulativeWaterIntake;

    public int Run()
    {
        if (settings.EnsembleSeeds is { Length: > 0 })
        {
            if (settings.MetricsPath != null || settings.SnapshotDirectory != null)
            {
                throw new InvalidOperationException("Metrics and snapshots are not supported during ensemble runs.");
            }

            EnsembleRunSummary ensemble = RunEnsemble();
            Console.Out.WriteLine(JsonSerializer.Serialize(ensemble, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        RunSummary summary = RunSingle();
        Console.Out.WriteLine(JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private RunSummary RunSingle()
    {
        logger.LogInformation(
            "Starting headless simulation: generator {Generator}, run seed {Seed} ({SeedSource}), ticks {Ticks}",
            settings.Generator,
            settings.Seed,
            settings.SeedSource,
            settings.Ticks);

        string initialStateHash = SimulationStateHasher.Compute(simulation, settings);

        using StreamWriter? metricsWriter = OpenMetricsWriter();
        string? snapshotDirectory = OpenSnapshotDirectory();
        CollectTickDiagnostics();
        RecordExtinctionIfNeeded();
        if (metricsWriter != null)
        {
            WriteMetrics(metricsWriter);
        }
        if (snapshotDirectory != null)
        {
            WriteSnapshot(snapshotDirectory);
        }

        for (int i = 0; i < settings.Ticks; i++)
        {
            simulation.Tick();
            CollectTickDiagnostics();
            RecordExtinctionIfNeeded();
            if (metricsWriter != null
                && (simulation.TickCount % settings.MetricsIntervalTicks == 0 || i == settings.Ticks - 1))
            {
                WriteMetrics(metricsWriter);
            }
            if (snapshotDirectory != null
                && (simulation.TickCount % settings.SnapshotIntervalTicks == 0 || i == settings.Ticks - 1))
            {
                WriteSnapshot(snapshotDirectory);
            }
        }
        metricsWriter?.Flush();

        string stateHash = SimulationStateHasher.Compute(simulation, settings);
        bool? replayMatched = null;
        if (settings.VerifyReplay)
        {
            WorldGenerator generator = HarnessHostBuilder.CreateGenerator(settings);
            var replay = new WorldSimulation(generator, new Pcg32Random(settings.Seed!.Value), settings.Seed.Value,
                settings.WorldWidth, settings.WorldHeight, settings.TickDurationMinutes);
            for (int i = 0; i < settings.Ticks; i++) replay.Tick();
            string replayHash = SimulationStateHasher.Compute(replay, settings);
            replayMatched = CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(stateHash), Convert.FromHexString(replayHash));
            if (replayMatched != true)
            {
                throw new InvalidOperationException($"Replay state hash mismatch: {stateHash} != {replayHash}");
            }
        }

        bool? saveLoadMatched = null;
        if (settings.VerifySaveLoad)
        {
            WorldGenerator checkpointGenerator = HarnessHostBuilder.CreateGenerator(settings);
            var checkpointRun = new WorldSimulation(
                checkpointGenerator, new Pcg32Random(settings.Seed!.Value), settings.Seed.Value,
                settings.WorldWidth, settings.WorldHeight, settings.TickDurationMinutes);
            int checkpointTick = settings.Ticks / 2;
            for (int i = 0; i < checkpointTick; i++) checkpointRun.Tick();

            string temporarySavePath = Path.Combine(Path.GetTempPath(), $"RogueLife-{Guid.NewGuid():N}.dlsave.json");
            try
            {
                SimulationStateFile.SaveAsync(temporarySavePath, checkpointRun.CaptureState(settings.Generator))
                    .GetAwaiter().GetResult();
                SimulationSaveState savedState = SimulationStateFile.LoadAsync(temporarySavePath)
                    .GetAwaiter().GetResult();
                WorldSimulation continuedRun = WorldSimulation.FromSavedState(savedState);
                for (int i = checkpointTick; i < settings.Ticks; i++) continuedRun.Tick();
                string continuedHash = SimulationStateHasher.Compute(continuedRun, settings);
                saveLoadMatched = CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(stateHash), Convert.FromHexString(continuedHash));
                if (saveLoadMatched != true)
                    throw new InvalidOperationException($"Save/load continuation hash mismatch: {stateHash} != {continuedHash}");
            }
            finally
            {
                if (File.Exists(temporarySavePath)) File.Delete(temporarySavePath);
            }
        }

        RunSummary summary = CreateSummary(initialStateHash, stateHash, replayMatched, saveLoadMatched);
        logger.LogInformation("Headless simulation completed after {Ticks} ticks", simulation.TickCount);
        return summary;
    }

    private EnsembleRunSummary RunEnsemble()
    {
        ulong[] seeds = settings.EnsembleSeeds!;
        int?[] populationSettings = settings.PopulationSweep is { Length: > 0 }
            ? settings.PopulationSweep.Select(population => (int?)population).ToArray()
            : new[] { settings.InitialPopulation };
        var groups = new List<EnsembleGroupSummary>();

        foreach (int? populationSetting in populationSettings)
        {
            var replicates = new List<EnsembleReplicateResult>();
            foreach (ulong seed in seeds)
            {
                HarnessStartupSettings replicateSettings = settings with
                {
                    Seed = seed,
                    SeedSource = SeedSource.Ensemble,
                    InitialPopulation = populationSetting,
                    EnsembleSeeds = null,
                    PopulationSweep = null,
                };
                var replicateSimulation = new WorldSimulation(
                    HarnessHostBuilder.CreateGenerator(replicateSettings),
                    new Pcg32Random(seed),
                    seed,
                    settings.WorldWidth,
                    settings.WorldHeight,
                    settings.TickDurationMinutes);
                RunSummary summary = new SimulationRunner(replicateSimulation, replicateSettings, logger).RunSingle();
                replicates.Add(new EnsembleReplicateResult(
                    seed,
                    summary.InitialPopulation,
                    summary.LivingEntityCount,
                    summary.ReproductionEvents.Births,
                    summary.AlgaeBiomass,
                    summary.CumulativeAlgaeIntake,
                    summary.DeathsByCause,
                    summary.ReproductionEvents,
                    summary.ExtinctionTick,
                    summary.InitialStateHash,
                    summary.StateHash));
            }

            groups.Add(new EnsembleGroupSummary(
                populationSetting,
                replicates.Count,
                CreateEnsembleStatistics(replicates),
                replicates.ToArray()));
        }

        (string? revision, bool? workingTreeDirty) = GetGitMetadata();
        return new EnsembleRunSummary(
            "stochastic-ensemble",
            settings.PopulationSweep is null
                ? "distinct seeds; each member is deterministically replayable"
                : "initial-population sweep across distinct seeds; each member is deterministically replayable",
            WorldSettings.RulesVersion,
            settings.Generator,
            settings.Scenario,
            settings.WorldWidth,
            settings.WorldHeight,
            settings.Ticks,
            "PCG32",
            revision,
            workingTreeDirty,
            CreateRunManifestParameters(settings),
            seeds,
            groups.ToArray());
    }

    private static EnsembleGroupStatistics CreateEnsembleStatistics(IReadOnlyCollection<EnsembleReplicateResult> replicates)
    {
        double[] livingPopulations = replicates.Select(replicate => (double)replicate.LivingPopulation).ToArray();
        double[] births = replicates.Select(replicate => (double)replicate.Births).ToArray();
        double[] algae = replicates.Select(replicate => replicate.AlgaeBiomass).ToArray();
        long[] extinctionTicks = replicates.Where(replicate => replicate.ExtinctionTick.HasValue)
            .Select(replicate => replicate.ExtinctionTick!.Value).ToArray();
        return new EnsembleGroupStatistics(
            livingPopulations.Average(),
            SampleStandardDeviation(livingPopulations),
            births.Average(),
            SampleStandardDeviation(births),
            algae.Average(),
            SampleStandardDeviation(algae),
            extinctionTicks.Length,
            extinctionTicks.Length == 0 ? null : extinctionTicks.Average());
    }

    private static double SampleStandardDeviation(double[] values)
    {
        double mean = values.Average();
        double sumSquaredDifferences = values.Sum(value => (value - mean) * (value - mean));
        return Math.Sqrt(sumSquaredDifferences / (values.Length - 1));
    }

    private StreamWriter? OpenMetricsWriter()
    {
        if (string.IsNullOrWhiteSpace(settings.MetricsPath))
        {
            return null;
        }

        string path = Path.GetFullPath(settings.MetricsPath);
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        logger.LogInformation("Writing population metrics to {MetricsPath} every {MetricsIntervalTicks} ticks",
            path, settings.MetricsIntervalTicks);
        return new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private string? OpenSnapshotDirectory()
    {
        if (settings.SnapshotDirectory is not string directory)
        {
            return null;
        }

        Directory.CreateDirectory(directory);
        logger.LogInformation("Writing saved-state snapshots to {SnapshotDirectory} every {SnapshotIntervalTicks} ticks",
            directory, settings.SnapshotIntervalTicks);
        return directory;
    }

    private void WriteSnapshot(string directory)
    {
        string path = Path.Combine(directory, $"tick-{simulation.TickCount:D12}.dlsave.json");
        SimulationStateFile.SaveAsync(path, simulation.CaptureState(settings.Generator))
            .GetAwaiter().GetResult();
    }

    private void WriteMetrics(StreamWriter writer)
    {
        OinkEntity[] oinks = simulation.Entities.OfType<OinkEntity>().ToArray();
        OinkEntity[] living = oinks.Where(oink => !oink.IsDead).ToArray();
        (int overcrowdedOinks, int maximumLocalDensity) = GetDensityMetrics(living);
        WorldCell[] cells = simulation.Cells.Where(cell => cell != null).ToArray();
        FloorWorldCell[] floors = cells.OfType<FloorWorldCell>().ToArray();
        double algaeBiomass = floors.Sum(floor => (double)floor.AlgaeLevel);
        PopulationMetrics metrics = new(
            WorldSettings.RulesVersion,
            settings.Generator,
            settings.Scenario,
            settings.InitialPopulation,
            _initialPopulation,
            settings.WorldWidth,
            settings.WorldHeight,
            settings.Seed,
            simulation.TickCount,
            (long)simulation.WorldTime.TotalMinutes,
            oinks.Length,
            living.Length,
            oinks.Length - living.Length,
            living.Count(oink => !oink.IsAdult),
            living.Count(oink => oink.IsAdult),
            living.Count(oink => oink.Gender == Gender.Female),
            living.Count(oink => oink.Gender == Gender.Male),
            living.Count(oink => oink.Gender == Gender.Female && oink.IsPregnant),
            _extinctionTick,
            _extinctionWorldTimeMinutes,
            overcrowdedOinks,
            maximumLocalDensity,
            floors.Count(floor => floor.AlgaeLevel > 0),
            living.Length == 0 ? 0 : living.Average(oink => oink.Hunger),
            living.Length == 0 ? 0 : living.Average(oink => oink.Thirst),
            algaeBiomass,
            CreateDistribution(cells.Select(cell => cell.Temperature), new[] { 10.0, 20.0, 30.0, 40.0, 50.0 }),
            CreateDistribution(cells.Select(cell => cell.Humidity), new[] { 0.2, 0.4, 0.6, 0.8, 1.0 }),
            new DeathCauseMetrics(_oldAgeDeaths, _dehydrationDeaths, _starvationDeaths, _otherDeaths),
            _cumulativeAlgaeIntake,
            _cumulativeWaterIntake,
            simulation.ReproductionEvents);
        writer.WriteLine(JsonSerializer.Serialize(metrics));
        writer.Flush();
    }

    private void RecordExtinctionIfNeeded()
    {
        if (_extinctionTick is null && !simulation.Entities.OfType<OinkEntity>().Any(oink => !oink.IsDead))
        {
            _extinctionTick = simulation.TickCount;
            _extinctionWorldTimeMinutes = (long)simulation.WorldTime.TotalMinutes;
        }
    }

    private void CollectTickDiagnostics()
    {
        foreach (Entity entity in simulation.Entities)
        {
            _cumulativeAlgaeIntake += entity.AlgaeIntakeThisTick;
            _cumulativeWaterIntake += entity.WaterIntakeThisTick;
            if (!entity.IsDead || !_observedDeaths.Add(entity.Id))
            {
                continue;
            }

            switch (entity.ActiveBehavior?.ToString())
            {
                case "Dead":
                    _oldAgeDeaths++;
                    break;
                case "Dehydrated":
                    _dehydrationDeaths++;
                    break;
                case "Starving":
                    _starvationDeaths++;
                    break;
                default:
                    _otherDeaths++;
                    break;
            }
        }
    }

    private static MetricDistribution CreateDistribution(IEnumerable<float> source, double[] binUpperBounds)
    {
        float[] values = source.ToArray();
        int[] bins = new int[binUpperBounds.Length];
        foreach (float value in values)
        {
            int bin = Array.FindIndex(binUpperBounds, upperBound => value <= upperBound);
            bins[bin < 0 ? bins.Length - 1 : bin]++;
        }

        return values.Length == 0
            ? new MetricDistribution(0, 0, 0, binUpperBounds, bins)
            : new MetricDistribution(values.Min(), values.Average(value => (double)value), values.Max(),
                binUpperBounds, bins);
    }

    private static (int OvercrowdedOinks, int MaximumLocalDensity) GetDensityMetrics(OinkEntity[] living)
    {
        const double densityRadiusSquared = 64.0;
        const int preferredDensity = 8;
        int overcrowdedOinks = 0;
        int maximumLocalDensity = 0;

        foreach (OinkEntity center in living)
        {
            int localDensity = living.Count(candidate =>
            {
                double dx = candidate.Position.X - center.Position.X;
                double dy = candidate.Position.Y - center.Position.Y;
                return (dx * dx) + (dy * dy) <= densityRadiusSquared;
            });
            maximumLocalDensity = Math.Max(maximumLocalDensity, localDensity);
            if (localDensity > preferredDensity)
            {
                overcrowdedOinks++;
            }
        }

        return (overcrowdedOinks, maximumLocalDensity);
    }

    private RunSummary CreateSummary(
        string initialStateHash,
        string stateHash,
        bool? replayMatched,
        bool? saveLoadMatched)
    {
        int cellCount = 0;
        int floorCellCount = 0;
        int occupiedAlgaeCells = 0;
        double algaeBiomass = 0;
        double totalTemperature = 0;
        double totalHumidity = 0;

        foreach (WorldCell? cell in simulation.Cells)
        {
            if (cell == null)
            {
                continue;
            }

            cellCount++;
            totalTemperature += cell.Temperature;
            totalHumidity += cell.Humidity;
            if (cell is FloorWorldCell floor)
            {
                floorCellCount++;
                algaeBiomass += floor.AlgaeLevel;
                if (floor.AlgaeLevel > 0) occupiedAlgaeCells++;
            }
        }

        Entity[] entities = simulation.Entities.ToArray();
        long[] entityIds = entities.Select(entity => entity.Id).ToArray();
        long[] expectedIds = Enumerable.Range(1, entities.Length).Select(id => (long)id).ToArray();
        if (!entityIds.SequenceEqual(expectedIds))
        {
            throw new InvalidOperationException("Entity IDs are not unique, contiguous, and in stable collection order.");
        }

        long[] firstTickPriorityIds = simulation.Entities.InPriorityOrder(0).Select(entity => entity.Id).ToArray();
        long[] secondTickPriorityIds = simulation.Entities.InPriorityOrder(settings.TickDurationMinutes).Select(entity => entity.Id).ToArray();
        int secondTickStart = entityIds.Length == 0 ? 0 : settings.TickDurationMinutes % entityIds.Length;
        long[] expectedSecondTickIds = entityIds.Length == 0
            ? Array.Empty<long>()
            : entityIds.Skip(secondTickStart).Concat(entityIds.Take(secondTickStart)).ToArray();
        if (!firstTickPriorityIds.SequenceEqual(entityIds) || !secondTickPriorityIds.SequenceEqual(expectedSecondTickIds))
        {
            throw new InvalidOperationException("Entity tick priority does not follow the expected stable-ID rotation.");
        }

        int entityCount = 0;
        int livingEntityCount = 0;
        foreach (Entity entity in entities)
        {
            entityCount++;
            if (!entity.IsDead)
            {
                livingEntityCount++;
            }
        }
        int deadEntityCount = entityCount - livingEntityCount;
        (int overcrowdedOinks, int maximumLocalDensity) = GetDensityMetrics(
            entities.OfType<OinkEntity>().Where(oink => !oink.IsDead).ToArray());
        (string? revision, bool? workingTreeDirty) = GetGitMetadata();
        return new RunSummary(
            "single-seeded-run",
            WorldSettings.RulesVersion,
            settings.Generator,
            settings.Scenario,
            settings.InitialPopulation,
            _initialPopulation,
            settings.WorldWidth,
            settings.WorldHeight,
            "PCG32",
            revision,
            workingTreeDirty,
            CreateRunManifestParameters(settings),
            initialStateHash,
            settings.SnapshotDirectory,
            settings.SnapshotDirectory is null ? null : settings.SnapshotIntervalTicks,
            settings.Seed,
            settings.SeedSource.ToString(),
            settings.Ticks,
            simulation.TickCount,
            (long)simulation.WorldTime.TotalMinutes,
            cellCount,
            floorCellCount,
            algaeBiomass,
            cellCount == 0 ? 0 : totalTemperature / cellCount,
            cellCount == 0 ? 0 : totalHumidity / cellCount,
            entityCount,
            livingEntityCount,
            deadEntityCount,
            _extinctionTick,
            _extinctionWorldTimeMinutes,
            overcrowdedOinks,
            maximumLocalDensity,
            occupiedAlgaeCells,
            CreateDistribution(simulation.Cells.Where(cell => cell != null).Select(cell => cell.Temperature),
                new[] { 10.0, 20.0, 30.0, 40.0, 50.0 }),
            CreateDistribution(simulation.Cells.Where(cell => cell != null).Select(cell => cell.Humidity),
                new[] { 0.2, 0.4, 0.6, 0.8, 1.0 }),
            new DeathCauseMetrics(_oldAgeDeaths, _dehydrationDeaths, _starvationDeaths, _otherDeaths),
            _cumulativeAlgaeIntake,
            _cumulativeWaterIntake,
            stateHash,
            replayMatched,
            saveLoadMatched,
            entityIds,
            firstTickPriorityIds,
            secondTickPriorityIds,
            simulation.ReproductionEvents);
    }

    private static RunManifestParameters CreateRunManifestParameters(HarnessStartupSettings settings)
    {
        var oink = new OinkEntity(0, 0, new Pcg32Random(1), Gender.Female);
        DeathByOldAgeBehavior oldAge = oink.Behaviors.OfType<DeathByOldAgeBehavior>().Single();
        return new RunManifestParameters(
            settings.TickDurationMinutes,
            WorldSimulation.FoundingAgeSpread.TotalDays,
            WorldSettings.MinimumTemperature,
            WorldSettings.IdealTemperature,
            WorldSettings.MaximumTemperature,
            oink.Metabolism,
            oink.HungerMultiplier,
            oink.ThirstMultiplier,
            (int)oink.MaturityAge.TotalDays,
            (int)oldAge.MaxLifeSpan.TotalDays,
            (int)(oldAge.MaxLifeSpan.TotalDays * 2),
            NeedRules.LethalNeedThreshold,
            ReproductionRules.MaximumNeed,
            ReproductionRules.MatingRadius,
            ReproductionRules.DensityRadius,
            ReproductionRules.PreferredDensity,
            ReproductionRules.StartingConceptionProbability,
            ReproductionRules.PeakConceptionProbability,
            ReproductionRules.PeakLifespanFraction,
            ReproductionRules.MaximumLifespanDays,
            (int)ReproductionRules.Gestation.TotalDays,
            (int)ReproductionRules.PostBirthCooldown.TotalDays,
            ReproductionRules.PlacementRadius,
            WaterSourcesDeplete: false);
    }

    private static (string? Revision, bool? WorkingTreeDirty) GetGitMetadata()
    {
        string? repositoryRoot = FindRepositoryRoot();
        if (repositoryRoot is null)
        {
            return (null, null);
        }

        try
        {
            string? revision = RunGit(repositoryRoot, "rev-parse", "HEAD");
            string? status = RunGit(repositoryRoot, "status", "--porcelain");
            return revision is null || status is null
                ? (null, null)
                : (revision, status.Length > 0);
        }
        catch (Exception)
        {
            return (null, null);
        }
    }

    private static string? FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            string gitPath = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    private static string? RunGit(string workingDirectory, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start git.");
        string output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : null;
    }
}




