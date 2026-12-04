using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The army's upkeep and the gold sinks (wave 3, К8, К35): a soldier eats twice, pays a resident's tax and is paid a wage that
/// grows with the center level, so it never brings in gold; unpaid, it stays and the army is in debt — its squads start a fight with
/// lower morale, nothing else (step 2 wave 2.4a, CUT-15). Gold costs of buildings come out of the treasury and go back into it.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class UpkeepTests
{
    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-ECO-10")]
    public void ASoldierEatsTwicePaysTaxAndIsPaidMoreThanItPays()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ArmyUpkeepDef army = sim.Content.Economy.Army!;
        SpawnIdle(sim, "farmer");
        SpawnIdle(sim, "farmer");
        SpawnIdle(sim, "guard");
        SpawnIdle(sim, "archer");
        Assert.Equal(2, FoodSupply.Soldiers(sim));
        Assert.Equal((4L * 4) + (2L * army.ExtraFoodPerDay), FoodSupply.DailyNeed(sim));
        Assert.Equal(2L * army.ExtraFoodPerDay, FoodSupply.ArmyFoodPerDay(sim));
        Assert.Equal(1, FoodSupply.CenterLevel(sim)); // the campfire
        Assert.Equal(4 * sim.Content.Economy.TaxPerResidentPerDay, FoodSupply.TaxPerDay(sim)); // wave 3 (AO14): the soldiers pay too
        Assert.Equal(army.WageBase + army.WagePerCenterLevel, FoodSupply.WagePerSoldier(sim));
        Assert.Equal(2 * (army.WageBase + army.WagePerCenterLevel), FoodSupply.WagesPerDay(sim));

        // К8: at every center level a soldier's wage is more than the tax it pays — it never brings income.
        Assert.True(army.PaysTax);
        for (int level = 1; level <= 3; level++)
        {
            Assert.True(army.WageAt(level) > sim.Content.Economy.TaxPerResidentPerDay * level);
        }

        // The day's start: tax in, wages out.
        Fill(sim, storage, "bread", 100);
        sim.World!.Treasury = 10;
        StepToDay(sim, 1);
        Assert.Equal(10 + (4 * sim.Content.Economy.TaxPerResidentPerDay) - 4, sim.World.Treasury);
        EconomyEvent wages = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Wages);
        Assert.Equal((4, 0, 2), (wages.Amount, wages.Lost, wages.DaysLeft));
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    public void TheDailyBalanceIsTaxLessWages()
    {
        (Simulation sim, _) = NewSettlement();
        for (int i = 0; i < 6; i++)
        {
            SpawnIdle(sim, "farmer");
        }

        SpawnIdle(sim, "guard");
        DailyBalance day = DailyBalance.Of(sim);
        Assert.Equal((7, 2, 1), (day.Tax, day.Wages, day.Soldiers)); // the guard pays its tax too
        Assert.Equal(5, day.Net);
        Assert.Equal(sim.Content.Economy.Army!.ExtraFoodPerDay, day.ArmyFood);
        Assert.Equal(21, day.DaysToWinter);
        Assert.Equal(4, day.Firewood); // 7 × 500 ‰, rounded up

        // A tavern is a building only (its feast was cut in step 2, wave 2.2, CUT-07): the day's gold stays the same.
        Core.Tests.Buildings.BuildingTestWorld.UnlockEraOf(sim, "tavern");
        sim.World!.Treasury = 100;
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "tavern");
        DailyBalance withTavern = DailyBalance.Of(sim);
        Assert.Equal((day.Tax, day.Wages, day.Net), (withTavern.Tax, withTavern.Wages, withTavern.Net));
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-WAR-01")]
    public void UnpaidSoldiersStayInDebtUntilTheGoldComesAndStillFightAndMarch()
    {
        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 1);
        EntityId farmer = sim.World!.Residents.Entities[0];
        EntityId guard = SpawnIdle(sim, "guard");
        EntityId archer = SpawnIdle(sim, "archer");
        ArmyUpkeepDef army = sim.Content.Economy.Army!;
        int wages = FoodSupply.WagesPerDay(sim);
        int tax = FoodSupply.TaxPerDay(sim);
        Assert.Equal((2 * army.WageAt(1), 3), (wages, tax)); // two soldiers at the campfire's wage; everyone pays the tax of 1 (AO14)
        sim.World.Treasury = 1000;
        StepToDay(sim, 1); // the first payday: before it nobody has missed a wage
        sim.World.Treasury = (3 * wages) - (2 * tax); // the warning's day count: the debt comes on the fourth morning
        sim.Step();
        Assert.False(ArmyMorale.InDebt(sim));
        int days = ArmyMorale.DaysUntilUnpaid(sim);
        Assert.Equal((sim.World.Treasury + tax - wages) / (wages - tax) + 1, days);
        Assert.True(days > 0);
        Core.Combat.FighterStats guardPaid = Stats(sim, guard);
        Core.Combat.FighterStats farmerPaid = Stats(sim, farmer);

        // A morning without the wages: the soldiers stay (P-78), the army is in debt — the event comes, but nothing is refused and
        // nobody fights weaker (step 2 wave 2.4a, CUT-15: the debt only lowers the squads' start morale).
        sim.World.Treasury = 0;
        sim.Step();
        Assert.True(ArmyMorale.InDebt(sim));
        Assert.Equal(0, ArmyMorale.DaysUntilUnpaid(sim));
        StepToDay(sim, 2);
        EconomyEvent unpaid = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Wages);
        Assert.Equal((tax, wages - tax), (unpaid.Amount, unpaid.Lost)); // the morning's tax paid what it could
        Assert.Contains(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.ArmyDebt && e.Amount == 2 && e.Lost == wages - tax);
        Assert.All(new[] { guard, archer }, s => Assert.NotEqual(ResidentState.Leaving, sim.World.Residents.Get(s).State));
        Assert.True(ArmyMorale.IsSoldierInDebt(sim, guard));
        Assert.False(ArmyMorale.IsSoldierInDebt(sim, farmer)); // a villager (the militia) owes nothing
        Assert.Equal(guardPaid, Stats(sim, guard));
        Assert.Equal(farmerPaid, Stats(sim, farmer));

        // The soldiers in debt march: following the hero, the raid on the camp sets out.
        sim.Enqueue(new CommandFollowCommand(new UnitSelection([guard])));
        sim.Step();
        Assert.True(ArmyMorale.InDebt(sim));
        Assert.Null(Core.Raids.PlayerRaidRules.WhyNot(sim, OrcCamp(sim), Core.Factions.AssaultMode.Plunder));

        // The gold comes (a sale, the tax): the debt ends at once, nobody went.
        sim.World.Treasury = 100;
        sim.Step();
        Assert.False(ArmyMorale.InDebt(sim));
        Assert.False(ArmyMorale.IsSoldierInDebt(sim, guard));

        // No food is a debt too.
        sim.World.DaysWithoutFood = 1;
        sim.Step();
        Assert.True(ArmyMorale.InDebt(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-03")]
    public void SoldiersInDebtTakeTheirAlarmPosts()
    {
        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 0);
        EntityId guard = SpawnIdle(sim, "guard");
        sim.World!.Treasury = 100;
        StepToDay(sim, 1);
        sim.World.Treasury = 0;
        sim.Step();
        Assert.True(ArmyMorale.InDebt(sim)); // the guard's own tax of 1 does not pay its wage
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        Assert.Equal(ResidentState.Defending, sim.World.Residents.Get(guard).State);
        Assert.True(sim.World.CombatOrders.Has(guard)); // on its post, in debt as paid (step 2 wave 2.4a)
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-COMBAT")]
    public void ASquadOfSoldiersInDebtStartsTheFightWithLowerMoraleOnceAndTheMilitiaDoesNot()
    {
        MoraleDef morale = SimTestData.Real.Combat.MoraleRules;
        Assert.InRange(morale.DebtStartPenalty, 1, morale.StartOf("unit_guard") - morale.RoutBelow - 1); // nearer to wavering, never routed at once

        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 1);
        GameWorld world = sim.World!;
        EntityId farmer = world.Residents.Entities[0];
        world.Treasury = 1000;
        StepToDay(sim, 1);
        EntityId guard = SpawnIdle(sim, "guard");
        SpawnIdle(sim, "archer");
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.False(ArmyMorale.InDebt(sim));
        int index = world.Combat.SquadIndexOf(guard);
        int start = world.Combat.SquadsList[index].Morale; // formed while paid: the full start
        Assert.Equal(morale.StartOf(sim.Content.Get(world.Combatants.Get(guard).Unit).Id), start);

        // Paid, a fight begins: the squad keeps its morale.
        Core.Combat.Morale.OnFightBegins(sim, world, Core.Combat.SquadRecord.NoParty);
        Assert.Equal(start, world.Combat.SquadsList[index].Morale);

        // In debt: the fight begins at start − penalty, once — a second beginning takes nothing more; a villager owes nothing.
        world.Treasury = 0;
        sim.Step();
        Assert.True(ArmyMorale.InDebt(sim));
        Core.Combat.Morale.OnFightBegins(sim, world, Core.Combat.SquadRecord.NoParty);
        Assert.Equal(start - morale.DebtStartPenalty, world.Combat.SquadsList[index].Morale);
        Core.Combat.Morale.OnFightBegins(sim, world, Core.Combat.SquadRecord.NoParty);
        Assert.Equal(start - morale.DebtStartPenalty, world.Combat.SquadsList[index].Morale);
        Assert.Equal(0, Core.Combat.Squads.DebtPenalty(sim, farmer));
        Assert.Equal(morale.DebtStartPenalty, Core.Combat.Squads.DebtPenalty(sim, guard));

        // A campaign's fight takes nothing from the squads at home.
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Morale = start };
        Core.Combat.Morale.OnFightBegins(sim, world, Core.Combat.SquadRecord.NoParty + 1);
        Assert.Equal(start, world.Combat.SquadsList[index].Morale);
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-WAR-06")]
    public void ASquadFormedWhilePaidMeetsARaidInDebtWithLowerMoraleAndAPaidOneDoesNot()
    {
        MoraleDef morale = SimTestData.Real.Combat.MoraleRules;
        (int inDebt, int start) = MoraleAtTheRaidsFight(treasury: 0);
        Assert.InRange(inDebt, start - morale.DebtStartPenalty - morale.OutnumberedPenalty, start - morale.DebtStartPenalty + morale.HeroBonus);
        (int paid, _) = MoraleAtTheRaidsFight(treasury: 1000);
        Assert.True(paid >= start, $"a paid squad keeps its morale ({paid} < {start})");
    }

    // A town past its first payday whose guards and archer formed their squads while paid; then the treasury holds `treasury` and a raid
    // comes: the morale of a guard's squad in the tick the defence's fight began, and the full start the squad formed with.
    private static (int Morale, int Start) MoraleAtTheRaidsFight(int treasury)
    {
        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 2);
        GameWorld world = sim.World!;
        world.Treasury = 1000;
        StepToDay(sim, 1);
        EntityId guard = SpawnIdle(sim, "guard");
        SpawnIdle(sim, "guard");
        SpawnIdle(sim, "archer");
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Core.Combat.Squads.TryGet(world, guard, out Core.Combat.SquadRecord formed));
        int start = formed.Morale;

        world.Treasury = treasury;
        Core.Factions.PartyRecord party = Core.Tests.War.RaidTestWorld.ForceRaid(sim, 60);
        Core.Tests.Battle.BattleTestWorld.StepTo(sim, party.WarnTick - 1);
        Core.Battle.BattleTheatre theatre = Assert.IsType<Core.Battle.BattleTheatre>(Core.Battle.BattleRules.OpenDefense(sim, party.Id));
        Core.Tests.Battle.BattleTestWorld.StepUntil(sim, () => theatre.Phase == Core.Battle.BattlePhase.Fight, 5000);
        Assert.Equal(treasury == 0, ArmyMorale.InDebt(sim));
        Assert.True(Core.Combat.Squads.TryGet(world, guard, out Core.Combat.SquadRecord squad));
        return (squad.Morale, start);
    }

    private static Core.Combat.FighterStats Stats(Simulation sim, EntityId entity) =>
        Core.Combat.WeaponTiers.StatsOf(sim, entity, sim.World!.Combatants.Get(entity), 0);

    private static int OrcCamp(Simulation sim) =>
        sim.World!.Factions.Settlements.First(s => Core.Factions.FactionIds.RaceOf(sim.Content, s.Faction).Raids).Id;

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    [Trait("Req", "FR-ECO-06")]
    public void AGoldCostIsPaidOutOfTheTreasuryAndRefundedIntoIt()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "sawmill");
        Core.Tests.Buildings.BuildingTestWorld.UnlockEraOf(sim, "barracks"); // the village opens the sawmill II
        Assert.True(sim.Content.TryGetId("gold", out DefId gold));
        Assert.Equal(new ItemAmountDef("gold", 60), sim.Content.Get<BuildingDef>(sim.World!.Buildings.Get(sawmill).Def).Levels[1].Cost.Single(c => c.Item == "gold"));

        Core.Tests.Buildings.BuildingTestWorld.Give(sim, "lumber", 25);
        Core.Tests.Buildings.BuildingTestWorld.Give(sim, "stone", 15);
        sim.World.Treasury = 59;
        Assert.Equal(59, Construction.CountAvailable(sim, gold));
        Assert.Equal(BuildResult.NotEnoughMaterials, Construction.CheckUpgrade(sim, sawmill));
        sim.World.Treasury = 100;
        Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new UpgradeBuildingCommand(sawmill)).Result);
        Assert.Equal(40, sim.World.Treasury);
        Assert.Equal(0, Core.Tests.Buildings.BuildingTestWorld.BackpackCount(sim, "gold")); // never into a pack or a storage

        // Cancelled, the gold comes back into the treasury.
        Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new CancelBuildingCommand(sawmill)).Result);
        Assert.Equal(100, sim.World.Treasury);
    }

    [Fact]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-BUILD-09")]
    public void EachEraAllowsOnlySoManyOfABuildingAndTheNextRaisesIt()
    {
        (Simulation sim, _) = NewSettlement();
        Assert.True(sim.Content.TryGet("house", out BuildingDef house));
        Assert.Equal(4, Construction.EraLimitOf(sim, house));
        for (int i = Construction.CountOwned(sim, "house"); i < 4; i++)
        {
            Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "house", 1);
            (int x, int y) = Core.Tests.Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 3);
            Core.Tests.Buildings.BuildingTestWorld.Place(sim, "house", x, y, give: false); // unfinished ones count too
        }

        Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "house", 1);
        (int fx, int fy) = FreeTile(sim);
        Assert.Equal(BuildResult.EraLimit, Construction.CheckPlacement(sim, "house", fx, fy, 0).Reason);
        Assert.Equal("era_limit", Construction.NameOf(BuildResult.EraLimit));
        Assert.Equal("village", Construction.EraRaisingLimit(sim.Content, house, 4)!.Id);
        Assert.Null(Construction.EraRaisingLimit(sim.Content, house, 50));

        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        Assert.Equal(10, Construction.EraLimitOf(sim, house));
        Assert.NotEqual(BuildResult.EraLimit, Construction.CheckPlacement(sim, "house", fx, fy, 0).Reason);
    }

    // A tile where a house could stand but for its era limit (searched with the limit lifted for a moment).
    private static (int X, int Y) FreeTile(Simulation sim)
    {
        DefId reached = sim.World!.ReachedEra;
        Assert.True(sim.Content.TryGetId("fortress", out DefId fortress));
        sim.World.ReachedEra = fortress;
        (int x, int y) spot = Core.Tests.Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 3);
        sim.World.ReachedEra = reached;
        return spot;
    }
}
