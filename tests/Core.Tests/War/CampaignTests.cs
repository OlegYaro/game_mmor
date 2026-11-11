using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using static Core.Tests.War.CampaignTestWorld;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The thin campaign of wave 5b-2 (ADR 0029; 06_siege_research §3, 07_critic_siege С19, С21, С27, С28): one command calls it, the soldiers
/// gather at the banner, march off the map and walk the last tiles, camp, storm, fall back, withdraw and come home with a report; the
/// food moves from the storages to the campaign and back; the field camp heals at most half as well as a barracks and only with food;
/// the horn sounds by itself after heavy losses; the town is warned early; everything saves and goes on alike.
/// </summary>
public sealed class CampaignTests
{
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheDataSwitchTheCampaignOnWithAFieldCampHalfAsGoodAsABarracks()
    {
        CampaignBalanceDef rules = Core.Tests.Sim.SimTestData.Real.Campaign;
        Assert.True(rules.Enabled);
        Assert.InRange(rules.CampHealPermille, 1, 500);
        EconomyBalanceDef economy = Core.Tests.Sim.SimTestData.Real.Economy;
        Assert.Equal(economy.FoodPerResidentPerDay + economy.Army!.ExtraFoodPerDay, rules.FoodPerFighterPerDay); // С28: the food only moves
        Assert.Equal(["orc_hut"], rules.RazeBuildings);
        Assert.Equal(64, Core.Tests.Sim.SimTestData.Real.Factions.PlayerRaidFighters); // С5: the ceiling of the tick budget, in the data
        Assert.Equal([24, 24, 40, 64], Core.Tests.Sim.SimTestData.Real.Factions.PlayerRaidFightersByEra); // iteration 2 Б18: by the town hall
        Assert.True(rules.WalkTiles > rules.CampDistanceTiles);
        Assert.True(rules.Estimate.AdvantagePermille > rules.Estimate.EvenPermille && rules.Estimate.EvenPermille > rules.Estimate.RiskyPermille);
    }

