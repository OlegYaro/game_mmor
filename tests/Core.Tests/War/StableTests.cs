using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Jobs;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The stable's simplified cavalry (wave 4b, Г5, owner's question 8 = (а)): a swordsman becomes a rider for gold, the stable is the
/// riders' barracks with its places, and every rider costs his keep a day with the soldiers' wages.
/// </summary>
public sealed class StableTests
{
    private static RidersDef Riders => Sim.SimTestData.Real.Combat.Riders!;

    [Fact]
    [Trait("Req", "FR-WAR-04")]
    public void ASwordsmanBecomesARiderOfTheStableForGoldAndFightsAsOne()
    {
        (Simulation sim, EntityId barracks, EntityId stable) = Fortified();
        GameWorld world = sim.World!;
        EntityId guard = Recruit(sim, barracks, "guard");
        EntityId archer = Recruit(sim, barracks, "archer");
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Treasury.Lose(sim, Treasury.GoldOf(sim));
        Assert.Equal(Stables.NoGold, Stables.WhyNot(sim, stable, guard));
        Assert.Equal([guard], Stables.Candidates(sim, stable));
        Assert.Equal(Stables.NotASwordsman, Stables.WhyNot(sim, stable, archer));
        Assert.Equal(Stables.NotASwordsman, Stables.WhyNot(sim, stable, farmer));
        Assert.Equal(Stables.NotAStable, Stables.WhyNot(sim, barracks, guard));

        Treasury.Add(sim, Riders.GoldCost + 7, LedgerFlow.Found);
        int wages = FoodSupply.WagesPerDay(sim);
        int hp = CombatantOf(sim, guard).Hp;
        sim.Enqueue(new TrainRiderCommand(stable, guard));
        sim.Step();

        Resident rider = world.Residents.Get(guard);
        Assert.Equal("rider", sim.Content.Get(rider.Profession).Id);
        Assert.Equal(stable, rider.HomeBarracks);
        Assert.Equal("farmer", sim.Content.Get(rider.FormerProfession).Id); // the trade he had before the barracks
        Assert.Contains(guard, WorkCrews.Of(world, stable));
        Assert.DoesNotContain(guard, WorkCrews.Of(world, barracks));
        Assert.Equal((1, 1), (JobBoard.GarrisonCount(sim, barracks), JobBoard.GarrisonCount(sim, stable)));
        Assert.Equal(7, Treasury.GoldOf(sim));
        Assert.Equal(1, Stables.Riders(sim));
        Assert.Equal(wages + Riders.UpkeepGoldPerDay, FoodSupply.WagesPerDay(sim));
        Assert.Equal(Riders.Unit, sim.Content.Get(CombatantOf(sim, guard).Unit).Id);
        Assert.Equal(hp * UnitHp(sim, Riders.Unit) / UnitHp(sim, Riders.From), CombatantOf(sim, guard).Hp); // the same share of health
        Assert.Equal(BuildResult.Ok, world.BuildingEvents[^1].Result);
        Assert.Equal(TrainRiderCommand.KindName, world.BuildingEvents[^1].Command);

        // He stays a rider (the fight keeps a resident's unit with its profession) and finds no squad of swordsmen.
        sim.Step(50);
        Assert.Equal(Riders.Unit, sim.Content.Get(CombatantOf(sim, guard).Unit).Id);
        if (Squads.TryGet(world, guard, out SquadRecord squad))
        {
            Assert.All(squad.Members, m => Assert.Equal(Riders.Unit, sim.Content.Get(CombatantOf(sim, m).Unit).Id));
        }

        Assert.Equal(Stables.NotASwordsman, Stables.WhyNot(sim, stable, guard));
    }

    [Fact]
    [Trait("Req", "FR-WAR-04")]
    public void TheStableHoldsItsPlacesAndTakesNoRiderInAnAlarm()
    {
        (Simulation sim, EntityId barracks, EntityId stable) = Fortified();
        GameWorld world = sim.World!;
        EntityId[] guards = [.. Enumerable.Range(0, Riders.Places + 1).Select(_ => Recruit(sim, barracks, "guard"))];
        Treasury.Add(sim, Riders.GoldCost * (Riders.Places + 1), LedgerFlow.Found);
        foreach (EntityId guard in guards.Take(Riders.Places))
        {
            sim.Enqueue(new TrainRiderCommand(stable, guard));
        }

        sim.Step();
        Assert.Equal(Riders.Places, Stables.Riders(sim));
        Assert.Equal(Stables.StableFull, Stables.WhyNot(sim, stable, guards[^1]));
        Assert.Empty(Stables.Candidates(sim, stable));
        sim.Enqueue(new TrainRiderCommand(stable, guards[^1]));
        sim.Step();
        Assert.Equal(Riders.Places, Stables.Riders(sim));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == Stables.StableFull);

