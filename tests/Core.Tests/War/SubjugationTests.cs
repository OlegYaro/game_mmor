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
/// Subjugating a camp (wave 6, plan «живой мир» п. 1, <see cref="SubjugationRules"/>): once the garrison fell the squad holds the camp for
/// the data's ticks, then it is subjugated once (−20), its warriors lay down their arms, the raid or the campaign ends with the outcome;
/// a subjugated camp sends no raid, does not grow, is no target, opens its gates and pays its tribute once a day; it can be released;
/// everything saves and goes on alike, and a game that never subjugates saves and hashes what it did.
/// </summary>
public sealed class SubjugationTests
{
    private static SubjugationDef Rules => SimTestData.Real.Factions.Subjugation;

    // The hold starts in the tick the garrison is down and a member is near, ends the data's ticks later and subjugates the camp once.
    [Fact]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void AHoldAfterTheGarrisonFellSubjugatesTheCampOnce()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 1);
        Assert.Null(PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Subjugate));
        Aim(sim, camp.Id, "subjugate");
        Assert.Equal(AssaultMode.Subjugate, Record(sim, camp.Id).AssaultMode);

        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SubjugationStarted), 50);
        FactionEvent started = world.FactionEvents.Last(e => e.Kind == FactionEventKind.SubjugationStarted);
        Assert.Equal(started.Tick + Rules.SubjugateTicks, started.AtTick);
        Assert.Equal(started.AtTick, Record(sim, camp.Id).PlunderEndTick);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.PlunderStarted);

        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).IsSubjugated, Rules.SubjugateTicks + 10);
        Assert.Equal(started.AtTick, sim.Tick);
        SettlementRecord after = Record(sim, camp.Id);
        Assert.Equal((SettlementState.Active, sim.Tick, 0, AssaultMode.None, FactionTable.Never, FactionTable.Never),
            (after.State, after.SubjugatedSinceTick, after.TributePaid, after.AssaultMode, after.PlunderEndTick, after.StateUntilTick));
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == Rules.Reason);
        Assert.Equal((-20, camp.Id, sim.Tick), (reason.Delta, reason.Param, reason.CreatedTick));
        FactionEvent subjugated = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CampSubjugated);
        Assert.Equal((camp.Id, Rules.Reason, -20, SubjugationRules.TributeOf(sim.Content, after)), (subjugated.Settlement, subjugated.Reason, subjugated.Shift, subjugated.Total));
        Assert.False(PlayerRaidRules.HasParty(world));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlunderRules.Subjugated);

        // No target any more, for the raid and for the campaign, whatever the aim.
        foreach (AssaultMode mode in new[] { AssaultMode.Plunder, AssaultMode.Destroy, AssaultMode.Subjugate })
        {
            Assert.Equal(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp.Id, mode));
            Assert.Equal(PlayerRaidRules.SubjugatedTarget, CampaignRules.WhyNot(sim, camp.Id, FactionNames.AssaultModes[(int)mode], default));
        }

        // The factions window names it subjugated with its tribute.
        FactionSettlementView view = FactionsView.Build(sim).Single(f => f.Faction == camp.Faction).Settlements.Single(s => s.Id == camp.Id);
        Assert.Equal(("subjugated", SubjugationRules.TributeOf(sim.Content, after)), (view.State, view.TributePerDay));

        // Off the map it is subjugated; back on it it stands without a fighter or a peaceful figure, with open gates and no hut to raze.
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
        Assert.All(buildings, b => Assert.False(RazeRules.IsRazable(sim, b)));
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
        Aim(sim, camp.Id, "subjugate");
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
        Assert.Equal(sim.Tick + Rules.SubjugateTicks, Record(sim, camp.Id).PlunderEndTick);

        // Changing the aim to plunder drops the hold; sending «subjugate» again keeps a running one.
        long end = Record(sim, camp.Id).PlunderEndTick;
        Aim(sim, camp.Id, "subjugate");
        Assert.Equal(end, Record(sim, camp.Id).PlunderEndTick);
        Aim(sim, camp.Id, "plunder");
        Assert.NotEqual(end, Record(sim, camp.Id).PlunderEndTick);
    }

    // The campaign of wave 5b-2 with the third aim: the storm, the hold, the horn that cannot be called off, the report.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    public void ACampaignSubjugatesTheCampAndComesHomeWithTheOutcome()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 8, archers: 2);
        Assert.Null(CampaignRules.WhyNot(sim, camp.Id, "subjugate", default));
        CampaignTestWorld.Start(sim, camp.Id, "subjugate");
        Assert.Equal(AssaultMode.Subjugate, Record(sim, camp.Id).AssaultMode);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp);
        CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
        sim.Step(100);
        KillGarrison(sim, camp.Id);
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).IsSubjugated, Rules.SubjugateTicks + 3000);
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

    // Every day's first tick each camp subjugated before it pays its level's tribute into the treasury: one event a day and faction.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-10")]
    public void ASubjugatedCampPaysItsTributeOnceADayAndStandsStill()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, garrison: 100, level: 1);
        int free = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, garrison: 100, level: 1);
        long day = sim.Calendar.TicksPerDay;
        Factions.FactionTestWorld.StepTo(sim, day + 100);
        SubjugateByHand(sim, camp);
        HoldByRelation(sim);
        SettlementRecord before = Record(sim, camp);
        int tribute = SubjugationRules.TributeOf(sim.Content, before);
        Assert.Equal(Rules.TributeGoldPerDayByLevel[1], tribute);
        Assert.Equal(tribute, SubjugationRules.TributePerDay(sim, RaidTestWorld.Orc));
        Assert.True(Treasury.TryGetGold(sim.Content, out DefId gold));

        for (int d = 2; d <= 4; d++)
        {
            Factions.FactionTestWorld.StepTo(sim, (d * day) - 1);
            long ledger = sim.World!.Ledger.Get(LedgerFlow.Tribute, gold);
            int treasury = sim.World.Treasury;
            long seen = sim.World.FactionEvents.Count == 0 ? 0 : sim.World.FactionEvents[^1].Sequence;
            sim.Step();
            Assert.Equal(sim.Calendar.FirstTickOf(d, 0), sim.Tick);
            Assert.Equal(tribute, sim.World.Ledger.Get(LedgerFlow.Tribute, gold) - ledger);
            Assert.True(sim.World.Treasury - treasury >= tribute); // the day's tax comes in the same tick
            FactionEvent paid = Assert.Single(sim.World.FactionEvents, e => e.Sequence > seen && e.Kind == FactionEventKind.TributePaid);
            Assert.Equal((RaidTestWorld.Orc, camp, tribute, 1), (paid.Faction, paid.Settlement, paid.Shift, paid.Total));
            Assert.Equal((d - 1) * tribute, Record(sim, camp).TributePaid);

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

    // Two subjugated camps of a faction: one event with both, the settlement 0.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheTributeOfSeveralCampsIsOneEventADay()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int a = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, level: 0);
        int b = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc, level: 2);
        SubjugateByHand(sim, a);
        SubjugateByHand(sim, b);
        HoldByRelation(sim);
        long seen = sim.World!.FactionEvents.Count == 0 ? 0 : sim.World.FactionEvents[^1].Sequence;
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.TicksPerDay);
        FactionEvent paid = Assert.Single(sim.World.FactionEvents, e => e.Sequence > seen && e.Kind == FactionEventKind.TributePaid);
        int both = Rules.TributeGoldPerDayByLevel[0] + Rules.TributeGoldPerDayByLevel[2];
        Assert.Equal((0, both, 2), (paid.Settlement, paid.Shift, paid.Total));
        Assert.Equal(both, SubjugationRules.TributePerDay(sim, RaidTestWorld.Orc));
    }

    // A faction whose only camp is subjugated decides no raid however angry it was; the same town with the camp free is raided.
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(true)]
    [InlineData(false)]
    public void ASubjugatedCampNeverRaids(bool subjugated)
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        if (subjugated)
        {
            SubjugateByHand(sim, camp);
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

        Assert.Equal(!subjugated, raided);
        if (subjugated)
        {
            Assert.Equal(0, sim.World.Factions.States.Single(s => s.Faction == RaidTestWorld.Orc).Anger);
            Assert.NotEqual(RaidTestWorld.Orc, RaidForecast.Of(sim).Faction); // nothing to forecast from it
            sim.Enqueue(new DevForceRaidCommand("orc", 0));
            sim.Step();
            Assert.Empty(sim.World.Factions.Parties);
        }
    }

    // The release frees the camp (strategic off the map), the tribute stops and the relation stays; the refusals name their reason.
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ReleasingACampFreesItStopsTheTributeAndKeepsTheRelation()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        Assert.Equal(SubjugationRules.NotSubjugated, SubjugationRules.WhyNotRelease(sim, camp));
        Assert.Equal(PlayerRaidRules.NoSettlement, SubjugationRules.WhyNotRelease(sim, 999));
        sim.Enqueue(new ReleaseCampCommand(camp));
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.CommandsHashName, out _)); // the pending command hashes with its settlement
        Assert.Equal(ReleaseCampCommand.KindName, new ReleaseCampCommand(camp).Kind);
        sim.Step();
        Assert.Contains(sim.World.CombatEvents, e => e.Kind == Combat.CombatEventKind.CommandRejected && e.Reason == SubjugationRules.NotSubjugated);

        SubjugateByHand(sim, camp);
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.TicksPerDay);
        int paid = Record(sim, camp).TributePaid;
        Assert.True(paid > 0);
        int relation = RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc);
        Assert.Null(SubjugationRules.WhyNotRelease(sim, camp));
        sim.Enqueue(new ReleaseCampCommand(camp));
        sim.Step();

        SettlementRecord free = Record(sim, camp);
        Assert.Equal((SettlementState.Strategic, false, 0), (free.State, free.IsSubjugated, free.TributePaid));
        Assert.True(free.HasSubjugationDefaults);
        Assert.Equal(relation, RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc));
        FactionEvent released = Assert.Single(sim.World.FactionEvents, e => e.Kind == FactionEventKind.CampReleased);
        Assert.Equal((camp, paid), (released.Settlement, released.Total));
        Assert.Equal(0, SubjugationRules.TributePerDay(sim, RaidTestWorld.Orc));
        Assert.True(Treasury.TryGetGold(sim.Content, out DefId gold));
        long ledger = sim.World.Ledger.Get(LedgerFlow.Tribute, gold);
        Factions.FactionTestWorld.StepTo(sim, 2 * sim.Calendar.TicksPerDay);
        Assert.Equal(ledger, sim.World.Ledger.Get(LedgerFlow.Tribute, gold));

        // Free, it is a target again; data that forbid the release refuse it.
        Assert.NotEqual(PlayerRaidRules.SubjugatedTarget, PlayerRaidRules.WhyNot(sim, camp, AssaultMode.Subjugate));
        ContentCatalog locked = SimTestData.WithFiles(("balance/factions.json",
            json => json.Replace("\"releaseCampAllowed\": true", "\"releaseCampAllowed\": false", StringComparison.Ordinal)));
        (Simulation other, _) = RaidTestWorld.NewTown(villagers: 3, content: locked);
        int lockedCamp = other.World!.Factions.Settlements.Single().Id;
        SubjugateByHand(other, lockedCamp);
        Assert.Equal(SubjugationRules.ReleaseOff, SubjugationRules.WhyNotRelease(other, lockedCamp));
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

    // The subjugation is saved and hashed only while a camp uses it: without one the save and the hash are what they were; a save whose
    // camp is subjugated off the map but lost its subjugation is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheSubjugationIsSavedOnlyWhileACampIsSubjugated()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int camp = sim.World!.Factions.Settlements.Single().Id;
        var indented = new SaveWriteOptions(Indented: true);
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong before));
        string plain = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented));
        Assert.DoesNotContain("\"subjugation\"", plain, StringComparison.Ordinal);

        SubjugateByHand(sim, camp);
        string text = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, indented));
        Assert.Contains("\"subjugation\"", text, StringComparison.Ordinal);
        Assert.Contains("\"subjugated\"", text, StringComparison.Ordinal);
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong after));
        Assert.NotEqual(before, after);
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.True(Record(copy, camp).IsSubjugated);

        // A subjugated state without the subjugation's fields is refused.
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

    // A game that never subjugated (the chief's slice of the save tests) loads with every settlement free and writes no subjugation.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AGameWithoutSubjugationLoadsFreeAndWritesNoSubjugation()
    {
        SaveLoadResult result = SaveGame.Read(SaveGame.ToBytes(Core.Tests.Save.SaveTestData.BuildChiefSlice()), SimTestData.Real);
        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation sim = result.Simulation!;
        Assert.All(sim.World!.Factions.Settlements, s => Assert.True(s.HasSubjugationDefaults && s.State != SettlementState.Subjugated));
        Assert.DoesNotContain("\"subjugation\"", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true))),
            StringComparison.Ordinal);
    }

    // A save in each phase — the hold, the withdrawal after the subjugation, the tribute's day, after the release — goes on tick for tick
    // like the run without it; two runs are the same.
    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("hold")]
    [InlineData("withdraw")]
    [InlineData("tribute")]
    [InlineData("released")]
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
            if (phase is "tribute" or "released")
            {
                (Simulation town, _) = RaidTestWorld.NewTown(villagers: 3);
                int camp = town.World!.Factions.Settlements.Single().Id;
                SubjugateByHand(town, camp);
                Factions.FactionTestWorld.StepTo(town, town.Calendar.TicksPerDay - 300); // the day's tribute falls into the steps after the load
                if (phase == "released")
                {
                    Factions.FactionTestWorld.StepTo(town, town.Calendar.TicksPerDay + 10);
                    town.Enqueue(new ReleaseCampCommand(camp));
                    town.Step();
                }

                return town;
            }

            (Simulation sim, _, SettlementRecord record, _) = CampaignTestWorld.NewGame(guards: 6, archers: 2);
            CampaignTestWorld.Start(sim, record.Id, "subjugate");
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

            CombatTestWorld.StepUntil(sim, () => Record(sim, record.Id).IsSubjugated, Rules.SubjugateTicks + 100);
            sim.Step(5);
            Assert.Equal(CampaignOutcome.Subjugated, CampaignTestWorld.Party(sim).Outcome);
            return sim;
        }
    }

    // A camp subjugated by hand off the map, as the hold leaves it once the camp has left the map.
    private static void SubjugateByHand(Simulation sim, int camp)
    {
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == camp);
        settlements[index] = settlements[index] with { State = SettlementState.Subjugated, SubjugatedSinceTick = sim.Tick };
    }

    // Iteration 2 (Б20): the orcs' relation lifted to the hold line, so the subjugated camps are held and pay in full (one tick).
    private static void HoldByRelation(Simulation sim)
    {
        int below = Rules.HoldRelation - RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc);
        if (below > 0)
        {
            sim.Enqueue(new DevRelationCommand(FactionIds.NameOf(sim.Content, RaidTestWorld.Orc), below));
            sim.Step();
        }

        Assert.True(RelationRules.Get(sim, FactionIds.Player, RaidTestWorld.Orc) >= Rules.HoldRelation);
    }
}
