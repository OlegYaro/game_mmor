using Core.Content;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tests.War;

namespace Core.Tests.Factions;

/// <summary>
/// The final «Великая орда» (wave 4b, stream 4b-3, Г7; 05_progression §4.4, §9 п. 8, 11; <c>chief.json horde</c>): the chief of a hostile
/// faction with a free stronghold declares it only when roused and from its day on, the letter comes and it marches after the warning, the
/// free camps and the unheld subjects send their share (the held ones and those on the map do not), the cap of the Horde is its own and not
/// the raids', a Horde beaten off weakens the stronghold and counts the arc's milestone of the Horde (step 2 wave 2.5: once it is next), one not beaten
/// off sets the settlement back and the party goes on, a stronghold that falls before the march calls it off, and the state goes through its
/// save block and the hash alike.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class HordeRulesTests
{
    // The real data without the first raid's floor, the Horde from day 0, one day of warning and one day of weakness, and the camps of the
    // small map off it whatever the hero does (the rest as in data/).
    private static readonly Lazy<ContentCatalog> _content = new(() => SimTestData.WithFiles(
        ("balance/raids.json", json => json.Replace("\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal)),
        ("balance/factions.json", json => json.Replace("\"materializeTiles\": 96,", "\"materializeTiles\": 1,", StringComparison.Ordinal)),
        ("balance/chief.json", json => json.Replace("\"minDay\": 45, \"warnDays\": 5,", "\"minDay\": 0, \"warnDays\": 1,", StringComparison.Ordinal)
            .Replace("\"weakenDays\": 10", "\"weakenDays\": 1", StringComparison.Ordinal))));

    private static ContentCatalog Content => _content.Value;

    private static byte Orc => RaidTestWorld.Orc;

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void TheDataHoldsTheNumbersOfThePlan()
    {
        // Wave 5 (5-F2, _blockers W5F2): the plan's share 600 and weakness 600 ‰ for 5 days made a Horde of 34–38 that no design_ladder town
        // of 25–40 residents beat off on 1024, and each soft defeat brought the next one; now the share 300 (14–15 fighters) and 800 ‰ for 10 days.
        HordeDef horde = SimTestData.Real.Chief.Horde!;
        Assert.Equal((80, -50, 45, 5, 300, -30, 800, 10), (horde.Cap, horde.DeclareRelationAtMost, horde.MinDay, horde.WarnDays, horde.GarrisonSharePermille,
            horde.SubjectRelationBelow, horde.WeakenPermille, horde.WeakenDays));
        Assert.True(horde.Cap > SimTestData.Real.Raids.MaxFighters); // the Horde is bigger than any raid
    }

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void ARousedChiefWithAStrongholdDeclaresItTheCampsSendTheirShareAndABeatenHordeWeakensTheStrongholdAndOpensTheLastMilestone()
    {
        (Simulation sim, int camp, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        HordeDef rules = Content.Chief.Horde!;

        // Hostile and with a stronghold, but not roused (no anger, no might, nothing seen): no Horde.
        StepToHour(sim);
        Assert.True(world.Factions.Horde.IsDefault);

        // A friendlier chief does not declare even when roused.
        SetMight(world, stronghold, RaceOf(sim).SettlementLevels[2].Might);
        SetRelation(sim, rules.DeclareRelationAtMost + 1);
        StepToHour(sim);
        Assert.Equal(HordeStage.None, HordeRules.Stage(sim));

        // Hostile and roused by the stronghold's might: the letter, the march a warning later.
        SetRelation(sim, rules.DeclareRelationAtMost);
        StepToHour(sim);
        HordeState horde = world.Factions.Horde;
        Assert.Equal((HordeStage.Declared, Orc, stronghold, sim.Tick), (horde.Stage, horde.Faction, horde.Stronghold, horde.DeclaredTick));
        Assert.Equal(sim.Tick + ((long)rules.WarnDays * sim.Calendar.TicksPerDay), horde.MarchTick);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.HordeDeclared && e.Name == "orc" && e.Amount == rules.WarnDays);
        Assert.Equal(0, HordeRules.ReadinessPermille(sim));
        Assert.Equal([camp, stronghold], HordeRules.Joiners(sim, Orc));
        int points = HordeRules.Points(sim, Orc);
        Assert.Equal((Garrison(world, camp) * rules.GarrisonSharePermille / 1000) + (Garrison(world, stronghold) * rules.GarrisonSharePermille / 1000), points);

        // Half way: the readiness bar is half full; no party yet.
        sim.Step((int)(sim.Calendar.TicksPerDay / 2));
        Assert.InRange(HordeRules.ReadinessPermille(sim), 450, 550);
        Assert.DoesNotContain(world.Factions.Parties, p => p.Faction == Orc);

        // It marches: a raid of the stronghold on the town, the joiners' garrisons paying for it.
        int campBefore = Garrison(world, camp);
        CombatTestWorld.StepUntil(sim, () => horde.Stage == HordeStage.Marching, (int)sim.Calendar.TicksPerDay);
        PartyRecord party = Assert.Single(world.Factions.Parties, p => p.Id == horde.Party);
        Assert.Equal((stronghold, PartyKind.Raid, Core.Buildings.Building.PlayerSettlement), (party.Source, party.Kind, party.Target));
        Assert.Equal(RaidParty.CountOf(party.Composition), horde.Fighters);
        Assert.InRange(horde.Fighters, 1, rules.Cap);
        Assert.True(Garrison(world, camp) < campBefore);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.HordeMarched && e.Amount == horde.Fighters);
        Assert.Equal(1000, HordeRules.ReadinessPermille(sim));

        // Step 2 wave 2.5: the arc counts only its next milestone, so the acts of the founding and the raids are played first (the
        // console's way): the Great Horde is next.
        for (int i = 0; i < 4; i++)
        {
            Assert.True(PartyRules.Step(sim));
        }

        Assert.Equal("beat_horde", PartyRules.NextMilestone(sim)?.Id);

        // Beaten off: every fighter fell. The stronghold keeps 400 ‰ of its garrison and the Horde's milestone is reached.
        int strongBefore = Garrison(world, stronghold);
        EndParty(world, horde.Party, fallen: true);
        sim.Step();
        Assert.Equal(HordeStage.Beaten, horde.Stage);
        Assert.True(HordeRules.IsBeaten(sim));
        Assert.Equal(horde.WeakGarrison, Garrison(world, stronghold));
        Assert.Equal(strongBefore * (1000 - rules.WeakenPermille) / 1000, horde.WeakGarrison);
        Assert.Equal(horde.BeatenTick + ((long)rules.WeakenDays * sim.Calendar.TicksPerDay), horde.WeakUntilTick);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.HordeBeaten && e.Amount == rules.WeakenDays);
        Assert.Equal(5, PartyRules.Milestone(sim));
        Assert.Equal("take_stronghold", PartyRules.NextMilestone(sim)?.Id);

        // While weak, the stronghold does not grow back; afterwards it may.
        SetGarrison(world, stronghold, 900);
        StepToHour(sim);
        Assert.Equal(horde.WeakGarrison, Garrison(world, stronghold));
        sim.Step((int)sim.Calendar.TicksPerDay);
        SetGarrison(world, stronghold, 900);
        StepToHour(sim);
        Assert.Equal(900, Garrison(world, stronghold));

        // No second Horde; the stronghold taken wins the party.
        Assert.Equal(HordeStage.Beaten, horde.Stage);
        Assert.False(HordeRules.StrongholdTaken(sim));
        SetState(world, stronghold, SettlementState.Destroyed);
        PartyRules.OnCampDestroyed(sim, Orc);
        Assert.True(HordeRules.StrongholdTaken(sim));
        Assert.Equal((PartyRules.Victory, 6), (world.Chief.Outcome, world.Chief.Milestone));
    }

    // Step 2 wave 2.5: a party without raids plays no act of the war, so no chief declares a Horde there — not even a hostile one roused by
    // his stronghold's might after the Horde's day; the same world on the normal difficulty does.
    [Fact]
    [Trait("Req", "FR-WAR")]
    public void OnADifficultyWithoutRaidsNoHordeIsDeclared()
    {
        (Simulation normal, _, int stronghold) = NewWorld();
        Simulation sim = Simulation.Restore(Content, normal.CaptureState() with { Difficulty = Difficulty.Peaceful });
        GameWorld world = sim.World!;
        Assert.False(PartyRules.HasRaids(sim));
        Assert.True(RelationRules.Get(sim, FactionIds.Player, Orc) <= Content.Chief.Horde!.DeclareRelationAtMost);
        Assert.True(sim.Now.Day >= Content.Chief.Horde.MinDay);

        SetMight(world, stronghold, RaceOf(sim).SettlementLevels[2].Might);
        for (int hour = 0; hour < 24; hour++)
        {
            StepToHour(sim);
        }

        Assert.True(world.Factions.Horde.IsDefault);
        Assert.DoesNotContain(world.ChiefEvents, e => e.Kind == ChiefEventKind.HordeDeclared);

        Declare(normal, stronghold);
    }

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void AHordeNotBeatenOffSetsTheSettlementBackTheGameGoesOnAndAChiefMayDeclareAgain()
    {
        (Simulation sim, _, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        Declare(sim, stronghold);
        HordeState horde = world.Factions.Horde;
        CombatTestWorld.StepUntil(sim, () => horde.Stage == HordeStage.Marching, (int)sim.Calendar.TicksPerDay * 2);
        world.Treasury = 1000;

        // The raid went home having lost only a few: not beaten off.
        EndParty(world, horde.Party, fallen: false);
        sim.Step();
        Assert.Equal((HordeStage.None, 1), (horde.Stage, horde.Failed));
        Assert.False(horde.IsDefault);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.HordeNotBeaten && e.Name == "orc");
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Setback);
        Assert.Equal(1000 - (1000 * Content.Chief.Defeat.SetbackGoldPermille / 1000), world.Treasury);
        Assert.Equal(PartyRules.None, PartyRules.Outcome(sim));
        Assert.Equal(0, PartyRules.Milestone(sim));

        // The chief may declare again once his warriors are home and his cooldown is over.
        world.Factions.PartiesList.RemoveAll(p => p.Faction == Orc);
        ClearCooldown(world);
        StepToHour(sim);
        Assert.Equal(HordeStage.Declared, horde.Stage);
    }

    // Critic, stream 7-F: a Horde party that comes with no fighter on the map (Materialize placed nobody) is gone without going home; it is
    // called off, not beaten off: no milestone, no weakness, no failure.
    [Fact]
    [Trait("Req", "FR-WAR")]
    [Trait("Req", "FR-PROG")]
    public void AHordePartyThatArrivesWithNoFighterCallsTheHordeOffAndIsNotBeatenOff()
    {
        (Simulation sim, _, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        Declare(sim, stronghold);
        HordeState horde = world.Factions.Horde;
        CombatTestWorld.StepUntil(sim, () => horde.Stage == HordeStage.Marching, (int)sim.Calendar.TicksPerDay * 2);
        int garrison = Garrison(world, stronghold);
        int at = world.Factions.PartiesList.FindIndex(p => p.Id == horde.Party);
        world.Factions.PartiesList[at] = world.Factions.PartiesList[at] with { Composition = [], ArriveTick = sim.Tick + 1 };

        sim.Step(2);
        Assert.Empty(world.Factions.Parties);
        sim.Step();
        Assert.True(horde.IsDefault);
        Assert.DoesNotContain(world.ChiefEvents, e => e.Kind is ChiefEventKind.HordeBeaten or ChiefEventKind.HordeNotBeaten);
        Assert.Equal(0, PartyRules.Milestone(sim));
        Assert.Equal(garrison, Garrison(world, stronghold));
    }

    // Critic, stream 7-F: one raid at a time (RaidDecision.RaidUnderway); the declared Horde waits for the raid on its way to end, an hour at a
    // time, and marches the first hour after it.
    [Fact]
    [Trait("Req", "FR-WAR")]
    public void TheHordeWaitsForTheRaidUnderwayBeforeItMarches()
    {
        (Simulation sim, int camp, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        Declare(sim, stronghold);
        HordeState horde = world.Factions.Horde;
        FactionTable table = world.Factions;
        long far = sim.Tick + (10L * sim.Calendar.TicksPerDay);
        int raid = table.NextPartyId++;
        table.PartiesList.Add(new PartyRecord(raid, Orc, PartyKind.Raid, camp, Core.Buildings.Building.PlayerSettlement, 0, [], PartyState.Marching,
            sim.Tick, sim.Tick, far, far, -1, 0, FactionTable.Never));
        Assert.True(RaidDecision.RaidUnderway(world));

        CombatTestWorld.StepUntil(sim, () => sim.Tick > horde.MarchTick + sim.Calendar.TicksPerDay, (int)sim.Calendar.TicksPerDay * 3);
        Assert.Equal(HordeStage.Declared, horde.Stage);

        table.PartiesList.RemoveAll(p => p.Id == raid);
        StepToHour(sim);
        Assert.Equal(HordeStage.Marching, horde.Stage);
    }

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void TheHordeComesNotBeforeItsDayAndAStrongholdThatFallsBeforeTheMarchCallsItOff()
    {
        // The real day floor: day 45.
        (Simulation real, _) = RaidTestWorld.NewTown(content: SimTestData.NoFirstRaidFloor);
        int strong = RaidTestWorld.AddCamp(real, Orc, garrison: 900, level: 2);
        SetRelation(real, -80);
        SetMight(real.World!, strong, RaceOf(real).SettlementLevels[2].Might);
        StepToHour(real);
        Assert.True(real.Now.Day < real.Content.Chief.Horde!.MinDay);
        Assert.True(real.World!.Factions.Horde.IsDefault);

        // Seen stone walls rouse the chief too; the stronghold burnt before the march calls the Horde off.
        (Simulation sim, _, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        world.Factions.Intel.Set(new IntelRecord(Orc, Core.Buildings.Building.PlayerSettlement, sim.Tick, -1, -1, 0, 0, 2, 0, false, [], 0, sim.Tick));
        StepToHour(sim);
        Assert.Equal(HordeStage.Declared, world.Factions.Horde.Stage);
        SetState(world, stronghold, SettlementState.Destroyed);
        StepToHour(sim);
        Assert.True(world.Factions.Horde.IsDefault);
        Assert.Empty(world.Factions.Parties);
    }

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void TheHeldSubjectsAndTheCampsOnTheMapStayHomeAndTheCapIsTheHordesOwn()
    {
        (Simulation sim, int camp, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        int subject = RaidTestWorld.AddCamp(sim, Orc, garrison: 240, level: 1);
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == subject);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { SubjugatedSinceTick = sim.Tick, State = SettlementState.Subjugated };

        // A hostile subject nobody holds joins; a soldier of the player near it holds it home.
        Assert.Equal([camp, stronghold, subject], HordeRules.Joiners(sim, Orc));
        SettlementRecord record = PlayerRaidTestWorld.Record(sim, subject);
        (int x, int y) = PlayerRaidTestWorld.InFront(sim, record, 10);
        CombatTestWorld.Soldier(sim, "guard", x, y);
        Assert.True(SubjugationRules.IsHeld(sim, PlayerRaidTestWorld.Record(sim, subject)));
        Assert.Equal([camp, stronghold], HordeRules.Joiners(sim, Orc));

        // A camp on the map fights where it stands.
        SetState(world, camp, SettlementState.Active);
        Assert.Equal([stronghold], HordeRules.Joiners(sim, Orc));
    }

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void TheHordeMarchesWithItsOwnCapAboveTheRaidsMostFighters()
    {
        (Simulation sim, _, int stronghold) = NewWorld();
        SetGarrison(sim.World!, stronghold, 20_000);
        Declare(sim, stronghold);
        HordeState horde = sim.World!.Factions.Horde;
        CombatTestWorld.StepUntil(sim, () => horde.Stage == HordeStage.Marching, (int)sim.Calendar.TicksPerDay * 2);
        Assert.Equal(Content.Chief.Horde!.Cap, horde.Fighters);
        Assert.True(horde.Fighters > Content.Raids.MaxFighters);
        Assert.True(Garrison(sim.World, stronghold) > 0); // the cap leaves the rest of the shares at home
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheHordeGoesThroughItsSaveBlockAndHashesAlike()
    {
        (Simulation sim, _, int stronghold) = NewWorld();
        GameWorld world = sim.World!;
        Assert.Null(world.Factions.Horde.Write());
        ulong before = sim.ComputeHashes().Combined;
        Declare(sim, stronghold);
        Assert.NotEqual(before, sim.ComputeHashes().Combined); // a declared Horde is in the hash

        HordeDto dto = world.Factions.Horde.Write()!;
        Assert.Equal("declared", dto.Stage);
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(dto, copy.World!.Factions.Horde.Write()); // the save carries the block (FactionsDto.Horde)
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        sim.Step(30);
        copy.Step(30);
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        // Broken blocks are refused and leave no Horde behind.
        Assert.NotNull(HordeState.Read(copy, dto with { Stage = "victorious" }));
        Assert.True(copy.World!.Factions.Horde.IsDefault);
        Assert.NotNull(HordeState.Read(copy, dto with { DeclaredTick = copy.Tick + 1 }));
        Assert.NotNull(HordeState.Read(copy, dto with { Stronghold = 999 }));
        Assert.NotNull(HordeState.Read(copy, dto with { Party = 7 }));
        Assert.NotNull(HordeState.Read(copy, dto with { Stage = "none" }));
        Assert.NotNull(HordeState.Read(copy, dto with { Stage = "marching" }));
        Assert.NotNull(HordeState.Read(copy, dto with { Failed = -1 }));
        Assert.True(copy.World.Factions.Horde.IsDefault);
        Assert.Null(HordeState.Read(copy, null));
    }

    // The v25 tail block through the real save (ADR 0007, 06_plan §1.7): saved half way to the march, the copy marches on the same tick with the
    // same fighters; saved again while it marches, the copy beats it off alike.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfADeclaredHordeGoesOnTickForTickThroughItsMarchAndItsEnd()
    {
        (Simulation sim, _, int stronghold) = NewWorld();
        Declare(sim, stronghold);
        HordeState horde = sim.World!.Factions.Horde;
        sim.Step((int)(sim.Calendar.TicksPerDay / 2));
        Assert.Equal(HordeStage.Declared, horde.Stage);

        Simulation copy = SiegeWorksTests.RoundTrip(sim); // the save carries the block (FactionsDto.Horde), byte for byte
        Assert.Equal(horde.Write(), copy.World!.Factions.Horde.Write());
        StepBoth(sim, copy, (int)(horde.MarchTick - sim.Tick) + 20);
        Assert.Equal(HordeStage.Marching, horde.Stage);
        Assert.Equal(horde.Write(), copy.World.Factions.Horde.Write());

        Simulation marching = SiegeWorksTests.RoundTrip(sim);
        GameWorld loaded = marching.World!;
        Assert.Equal(HordeStage.Marching, loaded.Factions.Horde.Stage);
        StepBoth(sim, marching, 20);
        EndParty(sim.World!, horde.Party, fallen: true);
        EndParty(loaded, loaded.Factions.Horde.Party, fallen: true);
        StepBoth(sim, marching, 5);
        Assert.Equal(HordeStage.Beaten, loaded.Factions.Horde.Stage);
        Assert.Equal(horde.Write(), loaded.Factions.Horde.Write());
    }

    // A quiet town with an orc camp (garrison 240) and an orc stronghold (the race's last level, its full garrison) in the far corner; the orcs'
    // relation at -80. Returns the camp and the stronghold.
    private static (Simulation Sim, int Camp, int Stronghold) NewWorld()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(content: Content);
        int camp = sim.World!.Factions.Settlements.Single(s => s.Faction == Orc).Id;
        int stronghold = RaidTestWorld.AddCamp(sim, Orc, garrison: RaceOf(sim).SettlementLevels[2].Garrison, level: 2);
        SetRelation(sim, -80);
        Assert.All(sim.World.Factions.Settlements, s => Assert.Equal(SettlementState.Strategic, s.State));
        return (sim, camp, stronghold);
    }

    // The stronghold roused by its might, then the next hour: the Horde is declared.
    private static void Declare(Simulation sim, int stronghold)
    {
        SetMight(sim.World!, stronghold, RaceOf(sim).SettlementLevels[2].Might);
        StepToHour(sim);
        Assert.Equal(HordeStage.Declared, sim.World!.Factions.Horde.Stage);
    }

    private static RaceDef RaceOf(Simulation sim) => FactionIds.RaceOf(sim.Content, Orc);

    private static void SetRelation(Simulation sim, int relation)
    {
        Assert.True(sim.Content.TryGetId(sim.Content.Factions.DebugReason, out DefId debug));
        int now = RelationRules.Get(sim, FactionIds.Player, Orc);
        if (now != relation)
        {
            Assert.True(RelationRules.Add(sim, FactionIds.Player, Orc, debug, 0, relation - now));
        }

        Assert.Equal(relation, RelationRules.Get(sim, FactionIds.Player, Orc));
    }

    private static int Garrison(GameWorld world, int id) => world.Factions.Settlements.Single(s => s.Id == id).Garrison;

    private static void SetMight(GameWorld world, int id, int might) => Change(world, id, s => s with { Might = might });

    private static void SetGarrison(GameWorld world, int id, int garrison) => Change(world, id, s => s with { Garrison = garrison });

    private static void SetState(GameWorld world, int id, SettlementState state) => Change(world, id, s => s with { State = state });

    private static void Change(GameWorld world, int id, Func<SettlementRecord, SettlementRecord> change)
    {
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == id);
        world.Factions.SettlementsList[at] = change(world.Factions.SettlementsList[at]);
    }

    private static void ClearCooldown(GameWorld world)
    {
        int at = world.Factions.StatesList.FindIndex(s => s.Faction == Orc);
        world.Factions.StatesList[at] = world.Factions.StatesList[at] with { CooldownUntilTick = 0 };
    }

    // The Horde's party leaves the map as RaidTactics.Finish leaves it: home-bound, with all its fighters fallen or only one of ten.
    private static void EndParty(GameWorld world, int id, bool fallen)
    {
        int at = world.Factions.PartiesList.FindIndex(p => p.Id == id);
        PartyRecord party = world.Factions.PartiesList[at];
        int count = RaidParty.CountOf(party.Composition);
        world.Factions.PartiesList[at] = fallen
            ? party with { State = PartyState.Returning, InitialCount = count, Fallen = party.Composition, Composition = [], ReturnTick = long.MaxValue }
            : party with { State = PartyState.Returning, InitialCount = 10, Fallen = [], ReturnTick = long.MaxValue };
    }

    // Steps both games tick by tick; their hashes stay equal.
    private static void StepBoth(Simulation sim, Simulation copy, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Step();
            copy.Step();
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the load.");
        }
    }

    // Steps to the first tick of the next game hour.
    private static void StepToHour(Simulation sim)
    {
        do
        {
            sim.Step();
        }
        while (sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) != sim.Tick);
    }
}
