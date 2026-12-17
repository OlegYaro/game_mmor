using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;
using Construction = Core.Buildings.Construction;
using TileOfEntity = Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The residents a raid carries off (concept rework step 3b, wave 3б.11, A2-19, <see cref="AbductionRules"/>): a retreating raider seizes a resident
/// next to him who is no soldier and in no shelter, never in the first raid, on the step of the theft or in a broken raid; killed before he is out, he
/// drops him; a raid that leaves on its own takes him to its source, where he waits without a term, eating nothing and counted by no newcomer, and its
/// way back shows rags; he comes home when his holder is taken; a stand left hands him on to its camp; everything saves and goes on alike.
/// </summary>
public sealed class AbductionTests
{
    private static AbductionDef Rules => SimTestData.Real.Raids.Abduction!;

    // A town whose first raid is behind it (the first raid's safety spent), with a raid of `points` engaged and turned to retreat.
    private static (Simulation Sim, PartyRecord Party) Retreating(bool firstRaidOver = true, int points = 120)
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        ForceRaid(sim, points);
        StepUntil(sim, PartyState.Engaged);
        PartyRecord party = Party(sim);
        if (firstRaidOver)
        {
            world.Factions.LastRaid = new LastRaidRecord(party.Source, Orc, party.EntryTile, 0, RaidOutcome.Retreated, 0);
        }

        Assert.True(RaidTactics.BeginRetreat(sim, world, party.Id));