    // One command: the muster at the banner, the trip off the map, the walk, the field camp, the storm, the plunder, the way home; the
    // report tells it, the food left goes back, the soldiers are home and free again.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    public void ACampaignMarchesCampsStormsAndComesHomeWithAReport()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 8, archers: 2);
        long foodBefore = FoodSupply.Stored(sim);
        PartyRecord party = Start(sim, camp.Id);
        Assert.Equal(CampaignPhase.Muster, party.Phase);
        Assert.Equal(soldiers.Count + 1, PlayerRaidRules.Members(sim.World!).Count);
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.Mustered && e.Ticks == soldiers.Count);

        StepUntil(sim, CampaignPhase.March);
        party = Party(sim);
        Assert.Equal(soldiers.Count, party.InitialCount);
        Assert.Equal(soldiers.Count * sim.Content.Campaign.FoodPerFighterPerDay * sim.Content.Campaign.SupplyDays, party.FoodTaken);
        Assert.Equal(foodBefore - party.FoodTaken, FoodSupply.Stored(sim));
        Assert.True(CampaignRules.IsOffMap(sim, party));
        Assert.Equal(HeroActivity.Travelling, sim.World.Heroes.Get(sim.World.HeroEntity).Activity);

        CombatTestWorld.StepUntil(sim, () => !CampaignRules.IsOffMap(sim, Party(sim)), 5000);
        Assert.Contains(sim.World.CampaignEvents, e => e.Kind == CampaignEventKind.Arrived);
        StepUntil(sim, CampaignPhase.Camp, 3000);
        party = Party(sim);
        Assert.True(Within(sim, sim.World.HeroEntity, party.CampTile, sim.Content.Campaign.CampRadiusTiles));
        Assert.True(AgentMovement.Distance(party.CampTile % sim.World.Size, party.CampTile / sim.World.Size, camp.X, camp.Y) >= sim.Content.Campaign.CampDistanceTiles - 4);

        Order(sim, CampaignRules.AssaultOrder);
        Assert.Equal(CampaignPhase.Assault, Phase(sim));
        Assert.Equal(PartyState.Engaged, Party(sim).State);
        sim.Step(100);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id);
        CampaignReport report = StepUntilHome(sim, 30000);

        Assert.Equal("plundered", report.Outcome);
        Assert.Equal(soldiers.Count, report.Out);
        Assert.True(report.Slain >= 1);
        Assert.Equal(foodBefore - report.FoodEaten, FoodSupply.Stored(sim)); // the food left went back to the storages
        Assert.NotEqual(FactionTable.Never, PlayerRaidTestWorld.Record(sim, camp.Id).StateUntilTick); // plundered: it recovers
        Assert.Contains(sim.World.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == "plundered");
        Assert.Contains(sim.World.FactionEvents, e => e.Kind == FactionEventKind.SettlementPlundered);
        foreach (EntityId soldier in soldiers.Where(s => CombatRules.IsAlive(sim, s)))
        {
            Assert.False(sim.World.PartyMembers.Has(soldier));
            Assert.False(sim.World.CombatOrders.Has(soldier));
            Assert.NotEqual(Core.Residents.ResidentState.Travelling, sim.World.Residents.Get(soldier).State); // back to its life
            Assert.True((sim.World.Combatants.Get(soldier).Flags & CombatantConditions.Sheltered) == 0);
        }

        Assert.Equal(HeroActivity.Idle, sim.World.Heroes.Get(sim.World.HeroEntity).Activity);
        (int mx, int my) = MeetingTile(sim);
        Assert.True(AgentMovement.Distance(TileOf(sim, sim.World.HeroEntity).X, TileOf(sim, sim.World.HeroEntity).Y, mx, my) <= sim.Content.Travel.PlaceRadiusTiles + 2);
    }

    // The refusals name their reason (and greyed-out buttons show it before the click).
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ACampaignIsRefusedWithItsReason()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        Assert.Equal(CampaignRules.Unexplored, CampaignRules.WhyNot(sim, camp.Id, "plunder", default));
        Explore(sim, camp);
        Assert.Equal(CampaignRules.NoArmy, CampaignRules.WhyNot(sim, camp.Id, "plunder", default)); // iteration 2 И4: no soldier at all
        Assert.Equal(PlayerRaidRules.UnknownMode, CampaignRules.WhyNot(sim, camp.Id, "conquer", default));
        Assert.Equal(PlayerRaidRules.NoSettlement, CampaignRules.WhyNot(sim, 999, "plunder", default));
        (int hx, int hy) = TileOf(sim, sim.World!.HeroEntity);
        (int x, int y) = PassableAt(sim, hx, hy, 1);
        Soldier(sim, "guard", x, y);
        Assert.Null(CampaignRules.WhyNot(sim, camp.Id, "plunder", default));

        sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder));
        sim.Step();
        Assert.Equal(CampaignRules.NoCampaign, LastRefusal(sim));

        Start(sim, camp.Id);
        Assert.Equal(PlayerRaidRules.Busy, CampaignRules.WhyNot(sim, camp.Id, "plunder", default));
        Assert.Equal(CampaignRules.NotNow, CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1));
        Assert.Equal(CampaignRules.UnknownOrder, CampaignRules.WhyNotOrder(sim, "dance", -1));
        sim.Enqueue(new CampaignSetCommand(camp.Id, "plunder", default));
        sim.Step();
        Assert.Equal(PlayerRaidRules.Busy, LastRefusal(sim));
        _ = storage;
    }

    // The default campaign takes the soldiers of the barracks and the engines, never the militia, at most the ceiling.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheDefaultCampaignTakesTheSoldiersButNotTheMilitia()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 3, archers: 1);
        Assert.Equal(soldiers, CampaignRules.DefaultFighters(sim));
        Assert.Equal(0, CampaignRules.StayHome(sim, soldiers));
        Assert.Equal(1, CampaignRules.StayHome(sim, soldiers.Take(3).ToList()));
        Assert.Equal(soldiers.Take(2).ToList(), CampaignRules.FightersFor(sim, new UnitSelection(soldiers.Take(2).Append(soldiers[0]))));
        PartyRecord party = Start(sim, camp.Id, units: soldiers.Take(2));
        Assert.Equal(3, PlayerRaidRules.Members(sim.World!).Count);
        Assert.Equal(CampaignPhase.Muster, party.Phase);
    }

    // С28: once out, the campaign's residents eat from its supplies, not at home; when the supplies are gone it is hungry, heals no more,
    // and turns home a day later.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-ECO-10")]
    public void TheSoldiersOutEatTheirSuppliesAndTurnHomeHungry()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 4);
        long need = FoodSupply.DailyNeed(sim);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.March);
        int perDay = sim.Content.Campaign.FoodPerFighterPerDay;
        Assert.Equal(need - (soldiers.Count * perDay), FoodSupply.DailyNeed(sim));
        Assert.Equal(soldiers.Count, CampaignRules.AwayEaters(sim, out int awaySoldiers));
        Assert.Equal(soldiers.Count, awaySoldiers);

        StepUntil(sim, CampaignPhase.Camp);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id); // nobody sorties against the camp while the day goes by
        PartyRecord party = Party(sim);
        long day = sim.Calendar.TicksPerDay;
        long left = CampaignRules.FoodLeft(sim.Content, party);
        sim.Step((int)(party.DepartTick + day - sim.Tick));
        Assert.Equal(left - (soldiers.Count * perDay), CampaignRules.FoodLeft(sim.Content, Party(sim)));
        Assert.Equal(FactionTable.Never, Party(sim).HungryTick);

        // The food runs out: the supplies are emptied, the next meal finds nothing.
        int index = sim.World!.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        sim.World.Factions.PartiesList[index] = Party(sim) with { Supplies = [] };
        sim.Step((int)day);
        long hungry = Party(sim).HungryTick;
        Assert.NotEqual(FactionTable.Never, hungry);
        Assert.Contains(sim.World.CampaignEvents, e => e.Kind == CampaignEventKind.Hungry);
        Assert.NotEqual(CampaignPhase.Withdraw, Phase(sim));

        // A day without food later the campaign turns home by itself.
        long hours = sim.Content.Campaign.HungerWithdrawHours * (day / Calendar.HoursPerDay);
        sim.World.Factions.PartiesList[index] = Party(sim) with { HungryTick = sim.Tick - hours + 1 };
        sim.Step(2);
        Assert.Equal(CampaignOutcome.Hungry, Party(sim).Outcome);
        Assert.Equal(CampaignRules.Final, CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1));
        _ = storage;
    }

    // С27: a member heals only within the field camp's radius, at the barracks' rest times the camp's share, and only while there is food.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheFieldCampHealsHalfAsWellAsABarracksAndOnlyWithFood()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        sim.Step(200);
        GameWorld world = sim.World!;
        List<EntityId> fighters = Fighters(sim);
        EntityId inCamp = fighters[0];
        Assert.True(Within(sim, inCamp, Party(sim).CampTile, sim.Content.Campaign.CampRadiusTiles));
        int max = Combatants.MaxHp(sim, inCamp);
        CombatBalanceDef balance = sim.Content.Combat;
        int expected = (int)((long)max * balance.HealPermillePerHour / 1000 * balance.RestHealPermille / 1000 * sim.Content.Campaign.CampHealPermille / 1000);
        Assert.True(CampaignRules.HealsOnCampaign(sim, inCamp, max, out int heal));
        Assert.Equal(Math.Max(1, expected), heal);
        long barracks = (long)max * balance.HealPermillePerHour / 1000 * balance.RestHealPermille / 1000;
        Assert.True(heal * 2 <= barracks + 1);

        // Out of the camp's radius: nothing.
        EntityId away = fighters[1];
        PartyRecord party = Party(sim);
        (int cx, int cy) = (party.CampTile % world.Size, party.CampTile / world.Size);
        (int ax, int ay) = PassableAt(sim, cx, cy, sim.Content.Campaign.CampRadiusTiles + 3);
        CombatRules.SetOrder(sim, away, new CombatOrder(CombatOrderKind.Hold, (ay * world.Size) + ax, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true));
        Put(sim, away, ax, ay);
        Assert.True(CampaignRules.HealsOnCampaign(sim, away, max, out int none));
        Assert.Equal(0, none);

        // Hungry: nothing anywhere.
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = party with { HungryTick = sim.Tick };
        Assert.True(CampaignRules.HealsOnCampaign(sim, inCamp, max, out int hungry));
        Assert.Equal(0, hungry);

        // Anybody else heals as before.
        Assert.False(CampaignRules.HealsOnCampaign(sim, PlayerRaidTestWorld.Garrison(sim, camp.Id)[0], max, out _));
    }

    // The horn sounds by itself once the share of the soldiers fell; the player may call it off once, then it does not sound again.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheHornSoundsByItselfAfterHeavyLossesAndMayBeCalledOffOnce()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 5);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        Order(sim, CampaignRules.AssaultOrder);
        sim.Step(100);
        foreach (EntityId soldier in soldiers.Take(3))
        {
            sim.Enqueue(new DevKillCommand(soldier));
        }

        sim.Step(2);
        Assert.Equal(CampaignPhase.Withdraw, Phase(sim));
        Assert.Equal(CampaignOutcome.Losses, Party(sim).Outcome);
        Assert.Null(CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1));
        Order(sim, CampaignRules.AssaultOrder);
        Assert.Equal(CampaignPhase.Assault, Phase(sim));
        Assert.True(Party(sim).AutoRetreatOff);
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.HornCalledOff);
        sim.Enqueue(new DevKillCommand(soldiers[3]));
        sim.Step(2);
        Assert.Equal(CampaignPhase.Assault, Phase(sim)); // the horn called off does not sound by itself again
        Assert.True(Party(sim).SoldiersLost >= 4);

        Order(sim, CampaignRules.WithdrawOrder);
        Assert.Equal(CampaignOutcome.Withdrew, Party(sim).Outcome);
        int lost = Party(sim).SoldiersLost;
        CampaignReport report = StepUntilHome(sim);
        Assert.Equal("withdrew", report.Outcome);
        Assert.True(report.Lost >= lost);
    }

    // The hero goes down: the campaign turns home with the soldiers, the hero rises at home as always.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-HERO-09")]
    public void TheHeroDownTurnsTheCampaignHome()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 3);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        sim.Enqueue(new DevKillCommand(sim.World!.HeroEntity));
        sim.Step(2);
        Assert.Equal(CampaignOutcome.HeroDown, Party(sim).Outcome);
        Assert.Equal(CampaignRules.HeroDown, CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1));
        CampaignReport report = StepUntilHome(sim);
        Assert.Equal("hero_down", report.Outcome);
        Assert.All(soldiers, s => Assert.False(sim.World.PartyMembers.Has(s)));
        Assert.False(sim.World.PartyMembers.Has(sim.World.HeroEntity));
    }

    // At the banner the horn calls the muster off (nothing was taken); on the trip out it turns the campaign back home in the time it was out.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheHornCallsTheMusterOffAndTurnsTheTripBack()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        long food = FoodSupply.Stored(sim);
        Start(sim, camp.Id);
        Order(sim, CampaignRules.WithdrawOrder);
        Assert.False(CampaignRules.TryGet(sim.World!, out _));
        Assert.Equal(food, FoodSupply.Stored(sim));
        Assert.DoesNotContain(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.Report);

        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.March);
        sim.Step(100);
        long departed = Party(sim).DepartTick;
        Order(sim, CampaignRules.WithdrawOrder);
        PartyRecord party = Party(sim);
        Assert.Equal(CampaignPhase.Withdraw, party.Phase);
        long horn = sim.World!.CampaignEvents.Last(e => e.Kind == CampaignEventKind.Withdraw).Tick;
        Assert.Equal(horn + (horn - departed), party.ReturnTick);
        CampaignReport report = StepUntilHome(sim, 2000);
        Assert.Equal("withdrew", report.Outcome);
        Assert.Equal(food, FoodSupply.Stored(sim) + report.FoodEaten);
    }

    // «В лагерь» brings the storm back to the field camp; the camp moves to a tile before the target, not into it.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheSoldiersFallBackToTheCampAndTheCampMoves()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        Order(sim, CampaignRules.AssaultOrder);
        sim.Step(50);
        Order(sim, CampaignRules.CampOrder);
        Assert.Equal(CampaignPhase.Camp, Phase(sim));
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.FellBack);
        Assert.All(Fighters(sim), f => Assert.Equal(CombatOrderKind.Follow, sim.World.CombatOrders.Get(f).Kind));

        Assert.Equal(CampaignRules.BadTile, CampaignRules.WhyNotOrder(sim, CampaignRules.CampOrder, (camp.Y * sim.World.Size) + camp.X));
        (int x, int y) = PlayerRaidTestWorld.InFront(sim, camp, 30);
        int tile = (y * sim.World.Size) + x;
        Assert.Null(CampaignRules.WhyNotOrder(sim, CampaignRules.CampOrder, tile));
        Order(sim, CampaignRules.CampOrder, tile);
        PartyRecord party = Party(sim);
        Assert.True(AgentMovement.Distance(party.CampTile % sim.World.Size, party.CampTile / sim.World.Size, x, y) <= sim.Content.Travel.PlaceRadiusTiles);
        Assert.Contains(sim.World.CampaignEvents, e => e.Kind == CampaignEventKind.CampMoved);
    }

    // С13, С26: the huts behind a whole palisade cannot be reached; once the gate is broken they can, and razers next to a hut draw a
    // sortie of its camp; walls are no huts, the hero razes nothing.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void RazersDrawASortieAndOnlyReachableHutsCanBeRazed()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 6);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        GameWorld world = sim.World!;
        PartyRecord party = Party(sim);
        List<EntityId> huts = Huts(sim, camp.Id);
        Assert.Equal(3, huts.Count);
        var razers = new UnitSelection(Fighters(sim));
        Assert.All(huts, h => Assert.Equal(CommandOrders.NoWayToHut, CommandOrders.WhyNotRaze(sim, razers, h))); // behind the whole palisade
        EntityId wall = SettlementMaterializer.BuildingsOf(world, camp.Id).First(b => Core.Buildings.Construction.DefOf(sim.Content, world.Buildings.Get(b)).Id == "wall");
        Assert.Equal(CommandOrders.NotAHut, CommandOrders.WhyNotRaze(sim, razers, wall));
        Assert.Equal(CommandOrders.NoRazer, CommandOrders.WhyNotRaze(sim, new UnitSelection([world.HeroEntity]), huts[0]));

        BreakTheGate(sim, camp.Id);
        EntityId hut = huts.OrderBy(h => Distance(sim, h, party.CampTile)).First();
        Assert.Null(CommandOrders.WhyNotRaze(sim, razers, hut));
        long seen = world.CombatEvents.Count == 0 ? 0 : world.CombatEvents[^1].Sequence;
        sim.Enqueue(new CommandRazeCommand(razers, hut));
        sim.Step();
        Assert.All(Fighters(sim), f => Assert.Equal(CombatOrderKind.Raze, world.CombatOrders.Get(f).Kind));
        CombatTestWorld.StepUntil(sim, () => world.CombatEvents.Any(e => e.Sequence > seen && e.Kind == CombatEventKind.Sortie), 2000);
    }

    // С13, С26: a hut falls after the razers worked by it; the camp regrows slower for the days of the data, once — razing again neither
    // adds up nor prolongs; the campaign counts the huts for its report.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void RazingAHutSlowsTheCampOnce()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 4);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        GameWorld world = sim.World!;
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id); // nobody sorties: the work alone
        BreakTheGate(sim, camp.Id);
        PartyRecord party = Party(sim);
        var razers = new UnitSelection(Fighters(sim));
        List<EntityId> huts = [.. Huts(sim, camp.Id).Where(h => CommandOrders.WhyNotRaze(sim, razers, h) is null).OrderBy(h => Distance(sim, h, party.CampTile))];
        Assert.True(huts.Count >= 2);
        sim.Enqueue(new CommandRazeCommand(razers, huts[0]));
        sim.Step();
        int took = CombatTestWorld.StepUntil(sim, () => !world.Buildings.Has(huts[0]), 4000);
        Assert.True(took >= sim.Content.Campaign.RazeTicks, $"razed in {took} ticks");
        SettlementRecord razed = PlayerRaidTestWorld.Record(sim, camp.Id);
        long until = sim.Tick - 1 + ((long)sim.Content.Campaign.RazeDays * sim.Calendar.TicksPerDay);
        Assert.InRange(razed.RazedUntilTick, until - 1, until + 1);
        Assert.Equal(1, Party(sim).HutsRazed);
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.HutRazed && e.Reason == CampaignRules.Slowed);
        sim.Step();
        Assert.All(Fighters(sim), f => Assert.NotEqual(CombatOrderKind.Raze, world.CombatOrders.TryGet(f, out CombatOrder o) ? o.Kind : CombatOrderKind.Follow));

        sim.Enqueue(new CommandRazeCommand(new UnitSelection(Fighters(sim)), huts[1]));
        sim.Step();
        CombatTestWorld.StepUntil(sim, () => !world.Buildings.Has(huts[1]), 4000);
        Assert.Equal(razed.RazedUntilTick, PlayerRaidTestWorld.Record(sim, camp.Id).RazedUntilTick); // not prolonged
        Assert.Equal(2, Party(sim).HutsRazed);
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.HutRazed && e.Reason.Length == 0);
    }

    // The camp's gate breaks (its health to 0, as a ram leaves it): the palisade is open.
    private static void BreakTheGate(Simulation sim, int camp)
    {
        GameWorld world = sim.World!;
        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp).First(b => Core.Buildings.Construction.DefOf(sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        world.Durabilities.Get(gate) = new Core.Siege.Durability(0, sim.Tick);
        world.Walls.Refresh(sim);
        Assert.False(world.Walls.IsWhole(gate));
    }

    // С27: a field camp that stands before its target long enough draws a sortie of its garrison — when the garrison's melee fighters are
    // at least as many as the campers able to fight; a stronger field camp is not sortied against (AT6).
    [Theory]
    [Trait("Req", "FR-WAR-09")]
    [InlineData(3, true)]
    [InlineData(12, false)]
    public void TheCampSortiesAgainstAWeakFieldCampThatStaysLong(int guards, bool sorties)
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        GameWorld world = sim.World!;
        long hours = sim.Content.Campaign.CampSortieHours * (sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        long seen = world.CombatEvents.Count == 0 ? 0 : world.CombatEvents[^1].Sequence;
        sim.Step((int)(hours - 20));
        Assert.DoesNotContain(world.CombatEvents, e => e.Sequence > seen && e.Kind == CombatEventKind.Sortie);
        Assert.False(CampaignRules.TryGetCampSortie(sim, world, out _, out _));
        sim.Step(40);
        Assert.Equal(sorties, CampaignRules.TryGetCampSortie(sim, world, out int settlement, out EntityId target));
        Assert.Equal(sorties, world.CombatEvents.Any(e => e.Sequence > seen && e.Kind == CombatEventKind.Sortie));
        if (sorties)
        {
            Assert.Equal(camp.Id, settlement);
            Assert.Contains(PlayerRaidRules.Members(world), m => m == target);
        }
    }

    // 06 §3.5: the strength in words — more fighters tell better words; an unseen camp is a range, a seen one is counted; the ram makes the
    // wall count less; who stays home is told.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheEstimateTellsTheStrengthInWords()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 12);
        CampaignEstimate few = CampaignEstimate.Of(sim, camp.Id, soldiers.Take(2).ToList())!;
        CampaignEstimate many = CampaignEstimate.Of(sim, camp.Id, soldiers)!;
        Assert.True(many.Band > few.Band, $"{few.Band} with 2, {many.Band} with 12");
        Assert.Equal(StrengthBand.Hopeless, few.Band);
        Assert.True(few.Walled);
        Assert.Equal(10, few.StayHome);
        Assert.Equal(0, many.StayHome);
        Assert.Equal(sim.Content.Campaign.SupplyDays, many.FoodDays);

        if (!few.Seen)
        {
            Assert.True(few.GarrisonLow < few.GarrisonHigh);
        }

        PlayerRaidTestWorld.Materialize(sim, camp, 14);
        CampaignEstimate seen = CampaignEstimate.Of(sim, camp.Id, soldiers)!;
        Assert.True(seen.Seen);
        Assert.Equal(seen.GarrisonLow, seen.GarrisonHigh);
        Assert.Equal(PlayerRaidTestWorld.Garrison(sim, camp.Id).Count, seen.GarrisonLow);
        Assert.Null(CampaignEstimate.Of(sim, 999, soldiers));
    }

    // С19: a camp on the map sends no raid; a raid decided while the campaign is out is announced at least the data's hours ahead and told to it.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-05")]
    public void WhileTheCampaignIsOutRaidsAreAnnouncedADayAhead()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.March);
        Assert.Equal(sim.Content.Campaign.AwayWarnHours * (sim.Calendar.TicksPerDay / Calendar.HoursPerDay), CampaignRules.AwayWarnTicks(sim));

        // The targeted camp stands on the map and sends nobody; a second camp of the orcs (the test map has one) sends the raid.
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        SettlementRecord target = PlayerRaidTestWorld.Record(sim, camp.Id);
        Assert.Equal(SettlementState.Active, target.State);
        int nextId = settlements.Max(r => r.Id) + 1;
        settlements.Add(target with { Id = nextId, X = Math.Max(20, target.X - 60), State = SettlementState.Strategic, AssaultMode = AssaultMode.None, Garrison = 240 });
        sim.Enqueue(new DevForceRaidCommand(string.Empty, 0));
        sim.Step();
        PartyRecord raid = sim.World.Factions.Parties.First(p => p.Kind == PartyKind.Raid);
        Assert.Equal(nextId, raid.Source);
        Assert.True(raid.ArriveTick - raid.WarnTick >= CampaignRules.AwayWarnTicks(sim));
        CombatTestWorld.StepUntil(sim, () => sim.World.CampaignEvents.Any(e => e.Kind == CampaignEventKind.HomeThreat), (int)(raid.WarnTick - sim.Tick) + 5);
        Assert.Equal(raid.ArriveTick, sim.World.CampaignEvents.Last(e => e.Kind == CampaignEventKind.HomeThreat).Ticks);
    }

    // М14: a campaign is the same every run, and a save in each of its phases (the muster, the trip, the walk, the camp, the storm, the
    // withdrawal, the way home) goes on tick for tick like the run without it; the save is the same bytes again.
    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("muster")]
    [InlineData("trip")]
    [InlineData("walk")]
    [InlineData("camp")]
    [InlineData("assault")]
    [InlineData("withdraw")]
    [InlineData("home")]
    public void ASaveInEveryPhaseGoesOnAlike(string phase)
    {
        Simulation first = Run(phase);
        Simulation second = Run(phase);
        Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));
        Simulation copy = SiegeWorksTests.RoundTrip(first);
        for (int i = 0; i < 400; i++)
        {
            first.Step();
            copy.Step();
            SubsystemHashes a = first.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {first.Tick}: {a.FindFirstMismatch(b)} differs after the load in {phase}.");
        }

        static Simulation Run(string phase)
        {
            (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 6, archers: 2);
            Start(sim, camp.Id);
            if (phase == "muster")
            {
                return sim;
            }

            StepUntil(sim, CampaignPhase.March);
            sim.Step(20);
            if (phase == "trip")
            {
                Assert.True(CampaignRules.IsOffMap(sim, Party(sim)));
                return sim;
            }

            CombatTestWorld.StepUntil(sim, () => !CampaignRules.IsOffMap(sim, Party(sim)), 5000);
            sim.Step(10);
            if (phase == "walk")
            {
                return sim;
            }

            StepUntil(sim, CampaignPhase.Camp, 3000);
            if (phase == "camp")
            {
                return sim;
            }

            Order(sim, CampaignRules.AssaultOrder);
            sim.Step(150);
            if (phase == "assault")
            {
                return sim;
            }

            Order(sim, CampaignRules.WithdrawOrder);
            sim.Step(5);
            if (phase == "withdraw")
            {
                return sim;
            }

            CombatTestWorld.StepUntil(sim, () => Party(sim).ReturnTick != FactionTable.Never, 3000);
            sim.Step(10);
            return sim;
        }
    }

    // The campaign's fields are saved and hashed only while a campaign uses them: a game without one writes and hashes what it did.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheCampaignIsSavedOnlyWhileOneIsOut()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        var indented = new SaveWriteOptions(Indented: true);
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong before));
        Assert.DoesNotContain("\"campaign\"", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented)), StringComparison.Ordinal);
        Start(sim, camp.Id);
        Assert.True(Party(sim).HasCampaignDefaults); // the muster uses only the frame's fields
        StepUntil(sim, CampaignPhase.March);
        string text = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented));
        Assert.Contains("\"campaign\"", text, StringComparison.Ordinal);
        Assert.False(Party(sim).HasCampaignDefaults);
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong after));
        Assert.NotEqual(before, after);

        // A loaded campaign whose member is not away while it is off the map is refused.
        string bad = text.Replace("\"state\": \"travelling\"", "\"state\": \"idle\"", StringComparison.Ordinal);
        Assert.NotEqual(text, bad);
        SaveLoadResult refused = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(bad), sim.Content);
        Assert.False(refused.Succeeded);
        Assert.Contains("campaign", refused.Error!.Message, StringComparison.Ordinal);
    }

    private static int Distance(Simulation sim, EntityId building, int tile)
    {
        Core.Buildings.Building b = sim.World!.Buildings.Get(building);
        return AgentMovement.Distance(b.X, b.Y, tile % sim.World.Size, tile / sim.World.Size);
    }
}
