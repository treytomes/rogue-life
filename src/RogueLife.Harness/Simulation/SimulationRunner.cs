using RogueLife.Harness.Hosting;
using Microsoft.Extensions.Logging;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace RogueLife.Harness.Simulation;

internal sealed class SimulationRunner(
    WorldSimulation simulation,
    HarnessStartupSettings settings,
    ILogger<SimulationRunner> logger)
{
    private long? _extinctionTick;
    private readonly int _initialPopulation = simulation.Entities.Count();

    public int Run()
    {
        logger.LogInformation(
            "Starting headless simulation: generator {Generator}, run seed {Seed} ({SeedSource}), ticks {Ticks}",
            settings.Generator,
            settings.Seed,
            settings.SeedSource,
            settings.Ticks);

        using StreamWriter? metricsWriter = OpenMetricsWriter();
        RecordExtinctionIfNeeded();
        if (metricsWriter != null)
        {
            WriteMetrics(metricsWriter);
        }

        for (int i = 0; i < settings.Ticks; i++)
        {
            simulation.Tick();
            RecordExtinctionIfNeeded();
            if (metricsWriter != null
                && (simulation.TickCount % settings.MetricsIntervalTicks == 0 || i == settings.Ticks - 1))
            {
                WriteMetrics(metricsWriter);
            }
        }
        metricsWriter?.Flush();

        string stateHash = SimulationStateHasher.Compute(simulation, settings);
        bool? replayMatched = null;
        if (settings.VerifyReplay)
        {
            WorldGenerator generator = HarnessHostBuilder.CreateGenerator(settings);
            var replay = new WorldSimulation(generator, new Pcg32Random(settings.Seed!.Value), settings.Seed.Value,
                settings.WorldWidth, settings.WorldHeight);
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
                settings.WorldWidth, settings.WorldHeight);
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

        RunSummary summary = CreateSummary(stateHash, replayMatched, saveLoadMatched);
        Console.Out.WriteLine(JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        logger.LogInformation("Headless simulation completed after {Ticks} ticks", simulation.TickCount);
        return 0;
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

    private void WriteMetrics(StreamWriter writer)
    {
        OinkEntity[] oinks = simulation.Entities.OfType<OinkEntity>().ToArray();
        OinkEntity[] living = oinks.Where(oink => !oink.IsDead).ToArray();
        (int overcrowdedOinks, int maximumLocalDensity) = GetDensityMetrics(living);
        double algaeBiomass = simulation.Cells.OfType<FloorWorldCell>().Sum(floor => (double)floor.AlgaeLevel);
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
            overcrowdedOinks,
            maximumLocalDensity,
            living.Length == 0 ? 0 : living.Average(oink => oink.Hunger),
            living.Length == 0 ? 0 : living.Average(oink => oink.Thirst),
            algaeBiomass,
            simulation.ReproductionEvents);
        writer.WriteLine(JsonSerializer.Serialize(metrics));
    }

    private void RecordExtinctionIfNeeded()
    {
        if (_extinctionTick is null && !simulation.Entities.OfType<OinkEntity>().Any(oink => !oink.IsDead))
        {
            _extinctionTick = simulation.TickCount;
        }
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

    private RunSummary CreateSummary(string stateHash, bool? replayMatched, bool? saveLoadMatched)
    {
        int cellCount = 0;
        int floorCellCount = 0;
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
        long[] secondTickPriorityIds = simulation.Entities.InPriorityOrder(1).Select(entity => entity.Id).ToArray();
        long[] expectedSecondTickIds = entityIds.Length == 0
            ? Array.Empty<long>()
            : entityIds.Skip(1).Concat(entityIds.Take(1)).ToArray();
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
        return new RunSummary(
            WorldSettings.RulesVersion,
            settings.Generator,
            settings.Scenario,
            settings.InitialPopulation,
            _initialPopulation,
            settings.WorldWidth,
            settings.WorldHeight,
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
            overcrowdedOinks,
            maximumLocalDensity,
            stateHash,
            replayMatched,
            saveLoadMatched,
            entityIds,
            firstTickPriorityIds,
            secondTickPriorityIds,
            simulation.ReproductionEvents);
    }
}




