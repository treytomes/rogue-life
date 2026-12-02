namespace RogueLife.Tests;

public sealed class NeedMortalityTests
{
    [Fact]
    public void FullThirstProducesDehydrationDeathIntent()
    {
        WorldSimulation simulation = CreateSimulation();
        OinkEntity oink = AddOink(simulation);
        oink.Thirst = NeedRules.LethalNeedThreshold;

        EntityIntent intent = oink.Decide(CreateSnapshot(simulation));

        Assert.True(intent.Dies);
        Assert.IsType<EntityDehydrationBehavior>(intent.SelectedBehavior);
    }

    [Fact]
    public void FullHungerProducesStarvationDeathIntent()
    {
        WorldSimulation simulation = CreateSimulation();
        OinkEntity oink = AddOink(simulation);
        oink.Hunger = NeedRules.LethalNeedThreshold;

        EntityIntent intent = oink.Decide(CreateSnapshot(simulation));

        Assert.True(intent.Dies);
        Assert.IsType<EntityStarvationBehavior>(intent.SelectedBehavior);
    }

    [Fact]
    public void NeedsBelowFullSaturationDoNotDirectlyKill()
    {
        WorldSimulation simulation = CreateSimulation();
        OinkEntity oink = AddOink(simulation);
        oink.Hunger = NeedRules.LethalNeedThreshold - 0.001f;
        oink.Thirst = NeedRules.LethalNeedThreshold - 0.001f;

        EntityIntent intent = oink.Decide(CreateSnapshot(simulation));

        Assert.False(intent.Dies);
    }

    private static WorldSimulation CreateSimulation()
    {
        const ulong seed = 13;
        return new WorldSimulation(new EmptyWorldGenerator(), new Pcg32Random(seed), seed);
    }

    private static OinkEntity AddOink(WorldSimulation simulation)
    {
        var oink = new OinkEntity(10, 10, WorldSimulation.CreateEntityRandom(simulation.RunSeed, 1), Gender.Female);
        simulation.Entities.Add(oink);
        return oink;
    }

    private static EntityDecisionSnapshot CreateSnapshot(WorldSimulation simulation) =>
        new(simulation.Cells.CaptureSnapshot(), simulation.Entities, simulation.WorldTime.Ticks);

    private sealed class EmptyWorldGenerator : WorldGenerator
    {
        public override void BuildWorld(IWorldState world) { }
        public override void PlaceEntities(IWorldState world) { }
    }
}
