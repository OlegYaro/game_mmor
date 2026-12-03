using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Loads reach the storage (FR-ECO-01, FR-NPC-06): in an early settlement on the real data every kind of work hands its
/// load in, and a load that cannot reach a storage says why instead of "waiting for work" and is handed in once the way
/// is free again; a resident the player assigns to a building while it carries something hands the load in first.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StorageDeliveryTests(ITestOutputHelper output)
{
    // One hand-in seen from the outside: who, which job brought the load, what and how much, when.
    private readonly record struct HandIn(EntityId Resident, string Job, string Item, int Count, long Tick);

    // Steps `ticks` ticks and records every load a resident hands in at a storage: a resident walking to a storage whose
    // load got smaller in the tick. The job of a delivered load is the last board job the resident had.
    // `full`: the first tick in which no storage had room for wood any more, or -1.
    private static List<HandIn> Watch(Simulation sim, int ticks, out long full)
    {
        GameWorld world = sim.World!;
        DefId wood = Item(sim, "wood");
        full = -1;
        var seen = new List<HandIn>();
        var before = new Dictionary<EntityId, ResidentJob>();
        var origin = new Dictionary<EntityId, JobKind>();
        for (int t = 0; t < ticks; t++)
        {
            foreach (EntityId r in world.Residents.Entities)
            {
                ResidentJob job = world.Jobs.Get(r);
                before[r] = job;
                if (job.Kind is not (JobKind.None or JobKind.Deliver))
                {
                    origin[r] = job.Kind;
                }
            }

            sim.Step();
            if (full < 0 && Storages.RefusalOf(sim, wood) == StorageRefusal.Full)
            {
                full = sim.Tick;
            }

            foreach ((EntityId r, ResidentJob was) in before)
            {
                if (!world.Jobs.TryGet(r, out ResidentJob now) || was.Phase != JobPhase.ToStorage || now.CarryCount >= was.CarryCount)
                {
                    continue;
                }

                JobKind kind = was.Kind == JobKind.Deliver && origin.TryGetValue(r, out JobKind last) ? last : was.Kind;
                seen.Add(new HandIn(r, JobKinds.NameOf(kind), sim.Content.Get(was.CarryItem).Id, was.CarryCount - now.CarryCount, sim.Tick));
            }
        }

        return seen;
    }

    // Ticks between consecutive hand-ins of the same resident.
    private static long[] Gaps(IEnumerable<HandIn> handIns) =>
        [.. handIns.GroupBy(h => h.Resident).SelectMany(g => g.Zip(g.Skip(1), (a, b) => b.Tick - a.Tick))];

    private static long Median(long[] values)
    {
        long[] sorted = [.. values.Order()];
        return sorted[sorted.Length / 2];
    }

    private static string ProfessionOf(Simulation sim, EntityId resident) => sim.Content.Get(sim.World!.Residents.Get(resident).Profession).Id;

    // Occupies every free tile around the storage's footprint with a stand-in wall, so nobody can walk up to it; returns
    // the wall and its tiles.
    private static (EntityId Wall, List<(int X, int Y)> Tiles) WallIn(Simulation sim, EntityId storage)
    {
        GameWorld world = sim.World!;
        Building building = world.Buildings.Get(storage);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        EntityId wall = sim.Entities.Create();
        var tiles = new List<(int, int)>();
        for (int y = building.Y - 1; y <= building.Y + height; y++)
        {
            for (int x = building.X - 1; x <= building.X + width; x++)
            {
                bool ring = x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height;
                if (ring && world.Map.Terrain.Contains(x, y) && !world.Tiles.IsOccupied(x, y))
                {
                    Assert.True(world.Tiles.TryOccupy(x, y, wall));
                    tiles.Add((x, y));
                }
            }
        }

        return (wall, tiles);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void EveryKindOfWorkInAnEarlySettlementHandsItsLoadIn()
    {
        // The vein map: a campfire, the storage, a field, a mine on the ore vein and a sawmill with wood in the storage
        // and an unlimited order.
        (Simulation sim, EntityId storage) = MineJobTests.NewVeinSettlement();
        Build(sim, "field");
        (int mx, int my) = MineJobTests.MineSpot(sim);
        EntityId mine = Place(sim, "mine", mx, my, give: false);
        StepUntilActive(sim, mine);
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 60);
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
        sim.Step();

        // Two lumberjacks, a stonemason, three farmers and three builders; the sawmill takes the third builder by itself (step 1,
        // A1-05: more than two laborers are free) and the player presses "+" twice on the mine (the nearest free residents become
        // a miner each).
        string[] professions = ["lumberjack", "lumberjack", "stonemason", "farmer", "farmer", "farmer", "builder", "builder", "builder"];
        EntityId[] residents = [.. professions.Select(p => Spawn(sim, p))];
        Assert.Equal("craftsman", sim.Content.Get(sim.World!.Residents.Get(Assert.Single(WorkCrews.Of(sim.World, sawmill))).Profession).Id);
        foreach (EntityId building in new[] { mine, mine })
        {
            Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(building, 1)).Result);
        }

        long start = sim.Tick;
        List<HandIn> handIns = Watch(sim, 40_000, out long full); // about 67 minutes of play at normal speed

        // The numbers behind the owner's "nobody carries anything to the storage" (printed, not asserted: balance).
        output.WriteLine($"carryCapacity {sim.Content.Economy.CarryCapacity}, {sim.Calendar.TicksPerDay} ticks per game day");
        foreach (EntityId r in residents)
        {
            HandIn[] own = [.. handIns.Where(h => h.Resident == r)];
            string first = own.Length == 0 ? "never" : $"{own[0].Tick - start} ticks: {own[0].Count} {own[0].Item} ({own[0].Job})";
            output.WriteLine($"{r} {ProfessionOf(sim, r),-11} first hand-in {first}, {own.Length} hand-ins");
        }

        foreach (IGrouping<string, HandIn> job in handIns.GroupBy(h => h.Job).OrderBy(g => g.First().Tick))
        {
            HandIn[] all = [.. job];
            long[] gaps = Gaps(all);
            string between = gaps.Length == 0 ? "" : $", between hand-ins of one resident median {Median(gaps)} max {gaps.Max()} ticks";
            output.WriteLine($"{job.Key,-7} first after {all[0].Tick - start,5} ticks, {all.Length,3} hand-ins, {all.Sum(h => h.Count),4} items, mean load {all.Average(h => h.Count):0.0}{between}");
        }

        output.WriteLine(full < 0 ? "the storage still takes wood" : $"the storage is full for wood after {full - start} ticks");

        // Every resident handed loads in, and so did every kind of work.
        Assert.All(residents, r => Assert.Contains(handIns, h => h.Resident == r));
        foreach (string job in new[] { "chop", "quarry", "forage", "farm", "mine", "craft" })
        {
            Assert.Contains(handIns, h => h.Job == job);
        }

        // A load is never more than a resident carries, and the loads are small enough to come in every few minutes
        // (owner's target of 23.10.2026: a hand-in every 1 to 5 minutes of work, plus the walk): every kind of work hands
        // its first load in within six minutes, and one resident's hand-ins of it are no further apart than that in the
        // median. With a load of 20 the field and the mine took 9 to 10 minutes for both.
        const long SixMinutes = 3_600;
        Assert.All(handIns, h => Assert.InRange(h.Count, 1, sim.Content.Economy.CarryCapacity));
        foreach (IGrouping<string, HandIn> job in handIns.Where(h => h.Job != "deliver").GroupBy(h => h.Job))
        {
            Assert.True(job.First().Tick - start <= SixMinutes, $"{job.Key}: first hand-in after {job.First().Tick - start} ticks");
            long[] gaps = Gaps(job);
            Assert.True(gaps.Length == 0 || Median(gaps) <= SixMinutes, $"{job.Key}: median {(gaps.Length == 0 ? 0 : Median(gaps))} ticks between hand-ins");
        }
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ALoadNoStorageCanBeReachedForSaysSoAndIsHandedInOnceTheWayIsFree()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1));
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.Working);

        // The only storage gets walled in while the lumberjack chops: with a full load it cannot walk up to it, bans it
        // and stands idle with the load. The storage has room and takes wood, so the settlement-wide reason is none; the
        // resident's own reason is that no storage can be reached (not "waiting for work").
        (EntityId wall, List<(int X, int Y)> tiles) = WallIn(sim, storage);
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.None && JobOf(sim, lumberjack).IsCarrying, limit: 5_000);
        ReservationTarget into = ReservationTarget.OfBuilding(ReservationLayer.Storage, storage);
        Assert.True(sim.World!.Reservations.IsBanned(lumberjack, into, sim.Tick));
        Assert.Equal(StorageRefusal.None, Storages.RefusalOf(sim, Item(sim, "wood")));
        Assert.Equal(StorageRefusal.Unreachable, JobBoard.LoadRefusal(sim, lumberjack));
        Assert.DoesNotContain(sim.World.EconomyEvents, e => e.Kind is EconomyEventKind.ItemRefused or EconomyEventKind.StoragesFull);

        // The way is free again: once the ban ends the load goes in, and the status clears.
        foreach ((int x, int y) in tiles)
        {
            Assert.True(sim.World.Tiles.Release(x, y, wall));
        }

        int load = JobOf(sim, lumberjack).CarryCount;
        StepUntil(sim, () => Stored(sim, storage, "wood") > 0, limit: sim.Content.Economy.JobRetryCooldownTicks + sim.Content.Economy.IdleThinkMaxIntervalTicks + 2_000);
        Assert.Equal(load, Stored(sim, storage, "wood"));
        Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(sim, lumberjack));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ASecondStorageTakesTheWorkTheFullFirstOneHasNoRoomFor()
    {
        // The first storage is full: the lumberjack stands with empty hands and "no room in the storages".
        (Simulation sim, EntityId first) = NewSettlement();
        Fill(sim, first, "stone", 50 * 19);
        Fill(sim, first, "berries", 100);
        EntityId lumberjack = Spawn(sim, "lumberjack");
        sim.Step(20);
        Assert.Equal(StorageRefusal.Full, JobBoard.IdleRefusal(sim, lumberjack));

        // The player builds a second storage (any number may stand): the status clears and full loads go into it.
        EntityId second = Build(sim, "storage");
        Assert.Equal(2, sim.World!.Buildings.Values.ToArray().Count(b => sim.Content.Get(b.Def).Id == "storage"));
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, lumberjack));
        StepUntil(sim, () => Stored(sim, second, "wood") == sim.Content.Economy.CarryCapacity, limit: 10_000);
        Assert.Equal(0, Stored(sim, first, "wood"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-SAVE-02")]
    public void ALoadLargerThanTheCarryCapacityFromAnOlderSaveIsDeliveredWhole()
    {
        // A save made while carryCapacity was 20 holds a lumberjack chopping with 18 wood; the capacity is 10 now. The
        // action ends without taking more (nothing negative is asked of the tree), and all 18 go to the storage.
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1));
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.Working);
        int load = sim.Content.Economy.CarryCapacity + 8;
        ref ResidentJob job = ref sim.World!.Jobs.Get(lumberjack);
        job = job with { CarryItem = Item(sim, "wood"), CarryCount = load };
        long gathered = sim.World.Ledger.Get(LedgerFlow.Gathered, Item(sim, "wood"));

        StepUntil(sim, () => Stored(sim, storage, "wood") > 0, limit: 5_000);
        Assert.Equal(load, Stored(sim, storage, "wood"));
        Assert.Equal(gathered, sim.World.Ledger.Get(LedgerFlow.Gathered, Item(sim, "wood")));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AResidentAssignedToAFieldWhileItCarriesWoodHandsTheWoodInFirst()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId field = Build(sim, "field");
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1));
        StepUntil(sim, () => JobOf(sim, lumberjack) is { Phase: JobPhase.Working, CarryCount: > 0 });

        // "+" takes no lumberjack (wave 1b); the player picks it: it becomes a farmer, its chop job ends, the wood stays with it.
        Assert.Equal(BuildResult.NoFreeLaborer, Order(sim, new AssignWorkerCommand(field, 1)).Result);
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignResidentCommand(field, lumberjack)).Result);
        Assert.Equal("farmer", ProfessionOf(sim, lumberjack));
        int load = JobOf(sim, lumberjack).CarryCount;
        Assert.True(load > 0);

        // It delivers the wood first, then goes to work on the field.
        Assert.Equal(JobKind.Deliver, JobOf(sim, lumberjack).Kind);
        StepUntil(sim, () => Stored(sim, storage, "wood") == load, limit: 2_000);
        StepUntil(sim, () => JobOf(sim, lumberjack) is { Kind: JobKind.Farm, Building: var b } && b == field, limit: 2_000);
    }
}
