using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The loot lies at the raiders' camp (concept rework step 3b, wave 3б.13, A2-18, <see cref="LootRules"/>): what a raid carried off goes home with it and
/// lies at its source for a week; the player who plunders or burns that place in time takes it back with a fifth more; a stand its clan left hands it
/// to its camp; a holder gone or a raid that never came home drops it; everything saves and goes on alike.
/// </summary>
public sealed class LootHeldTests
{
    private static SearchRewardsDef Rules => SimTestData.Real.Raids.SearchRewards!;

    // A town robbed by a raid of 90 points (three thieves, one load each) whose survivors walk home; no other raid comes.
    private static (Simulation Sim, EntityId Storage, PartyRecord Party) Robbed()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 2);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        PartyRecord party = ForceRaid(sim, 90);
        sim.World!.Factions.GraceUntilTick = long.MaxValue / 4;
        StepUntil(sim, PartyState.Retreating);
        StepUntil(sim, null);
        return (sim, storage, Party(sim));
    }

    private static void StepTo(Simulation sim, long tick) => Factions.FactionTestWorld.StepTo(sim, tick);

    private static long Hour(Simulation sim) => sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

    private static int Wood(Simulation sim, EntityId storage) =>
        sim.World!.Inventories.Get(storage).Backpack.Where(s => !s.IsEmpty && s.Item == Id("wood")).Sum(s => s.Count);

    private static int Items(Simulation sim, EntityId storage) => sim.World!.Inventories.Get(storage).Backpack.Where(s => !s.IsEmpty).Sum(s => s.Count);

    // Every load in the packs of the thieves who walked off is the raid's, bound for its source; once the survivors are home it lies there a week,
    // then it is eaten up. The camp's might grew by the raid at the homecoming, as before.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-07")]
    public void TheLoadsGoHomeWithTheRaidAndLieAtItsCampForAWeek()
    {
        (Simulation sim, EntityId storage, PartyRecord party) = Robbed();
        GameWorld world = sim.World!;
        Assert.Equal(PartyState.Returning, party.State);
        Assert.Equal(7, Rules.LootKeepDays);
        Assert.Equal(200, Rules.LootReturnBonusPermille);

        IReadOnlyList<LootLot> lots = world.Factions.LootHeld.All;
        Assert.Equal(party.StacksTaken, lots.Count); // one load per thief who walked off with goods
        Assert.All(lots, l => Assert.Equal((party.Source, party.Id, FactionTable.Never), (l.Holder, l.Party, l.HeldTick)));
        Assert.Equal(200 - Wood(sim, storage), lots.Where(l => l.Item == Id("wood")).Sum(l => l.Count));
        Assert.Equal(lots.Count, LootRules.CarriedBy(world, party.Id));
        Assert.Empty(LootRules.HeldAt(world, party.Source)); // still on the way

        StepTo(sim, party.ReturnTick + 1);
        Assert.Empty(world.Factions.Parties);
        IReadOnlyList<LootLot> held = LootRules.HeldAt(world, party.Source);
        Assert.Equal(party.StacksTaken, held.Count);
        Assert.All(held, l => Assert.Equal((0, party.ReturnTick), (l.Party, l.HeldTick)));
        long eaten = party.ReturnTick + (Rules.LootKeepDays * sim.Calendar.TicksPerDay);
        Assert.Equal(eaten, LootRules.FirstEatenTick(sim, party.Source));

        StepTo(sim, eaten - Hour(sim));
        Assert.Equal(party.StacksTaken, LootRules.HeldAt(world, party.Source).Count);
        StepTo(sim, eaten + Hour(sim));
        Assert.True(world.Factions.LootHeld.IsDefault);
        Assert.Equal(FactionTable.Never, LootRules.FirstEatenTick(sim, party.Source));
    }

    // Plundering or burning the holder in time brings every load back into the storages with a fifth more; the letter's event counts them.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void TakingTheHolderInTimeBringsTheLoadsBackWithAFifthMore()
    {
        (Simulation sim, EntityId storage, PartyRecord party) = Robbed();
        GameWorld world = sim.World!;
        StepTo(sim, party.ReturnTick + 1);
        int before = Items(sim, storage);
        int carried = LootRules.HeldAt(world, party.Source).Sum(l => l.Count);
        int back = LootRules.HeldAt(world, party.Source).Sum(l => LootRules.WithBonus(Rules, l.Count));
        Assert.True(back > carried, $"{back} back for {carried} carried");

        LootRules.OnHolderTaken(sim, world, party.Source); // PlunderRules calls it for a plunder and for a burning

        Assert.True(world.Factions.LootHeld.IsDefault);
        Assert.Equal(before + back, Items(sim, storage));
        FactionEvent recovered = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.LootRecovered);
        Assert.Equal((party.Source, party.StacksTaken), (recovered.Settlement, recovered.Shift));
        Assert.True(recovered.Total >= back);
        Assert.Equal(12, LootRules.WithBonus(Rules, 10));

        // Taken again, nothing more comes.
        LootRules.OnHolderTaken(sim, world, party.Source);
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.LootRecovered);
    }

    // A stand its clan left hands its loads to its camp; a holder destroyed by anyone else, a stand the player took, or a raid gone from the table drops them.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ALeftStandHandsItsLoadsToItsCampAndAGoneHolderDropsThem()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        world.Factions.GraceUntilTick = long.MaxValue / 4;
        SettlementRecord camp = world.Factions.Settlements[0];
        int stand = camp.Id + 1;
        world.Factions.SettlementsList.Add(new SettlementRecord(stand, camp.Faction, camp.X - 6, camp.Y - 6, 0, 100, 0, SettlementState.Destroyed, FactionTable.Never,
            AssaultMode.None, FactionTable.Never, Kind: SettlementKind.Stand, Owner: camp.Id, LeaveTick: sim.Tick));
        LootHeld held = world.Factions.LootHeld;
        held.Add(new LootLot(stand, 0, Id("wood"), 5, sim.Tick));
        held.Add(new LootLot(camp.Id, world.Factions.NextPartyId++, Id("wood"), 4, FactionTable.Never)); // a raid not in the table
        StepTo(sim, sim.Tick + Hour(sim) + 1);

        LootLot moved = Assert.Single(held.All);
        Assert.Equal((camp.Id, 5), (moved.Holder, moved.Count));
        Assert.Equal(moved, Assert.Single(LootRules.HeldAt(world, camp.Id)));

        // The camp destroyed by another hand: gone. A stand the player took (no leave tick): gone too.
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        settlements[0] = settlements[0] with { State = SettlementState.Destroyed };
        StepTo(sim, sim.Tick + Hour(sim));
        Assert.True(held.IsDefault);

        settlements[^1] = settlements[^1] with { LeaveTick = FactionTable.Never };
        held.Add(new LootLot(stand, 0, Id("wood"), 5, sim.Tick));
        StepTo(sim, sim.Tick + Hour(sim));
        Assert.True(held.IsDefault);
    }

    // A save while the raid carries the loads home and one while they lie at the camp go on tick for tick (the homecoming, the eating); the hash shows
    // them only while there are some; the load refuses a load of an unknown place, good or count.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWhileTheLoadsAreHeldGoesOnTickForTick()
    {
        (Simulation a, _, PartyRecord party) = Robbed();
        Assert.False(a.World!.Factions.LootHeld.IsDefault);
        foreach (long until in new[] { party.ReturnTick + 1, party.ReturnTick + (Rules.LootKeepDays * a.Calendar.TicksPerDay) + (2 * Hour(a)) })
        {
            byte[] bytes = SaveGame.ToBytes(a);
            SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(copy));
            Assert.Equal(a.World.Factions.LootHeld.All, copy.World!.Factions.LootHeld.All);
            while (a.Tick < until)
            {
                a.Step();
                copy.Step();
                if (a.Tick % 500 == 0 || a.Tick == until)
                {
                    Assert.True(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {a.Tick}: {a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes())} differs after the load.");
                }
            }
        }

        Assert.True(a.World.Factions.LootHeld.IsDefault);

        // The hash shows a load only while there is one.
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        Core.Determinism.SubsystemHashes empty = sim.ComputeHashes();
        world.Factions.LootHeld.Add(new LootLot(world.Factions.Settlements[0].Id, 0, Id("wood"), 3, sim.Tick));
        Assert.NotNull(empty.FindFirstMismatch(sim.ComputeHashes()));
        Core.Determinism.SubsystemHashes one = sim.ComputeHashes();
        world.Factions.LootHeld.Set(0, world.Factions.LootHeld.All[0] with { Count = 4 });
        Assert.NotNull(one.FindFirstMismatch(sim.ComputeHashes()));
        world.Factions.LootHeld.RemoveAt(0);
        Assert.Null(empty.FindFirstMismatch(sim.ComputeHashes()));

        // A bad block does not load.
        int campId = world.Factions.Settlements[0].Id;
        foreach (LootLotDto bad in new[]
        {
            new LootLotDto(9999, 0, "wood", 3, 0),
            new LootLotDto(campId, 0, "no_such_good", 3, 0),
            new LootLotDto(campId, 0, "wood", 0, 0),
            new LootLotDto(campId, 0, "wood", 3, sim.Tick + 1),
            new LootLotDto(campId, 1, "wood", 3, 0),
            new LootLotDto(campId, world.Factions.NextPartyId, "wood", 3, FactionTable.Never),
        })
        {
            Assert.NotNull(LootHeld.Read(sim, [bad]));
            Assert.True(world.Factions.LootHeld.IsDefault);
        }

        Assert.Null(LootHeld.Read(sim, [new LootLotDto(campId, 0, "wood", 3, 0)]));
        Assert.Single(world.Factions.LootHeld.All);
    }

    // The player's own raids carry nothing for the clans; without the data's rewards nothing is kept.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void NothingIsKeptWithoutTheRewardsOrForThePlayersOwnParty()
    {
        ContentCatalog bare = SimTestData.WithFile("balance/raids.json", json => System.Text.RegularExpressions.Regex.Replace(json, @",\s*""searchRewards"": \{[^}]*\}", string.Empty));
        Assert.Null(bare.Raids.SearchRewards);
        (Simulation sim, EntityId storage) = NewTown(villagers: 2, content: bare);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        PartyRecord party = ForceRaid(sim, 90);
        StepUntil(sim, PartyState.Retreating);
        StepUntil(sim, null);
        Assert.True(Party(sim).StacksTaken > 0);
        Assert.True(sim.World!.Factions.LootHeld.IsDefault);
        Assert.Equal(0, CampWatch.WarnBonus(sim, sim.World, sim.World.Factions.Settlements[0], sim.World.Factions.Settlements[0]));
        Assert.Equal(Scouting.NoScouting, CampWatch.WhyNot(sim, EntityId.None, party.Source));
    }
}