        // The bell: the alarm is off, so the folk are out of their shelters (a sheltered one is never seized).
        AlarmRules.End(sim, "test");
        return (sim, Party(sim));
    }

    // A resident of `profession` put on a free tile next to `raider`.
    private static EntityId NextTo(Simulation sim, EntityId raider, string profession = "farmer")
    {
        (int x, int y) = TileOf(sim, raider);
        (int fx, int fy) = TileOfEntity.PassableAt(sim, x, y, 1);
        EntityId resident = JobTestWorld.SpawnIdle(sim, profession);
        TileOfEntity.Put(sim, resident, fx, fy);
        return resident;
    }

    // A farmer seized by the first raider of a retreating raid; returns the town, the party and the farmer.
    private static (Simulation Sim, PartyRecord Party, EntityId Farmer) Seized()
    {
        (Simulation sim, PartyRecord party) = Retreating();
        EntityId farmer = NextTo(sim, Members(sim, party)[0]);
        sim.Step();
        Assert.Single(sim.World!.Factions.Captives, c => c.Resident == farmer);
        return (sim, party, farmer);
    }

    // A farmer held at settlement `at` by the orcs (the record as a raid of its own leaves it), off the map.
    private static EntityId Hold(Simulation sim, int at)
    {
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Core.Travel.TravelRules.TakeOff(sim, world, farmer);
        world.Factions.CaptivesList.Add(new CaptiveRecord(world.Factions.NextCaptiveId++, Orc, FactionIds.Player, at, world.Combatants.Get(farmer).Unit, sim.Tick,
            Resident: farmer, Party: world.Factions.NextPartyId++));
        return farmer;
    }

    private static void StepHour(Simulation sim) => Factions.FactionTestWorld.StepTo(sim, sim.Tick + (sim.Calendar.TicksPerDay / Calendar.HoursPerDay));

    private static (int X, int Y) TileOf(Simulation sim, EntityId entity) => TileOfEntity.TileOf(sim, entity);

    private static (int X, int Y) MeetingTile(Simulation sim) => TileOfEntity.MeetingTile(sim);

    private static void StepUntil(Simulation sim, PartyState? state) => RaidTestWorld.StepUntil(sim, state);

    private static int Camp(Simulation sim) => sim.World!.Factions.Settlements[0].Id;

    private static void SetSettlement(Simulation sim, int id, Func<SettlementRecord, SettlementRecord> change)
    {
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == id);
        settlements[index] = change(settlements[index]);
    }

    private static bool OnMap(Simulation sim, EntityId resident) =>
        sim.World!.Residents.Get(resident).State != ResidentState.Travelling && (sim.World.Combatants.Get(resident).Flags & CombatantConditions.Sheltered) == 0;

    // A retreating raider seizes the farmer next to him: off the map, no mouth, no newcomer's count; the raid leaving on its own takes him to its
    // source, its way back shows rags and is the stronger for it; the letter's event names him.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-ECO-10")]
    public void ARaiderSeizesAResidentAndTheRaidLeavingOnItsOwnTakesHimToItsSource()
    {
        (Simulation sim, PartyRecord party) = Retreating();
        GameWorld world = sim.World!;
        List<EntityId> members = Members(sim, party);
        EntityId farmer = NextTo(sim, members[0]);
        int eaters = FoodSupply.Eaters(world);
        int residents = world.Residents.Count;
        sim.Step();

        CaptiveRecord taken = Assert.Single(world.Factions.Captives);
        Assert.Equal((Orc, FactionIds.Player, party.Source, farmer, party.Id), (taken.Holder, taken.Origin, taken.Settlement, taken.Resident, taken.Party));
        Assert.Contains(taken.Carrier, members);
        Assert.True(taken.IsAbducted);
        Assert.False(OnMap(sim, farmer));
        Assert.Equal(residents, world.Residents.Count); // he is still the town's
        Assert.Equal(eaters - 1, FoodSupply.Eaters(world));
        Assert.Equal(1, AbductionRules.Count(world));
        Assert.True(AbductionRules.IsAbducted(world, farmer));
        Assert.Equal(Construction.SettlementPopulation(sim) - 1, Arrivals.ComputeOdds(sim).Population);
        FactionEvent seized = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.ResidentAbducted);
        Assert.Equal((AbductionRules.Seized, party.Source, taken.Id, world.Residents.Get(farmer).Name), (seized.Reason, seized.Settlement, seized.Shift, seized.Total));
        Assert.Empty(AbductionRules.HeldAt(world, party.Source)); // still in the raider's hands

        // Only one a raid: a second farmer next to the raiders stays.
        EntityId second = NextTo(sim, Members(sim, party)[^1]);
        sim.Step();
        Assert.Single(world.Factions.Captives);
        Assert.True(OnMap(sim, second) || world.Residents.Get(second).State is ResidentState.Sheltered);

        StepUntil(sim, null);
        PartyRecord home = Party(sim);
        Assert.Equal(PartyState.Returning, home.State);
        Assert.Equal(RaidOutcome.Retreated, world.Factions.LastRaid!.Outcome);
        taken = Assert.Single(world.Factions.Captives);
        Assert.Equal((EntityId.None, party.Source), (taken.Carrier, taken.Settlement));
        Assert.Equal(taken, Assert.Single(AbductionRules.HeldAt(world, party.Source)));
        FactionEvent away = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.ResidentAbducted && e.Reason == AbductionRules.TakenAway);
        Assert.Equal((party.Source, taken.Id), (away.Settlement, away.Shift));

        // The way back shows rags, stronger by the cloth's bonus than the same way without him.
        RaidTrail trail = world.Factions.Trails.All.Last(t => t.Party == party.Id && t.Leg == TrailLeg.Retreat);
        Assert.Contains(trail.Marks, m => m.Kind == TrailMarkKind.Cloth);
        Assert.All(trail.Marks, m => Assert.Contains(m.Kind, new[] { TrailMarkKind.Cloth, TrailMarkKind.Halt }));
        RaidTrailDef rules = sim.Content.Raids.Trail!;
        int plain = TrailRules.RetreatStrengthOf(rules, RaidParty.CountOf(home.Composition), home.StacksTaken > 0, brokenWithFugitives: false);
        Assert.Equal(Math.Max(0, plain + Rules.ClothBonus + SearchRules.PersonalityStrength(sim, party.Source)), trail.Marks[0].Strength);
        Assert.True(AbductionRules.Carries(world, party.Id));
    }

    // His carrier killed before he is out, the farmer stands next to where the raider fell, the record gone; the second farmer is never seized after.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheCarrierKilledDropsHimWhereHeFell()
    {
        (Simulation sim, _, EntityId farmer) = Seized();
        GameWorld world = sim.World!;
        CaptiveRecord taken = world.Factions.Captives[0];
        (int cx, int cy) = TileOf(sim, taken.Carrier);
        int eaters = FoodSupply.Eaters(world);
        sim.Enqueue(new DevKillCommand(taken.Carrier));
        sim.Step();

        Assert.Empty(world.Factions.Captives);
        Assert.True(sim.Entities.IsAlive(farmer));
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(farmer).State);
        (int fx, int fy) = TileOf(sim, farmer);
        Assert.InRange(Math.Max(Math.Abs(fx - cx), Math.Abs(fy - cy)), 0, sim.Content.Travel.PlaceRadiusTiles);
        Assert.Equal(eaters + 1, FoodSupply.Eaters(world));
        FactionEvent freed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.ResidentFreed);
        Assert.Equal((AbductionRules.Rescued, 0, world.Residents.Get(farmer).Name), (freed.Reason, freed.Shift, freed.Total));

        // The raid has had its one: the raiders next to him take him no more.
        sim.Step(5);
        Assert.Empty(world.Factions.Captives);
        Assert.Equal(1, Party(sim).Seized);
    }

    // A raid broken by its losses (it counts as repelled) leaves him at the town's centre when it ends, though his carrier got out.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARepelledRaidLeavesHimAtTheCentre()
    {
        (Simulation sim, PartyRecord party, EntityId farmer) = Seized();
        GameWorld world = sim.World!;
        List<PartyRecord> parties = world.Factions.PartiesList;
        parties[0] = parties[0] with { Fallen = [new PartyUnitCount(party.Composition.Count > 0 ? party.Composition[0].Unit : Id("orc_warrior"), party.InitialCount)] };
        StepUntil(sim, null);

        Assert.Empty(AbductionRules.All(world)); // the plain captives of the repelled raid are the player's
        Assert.Equal(RaidOutcome.Repelled, world.Factions.LastRaid!.Outcome);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(farmer).State);
        (int mx, int my) = MeetingTile(sim);
        (int fx, int fy) = TileOf(sim, farmer);
        Assert.InRange(Math.Max(Math.Abs(fx - mx), Math.Abs(fy - my)), 0, sim.Content.Travel.PlaceRadiusTiles);
        Assert.Equal(AbductionRules.Rescued, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.ResidentFreed).Reason);
        Assert.False(AbductionRules.Carries(world, party.Id));
    }

    // Nobody is seized in the first raid on the player, by thieves, out of a broken raid, nor a soldier.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void NobodyIsSeizedInTheFirstRaidByThievesOutOfABrokenRaidNorASoldier()
    {
        (Simulation first, PartyRecord a) = Retreating(firstRaidOver: false);
        Assert.True(Rules.FirstRaidSafe);
        NextTo(first, Members(first, a)[0]);
        first.Step(3);
        Assert.Empty(first.World!.Factions.Captives);

        (Simulation thieves, PartyRecord b) = Retreating();
        int theft = TierOf(thieves, "edge");
        List<PartyRecord> parties = thieves.World!.Factions.PartiesList;
        parties[0] = parties[0] with { Tier = theft };
        NextTo(thieves, Members(thieves, b)[0]);
        thieves.Step(3);
        Assert.Empty(thieves.World.Factions.Captives);

        (Simulation broken, PartyRecord c) = Retreating();
        parties = broken.World!.Factions.PartiesList;
        parties[0] = parties[0] with { Fallen = [new PartyUnitCount(Id("orc_warrior"), c.InitialCount)] };
        Assert.True(RaidTactics.IsBroken(broken, parties[0]));
        NextTo(broken, Members(broken, c)[0]);
        broken.Step(3);
        Assert.Empty(broken.World.Factions.Captives);

        (Simulation guarded, PartyRecord d) = Retreating();
        EntityId guard = NextTo(guarded, Members(guarded, d)[0], "guard");
        guarded.Step(3);
        Assert.DoesNotContain(guarded.World!.Factions.Captives, r => r.Resident == guard);
    }

    // A villager of the militia is out of the shelters, no soldier: a retreating raider may seize him, and he leaves the militia like a fallen one; a
    // resident who shelters is never seized, nor one off with the hero (travelling), and the alarm leaves the one carried off alone.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AMilitiamanMayBeSeizedAndLeavesTheMilitiaButTheShelteredNever()
    {
        (Simulation sim, PartyRecord party) = Retreating();
        GameWorld world = sim.World!;
        List<EntityId> members = Members(sim, party);
        EntityId militiaman = NextTo(sim, members[0]);
        EntityId other = JobTestWorld.SpawnIdle(sim, "farmer");
        world.Combat.Militia = new MilitiaState(sim.Tick, sim.Tick + 5000, 2, militiaman.Index < other.Index ? [militiaman, other] : [other, militiaman]);
        sim.Step(2);

        Assert.Equal(militiaman, Assert.Single(world.Factions.Captives).Resident);
        Assert.Equal([other], world.Combat.Militia!.Members);

        // The bell rung again: the one carried off stays off the map, the alarm does not walk him to a shelter.
        AlarmRules.Raise(sim, AlarmReason.Manual);
        sim.Step(5);
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(militiaman).State);
        Assert.Null(AbductionRules.CheckOnLoad(sim));

        // A sheltered resident next to a raider of another retreating raid stays.
        (Simulation town, PartyRecord p) = Retreating();
        EntityId hidden = JobTestWorld.SpawnIdle(town, "farmer");
        AlarmRules.Raise(town, AlarmReason.Manual);
        CombatTestWorld.StepUntil(town, () => town.World!.Residents.Get(hidden).State == ResidentState.Sheltered, 600);
        (int rx, int ry) = TileOf(town, Members(town, p)[0]);
        (int hx, int hy) = TileOfEntity.PassableAt(town, rx, ry, 1);
        TileOfEntity.Put(town, hidden, hx, hy);
        town.Step(3);
        Assert.Empty(town.World!.Factions.Captives);
    }

    // The tier of the ladder whose objective is `objective` (1-based, as the party keeps it).
    private static int TierOf(Simulation sim, string objective)
    {
        IReadOnlyList<RaidTierDef> tiers = sim.Content.Raids.TierList;
        for (int i = 0; i < tiers.Count; i++)
        {
            if (tiers[i].Objective == objective)
            {
                return i + 1;
            }
        }

        throw new InvalidOperationException($"no tier goes for {objective}");
    }

    // He waits without a term: a hundred days on, held and no mouth, though the captives of the player go home after their days.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void HeWaitsWithoutATerm()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        world.Factions.GraceUntilTick = long.MaxValue / 4; // no raid in the hundred days
        EntityId farmer = Hold(sim, Camp(sim));
        Factions.FactionTestWorld.StepTo(sim, sim.Tick + (100L * sim.Calendar.TicksPerDay));
        int eaters = world.Residents.Values.ToArray().Count(r => r.State != ResidentState.Leaving) - 1;

        CaptiveRecord held = Assert.Single(world.Factions.Captives);
        Assert.Equal(farmer, held.Resident);
        Assert.True(sim.Entities.IsAlive(farmer));
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(farmer).State);
        Assert.Equal(eaters, FoodSupply.Eaters(world));
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.ResidentFreed);
    }

    // Every way his holder falls brings him home (plundered, burnt, destroyed, subjugated); a stand its clan leaves hands him on to its camp, a stand
    // the player took or one whose camp is gone lets him go home.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void HeComesHomeWhenHisHolderIsTakenAndGoesOnFromALeftStand()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        world.Factions.GraceUntilTick = long.MaxValue / 4;
        int camp = Camp(sim);

        // The player plundered or burnt it (PlunderRules, SubjugationRules call this).
        EntityId plundered = Hold(sim, camp);
        AbductionRules.OnHolderTaken(sim, world, camp);
        Assert.Empty(world.Factions.Captives);
        Assert.True(OnMap(sim, plundered));
        FactionEvent freed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.ResidentFreed);
        Assert.Equal((AbductionRules.Returned, camp), (freed.Reason, freed.Settlement));
        (int mx, int my) = MeetingTile(sim);
        (int fx, int fy) = TileOf(sim, plundered);
        Assert.InRange(Math.Max(Math.Abs(fx - mx), Math.Abs(fy - my)), 0, sim.Content.Travel.PlaceRadiusTiles);

        // Subjugated: the hourly pass.
        EntityId subjugated = Hold(sim, camp);
        SetSettlement(sim, camp, s => s with { SubjugatedSinceTick = sim.Tick });
        StepHour(sim);
        Assert.Empty(world.Factions.Captives);
        Assert.True(OnMap(sim, subjugated));
        SetSettlement(sim, camp, s => s with { SubjugatedSinceTick = FactionTable.Never });

        // A stand left by its clan hands him on to its camp; taken by the player, it lets him go.
        SettlementRecord c = world.Factions.Settlements[0];
        int standId = world.Factions.Settlements[^1].Id + 1;
        world.Factions.SettlementsList.Add(new SettlementRecord(standId, c.Faction, c.X - 6, c.Y - 6, 0, 100, 0, SettlementState.Strategic, FactionTable.Never,
            AssaultMode.None, FactionTable.Never, Kind: SettlementKind.Stand, Owner: camp, LeaveTick: sim.Tick + sim.Calendar.TicksPerDay));
        EntityId atStand = Hold(sim, standId);
        AbductionRules.OnStandLeft(sim, world, world.Factions.Settlements[^1], StandRules.LeftIdle);
        CaptiveRecord moved = Assert.Single(world.Factions.Captives);
        Assert.Equal((atStand, camp), (moved.Resident, moved.Settlement));
        Assert.Equal(2, world.FactionEvents.Count(e => e.Kind == FactionEventKind.ResidentFreed)); // moved on, not freed
        Assert.Equal(moved, Assert.Single(AbductionRules.HeldAt(world, camp)));

        // Destroyed (by any way): the hourly pass lets him go.
        SetSettlement(sim, camp, s => s with { State = SettlementState.Destroyed });
        StepHour(sim);
        Assert.Empty(world.Factions.Captives);
        Assert.True(OnMap(sim, atStand));
        SetSettlement(sim, camp, s => s with { State = SettlementState.Strategic });

        // A stand the player took (destroyed, no leave tick): home.
        SetSettlement(sim, standId, s => s with { State = SettlementState.Destroyed, LeaveTick = FactionTable.Never });
        EntityId atTaken = Hold(sim, standId);
        StepHour(sim);
        Assert.Empty(world.Factions.Captives);
        Assert.True(OnMap(sim, atTaken));

        // A stand left because its camp is gone: home.
        EntityId campGone = Hold(sim, standId);
        AbductionRules.OnStandLeft(sim, world, world.Factions.Settlements.Single(s => s.Id == standId), StandRules.LeftCampGone);
        Assert.Empty(world.Factions.Captives);
        Assert.True(OnMap(sim, campGone));
        Assert.Equal(5, world.FactionEvents.Count(e => e.Kind == FactionEventKind.ResidentFreed));
    }

    // A save while he is in the raider's hands and one while he is held go on tick for tick (the carrier, the way home, the rags, the release);
    // the load refuses a record whose resident walks the map.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWhileCarriedOffGoesOnTickForTick()
    {
        (Simulation a, PartyRecord party, _) = Seized();
        (Simulation b, _, _) = Seized();
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));

        a.Step(3);
        byte[] bytes = SaveGame.ToBytes(a);
        SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(a.World!.Factions.CaptureState(), copy.World!.Factions.CaptureState());
        Assert.NotEqual(EntityId.None, copy.World.Factions.Captives[0].Carrier);

        long end = a.Tick + 3000;
        while (a.Tick < end)
        {
            a.Step();
            copy.Step();
            if (a.Tick % 25 == 0 || a.World.Factions.Parties.Count == 0 || a.World.Factions.Parties[0].State != PartyState.Retreating)
            {
                Assert.True(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {a.Tick}: {a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes())} differs after the load.");
            }
        }

        Assert.Equal(EntityId.None, Assert.Single(a.World.Factions.Captives).Carrier);
        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.ResidentAbducted && e.Reason == AbductionRules.TakenAway);

        // Held: save, load, take the holder, alike.
        byte[] held = SaveGame.ToBytes(a);
        Simulation again = SaveGame.Read(held, a.Content).Simulation!;
        Assert.Equal(held, SaveGame.ToBytes(again));
        foreach (Simulation sim in new[] { a, again })
        {
            AbductionRules.OnHolderTaken(sim, sim.World!, party.Source);
            sim.Step(50);
        }

        Assert.Empty(a.World.Factions.Captives);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(again.ComputeHashes()));

        // A record whose resident walks the map does not load.
        (Simulation bad, _, EntityId farmer) = Seized();
        ref Resident r = ref bad.World!.Residents.Get(farmer);
        r = r with { State = ResidentState.Idle };
        SaveLoadResult refused = SaveGame.Read(SaveGame.ToBytes(bad), bad.Content);
        Assert.False(refused.Succeeded);
    }

    // The table refuses a record that is half a resident carried off, and the hash shows one only while there is one.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheTableChecksTheRecordsAndHashesThemOnlyWhileOneIsCarriedOff()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        EntityId farmer = Hold(sim, Camp(sim));
        FactionTableState state = world.Factions.CaptureState();
        Assert.Null(FactionTable.Check(state, sim.Content, world.Size));

        CaptiveRecord c = state.CaptiveList[0];
        foreach (CaptiveRecord bad in new[]
        {
            c with { Origin = Orc, Holder = FactionIds.Player },
            c with { Party = 0 },
            c with { Settlement = 9999 },
            c with { Source = c.Settlement },
            c with { Resident = EntityId.None },
            c with { Resident = new EntityId(farmer.Index, 0) },
        })
        {
            Assert.NotNull(FactionTable.Check(state with { Captives = [bad] }, sim.Content, world.Size));
        }

        Assert.Equal(TrailMarkKind.Cloth, (TrailMarkKind)(RaidTrailNames.MarkKinds.Count - 1));
        Assert.Equal("cloth", RaidTrailNames.MarkKinds[(int)TrailMarkKind.Cloth]);

        // The carrier lives only in the block behind the marker: changing it changes the hash.
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        captives[0] = captives[0] with { Carrier = sim.World!.HeroEntity };
        Assert.NotNull(before.FindFirstMismatch(sim.ComputeHashes()));
    }
}