        // A rider who falls frees his place; in an alarm nobody mounts.
        sim.Enqueue(new DevKillCommand(guards[0]));
        sim.Step(2);
        Assert.Null(Stables.WhyNot(sim, stable, guards[^1]));
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(Stables.InAlarm, Stables.WhyNot(sim, stable, guards[^1]));
    }

    [Fact]
    [Trait("Req", "FR-WAR-04")]
    [Trait("Req", "FR-ECO-07")]
    public void TheRidersKeepIsPaidWithTheWagesEveryMorning()
    {
        (Simulation sim, EntityId barracks, EntityId stable) = Fortified();
        GameWorld world = sim.World!;
        EntityId guard = Recruit(sim, barracks, "guard");
        Recruit(sim, barracks, "guard");
        Treasury.Add(sim, Riders.GoldCost + 500, LedgerFlow.Found);
        sim.Enqueue(new TrainRiderCommand(stable, guard));
        sim.Step();

        JobTestWorld.StepToDay(sim, sim.Now.Day + 1);
        sim.Step();
        Core.Economy.EconomyEvent paid = world.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Wages);
        Assert.Equal((FoodSupply.WagePerSoldier(sim) * 2) + Riders.UpkeepGoldPerDay, paid.Amount + paid.Lost);
    }

    [Fact]
    [Trait("Req", "FR-WAR-04")]
    public void TheRidersDataNamesAStableThatHoldsThemAndTwoSoldierProfessions()
    {
        ContentCatalog content = Sim.SimTestData.Real;
        Assert.True(content.TryGet(Riders.Building, out BuildingDef stable));
        Assert.All(stable.Levels, l => Assert.Equal((true, Riders.Places), (l.Garrison!.Takes("rider"), l.Garrison.Slots)));
        Assert.Equal("rider", content.Units.Single(u => u.Id == Riders.Unit).Profession);
        Assert.Equal("guard", content.Units.Single(u => u.Id == Riders.From).Profession);

        string error = Assert.Single(LoadErrors(("buildings/buildings.json", j => j.Replace("\"professions\": [ \"rider\" ],\n            \"slots\": 4",
            "\"professions\": [ \"rider\" ],\n            \"slots\": 5", StringComparison.Ordinal))));
        Assert.Contains("riders", error, StringComparison.Ordinal);
    }

    // Critic, stream 7-F: the stable takes riders only, so a guard hired straight into a post is kept by the barracks even when a stable
    // stands nearer to the post.
    [Fact]
    [Trait("Req", "FR-WAR-04")]
    [Trait("Req", "FR-WAR-12")]
    public void AGuardHiredIntoAPostIsKeptByABarracksNotByANearerStable()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 13, 4);
        EntityId post = SiegeTestWorld.Fort(sim, "tavern", x + 1, y + 1);
        EntityId stable = SiegeTestWorld.Fort(sim, Riders.Building, x + 5, y + 1);
        EntityId barracks = SiegeTestWorld.Fort(sim, "barracks", x + 9, y + 1);

        Assert.Equal(barracks, JobRules.BarracksWithRoom(sim, world, world.Buildings.Get(post), "guard"));
        Assert.Equal(stable, JobRules.BarracksWithRoom(sim, world, world.Buildings.Get(post), "rider"));
    }

    // A settlement with food, a barracks (6 places) and a stable put straight into the world.
    private static (Simulation Sim, EntityId Barracks, EntityId Stable) Fortified()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 4);
        EntityId barracks = SiegeTestWorld.Fort(sim, "barracks", x + 1, y + 1);
        EntityId stable = SiegeTestWorld.Fort(sim, Riders.Building, x + 5, y + 1);
        Arm(sim, 6);
        ArmBows(sim, 2);
        return (sim, barracks, stable);
    }

    private static EntityId Recruit(Simulation sim, EntityId barracks, string role)
    {
        EntityId resident = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, resident, role)).Result);
        return resident;
    }

    private static IEnumerable<string> LoadErrors((string Path, Func<string, string> Edit) edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            source.Add(file.Path, file.Path == edit.Path ? edit.Edit(file.Text) : file.Text);
        }

        return ContentCatalog.Load(source).Errors.Select(e => e.ToString());
    }
}
