using System.Numerics;
using System.Text.Json;

namespace RogueLife.Tests;

public sealed class SimulationRulesTests
{
    [Fact]
    public void CellTickKeepsEnvironmentalValuesWithinTheirBounds()
    {
        WorldSimulation simulation = CreateSimulation(new CellInvariantWorldGenerator());

        simulation.Tick();

        foreach (WorldCell? cell in simulation.Cells)
        {
            if (cell is null)
            {
                continue;
            }

            Assert.InRange(cell.Temperature, WorldSettings.MinimumTemperature, WorldSettings.MaximumTemperature);
            Assert.InRange(cell.Humidity, 0, 1);
            Assert.True(float.IsFinite(cell.Temperature));
            Assert.True(float.IsFinite(cell.Humidity));
            if (cell is FloorWorldCell floor)
            {
                Assert.InRange(floor.AlgaeLevel, 0, 1);
                Assert.True(float.IsFinite(floor.AlgaeLevel));
            }
        }
    }

    [Fact]
    public void EdgeNeighborhoodAverageUsesOnlyInBoundsCells()
    {
        var cells = new WorldCellCollection(2, 2);
        cells[0, 0] = new FloorWorldCell(0, 0) { Temperature = 10 };
        cells[0, 1] = new FloorWorldCell(0, 1) { Temperature = 20 };
        cells[1, 0] = new FloorWorldCell(1, 0) { Temperature = 30 };
        cells[1, 1] = new FloorWorldCell(1, 1) { Temperature = 40 };

        Assert.Equal(25, cells.GetRegionTemperature(Vector2.Zero, 1));
    }

    [Fact]
    public void MovementAdvancesOnFloorAndReversesAtWall()
    {
        WorldSimulation simulation = CreateSimulation(new TestWorldGenerator(placeOink: false));
        simulation.Cells[10, 10] = new FloorWorldCell(10, 10);
        simulation.Cells[11, 10] = new FloorWorldCell(11, 10);
        simulation.Cells[12, 10] = new WallWorldCell(12, 10);
        OinkEntity oink = AddOink(simulation);
        oink.MovingDirection = Vector2.UnitX;

        oink.Resolve(EntityIntent.None(oink), simulation, TimeSpan.FromMinutes(1));
        Assert.Equal(new Vector2(11, 10), oink.Position);

        oink.Resolve(EntityIntent.None(oink), simulation, TimeSpan.FromMinutes(1));
        Assert.Equal(new Vector2(11, 10), oink.Position);
        Assert.Equal(-Vector2.UnitX, oink.MovingDirection);
    }

    [Fact]
    public void OldAgeMortalityChangesLivingEntityToDead()
    {
        WorldSimulation simulation = CreateSimulation(new TestWorldGenerator(placeOink: false));
        OinkEntity oink = AddOink(simulation);
        oink.RestoreSavedState(oink.CaptureSavedState() with
        {
            AgeTicks = TimeSpan.FromDays(13).Ticks,
        });
        oink.Random = new FixedRandom(0);

        simulation.Tick();

        Assert.True(oink.IsDead);
        Assert.Equal(TimeSpan.FromDays(13), oink.Age);
    }

    [Fact]
    public void SameSeedAndTickCountProduceIdenticalSavedState()
    {
        WorldSimulation first = CreateSimulation(new TestWorldGenerator(placeOink: true));
        WorldSimulation second = CreateSimulation(new TestWorldGenerator(placeOink: true));

        for (int i = 0; i < 12; i++)
        {
            first.Tick();
            second.Tick();
        }

        string firstState = JsonSerializer.Serialize(first.CaptureState("test"));
        string secondState = JsonSerializer.Serialize(second.CaptureState("test"));
        Assert.Equal(firstState, secondState);
    }

    [Fact]
    public void CustomWorldDimensionsPersistThroughStateRestore()
    {
        const ulong seed = 23;
        var original = new WorldSimulation(
            new TestWorldGenerator(placeOink: false), new Pcg32Random(seed), seed, width: 16, height: 12);
        SimulationSaveState saved = original.CaptureState("test");
        var restored = new WorldSimulation(
            new TestWorldGenerator(placeOink: false), new Pcg32Random(seed), seed, width: 16, height: 12);

        restored.RestoreState(saved, "test");

        Assert.Equal(16, restored.Cells.Width);
        Assert.Equal(12, restored.Cells.Height);
        Assert.Equal(JsonSerializer.Serialize(original.CaptureState("test")),
            JsonSerializer.Serialize(restored.CaptureState("test")));
    }

    private static WorldSimulation CreateSimulation(WorldGenerator generator)
    {
        const ulong seed = 4815162342;
        return new WorldSimulation(generator, new Pcg32Random(seed), seed);
    }

    private static OinkEntity AddOink(WorldSimulation simulation)
    {
        var oink = new OinkEntity(10, 10,
            WorldSimulation.CreateEntityRandom(simulation.RunSeed, simulation.Entities.Count() + 1),
            Gender.Female);
        simulation.Entities.Add(oink);
        return oink;
    }

    private sealed class TestWorldGenerator(bool placeOink) : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[10, 10] = new FloorWorldCell(10, 10)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 0.5f,
                AlgaeLevel = 0.8f,
            };
            world.Cells[11, 10] = new FloorWorldCell(11, 10)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 0.5f,
                AlgaeLevel = 0.8f,
            };
        }

        public override void PlaceEntities(IWorldState world)
        {
            if (placeOink)
            {
                world.Entities.Add(new OinkEntity(10, 10, world.Random, Gender.Female));
            }
        }
    }

    private sealed class CellInvariantWorldGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[10, 10] = new FloorWorldCell(10, 10)
            {
                Temperature = WorldSettings.MaximumTemperature,
                Humidity = 1,
                AlgaeLevel = 1,
            };
            world.Cells[11, 10] = new WaterSourceCell(11, 10)
            {
                Temperature = WorldSettings.MinimumTemperature,
                Humidity = 0,
            };
            world.Cells[12, 10] = new WallWorldCell(12, 10)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 1,
            };
        }

        public override void PlaceEntities(IWorldState world) { }
    }

    private sealed class FixedRandom(double value) : IRandom
    {
        public void Reset() { }
        public void Reseed(ulong seed, ulong sequence = 0) { }
        public uint NextUInt() => (uint)(value * uint.MaxValue);
        public double NextDouble() => value;
        public int NextInt(int maxExclusive) => 0;
        public double NextGaussian() => 0;
    }
}
