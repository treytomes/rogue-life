using System.Numerics;

namespace RogueLife.Tests;

public sealed class ReproductionCycleTests
{
    private const int MotherX = 128;
    private const int MotherY = 128;
    private const ulong Seed = 42;

    [Fact]
    public void EligibleMatureFemaleConceivesDeterministically()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: true);
        OinkEntity female = AddOink(simulation, Gender.Female, MotherX, MotherY, ageDays: 14);
        OinkEntity male = AddOink(simulation, Gender.Male, MotherX + 1, MotherY, ageDays: 14);
        female.Random = new ConstantRandom(0);
        simulation.WorldTime = TimeSpan.FromDays(11);

        simulation.ResolveReproduction(simulation.Entities.ToArray());

        Assert.True(female.IsPregnant);
        Assert.Equal(TimeSpan.FromDays(14).Ticks, female.PregnancyDueWorldTimeTicks);
        Assert.Equal(11, female.LastMatingWorldDay);
        Assert.Equal(11, male.LastMatingWorldDay);
        Assert.Equal(1, simulation.ReproductionEvents.ConceptionAttempts);
        Assert.Equal(1, simulation.ReproductionEvents.Conceptions);
        Assert.Equal(0, simulation.ReproductionEvents.Births);
    }

    [Fact]
    public void DuePregnancyProducesOneOffspringAndStartsCooldown()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: true);
        OinkEntity female = AddOink(simulation, Gender.Female, MotherX, MotherY, ageDays: 15);
        AddOink(simulation, Gender.Male, MotherX + 1, MotherY, ageDays: 15);
        female.PregnancyDueWorldTimeTicks = TimeSpan.FromDays(12).Ticks;
        female.NextBirthAttemptWorldTimeTicks = female.PregnancyDueWorldTimeTicks;
        simulation.WorldTime = TimeSpan.FromDays(12);

        simulation.ResolveReproduction(simulation.Entities.ToArray());

        Assert.Equal(3, simulation.Entities.Count());
        Assert.False(female.IsPregnant);
        Assert.Equal(TimeSpan.FromDays(15).Ticks, female.ReproductionCooldownUntilWorldTimeTicks);
        Assert.Equal(1, simulation.ReproductionEvents.Births);
        Assert.Equal(1, simulation.ReproductionEvents.FemalesSuppressedCooldown);
        OinkEntity newborn = Assert.IsType<OinkEntity>(simulation.Entities.OrderBy(entity => entity.Id).Last());
        Assert.Equal(TimeSpan.Zero, newborn.Age);
        Assert.Equal(new Vector2(MotherX, MotherY), newborn.Position);
    }

    [Fact]
    public void MatureEligibleMaleSteersTowardNearestReadyFemale()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: false);
        OinkEntity male = AddOink(simulation, Gender.Male, 100, 100, ageDays: 14);
        male.MovingDirection = Vector2.Zero;
        OinkEntity hungryFemale = AddOink(simulation, Gender.Female, 103, 100, ageDays: 14);
        hungryFemale.Hunger = 0.51f;
        OinkEntity pregnantFemale = AddOink(simulation, Gender.Female, 100, 103, ageDays: 14);
        pregnantFemale.PregnancyDueWorldTimeTicks = TimeSpan.FromDays(20).Ticks;
        OinkEntity readyFemale = AddOink(simulation, Gender.Female, 110, 110, ageDays: 14);
        var snapshot = new EntityDecisionSnapshot(simulation.Cells.CaptureSnapshot(), simulation.Entities, TimeSpan.FromDays(10).Ticks);

        EntityIntent intent = male.Decide(snapshot);

        Assert.IsType<EntityMateAttractionBehavior>(intent.SelectedBehavior);
        Assert.Equal(Vector2.Normalize(readyFemale.Position - male.Position), intent.MovingDirection);
    }

    [Fact]
    public void MaleDoesNotSeekFemaleWhoIsInCooldown()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: false);
        OinkEntity male = AddOink(simulation, Gender.Male, 100, 100, ageDays: 14);
        male.MovingDirection = Vector2.Zero;
        OinkEntity female = AddOink(simulation, Gender.Female, 105, 105, ageDays: 14);
        female.ReproductionCooldownUntilWorldTimeTicks = TimeSpan.FromDays(11).Ticks;
        var snapshot = new EntityDecisionSnapshot(simulation.Cells.CaptureSnapshot(), simulation.Entities, TimeSpan.FromDays(10).Ticks);
        EntityStateSnapshot maleSnapshot = snapshot.GetEntity(male.Id);
        var context = new EntityDecisionContext(maleSnapshot, snapshot);
        var behavior = new EntityMateAttractionBehavior(male);

        bool decided = behavior.TryDecide(context, out EntityIntent intent);

        Assert.False(decided);
        Assert.Null(intent.MovingDirection);
    }

    [Fact]
    public void FemaleOverNeedThresholdDoesNotConceive()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: true);
        OinkEntity female = AddOink(simulation, Gender.Female, MotherX, MotherY, ageDays: 14);
        AddOink(simulation, Gender.Male, MotherX + 1, MotherY, ageDays: 14);
        female.Hunger = 0.51f;
        female.Random = new ConstantRandom(0);
        simulation.WorldTime = TimeSpan.FromDays(11);

        simulation.ResolveReproduction(simulation.Entities.ToArray());

        Assert.False(female.IsPregnant);
        Assert.Equal(1, simulation.ReproductionEvents.FemalesSuppressedByNeeds);
        Assert.Equal(0, simulation.ReproductionEvents.ConceptionAttempts);
    }

    [Fact]
    public void DeadPregnantFemaleRecordsPregnancyLoss()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: true);
        OinkEntity female = AddOink(simulation, Gender.Female, MotherX, MotherY, ageDays: 14);
        AddOink(simulation, Gender.Male, MotherX + 1, MotherY, ageDays: 14);
        female.PregnancyDueWorldTimeTicks = TimeSpan.FromDays(14).Ticks;
        female.NextBirthAttemptWorldTimeTicks = female.PregnancyDueWorldTimeTicks;
        female.IsDead = true;
        simulation.WorldTime = TimeSpan.FromDays(14);

        simulation.ResolveReproduction(simulation.Entities.ToArray());

        Assert.False(female.IsPregnant);
        Assert.Equal(1, simulation.ReproductionEvents.PregnancyLosses);
        Assert.Equal(0, simulation.ReproductionEvents.Births);
        Assert.Equal(2, simulation.Entities.Count());
    }

    [Fact]
    public void ConceptionCurveHasExpectedPeakAndZeroLifespanBoundary()
    {
        Assert.Equal(0.10, ReproductionRules.BaselineConceptionProbability(TimeSpan.FromDays(3), TimeSpan.FromDays(3)), 1e-12);
        Assert.Equal(0.90, ReproductionRules.BaselineConceptionProbability(TimeSpan.FromDays(14.4), TimeSpan.FromDays(3)), 1e-12);
        Assert.Equal(0.0, ReproductionRules.BaselineConceptionProbability(TimeSpan.FromDays(24), TimeSpan.FromDays(3)), 1e-12);
        Assert.True(ReproductionRules.DensityMultiplier(16) < ReproductionRules.DensityMultiplier(8));
        Assert.True(ReproductionRules.DensityMultiplier(8) > 0.0);
    }

    [Fact]
    public void StaggeredAdultAgeStillGetsAtMostOneConceptionCheckPerAgeDay()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: true);
        OinkEntity female = AddOink(simulation, Gender.Female, MotherX, MotherY, ageDays: 7.25);
        AddOink(simulation, Gender.Male, MotherX + 1, MotherY, ageDays: 7.25);
        female.Random = new ConstantRandom(0);

        simulation.ResolveReproduction(simulation.Entities.ToArray());
        simulation.ResolveReproduction(simulation.Entities.ToArray());

        Assert.Equal(1, simulation.ReproductionEvents.FemaleDailyChecks);
        Assert.Equal(4, female.LastConceptionAttemptAgeDay);
        female.Random = WorldSimulation.CreateEntityRandom(simulation.RunSeed, female.Id);
        EntitySavedState saved = female.CaptureSavedState();
        female.RestoreSavedState(saved);
        simulation.ResolveReproduction(simulation.Entities.ToArray());
        Assert.Equal(1, simulation.ReproductionEvents.FemaleDailyChecks);
    }

    private static WorldSimulation CreateSimulation(bool withBirthFloor)
    {
        return new WorldSimulation(
            new ReproductionTestWorldGenerator(withBirthFloor),
            new Pcg32Random(Seed),
            Seed);
    }

    private static OinkEntity AddOink(WorldSimulation simulation, Gender gender, int x, int y, double ageDays)
    {
        var entity = new OinkEntity(x, y, WorldSimulation.CreateEntityRandom(Seed, simulation.Entities.Count() + 1), gender);
        EntitySavedState savedState = entity.CaptureSavedState() with
        {
            AgeTicks = TimeSpan.FromDays(ageDays).Ticks,
            Hunger = 0,
            Thirst = 0,
            DirectionX = 0,
            DirectionY = 0,
        };
        entity.RestoreSavedState(savedState);
        simulation.Entities.Add(entity);
        return entity;
    }

    [Fact]
    public void DuePregnancyDefersWithoutFloorSpace()
    {
        WorldSimulation simulation = CreateSimulation(withBirthFloor: false);
        OinkEntity female = AddOink(simulation, Gender.Female, MotherX, MotherY, ageDays: 15);
        female.PregnancyDueWorldTimeTicks = TimeSpan.FromDays(12).Ticks;
        female.NextBirthAttemptWorldTimeTicks = female.PregnancyDueWorldTimeTicks;
        simulation.WorldTime = TimeSpan.FromDays(12);

        simulation.ResolveReproduction(simulation.Entities.ToArray());

        Assert.True(female.IsPregnant);
        Assert.Equal(TimeSpan.FromDays(13).Ticks, female.NextBirthAttemptWorldTimeTicks);
        Assert.Equal(1, simulation.ReproductionEvents.DeferredBirthAttempts);
        Assert.Equal(0, simulation.ReproductionEvents.Births);
    }

    private sealed class ReproductionTestWorldGenerator(bool withBirthFloor) : WorldGenerator
    {
        public override void BuildWorld(IWorldState world)
        {
            if (withBirthFloor)
            {
                var floor = new FloorWorldCell(MotherX, MotherY)
                {
                    Temperature = WorldSettings.IdealTemperature,
                    Humidity = 0.5f,
                    AlgaeLevel = 0.5f,
                };
                world.Cells[MotherX, MotherY] = floor;
            }
        }

        public override void PlaceEntities(IWorldState world)
        {
        }
    }

    private sealed class ConstantRandom(double value) : IRandom
    {
        public void Reset() { }
        public void Reseed(ulong seed, ulong sequence = 0) { }
        public uint NextUInt() => (uint)(value * uint.MaxValue);
        public double NextDouble() => value;
        public int NextInt(int maxExclusive) => 0;
        public double NextGaussian() => 0;
    }
}
