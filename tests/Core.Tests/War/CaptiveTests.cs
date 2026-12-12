using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Captives of a repelled raid (wave 6, plan «живой мир» п. 3, К18, <see cref="CaptiveRules"/>): a share of the fallen raiders is taken
/// captive up to the cap, never a resident; setting one free and its ransom move the relation (and give the good factions their
/// <c>friend_of_evil</c>), the ransom comes from the faction's treasury; a captive is let go after its days; everything saves and goes on
/// alike, and two runs take the same captives.
/// </summary>
public sealed class CaptiveTests
{
    private static CaptivesBalanceDef Rules => SimTestData.Real.Captives;

    // The real data without the first raid's floor and with room for every captive a large raid gives (the share itself, not the cap).
    private static readonly Lazy<ContentCatalog> _roomy = new(() => SimTestData.WithFiles(
        ("balance/raids.json", json => json.Replace("\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal)),
        ("balance/captives.json", json => json.Replace("\"maxCaptives\": 3,", "\"maxCaptives\": 64,", StringComparison.Ordinal))));

    // A raid of `points` comes, every fighter of it is killed on the map; returns the party as it was engaged and the tick it ended.
    private static PartyRecord RepelRaid(Simulation sim, int points)
    {
        GameWorld world = sim.World!;
        ForceRaid(sim, points);
        StepUntil(sim, PartyState.Engaged);
        PartyRecord party = Party(sim);
        foreach (EntityId member in Members(sim, party))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Count == 0, 200);
        return party;
    }

    // The fallen of a party that can be taken captive (no engine), by unit.
    private static Dictionary<DefId, int> Takeable(Simulation sim, PartyRecord party) =>
        party.Composition.Where(c => sim.Content.Get<UnitDef>(c.Unit).Engine is null).GroupBy(c => c.Unit).ToDictionary(g => g.Key, g => g.Sum(c => c.Count));

    // A captive of the orcs the player holds, taken now.
    private static CaptiveRecord Hold(Simulation sim, string unit = "orc_warrior")
    {
        GameWorld world = sim.World!;
        var captive = new CaptiveRecord(world.Factions.NextCaptiveId++, FactionIds.Player, Orc, Core.Buildings.Building.PlayerSettlement, Id(unit), sim.Tick);
        world.Factions.CaptivesList.Add(captive);
        return captive;
    }

    private static void SetTreasury(Simulation sim, int settlement, int gold)
    {
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == settlement);
        settlements[index] = settlements[index] with { Treasury = gold };
    }

    private static int TreasuryOf(Simulation sim, int settlement) => sim.World!.Factions.Settlements.Single(s => s.Id == settlement).Treasury;

