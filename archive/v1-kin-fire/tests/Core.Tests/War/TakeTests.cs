using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Replay;
using Core.Tests.Sim;
using static Core.Tests.War.PlayerRaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// «Взять» a camp (step 4, wave 4.13, A3-21, P-341, <see cref="TakeRules"/>; the subjugation of wave 6 before): once the garrison fell the
/// squad holds the camp for the data's ticks, then it is taken once (−20), its warriors lay down their arms, the raid or the campaign ends with
/// the outcome; a taken camp sends no raid, does not grow, is no target, opens its gates, pays its income once a day in full, gives the land
/// around it and never joins the Horde; its clan plans to win it back and does when its retaliation is not repelled; it can be released;
/// everything saves and goes on alike, and a game that never takes saves and hashes what it did.
/// </summary>
public sealed class TakeTests
{
    private static TakeDef Rules => SimTestData.Real.Factions.Take;

    // The hold starts in the tick the garrison is down and a member is near, ends the data's ticks later and takes the camp once.
    [Fact]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void AHoldAfterTheGarrisonFellTakesTheCampOnce()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 1);
        Assert.Null(PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Take));
        Aim(sim, camp.Id, "take");
        Assert.Equal(AssaultMode.Take, Record(sim, camp.Id).AssaultMode);

        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SubjugationStarted), 50);
        FactionEvent started = world.FactionEvents.Last(e => e.Kind == FactionEventKind.SubjugationStarted);
        Assert.Equal(started.Tick + Rules.TakeTicks, started.AtTick);
        Assert.Equal(started.AtTick, Record(sim, camp.Id).PlunderEndTick);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.PlunderStarted);

        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).IsSubjugated, Rules.TakeTicks + 10);
        Assert.Equal(started.AtTick, sim.Tick);
        SettlementRecord after = Record(sim, camp.Id);
        Assert.Equal((SettlementState.Active, sim.Tick, 0, AssaultMode.None, FactionTable.Never, FactionTable.Never),
            (after.State, after.SubjugatedSinceTick, after.TributePaid, after.AssaultMode, after.PlunderEndTick, after.StateUntilTick));
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == Rules.Reason);
        Assert.Equal((-20, camp.Id, sim.Tick), (reason.Delta, reason.Param, reason.CreatedTick));
        FactionEvent taken = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CampSubjugated);
        Assert.Equal((camp.Id, Rules.Reason, -20, TakeRules.IncomeOf(sim.Content, after)), (taken.Settlement, taken.Reason, taken.Shift, taken.Total));
        Assert.False(PlayerRaidRules.HasParty(world));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlunderRules.Subjugated);

        // The clan plans to win it back: a retaliation named after the camp, 4..8 days on, announced with its day.
        PartyRecord retake = Assert.Single(world.Factions.Parties, p => p.Kind == PartyKind.Retaliation);
        Assert.Equal((camp.Id, PartyState.Scheduled, Core.Buildings.Building.PlayerSettlement), (retake.Source, retake.State, retake.Target));
        long day = sim.Calendar.TicksPerDay;
        Assert.InRange(retake.DecisionTick - sim.Tick, Rules.RetakeMinDays * day, Rules.RetakeMaxDays * day);
        Assert.Equal(sim.Tick + TakeRules.RetakeDelay(sim, camp.Id, sim.Tick), retake.DecisionTick);
        FactionEvent planned = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RetakePlanned);
        Assert.Equal((camp.Id, retake.DecisionTick), (planned.Settlement, planned.AtTick));
        Assert.True(TakeRules.RetakeComing(world, camp.Id));
        Assert.Equal(retake.DecisionTick, TakeRules.RetakeTick(world, camp.Id));

        // No target any more, for the raid and for the campaign, whatever the aim.
        foreach (AssaultMode mode in new[] { AssaultMode.Plunder, AssaultMode.Take })
        {
            Assert.Equal(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp.Id, mode));
            Assert.Equal(PlayerRaidRules.SubjugatedTarget, CampaignRules.WhyNot(sim, camp.Id, FactionNames.AssaultModes[(int)mode], default));
        }

        // The factions window names it taken with its income.
        FactionSettlementView view = FactionsView.Build(sim).Single(f => f.Faction == camp.Faction).Settlements.Single(s => s.Id == camp.Id);
        Assert.Equal(("subjugated", TakeRules.IncomeOf(sim.Content, after)), (view.State, view.TributePerDay));

        // Off the map it is taken; back on it it stands without a fighter or a peaceful figure, with open gates.
        sim.Enqueue(new DevKillCommand(guards[0]));
        HeroHome(sim);
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).State != SettlementState.Active, sim.Content.Factions.DematerializeQuietTicks + 10);
        Assert.Equal(SettlementState.Subjugated, Record(sim, camp.Id).State);
        int points = Record(sim, camp.Id).Garrison;
        Materialize(sim, camp, distance: 20);
        Assert.Empty(Garrison(sim, camp.Id));
        Assert.Empty(SettlementMaterializer.CiviliansOf(sim, world, Record(sim, camp.Id)));
        Assert.Equal(points, Record(sim, camp.Id).Garrison); // the warriors stay in their huts, as points
        List<EntityId> buildings = SettlementMaterializer.BuildingsOf(world, camp.Id);
        Assert.NotEmpty(buildings);
        EntityId gate = buildings.First(b => Core.Buildings.Construction.DefOf(sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        Assert.True(world.Walls.IsOpenTo(PathSide.Player, gate));
    }

    // While a melee fighter of the garrison holds the camp the hold does not start; with nobody of the raid near it starts over.
    [Fact]
    [Trait("Req", "FR-WAR-10")]
    public void TheHoldWaitsForTheGarrisonAndStartsOverWhenNobodyIsNear()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        List<EntityId> guards = Followers(sim, 1);
        Aim(sim, camp.Id, "take");
        sim.Step(3);
        Assert.NotEmpty(Garrison(sim, camp.Id));
        Assert.Equal(FactionTable.Never, Record(sim, camp.Id).PlunderEndTick);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.SubjugationStarted);

        KillGarrison(sim, camp.Id);
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).PlunderEndTick != FactionTable.Never, 50);
        sim.Step(100);
        sim.Enqueue(new DevKillCommand(guards[0])); // only the hero is left at the camp
        sim.Step();

        (int fx, int fy) = InFront(sim, camp, 22);
        CombatTestWorld.Put(sim, world.HeroEntity, fx, fy);
        sim.Step();
        Assert.Equal(FactionTable.Never, Record(sim, camp.Id).PlunderEndTick);
        Assert.False(Record(sim, camp.Id).IsSubjugated);
        (int nx, int ny) = InFront(sim, camp, 11);
        CombatTestWorld.Put(sim, world.HeroEntity, nx, ny);
        sim.Step();
        Assert.Equal(sim.Tick + Rules.TakeTicks, Record(sim, camp.Id).PlunderEndTick);

        // Changing the aim to plunder drops the hold; sending «take» again keeps a running one.
        long end = Record(sim, camp.Id).PlunderEndTick;
        Aim(sim, camp.Id, "take");
        Assert.Equal(end, Record(sim, camp.Id).PlunderEndTick);
        Aim(sim, camp.Id, "plunder");
        Assert.NotEqual(end, Record(sim, camp.Id).PlunderEndTick);
    }

    // The campaign of wave 5b-2 with the aim «Взять»: the storm, the hold, the horn that cannot be called off, the report.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    public void ACampaignTakesTheCampAndComesHomeWithTheOutcome()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 8, archers: 2);
        Assert.Null(CampaignRules.WhyNot(sim, camp.Id, "take", default));
        CampaignTestWorld.Start(sim, camp.Id, "take");
        Assert.Equal(AssaultMode.Take, Record(sim, camp.Id).AssaultMode);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp);
        CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
        sim.Step(100);
        KillGarrison(sim, camp.Id);
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).IsSubjugated, Rules.TakeTicks + 3000);
        sim.Step();

        PartyRecord party = CampaignTestWorld.Party(sim);
        Assert.Equal((CampaignPhase.Withdraw, CampaignOutcome.Subjugated), (party.Phase, party.Outcome));
        Assert.Equal(CampaignRules.Final, CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1));
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.Withdraw && e.Reason == "subjugated");
        CampaignReport report = CampaignTestWorld.StepUntilHome(sim, 30000);
        Assert.Equal("subjugated", report.Outcome);
        Assert.Equal("subjugated", CampaignRules.NameOf(CampaignOutcome.Subjugated));
        Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == Rules.Reason);
        Assert.True(Record(sim, camp.Id).IsSubjugated);
    }

    // «Разорить» twice: a fresh camp is plundered (no hall struck); while it recovers the same aim burns it — the old aim «destroy».
    [Fact]
    [Trait("Req", "FR-WAR-10")]
    public void PlunderingACampStillRecoveringBurnsIt()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        Assert.False(PlunderRules.Recovering(sim, camp));
        string? fresh = PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder);
        int index = sim.World!.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        sim.World.Factions.SettlementsList[index] = Record(sim, camp.Id) with
        {
            State = SettlementState.Plundered, StateUntilTick = sim.Tick + 1000, AssaultMode = AssaultMode.Plunder,
        };

        SettlementRecord plundered = Record(sim, camp.Id);
        Assert.True(PlunderRules.Recovering(sim, plundered));
        Assert.True(PlunderRules.Burns(sim, plundered));
        Assert.False(PlunderRules.Burns(sim, plundered with { AssaultMode = AssaultMode.Take }));
        Assert.Equal(fresh, PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder)); // no refusal «already plundered» any more
        Assert.False(PlunderRules.Burns(sim, plundered with { StateUntilTick = sim.Tick }));

        // The three modes of iteration 2 are two now: «destroy» and «subjugate» are unknown names.
        Assert.Equal(["none", "plunder", "take"], FactionNames.AssaultModes);
        Assert.Equal(PlayerRaidRules.UnknownMode, CampaignRules.WhyNot(sim, camp.Id, "destroy", default));
        Assert.Equal(PlayerRaidRules.UnknownMode, CampaignRules.WhyNot(sim, camp.Id, "subjugate", default));
    }

    // Every day's first tick each camp taken before it pays its level's income in full into the treasury: one event a day and faction.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-10")]
    public void ATakenCampPaysItsIncomeOnceADayAndStandsStill()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, garrison: 100, level: 1);
        int free = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, garrison: 100, level: 1);
        long day = sim.Calendar.TicksPerDay;
        Factions.FactionTestWorld.StepTo(sim, day + 100);
        TakeByHand(sim, camp);
        SettlementRecord before = Record(sim, camp);
        int income = TakeRules.IncomeOf(sim.Content, before);
        Assert.Equal(Rules.IncomeGoldPerDayByLevel[1], income);
        Assert.Equal(income, TakeRules.IncomePerDay(sim, RaidTestWorld.Orc));
        Assert.Equal(income, TakeRules.IncomeNow(sim, camp));
        Assert.Equal(0, TakeRules.IncomeNow(sim, free));
        Assert.True(Treasury.TryGetGold(sim.Content, out DefId gold));

        // The relation does not matter any more (iteration 2's hold, Б20, is gone): the orcs as hostile as can be, the income in full.
        sim.Enqueue(new DevRelationCommand("orc", -1000));
        sim.Step();
        for (int d = 2; d <= 4; d++)
        {
            Factions.FactionTestWorld.StepTo(sim, (d * day) - 1);
            long ledger = sim.World!.Ledger.Get(LedgerFlow.Tribute, gold);
            int treasury = sim.World.Treasury;
            long seen = sim.World.FactionEvents.Count == 0 ? 0 : sim.World.FactionEvents[^1].Sequence;
            sim.Step();
            Assert.Equal(sim.Calendar.FirstTickOf(d, 0), sim.Tick);
            Assert.Equal(income, sim.World.Ledger.Get(LedgerFlow.Tribute, gold) - ledger);
            Assert.True(sim.World.Treasury - treasury >= income); // the day's tax comes in the same tick
            FactionEvent paid = Assert.Single(sim.World.FactionEvents, e => e.Sequence > seen && e.Kind == FactionEventKind.TributePaid);
            Assert.Equal((RaidTestWorld.Orc, camp, income, 1), (paid.Faction, paid.Settlement, paid.Shift, paid.Total));
            Assert.Equal((d - 1) * income, Record(sim, camp).TributePaid);

            // Not in the other ticks of the day.
            sim.Step(400);
            Assert.DoesNotContain(sim.World.FactionEvents, e => e.Sequence > paid.Sequence && e.Kind == FactionEventKind.TributePaid);
        }

        // It stands still (level, garrison, treasury, might) while the free camp of the same faction fills its treasury.
        SettlementRecord still = Record(sim, camp);
        Assert.Equal((before.Level, before.Garrison, before.Treasury, before.Might), (still.Level, still.Garrison, still.Treasury, still.Might));
        Assert.True(Record(sim, free).Treasury > 0);
        Assert.False(CampGrowth.Add(sim, sim.World!, camp, 500, CampGrowthReason.Raid));
        Assert.True(CampGrowth.Add(sim, sim.World!, free, 500, CampGrowthReason.Raid));
    }

    // Two taken camps of a faction: one event with both, the settlement 0.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheIncomeOfSeveralCampsIsOneEventADay()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int a = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, level: 0);
        int b = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, level: 2);
        TakeByHand(sim, a);
        TakeByHand(sim, b);
        long seen = sim.World!.FactionEvents.Count == 0 ? 0 : sim.World.FactionEvents[^1].Sequence;
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.TicksPerDay);
        FactionEvent paid = Assert.Single(sim.World.FactionEvents, e => e.Sequence > seen && e.Kind == FactionEventKind.TributePaid);
        int both = Rules.IncomeGoldPerDayByLevel[0] + Rules.IncomeGoldPerDayByLevel[2];
        Assert.Equal((0, both, 2), (paid.Settlement, paid.Shift, paid.Total));
        Assert.Equal(both, TakeRules.IncomePerDay(sim, RaidTestWorld.Orc));
    }

    // A faction whose only camp is taken decides no raid however angry it was; the same town with the camp free is raided.
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(true)]
    [InlineData(false)]
    public void ATakenCampNeverRaids(bool taken)
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        if (taken)
        {
            TakeByHand(sim, camp);
        }

        RaidTestWorld.EndGrace(sim);
        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        bool raided = false;
        for (int h = 0; h < 24 * 6 && !raided; h++)
        {
            List<FactionState> states = sim.World.Factions.StatesList;
            int index = states.FindIndex(s => s.Faction == RaidTestWorld.Orc);
            if (states[index].CycleThreshold != FactionTable.NoThreshold)
            {
                states[index] = states[index] with { Anger = states[index].CycleThreshold, CooldownUntilTick = 0 };
            }

            Factions.FactionTestWorld.StepTo(sim, ((sim.Tick / hour) + 1) * hour);
            raided = sim.World.Factions.Parties.Any(p => p.Kind == PartyKind.Raid && p.Source == camp);
        }

        Assert.Equal(!taken, raided);
        if (taken)
        {
            Assert.Equal(0, sim.World.Factions.States.Single(s => s.Faction == RaidTestWorld.Orc).Anger);
            Assert.NotEqual(RaidTestWorld.Orc, RaidForecast.Of(sim).Faction); // nothing to forecast from it
            sim.Enqueue(new DevForceRaidCommand("orc", 0));
            sim.Step();
            Assert.Empty(sim.World.Factions.Parties);
        }
    }

    // The land around a taken camp is the player's (as within an outpost's disc); a free or burnt camp gives none and holds its own.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ATakenCampGivesTheLandAroundIt()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        SettlementRecord free = Record(sim, camp);
        int r = Rules.TerritoryTiles;
        Assert.False(TakeRules.Covers(sim, free.X, free.Y, 1, 1)); // (the small test town's own land may reach the camp: Covers is the camp's part)
        Assert.True(TakeRules.HoldsLand(free));

        TakeByHand(sim, camp);
        SettlementRecord taken = Record(sim, camp);
        Assert.False(TakeRules.HoldsLand(taken));
        Assert.True(TakeRules.Covers(sim, taken.X, taken.Y, 1, 1));
        Assert.True(Core.Buildings.Construction.IsInTerritory(sim, taken.X, taken.Y, 1, 1));
        Assert.False(TakeRules.Covers(sim, taken.X + r + 2, taken.Y + r + 2, 1, 1));

        // Released, the land is the clan's again; with 0 tiles in the data a taken camp gives none.
        sim.Enqueue(new ReleaseCampCommand(camp));
        sim.Step();
        Assert.False(TakeRules.Covers(sim, taken.X, taken.Y, 1, 1));
        ContentCatalog none = SimTestData.WithFiles(("balance/factions.json",
            json => json.Replace("\"territoryTiles\": 24", "\"territoryTiles\": 0", StringComparison.Ordinal)));
        (Simulation other, _) = RaidTestWorld.NewTown(villagers: 3, content: none);
        int otherCamp = other.World!.Factions.Settlements.Single().Id;
        TakeByHand(other, otherCamp);
        Assert.False(TakeRules.Covers(other, Record(other, otherCamp).X, Record(other, otherCamp).Y, 1, 1));
    }

    // A taken camp never joins the Great Horde, whatever the relation (iteration 2 let an unheld subjugated camp join below −30).
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ATakenCampNeverJoinsTheHorde()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        int other = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, garrison: 100, level: 1);
        Assert.Contains(camp, HordeRules.Joiners(sim, RaidTestWorld.Orc));
        TakeByHand(sim, camp);
        sim.Enqueue(new DevRelationCommand("orc", -1000));
        sim.Step();
        IReadOnlyList<int> joiners = HordeRules.Joiners(sim, RaidTestWorld.Orc);
        Assert.DoesNotContain(camp, joiners);
        Assert.Contains(other, joiners);
    }

    // The clan's answer: at its day the retaliation is decided from the taken camp; not repelled it wins the camp back (the income stops), repelled
    // the camp stays; a retaliation of another camp changes nothing; the peaceful difficulty plans none.
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-04")]
    [InlineData(false)]
    [InlineData(true)]
    public void TheClanComesToWinTheCampBack(bool repelled)
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.Single().Id;
        RaidTestWorld.EndGrace(sim);
        TakeProperly(sim, camp);
        PartyRecord planned = Assert.Single(world.Factions.Parties);
        Assert.Equal((PartyKind.Retaliation, camp, PartyState.Scheduled), (planned.Kind, planned.Source, planned.State));

        // Its day, sooner for the test: it is decided from the taken camp like any retaliation.
        world.Factions.PartiesList[0] = planned with { DecisionTick = sim.Tick + 1 };
        sim.Step(2);
        PartyRecord decided = Assert.Single(world.Factions.Parties);
        Assert.NotEqual(PartyState.Scheduled, decided.State);
        Assert.Equal((PartyKind.Retaliation, camp), (decided.Kind, decided.Source));
        Assert.True(TakeRules.RetakeComing(world, camp));
        Assert.Equal(FactionTable.Never, TakeRules.RetakeTick(world, camp));

        // A party of another kind changes nothing.
        TakeRules.OnRetaliationEnd(sim, world, decided with { Kind = PartyKind.Raid }, repelled: false);
        Assert.True(Record(sim, camp).IsSubjugated);

        Factions.FactionTestWorld.StepTo(sim, sim.Tick + 10);
        TakeRules.OnRetaliationEnd(sim, world, decided, repelled);
        SettlementRecord after = Record(sim, camp);
        if (repelled)
        {
            Assert.True(after.IsSubjugated);
            Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RetakeRepelled && e.Settlement == camp);
            Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.CampRetaken);
            return;
        }

        Assert.False(after.IsSubjugated);
        Assert.Equal(SettlementState.Strategic, after.State);
        Assert.True(TakeRules.HoldsLand(after));
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CampRetaken && e.Settlement == camp);
        Assert.Equal(0, TakeRules.IncomePerDay(sim, RaidTestWorld.Orc));
        Assert.NotEqual(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp, AssaultMode.Take));

        // Once free, the camp's end of a retaliation is nothing.
        TakeRules.OnRetaliationEnd(sim, world, decided, repelled: false);
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CampRetaken);
    }

    // The whole answer through the raid's end: a town without soldiers does not repel the retaliation, so the clan wins its camp back.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AnUnrepelledRetakeWinsTheCampBackThroughTheRaid()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.Single().Id;
        RaidTestWorld.EndGrace(sim);
        TakeProperly(sim, camp);
        world.Factions.PartiesList[0] = world.Factions.Parties.Single() with { DecisionTick = sim.Tick + 1 };
        sim.Step(2);
        Assert.NotEqual(PartyState.Scheduled, RaidTestWorld.Party(sim).State);
        RaidTestWorld.StepUntil(sim, null, 60_000);
        Assert.False(Record(sim, camp).IsSubjugated);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.CampRetaken && e.Settlement == camp);
    }

    // The peaceful difficulty plans no retake; a race that does not retaliate neither.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void NoRetakeOnThePeacefulDifficulty()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        Assert.Equal(FactionTable.Never, RaidDecision.ScheduleRetake(sim, 0, camp)); // the player is no AI faction
        Simulation peaceful = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(7, 64, Difficulty.Peaceful));
        Assert.Equal(FactionTable.Never, RaidDecision.ScheduleRetake(peaceful, RaidTestWorld.Orc, 1));
        Assert.Empty(peaceful.World!.Factions.Parties);
    }

    // The release frees the camp (strategic off the map), the income stops, the planned retake is called off and the relation stays.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ReleasingACampFreesItStopsTheIncomeAndKeepsTheRelation()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        Assert.Equal(TakeRules.NotTaken, TakeRules.WhyNotRelease(sim, camp));
        Assert.Equal(PlayerRaidRules.NoSettlement, TakeRules.WhyNotRelease(sim, 999));
        sim.Enqueue(new ReleaseCampCommand(camp));
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.CommandsHashName, out _)); // the pending command hashes with its settlement
        Assert.Equal(ReleaseCampCommand.KindName, new ReleaseCampCommand(camp).Kind);
        sim.Step();
        Assert.Contains(sim.World.CombatEvents, e => e.Kind == Combat.CombatEventKind.CommandRejected && e.Reason == TakeRules.NotTaken);

        TakeProperly(sim, camp);
        Assert.True(TakeRules.RetakeComing(sim.World, camp));
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.TicksPerDay);
        int paid = Record(sim, camp).TributePaid;
        Assert.True(paid > 0);
        int relation = RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc);
        Assert.Null(TakeRules.WhyNotRelease(sim, camp));
        sim.Enqueue(new ReleaseCampCommand(camp));
        sim.Step();

        SettlementRecord free = Record(sim, camp);
        Assert.Equal((SettlementState.Strategic, false, 0), (free.State, free.IsSubjugated, free.TributePaid));
        Assert.True(free.HasSubjugationDefaults);
        Assert.False(TakeRules.RetakeComing(sim.World, camp));
        Assert.Equal(relation, RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc));
        FactionEvent released = Assert.Single(sim.World.FactionEvents, e => e.Kind == FactionEventKind.CampReleased);
        Assert.Equal((camp, paid), (released.Settlement, released.Total));
        Assert.Equal(0, TakeRules.IncomePerDay(sim, RaidTestWorld.Orc));
        Assert.True(Treasury.TryGetGold(sim.Content, out DefId gold));
        long ledger = sim.World.Ledger.Get(LedgerFlow.Tribute, gold);
        Factions.FactionTestWorld.StepTo(sim, 2 * sim.Calendar.TicksPerDay);
        Assert.Equal(ledger, sim.World.Ledger.Get(LedgerFlow.Tribute, gold));

        // Free, it is a target again; data that forbid the release refuse it.
        Assert.NotEqual(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp, AssaultMode.Take));
        ContentCatalog locked = SimTestData.WithFiles(("balance/factions.json",
            json => json.Replace("\"releaseCampAllowed\": true", "\"releaseCampAllowed\": false", StringComparison.Ordinal)));
        (Simulation other, _) = RaidTestWorld.NewTown(villagers: 3, content: locked);
        int lockedCamp = other.World!.Factions.Settlements.Single().Id;
        TakeByHand(other, lockedCamp);
        Assert.Equal(TakeRules.ReleaseOff, TakeRules.WhyNotRelease(other, lockedCamp));
        other.Enqueue(new ReleaseCampCommand(lockedCamp));
        other.Step();
        Assert.True(Record(other, lockedCamp).IsSubjugated);
    }

    // A release while the camp stands on the map leaves it active; it is free (a target) again.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ACampReleasedOnTheMapStaysThereFree()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        Materialize(sim, camp, distance: 20);
        int index = sim.World!.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        sim.World.Factions.SettlementsList[index] = Record(sim, camp.Id) with { SubjugatedSinceTick = sim.Tick };
        Assert.Equal(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder));
        sim.Enqueue(new ReleaseCampCommand(camp.Id));
        sim.Step();
        Assert.Equal((SettlementState.Active, false), (Record(sim, camp.Id).State, Record(sim, camp.Id).IsSubjugated));
        Assert.NotEqual(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder));
    }

    // The take is saved and hashed only while a camp uses it: without one the save and the hash are what they were; a save whose
    // camp is taken off the map but lost its fields is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheTakeIsSavedOnlyWhileACampIsTaken()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        var indented = new SaveWriteOptions(Indented: true);
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong before));
        string plain = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented));
        Assert.DoesNotContain("\"subjugation\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("tributeHolds", plain, StringComparison.Ordinal);

        TakeByHand(sim, camp);
        string text = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented));
        Assert.Contains("\"subjugation\"", text, StringComparison.Ordinal);
        Assert.Contains("\"subjugated\"", text, StringComparison.Ordinal);
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong after));
        Assert.NotEqual(before, after);
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.True(Record(copy, camp).IsSubjugated);

        // A taken state without the take's fields is refused.
        int at = text.IndexOf("\"subjugation\"", StringComparison.Ordinal);
        int open = text.IndexOf('{', at);
        int close = text.IndexOf('}', open);
        int comma = text.LastIndexOf(',', at);
        string bad = string.Concat(text.AsSpan(0, comma), text.AsSpan(close + 1));
        SaveLoadResult refused = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(bad), sim.Content);
        Assert.False(refused.Succeeded);

        // The fields back at their defaults: the hash of before (the state is the same as then).
        int index = sim.World.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        sim.World.Factions.SettlementsList[index] = Record(sim, camp) with { State = SettlementState.Strategic, SubjugatedSinceTick = FactionTable.Never };
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong again));
        Assert.Equal(before, again);
    }

    // A game that never took a camp (the chief's slice of the save tests) loads with every settlement free and writes no take.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AGameWithoutATakeLoadsFreeAndWritesNone()
    {
        SaveLoadResult result = SaveGame.Read(SaveGame.ToBytes(Core.Tests.Save.SaveTestData.BuildChiefSlice()), SimTestData.Real);
        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation sim = result.Simulation!;
        Assert.All(sim.World!.Factions.Settlements, s => Assert.True(s.HasSubjugationDefaults && s.State != SettlementState.Subjugated));
        Assert.DoesNotContain("\"subjugation\"", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true))),
            StringComparison.Ordinal);
    }

    // A save in each phase — the hold, the withdrawal after the take (the retake planned), the income's day, after the release, the retake
    // decided — goes on tick for tick like the run without it; two runs are the same.
    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("hold")]
    [InlineData("withdraw")]
    [InlineData("income")]
    [InlineData("released")]
    [InlineData("retake")]
    public void ASaveInEveryPhaseGoesOnAlike(string phase)
    {
        Simulation first = Run(phase);
        Simulation second = Run(phase);
        Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));
        Simulation copy = SiegeWorksTests.RoundTrip(first);
        for (int i = 0; i < 600; i++)
        {
            first.Step();
            copy.Step();
            SubsystemHashes a = first.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {first.Tick}: {a.FindFirstMismatch(b)} differs after the load in {phase}.");
        }

        static Simulation Run(string phase)
        {
            if (phase is "income" or "released" or "retake")
            {
                (Simulation town, _) = RaidTestWorld.NewTown(villagers: 3);
                int camp = town.World!.Factions.Settlements.Single().Id;
                RaidTestWorld.EndGrace(town);
                TakeProperly(town, camp);
                Factions.FactionTestWorld.StepTo(town, town.Calendar.TicksPerDay - 300); // the day's income falls into the steps after the load
                if (phase == "released")
                {
                    Factions.FactionTestWorld.StepTo(town, town.Calendar.TicksPerDay + 10);
                    town.Enqueue(new ReleaseCampCommand(camp));
                    town.Step();
                }
                else if (phase == "retake")
                {
                    town.World.Factions.PartiesList[0] = town.World.Factions.Parties.Single() with { DecisionTick = town.Tick + 1 };
                    town.Step(2);
                }

                return town;
            }

            (Simulation sim, _, SettlementRecord record, _) = CampaignTestWorld.NewGame(guards: 6, archers: 2);
            CampaignTestWorld.Start(sim, record.Id, "take");
            CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp);
            CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
            sim.Step(100);
            KillGarrison(sim, record.Id);
            CombatTestWorld.StepUntil(sim, () => Record(sim, record.Id).PlunderEndTick != FactionTable.Never, 3000);
            if (phase == "hold")
            {
                sim.Step(50);
                return sim;
            }

            CombatTestWorld.StepUntil(sim, () => Record(sim, record.Id).IsSubjugated, Rules.TakeTicks + 100);
            sim.Step(5);
            Assert.Equal(CampaignOutcome.Subjugated, CampaignTestWorld.Party(sim).Outcome);
            return sim;
        }
    }

    // A camp taken by hand off the map, as the hold leaves it once the camp has left the map (no retake planned).
    private static void TakeByHand(Simulation sim, int camp)
    {
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == camp);
        settlements[index] = settlements[index] with { State = SettlementState.Subjugated, SubjugatedSinceTick = sim.Tick };
    }

    // A camp taken by Core's rule (the relation mark, the event, the retake planned), off the map.
    private static void TakeProperly(Simulation sim, int camp)
    {
        int index = sim.World!.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        TakeRules.Take(sim, sim.World, index);
        int now = sim.World.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        sim.World.Factions.SettlementsList[now] = sim.World.Factions.SettlementsList[now] with { State = SettlementState.Subjugated };
        Assert.True(Record(sim, camp).IsSubjugated);
    }
}
