using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The raid party on the map (slice C3, FR-WAR-05, G5): objectives at the center, fight on contact, retreat at half the
/// fighters or after the siege time, one stack per survivor from storages within 40 tiles, the loot lost to the
/// settlement, the end of the raid.
/// </summary>
public sealed class RaidTacticsTests
{
    private static ContentCatalog Data => SimTestData.Real;

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheFightersHeadForTheMeetingTilesNearestToTheirEntry()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        PartyRecord party = ForceRaid(sim, 150);
        StepUntil(sim, PartyState.Engaged);
        GameWorld world = sim.World!;
        List<EntityId> members = Members(sim, party);
        Assert.Equal(5, members.Count);

        // Four orders a tick: four now, the fifth in the next tick.
        Assert.Equal(RaidTactics.OrdersPerTick, members.Count(m => world.CombatOrders.Has(m)));
        sim.Step();
        IReadOnlyList<int> objectives = RaidTactics.ObjectiveTiles(sim, world, Party(sim));
        for (int k = 0; k < members.Count; k++)
        {
            CombatOrder order = world.CombatOrders.Get(members[k]);
            Assert.Equal((CombatOrderKind.Objective, objectives[k % objectives.Count]), (order.Kind, order.Tile));
        }

        Assert.Equal(Arrivals.MeetingTiles(sim).Count, objectives.Count);
    }

    /// <summary>
    /// Seen in the raid bot run (<c>bot_raid_12</c>): a ring tile of the center shut in by the buildings next to it is passable but cut
    /// off; every raider given it as its objective stood at its entry tile until the raid went home (so no raid of that run was ever
    /// beaten). The objectives are the meeting tiles the party can get to from its entry.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void NoRaiderHeadsForAMeetingTileShutInNextToTheCenter()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        PartyRecord party = ForceRaid(sim, 150);
        GameWorld world = sim.World!;
        int size = world.Size;
        int shut = Arrivals.MeetingTiles(sim).OrderBy(t => Distance(t, party.EntryTile, size)).ThenBy(t => t).First();
        world.Pathfinder.SetRaise(shut % size, shut / size, 2); // a cliff: still passable, but nobody gets onto it
        StepUntil(sim, PartyState.Engaged);
        sim.Step(2);

        IReadOnlyList<int> objectives = RaidTactics.ObjectiveTiles(sim, world, Party(sim));
        Assert.DoesNotContain(shut, objectives);
        Assert.Equal(Arrivals.MeetingTiles(sim).Count - 1, objectives.Count);
        List<EntityId> members = Members(sim, party);
        Assert.All(members, m =>
        {
            Assert.NotEqual(shut, world.CombatOrders.Get(m).Tile);
            Assert.True(world.Movers.Get(m).IsMoving, "A raider stands at its entry tile.");
        });
    }

    private static long Distance(int tile, int other, int size) =>
        (((tile % size) - (other % size)) * ((tile % size) - (other % size))) + (((tile / size) - (other / size)) * ((tile / size) - (other / size)));

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    public void AnUndefendedTownLosesALoadPerRaiderAndTheLootIsLost()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 2);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 200);
        PartyRecord party = ForceRaid(sim, 90);
        long heldBefore = world.Inventories.Get(storage).Backpack.Sum(slot => (long)slot.Count);
        long lostBefore = TotalLost(sim);
        StepUntil(sim, PartyState.Retreating);
        StepUntil(sim, null);

        PartyRecord home = Party(sim);
        Assert.Equal(PartyState.Returning, home.State);
        Assert.Equal(3, RaidParty.CountOf(home.Composition));
        FactionEvent retreated = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidRetreated);
        int taken = world.CombatEvents.Count(e => e.Kind == CombatEventKind.LootTaken);
        Assert.Equal(3, taken);
        Assert.Equal(taken, retreated.Total); // one load per thief (step 2 wave 2.3г)

        // The loot left with the raiders: lost to the settlement, exactly what left the storage, at most a load of
        // RaidBalanceDef.LootPerFighter items per raider.
        long carried = heldBefore - world.Inventories.Get(storage).Backpack.Sum(slot => (long)slot.Count);
        Assert.InRange(carried, 1, 3L * sim.Content.Raids.LootPerFighter);
        Assert.Equal(lostBefore + carried, TotalLost(sim));
        Assert.Empty(Members(sim, home));
        Assert.Equal(0, sim.World!.PartyMembers.Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheRaidersRetreatAtHalfTheirNumber()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        PartyRecord party = ForceRaid(sim, 180);
        StepUntil(sim, PartyState.Engaged);
        List<EntityId> members = Members(sim, party);
        Assert.Equal(6, members.Count);

        // Two of six down: they press on; the third makes it half, and they turn back.
        sim.Enqueue(new DevKillCommand(members[0]));
        sim.Enqueue(new DevKillCommand(members[1]));
        sim.Step(2);
        Assert.Equal(PartyState.Engaged, Party(sim).State);
        sim.Enqueue(new DevKillCommand(members[2]));
        sim.Step(2);
        Assert.Equal(PartyState.Retreating, Party(sim).State);
        Assert.All(Members(sim, party), m => Assert.Equal(CombatOrderKind.Retreat, sim.World!.CombatOrders.Get(m).Kind));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheRaidersRetreatAfterSixHoursOnTheMap()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        PartyRecord party = ForceRaid(sim, 60);
        StepUntil(sim, PartyState.Engaged);

        // The hero leaves the shelter and stands in the corner away from the raid: a defender that never meets the raiders,
        // so the town is not undefended and only the time turns them back.
        sim.Enqueue(new HeroShelterCommand(false));
        sim.Step();
        int corner = party.EntryTile % 64 > 32 ? 1 : 62;
        (int hx, int hy) = CombatTestWorld.PassableNear(sim, corner, party.EntryTile / 64 > 32 ? 1 : 62);
        CombatTestWorld.Put(sim, world.HeroEntity, hx, hy);
        Factions.FactionTestWorld.StepTo(sim, party.ArriveTick + Data.Raids.MaxSiegeTicks - 1);
        Assert.Equal(PartyState.Engaged, Party(sim).State);
        Assert.True(RaidTactics.HasDefenders(sim, world));
        sim.Step();
        Assert.Equal(PartyState.Retreating, Party(sim).State);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AStorageFartherThanFortyTilesIsNotLooted()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 30);
        PartyRecord party = ForceRaid(sim, 60);
        StepUntil(sim, PartyState.Engaged);

        // The raiders stand in the map corner farthest from the storage, beyond forty tiles.
        Building building = world.Buildings.Get(storage);
        (int fx, int fy) = new[] { (1, 1), (62, 1), (1, 62), (62, 62) }
            .Select(c => CombatTestWorld.PassableNear(sim, c.Item1, c.Item2))
            .MaxBy(c => Storages.DistanceSquared(Data, building, c.X, c.Y));
        Assert.True(Storages.DistanceSquared(Data, building, fx, fy) > (long)Data.Raids.LootRadiusTiles * Data.Raids.LootRadiusTiles);
        List<EntityId> members = Members(sim, party);
        foreach (EntityId m in members)
        {
            CombatTestWorld.Put(sim, m, fx, fy);
        }

        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        Assert.All(members, m => Assert.Equal(-1, world.CombatOrders.Get(m).Tile)); // the ways are searched within the budget
        sim.Step();
        Assert.All(members, m => Assert.Equal(party.EntryTile, world.CombatOrders.Get(m).Tile));
        StepUntil(sim, null);
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.LootTaken);
        Assert.Equal(0, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidRetreated).Total);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-01")]
    public void GuardsBeatASmallRaidAndTheRaidIsOver()
    {
        (Simulation sim, _) = NewTown(villagers: 2, guards: 4);
        PartyRecord party = ForceRaid(sim, 30);
        StepUntil(sim, PartyState.Engaged);
        StepUntil(sim, null, 20_000);
        GameWorld world = sim.World!;
        Assert.Empty(world.Factions.Parties);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.RaidDefeated && e.Shift == party.Id);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EnemyKilled);
        FactionState orc = world.Factions.States.First(s => s.Faction == Orc);
        Assert.Equal(sim.Tick + Data.Raids.CooldownTicks, orc.CooldownUntilTick);
        Assert.Equal(sim.Tick, orc.LastRaidEndTick);
    }

    // Wave 2, MOT-021: kill the thief, get the goods back — what it carried goes into the storages, nothing is lost.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARaiderKilledWithItsLootGivesItBack()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 30);
        PartyRecord party = ForceRaid(sim, 60);
        StepUntil(sim, PartyState.Engaged);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        CombatTestWorld.StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.LootTaken), 3000);
        EntityId thief = world.CombatEvents.First(e => e.Kind == CombatEventKind.LootTaken).Subject;
        Inventory pack = world.Inventories.Get(thief);
        Assert.Equal(1, pack.UsedStacks);
        long lost = TotalLost(sim);
        string item = world.CombatEvents.First(e => e.Kind == CombatEventKind.LootTaken).Name;
        Assert.Equal("berries", item); // the most valuable stack: a hundred berries (worth 1 each) before thirty wood (К5)
        int stored = JobTestWorld.Stored(sim, storage, item);
        int carried = pack.Backpack.Sum(slot => slot.Count);
        sim.Enqueue(new DevKillCommand(thief));
        sim.Step(2);
        Assert.False(sim.Entities.IsAlive(thief));
        Assert.Equal(lost, TotalLost(sim));
        Assert.Equal(stored + carried, JobTestWorld.Stored(sim, storage, item));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.LootReturned && e.Subject == thief && e.Name == item);
        Assert.Equal(1, RaidParty.CountOf(world.Factions.Parties[0].FallenList)); // the thief counts among the raid's fallen
    }

    // A raider that leaves the map with its loot takes it away for good (counted lost and in the raid's stacks).
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARaiderThatGetsAwayWithItsLootTakesItAndTheRaidCountsIt()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 30);
        PartyRecord party = ForceRaid(sim, 60);
        StepUntil(sim, PartyState.Engaged);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        long lost = TotalLost(sim);
        StepUntil(sim, null);
        PartyRecord home = Party(sim);
        Assert.Equal(PartyState.Returning, home.State);
        Assert.True(home.StacksTaken >= 1);
        Assert.True(TotalLost(sim) > lost);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.RaidRetreated && e.Total == home.StacksTaken);
    }

    private static long TotalLost(Simulation sim)
    {
        long total = 0;
        for (int v = 1; v <= sim.Content.Count; v++)
        {
            total += sim.World!.Ledger.Get(LedgerFlow.Lost, new DefId(v));
        }

        return total;
    }
}
