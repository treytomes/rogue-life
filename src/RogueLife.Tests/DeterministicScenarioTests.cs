using System.Numerics;

namespace RogueLife.Tests;

public sealed class DeterministicScenarioTests
{
    private const ulong Seed = 938475;

    [Fact]
    public void IsolatedAlgaePatchLosesBiomassWithoutSupportiveNeighbors()
    {
        WorldSimulation simulation = CreateSimulation(new AlgaePatchGenerator());
        FloorWorldCell patch = Assert.IsType<FloorWorldCell>(simulation.Cells[20, 20]);
        patch.Random = new FixedRandom(0.5);

        WorldCellNextState next = patch.CalculateNextState(
            simulation.Cells.CaptureSnapshot(), TimeSpan.FromMinutes(1));

        Assert.Equal(0.444955f, next.AlgaeLevel, 4);
    }

    [Fact]
    public void WaterBesideDryFloorRaisesHumidityInFollowingTick()
    {
        WorldSimulation simulation = CreateSimulation(new WaterBesideFloorGenerator());
        FloorWorldCell floor = Assert.IsType<FloorWorldCell>(simulation.Cells[20, 20]);
        WaterSourceCell water = Assert.IsType<WaterSourceCell>(simulation.Cells[21, 20]);

        simulation.Tick();
        Assert.Equal(0.4995f, floor.Humidity, 5);
        Assert.Equal(0.5995f, water.Humidity, 5);

        simulation.Tick();

        Assert.True(floor.Humidity > 0.5f);
        Assert.Equal(0.5489505f, floor.Humidity, 5);
    }

    [Fact]
    public void OrganismBesideFoodConsumesAvailableAlgaeDeterministically()
    {
        WorldSimulation simulation = CreateSimulation(new FoodScenarioGenerator());
        OinkEntity oink = Assert.IsType<OinkEntity>(Assert.Single(simulation.Entities));
        FloorWorldCell food = Assert.IsType<FloorWorldCell>(simulation.Cells[20, 20]);
        oink.Hunger = 0.5f;
        oink.MovingDirection = Vector2.Zero;
        oink.Random = new FixedRandom(0);
        EntityDecisionSnapshot snapshot = new(simulation.Cells.CaptureSnapshot(), simulation.Entities, 0);

        EntityIntent intent = oink.Decide(snapshot);
        oink.Resolve(intent, simulation, TimeSpan.FromMinutes(1));

        Assert.Equal(0, food.AlgaeLevel);
        Assert.Equal(0.4205f, oink.Hunger, 5);
        Assert.Equal(0.4f, oink.AlgaeIntakeThisTick, 5);
    }

    [Fact]
    public void OrganismRecordsWaterIntakeWithoutDepletingWaterCell()
    {
        WorldSimulation simulation = CreateSimulation(new WaterIntakeScenarioGenerator());
        OinkEntity oink = Assert.IsType<OinkEntity>(Assert.Single(simulation.Entities));
        WaterSourceCell water = Assert.IsType<WaterSourceCell>(simulation.Cells[20, 20]);
        water.Humidity = 0.6f;
        oink.Thirst = 0.5f;
        oink.MovingDirection = Vector2.Zero;
        oink.Random = new FixedRandom(0);
        EntityDecisionSnapshot snapshot = new(simulation.Cells.CaptureSnapshot(), simulation.Entities, 0);

        oink.Resolve(oink.Decide(snapshot), simulation, TimeSpan.FromMinutes(1));

        Assert.Equal(0.1f, oink.WaterIntakeThisTick, 5);
        Assert.Equal(0.4001f, oink.Thirst, 4);
        Assert.Equal(0.6f, water.Humidity);
    }

    [Fact]
    public void OrganismCannotPassTheEndOfAFloorCorridor()
    {
        WorldSimulation simulation = CreateSimulation(new CorridorGenerator());
        OinkEntity oink = Assert.IsType<OinkEntity>(Assert.Single(simulation.Entities));
        oink.MovingDirection = Vector2.UnitX;

        oink.Resolve(EntityIntent.None(oink), simulation, TimeSpan.FromMinutes(1));
        Assert.Equal(new Vector2(21, 20), oink.Position);

        oink.Resolve(EntityIntent.None(oink), simulation, TimeSpan.FromMinutes(1));

        Assert.Equal(new Vector2(21, 20), oink.Position);
        Assert.Equal(-Vector2.UnitX, oink.MovingDirection);
    }

    private static WorldSimulation CreateSimulation(WorldGenerator generator) =>
        new(generator, new Pcg32Random(Seed), Seed);

    private static OinkEntity PlaceOink(IWorldState world, int x, int y)
    {
        var oink = new OinkEntity(x, y, world.Random, Gender.Female)
        {
            MovingDirection = Vector2.Zero,
        };
        world.Entities.Add(oink);
        return oink;
    }

    private sealed class AlgaePatchGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[20, 20] = new FloorWorldCell(20, 20)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 0.5f,
                AlgaeLevel = 0.5f,
            };
        }

        public override void PlaceEntities(IWorldState world) { }
    }

    private sealed class WaterBesideFloorGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[20, 20] = new FloorWorldCell(20, 20)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 0,
            };
            world.Cells[21, 20] = new WaterSourceCell(21, 20)
            {
                Temperature = WorldSettings.IdealTemperature + 1,
                Humidity = 1,
            };
        }

        public override void PlaceEntities(IWorldState world) { }
    }

    private sealed class FoodScenarioGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[20, 20] = new FloorWorldCell(20, 20)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 0.5f,
                AlgaeLevel = 0.4f,
            };
        }

        public override void PlaceEntities(IWorldState world) => PlaceOink(world, 20, 20);
    }

    private sealed class WaterIntakeScenarioGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[20, 20] = new WaterSourceCell(20, 20)
            {
                Temperature = WorldSettings.IdealTemperature,
                Humidity = 0.6f,
            };
        }

        public override void PlaceEntities(IWorldState world) => PlaceOink(world, 20, 20);
    }

    private sealed class CorridorGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            world.Cells[20, 20] = new FloorWorldCell(20, 20);
            world.Cells[21, 20] = new FloorWorldCell(21, 20);
            world.Cells[20, 19] = new WallWorldCell(20, 19);
            world.Cells[20, 21] = new WallWorldCell(20, 21);
            world.Cells[21, 19] = new WallWorldCell(21, 19);
            world.Cells[21, 21] = new WallWorldCell(21, 21);
            world.Cells[22, 20] = new WallWorldCell(22, 20);
        }

        public override void PlaceEntities(IWorldState world) => PlaceOink(world, 20, 20);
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