    private static CombatEvent LastRejection(Simulation sim) => sim.World!.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);

    // A repelled raid gives up its share of the fallen (the whole part, the remainder by the party's roll), units that fell, held by the
    // player in its settlement, never residents; with the real cap of three no more are held.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-02")]
    public void ARepelledRaidGivesItsShareOfTheFallenAsCaptives()
    {
        (Simulation sim, _) = NewTown(villagers: 1, garrison: 1000, content: _roomy.Value);
        GameWorld world = sim.World!;
        int residents = world.Residents.Count;
        PartyRecord party = RepelRaid(sim, 360);
        Dictionary<DefId, int> fallen = Takeable(sim, party);
        int expected = CaptiveRules.ShareOf(sim, party.Id, fallen.Values.Sum());
        Assert.True(expected >= 3, $"a raid of {fallen.Values.Sum()} gives {expected} captives");
        long whole = (long)fallen.Values.Sum() * Rules.TakeShareStartPermille / 1000;
        Assert.InRange(expected, whole, whole + 1);

        Assert.Equal(expected, world.Factions.Captives.Count);
        Assert.Equal(expected + FactionTable.FirstCaptiveId, world.Factions.NextCaptiveId);
        long ended = world.FactionEvents.Single(e => e.Kind == FactionEventKind.RaidRepelled).Tick;
        Assert.All(world.Factions.Captives, c => Assert.Equal((FactionIds.Player, Orc, Core.Buildings.Building.PlayerSettlement, ended),
            (c.Holder, c.Origin, c.Settlement, c.TakenTick)));
        foreach (IGrouping<DefId, CaptiveRecord> byUnit in world.Factions.Captives.GroupBy(c => c.Unit))
        {
            Assert.True(fallen.TryGetValue(byUnit.Key, out int count) && byUnit.Count() <= count, $"{sim.Content.Get(byUnit.Key).Id} fell");
        }

        FactionEvent taken = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptivesTaken);
        Assert.Equal((Orc, party.Source, expected, expected, ended), (taken.Faction, taken.Settlement, taken.Shift, taken.Total, taken.Tick));
        Assert.Equal(residents, world.Residents.Count); // К18: a captive is no resident

        // The real cap: the same raid in the real data leaves three.
        (Simulation real, _) = NewTown(villagers: 1, garrison: 1000);
        RepelRaid(real, 360);
        Assert.Equal(Rules.MaxCaptives, real.World!.Factions.Captives.Count);
        Assert.Equal(Rules.MaxCaptives, real.World.FactionEvents.Single(e => e.Kind == FactionEventKind.CaptivesTaken).Total);

        // A second raid finds the cap full: none more, no event.
        RepelRaid(real, 360);
        Assert.Equal(Rules.MaxCaptives, real.World.Factions.Captives.Count);
        Assert.Single(real.World.FactionEvents, e => e.Kind == FactionEventKind.CaptivesTaken);
    }

    // No fallen, or only engines fallen: no captive and no event; the share of nothing is nothing; one held below the cap leaves room for two.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void NoCaptiveIsTakenWhenNoneFell()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        PartyRecord party = ForceRaid(sim, 120);
        Assert.Equal(0, CaptiveRules.ShareOf(sim, party.Id, 0));
        Assert.Equal(0, CaptiveRules.OnRaidRepelled(sim, world, party with { Fallen = [] }));
        Assert.Equal(0, CaptiveRules.OnRaidRepelled(sim, world, party with { Fallen = [new PartyUnitCount(Id("orc_ram"), 5)] }));
        Assert.Empty(world.Factions.Captives);
        Assert.Equal(FactionTable.FirstCaptiveId, world.Factions.NextCaptiveId);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.CaptivesTaken);

        Hold(sim);
        Assert.Equal(Rules.MaxCaptives - 1, CaptiveRules.OnRaidRepelled(sim, world, party with { Fallen = [new PartyUnitCount(Id("orc_warrior"), 40)] }));
        Assert.Equal(Rules.MaxCaptives, world.Factions.Captives.Count);
        Assert.All(world.Factions.Captives.Skip(1), c => Assert.Equal(Id("orc_warrior"), c.Unit));
    }

    // Setting a captive free: it is gone, +8 with the orcs about its number, and the good humans get their friend_of_evil with the player.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-FAC-03")]
    public void SettingACaptiveFreeMovesTheRelationAndTheGoodFactionsMindIt()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        CaptiveRecord captive = Hold(sim);
        int orcBefore = RelationRules.Get(sim, FactionIds.Player, Orc);
        int humanBefore = RelationRules.Get(sim, FactionIds.Player, Human);
        Assert.Null(CaptiveRules.WhyNotRelease(sim, captive.Id));

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Release));
        sim.Step();

        Assert.Empty(world.Factions.Captives);
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Orc), p => p.Reason == Rules.ReleasedReason);
        Assert.Equal((8, captive.Id), (part.Delta, part.Param));
        Assert.Equal(orcBefore + 8, RelationRules.Get(sim, FactionIds.Player, Orc));
        int penalty = -(8 * sim.Content.Factions.EvilFriendshipPenaltyPermille / 1000);
        RelationPart mirror = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == sim.Content.Factions.FriendOfEvilReason);
        Assert.Equal((penalty, Orc), (mirror.Delta, mirror.Param));
        Assert.Equal(humanBefore + penalty, RelationRules.Get(sim, FactionIds.Player, Human));
        FactionEvent freed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveReleased);
        Assert.Equal((Orc, Rules.ReleasedReason, 8, captive.Id), (freed.Faction, freed.Reason, freed.Shift, freed.Total));

        // The same number again: refused, nothing changes.
        int modifiers = RelationRules.Breakdown(sim, FactionIds.Player, Orc).Count;
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Release));
        sim.Step();
        Assert.Equal((CaptiveOrderCommand.KindName, CaptiveRules.NoCaptive), (LastRejection(sim).Name, LastRejection(sim).Reason));
        Assert.Equal(modifiers, RelationRules.Breakdown(sim, FactionIds.Player, Orc).Count);
        Assert.Equal(CaptiveOrderCommand.KindName, new CaptiveOrderCommand(1, CaptiveOrder.Release).Kind);
        Assert.Equal(CaptiveRules.NoCaptive, CaptiveRules.WhyNot(sim, captive.Id, CaptiveOrder.Release));

        // An order the game does not know is refused with its reason.
        Hold(sim);
        sim.Enqueue(new CaptiveOrderCommand(world.Factions.Captives[0].Id, (CaptiveOrder)99));
        sim.Step();
        Assert.Equal((CaptiveOrderCommand.KindName, CaptiveRules.UnknownOrder), (LastRejection(sim).Name, LastRejection(sim).Reason));
        Assert.Equal(CaptiveRules.UnknownOrder, CaptiveRules.WhyNot(sim, world.Factions.Captives[0].Id, (CaptiveOrder)99));
        Assert.Single(world.Factions.Captives);
    }

    // Step 4, wave 4.18 (A3-30): a captive orc made a master stays and teaches the mine's shoring — no relation moves, it leaves the
    // captives; a wolf is no master, and with nothing left to teach the order is refused.
    [Fact]
    [Trait("Req", "A3-30")]
    public void ACaptiveMasterTeachesTheShoringAndIsRefusedWhenNoMasterOrNothingIsLeft()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        CaptiveRecord wolf = Hold(sim, "wolf");
        Assert.Equal(CaptiveRules.NoMaster, CaptiveRules.WhyNot(sim, wolf.Id, CaptiveOrder.Apprentice));
        CaptiveRecord captive = Hold(sim);
        int orcBefore = RelationRules.Get(sim, FactionIds.Player, Orc);
        Assert.Null(CaptiveRules.WhyNot(sim, captive.Id, CaptiveOrder.Apprentice));
        Assert.Equal("apprentice", CaptiveOrderNames.Orders[(int)CaptiveOrder.Apprentice]);

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Apprentice));
        sim.Step();
        Assert.Equal([wolf.Id], world.Factions.Captives.Select(c => c.Id));
        Assert.Equal(["mine_shoring"], world.Chief.Techs);
        Assert.Equal(orcBefore, RelationRules.Get(sim, FactionIds.Player, Orc));
        FactionEvent taught = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveApprenticed);
        Assert.Equal(("mine_shoring", captive.Id), (taught.Reason, taught.Total));
        Assert.Equal(2, Core.Heroes.WarTrophyRules.MineDays(sim, 4));

        // Nothing left to teach: refused with its reason, the captive stays.
        CaptiveRecord second = Hold(sim, "orc_archer");
        Assert.Equal(CaptiveRules.NothingToLearn, CaptiveRules.WhyNot(sim, second.Id, CaptiveOrder.Apprentice));
        sim.Enqueue(new CaptiveOrderCommand(second.Id, CaptiveOrder.Apprentice));
        sim.Step();
        Assert.Equal((CaptiveOrderCommand.KindName, CaptiveRules.NothingToLearn), (LastRejection(sim).Name, LastRejection(sim).Reason));
        Assert.Equal(2, world.Factions.Captives.Count);
        Assert.Equal(CaptiveRules.NoCaptive, CaptiveRules.WhyNot(sim, 9999, CaptiveOrder.Apprentice));
    }

    // The ransom: the richest orc camp pays the data's gold into the player's treasury (counted as ransom), +3 with the orcs and the
    // humans' friend_of_evil; refused while no camp holds that much, and for an unknown number.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-ECO-12")]
    public void ARansomComesFromTheFactionsTreasuryAndIsRefusedWhenItIsPoor()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        int poor = world.Factions.Settlements.Single(s => s.Faction == Orc).Id;
        int rich = AddCamp(sim, Orc);
        SetTreasury(sim, poor, Rules.RansomGoldPerUnit - 1);
        SetTreasury(sim, rich, 0);
        CaptiveRecord captive = Hold(sim);

        Assert.Equal(CaptiveRules.FactionPoor, CaptiveRules.WhyNotRansom(sim, captive.Id));
        int gold = world.Treasury;
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Ransom));
        sim.Step();
        Assert.Equal((CaptiveOrderCommand.KindName, CaptiveRules.FactionPoor), (LastRejection(sim).Name, LastRejection(sim).Reason));
        Assert.Single(world.Factions.Captives);
        Assert.Equal(gold, world.Treasury);
        Assert.Equal(CaptiveRules.NoCaptive, CaptiveRules.WhyNotRansom(sim, captive.Id + 1));

        SetTreasury(sim, poor, Rules.RansomGoldPerUnit);
        SetTreasury(sim, rich, Rules.RansomGoldPerUnit * 3);
        int humanBefore = RelationRules.Get(sim, FactionIds.Player, Human);
        Assert.True(Treasury.TryGetGold(sim.Content, out DefId goldItem));
        long ledger = world.Ledger.Get(LedgerFlow.Ransom, goldItem);
        gold = world.Treasury;
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Ransom));
        sim.Step();

        Assert.Empty(world.Factions.Captives);
        Assert.Equal(gold + Rules.RansomGoldPerUnit, world.Treasury);
        Assert.Equal(ledger + Rules.RansomGoldPerUnit, world.Ledger.Get(LedgerFlow.Ransom, goldItem));
        Assert.Equal((Rules.RansomGoldPerUnit, Rules.RansomGoldPerUnit * 2), (TreasuryOf(sim, poor), TreasuryOf(sim, rich)));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Orc), p => p.Reason == Rules.RansomedReason);
        Assert.Equal((3, captive.Id), (part.Delta, part.Param));
        int penalty = -(3 * sim.Content.Factions.EvilFriendshipPenaltyPermille / 1000);
        Assert.Equal(humanBefore + penalty, RelationRules.Get(sim, FactionIds.Player, Human));
        FactionEvent ransomed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveRansomed);
        Assert.Equal((Orc, rich, Rules.RansomedReason, 3, Rules.RansomGoldPerUnit), (ransomed.Faction, ransomed.Settlement, ransomed.Reason, ransomed.Shift, ransomed.Total));

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Ransom));
        sim.Step();
        Assert.Equal((CaptiveOrderCommand.KindName, CaptiveRules.NoCaptive), (LastRejection(sim).Name, LastRejection(sim).Reason));
    }

    // A captive held its days is let go in the first hour tick after them, without any modifier; while held it eats a resident's ration,
    // and the factions window shows it with its days and the ransom.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-ECO-10")]
    public void ACaptiveIsLetGoAfterItsDaysAndEatsWhileHeld()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        long need = FoodSupply.DailyNeed(sim);
        CaptiveRecord captive = Hold(sim);
        Assert.Equal(need + sim.Content.Economy.FoodPerResidentPerDay, FoodSupply.DailyNeed(sim));
        Assert.Equal(1, CaptiveRules.HeldCount(sim));

        // An orc's captive of the player's (the frame's other side) is neither counted, eaten for nor let go.
        world.Factions.CaptivesList.Add(new CaptiveRecord(world.Factions.NextCaptiveId++, Orc, FactionIds.Player, world.Factions.Settlements[0].Id,
            Id("unit_villager"), sim.Tick));
        Assert.Equal(1, CaptiveRules.HeldCount(sim));
        Assert.Equal(CaptiveRules.NoCaptive, CaptiveRules.WhyNotRelease(sim, captive.Id + 1));

        int ticksPerDay = sim.Calendar.TicksPerDay;
        FactionCaptiveView view = Assert.Single(FactionsView.Build(sim).Single(f => f.Faction == Orc).Captives);
        Assert.Equal((captive.Id, "orc", "orc_warrior", 0, Rules.HoldDays, Rules.RansomGoldPerUnit), (view.Id, view.RaceId, view.Unit, view.DaysHeld, view.DaysLeft, view.Ransom));
        Assert.Equal(CaptiveRules.WhyNotRansom(sim, captive.Id), view.RansomRefusal);
        Assert.All(FactionsView.Build(sim).Where(f => f.Faction != Orc), f => Assert.Empty(f.Captives));
        sim.Step(ticksPerDay + 1);
        view = FactionsView.Build(sim).Single(f => f.Faction == Orc).Captives.Single();
        Assert.Equal((1, Rules.HoldDays - 1), (view.DaysHeld, view.DaysLeft));

        long release = CaptiveRules.ReleaseTickOf(sim, captive);
        Assert.Equal(captive.TakenTick + ((long)Rules.HoldDays * ticksPerDay), release);
        int modifiers = RelationRules.Breakdown(sim, FactionIds.Player, Orc).Count;
        CombatTestWorld.StepUntil(sim, () => !world.Factions.Captives.Contains(captive), (Rules.HoldDays * ticksPerDay) + ticksPerDay);
        Assert.InRange(sim.Tick, release, release + (ticksPerDay / Calendar.HoursPerDay));
        CalendarDate now = sim.Now;
        Assert.Equal(sim.Calendar.FirstTickOf(now.Day, now.Hour), sim.Tick);
        FactionEvent letGo = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveLetGo);
        Assert.Equal((Orc, Rules.HoldDays, captive.Id), (letGo.Faction, letGo.Shift, letGo.Total));
        Assert.Equal(modifiers, RelationRules.Breakdown(sim, FactionIds.Player, Orc).Count(p => p.Reason != Rules.ReleasedReason));
        Assert.DoesNotContain(RelationRules.Breakdown(sim, FactionIds.Player, Orc), p => p.Reason == Rules.ReleasedReason || p.Reason == Rules.RansomedReason);
        Assert.Single(world.Factions.Captives); // the orcs' captive stays
        Assert.Equal(need, FoodSupply.DailyNeed(sim));
    }

    // Two runs of the same repelled raid take the same captives and hash alike; a save while they are held loads, saves the same bytes
    // and goes on tick for tick through a release, a ransom and the letting go.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void CaptivesAreDeterministicAndASaveWhileHeldGoesOnAlike()
    {
        (Simulation a, _) = NewTown(villagers: 1, garrison: 1000);
        (Simulation b, _) = NewTown(villagers: 1, garrison: 1000);
        RepelRaid(a, 360);
        RepelRaid(b, 360);
        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.World!.Factions.Captives, b.World!.Factions.Captives);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        Assert.Equal(Rules.MaxCaptives, a.World.Factions.Captives.Count);

        SetTreasury(a, a.World.Factions.Settlements[0].Id, Rules.RansomGoldPerUnit * 2);
        a.Step(50);
        byte[] bytes = SaveGame.ToBytes(a);
        SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(a.World.Factions.CaptureState(), copy.World!.Factions.CaptureState());

        int first = a.World.Factions.Captives[0].Id;
        int second = a.World.Factions.Captives[1].Id;
        long end = CaptiveRules.ReleaseTickOf(a, a.World.Factions.Captives[2]) + a.Calendar.TicksPerDay;
        long commands = a.Tick + 200;
        while (a.Tick < end)
        {
            foreach (Simulation sim in new[] { a, copy })
            {
                if (sim.Tick == commands)
                {
                    sim.Enqueue(new CaptiveOrderCommand(first, CaptiveOrder.Release));
                    sim.Enqueue(new CaptiveOrderCommand(second, CaptiveOrder.Ransom));
                }

                sim.Step();
            }

            if (a.Tick % 50 == 0 || a.Tick <= commands + 2 || a.World.Factions.Captives.Count != copy.World.Factions.Captives.Count)
            {
                Assert.True(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {a.Tick}: {a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes())} differs after the load.");
            }
        }

        Assert.Empty(a.World.Factions.Captives);
        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.CaptiveReleased);
        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.CaptiveRansomed);
        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.CaptiveLetGo);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }
}
