using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Jobs;

/// <summary>Helpers for job board, storage and food tests on the small real game of the building tests (64², the hero test seed).</summary>
internal static class JobTestWorld
{
    /// <summary>
    /// The real data without arrivals (the morning chance 0) and without the trades' automatic want, so only spawned residents live
    /// in the test settlements and they keep the trades they were given.
    /// </summary>
    private static readonly Lazy<ContentCatalog> _quiet = new(() => WithoutAutoWants(Residents.ResidentTestWorld.WithEconomy(Residents.ResidentTestWorld.NoArrivals)));

    /// <summary>The real data, except that nobody arrives on their own and no trade takes laborers by itself.</summary>
    public static ContentCatalog Quiet => _quiet.Value;

    private static readonly Lazy<ContentCatalog> _quietArmed = new(() => WithoutAutoWants(Core.Tests.Sim.SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals),
        ("balance/combat.json", json => json.Replace("\"baseTier\": 1,", "\"baseTier\": 3,", StringComparison.Ordinal)))));

    /// <summary>
    /// <see cref="Quiet"/> where every forge arms by its level (wave 4: as if its smith were at it): the combat stands measure the
    /// weapon tier of a forge level, the smith's rule is the business of <c>SpecialistWorkTests</c>.
    /// </summary>
    public static ContentCatalog QuietArmed => _quietArmed.Value;

    private static readonly Lazy<ContentCatalog> _openPlanting = new(() => WithoutAutoWants(Core.Tests.Sim.SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals),
        ("balance/regrowth.json", json => json
            .Replace("\"plantEdgeTrees\": 1", "\"plantEdgeTrees\": 0", StringComparison.Ordinal)
            .Replace("\"plantOnForestGround\": true", "\"plantOnForestGround\": false", StringComparison.Ordinal)
            .Replace("\"plantFarRadius\": 40", "\"plantFarRadius\": 0", StringComparison.Ordinal)
            .Replace("\"plantBuildingDistance\": 12", "\"plantBuildingDistance\": 0", StringComparison.Ordinal)))));

    /// <summary>
    /// <see cref="Quiet"/> where a sapling may go to any free tile near its felled tree (the planting place of iteration 2: no
    /// forest edge, only the tiles around a building kept free), so the planting mechanics can be watched next to the settlement;
    /// the edge and the distance to the buildings (step 1, A1-17) have their own tests in <c>PlantJobTests</c>.
    /// </summary>
    public static ContentCatalog OpenPlanting => _openPlanting.Value;

    /// <summary>A new 64² game of the hero test seed with a built campfire and storage near the hero (no residents).</summary>
    public static (Simulation Sim, EntityId Storage) NewSettlement(ContentCatalog? content = null, bool storage = true)
    {
        Simulation sim = NewGame(content ?? Quiet);
        Build(sim, "campfire");
        return (sim, storage ? Build(sim, "storage") : EntityId.None);
    }

    /// <summary>Spawns a resident of <paramref name="profession"/> at the center and returns it.</summary>
    public static EntityId Spawn(Simulation sim, string profession) => Residents.ResidentTestWorld.Spawn(sim, profession);

    public static ResidentJob JobOf(Simulation sim, EntityId resident) => sim.World!.Jobs.Get(resident);

    /// <summary>True for the gold item, which lives in the treasury since wave 1b.</summary>
    public static bool IsGold(string item) => string.Equals(item, Core.Economy.FoodSupply.TaxItem, StringComparison.Ordinal);

    public static DefId Item(Simulation sim, string id)
    {
        Assert.True(sim.Content.TryGetId(id, out DefId item));
        return item;
    }

    /// <summary>
    /// How many <paramref name="item"/> lie in <paramref name="storage"/>; for gold (wave 1b: no stored item any more) the
    /// settlement's treasury.
    /// </summary>
    public static int Stored(Simulation sim, EntityId storage, string item) =>
        IsGold(item) ? sim.World!.Treasury : sim.World!.Inventories.Get(storage).Count(Item(sim, item));

    /// <summary>How many <paramref name="item"/> lie in every storage together; for gold the treasury (wave 1b).</summary>
    public static int StoredEverywhere(Simulation sim, string item)
    {
        GameWorld world = sim.World!;
        if (IsGold(item))
        {
            return world.Treasury;
        }

        int total = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if (world.Inventories.TryGet(owners[i], out Inventory stock))
            {
                total += stock.Count(Item(sim, item));
            }
        }

        return total;
    }

    /// <summary>How many <paramref name="item"/> the residents carry.</summary>
    public static int Carried(Simulation sim, string item)
    {
        DefId id = Item(sim, item);
        return sim.World!.Jobs.Values.ToArray().Where(j => j.CarryItem == id).Sum(j => j.CarryCount);
    }

    /// <summary>
    /// Puts items straight into a storage (no command, no tick), onto the item's one pile (step 2 wave 2.3г); the storage must
    /// have the room in units. Gold goes into the treasury (wave 1b).
    /// </summary>
    public static void Fill(Simulation sim, EntityId storage, string item, int count)
    {
        if (IsGold(item))
        {
            sim.World!.Treasury += count;
            return;
        }

        Assert.True(count <= RoomLeft(sim, storage), $"{storage} has room for {RoomLeft(sim, storage)} items, not {count}.");
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.AddPile(Item(sim, item), count);
    }

    /// <summary>Fills the rest of <paramref name="storage"/>'s capacity with <paramref name="item"/>; returns how many went in.</summary>
    public static int FillUp(Simulation sim, EntityId storage, string item)
    {
        int room = RoomLeft(sim, storage);
        Fill(sim, storage, item, room);
        return room;
    }

    /// <summary>The items <paramref name="storage"/> may still hold: its capacity in units less its stock (loads on their way not counted).</summary>
    public static int RoomLeft(Simulation sim, EntityId storage) =>
        Storages.CapacityOf(sim.Content, sim.World!.Buildings.Get(storage)) - Storages.TotalStored(sim.World, storage);

    /// <summary>Sets every priority of <paramref name="resident"/> at once (straight into the component).</summary>
    public static void SetPriorities(Simulation sim, EntityId resident, params (JobKind Kind, int Priority)[] priorities)
    {
        var set = default(WorkPriorities);
        foreach ((JobKind kind, int priority) in priorities)
        {
            set = set.With(kind, priority);
        }

        ref Resident r = ref sim.World!.Residents.Get(resident);
        r = r with { Priorities = set };
    }

    /// <summary>
    /// The priority of one job type of <paramref name="resident"/>, straight into the component (step 2 wave 2.3в: no order sets a
    /// priority any more); 0 ends a running job of that type at once, its load staying, as the removed order did.
    /// </summary>
    public static void SetPriority(Simulation sim, EntityId resident, JobKind kind, int priority)
    {
        ref Resident r = ref sim.World!.Residents.Get(resident);
        r = r with { Priorities = r.Priorities.With(kind, priority) };
        if (priority == 0 && JobOf(sim, resident).Kind == kind)
        {
            JobRules.HoldForCombat(sim, sim.World, resident, sim.Tick);
        }
    }

    /// <summary>
    /// Keeps <paramref name="resident"/> off all work: every priority 0, straight into the component (step 2 wave 2.3в: no order
    /// sets a priority any more), and a running job ends at once (its load stays, as a fight ends it); then one tick. A trade's
    /// resident without any priority does no work, not even hands work (<see cref="JobRules"/>).
    /// </summary>
    public static void ForbidAllWork(Simulation sim, EntityId resident)
    {
        SetPriorities(sim, resident);
        JobRules.HoldForCombat(sim, sim.World!, resident, sim.Tick);
        sim.Step();
        Assert.Equal(JobKind.None, JobOf(sim, resident).Kind);
    }

    /// <summary>
    /// Spawns a resident of <paramref name="profession"/> that never works (<see cref="ForbidAllWork"/>). A laborer (wave 1b,
    /// <c>builder</c>) has no priorities to forbid; it stays idle while it finds no hands work, so the settlement's food limit is
    /// set to 0 first (no help on the fields, no berries) — set it back for a test that farms.
    /// </summary>
    public static EntityId SpawnIdle(Simulation sim, string profession)
    {
        if (profession == Laborer)
        {
            sim.Enqueue(new SetStockLimitCommand("food", 0));
            sim.Step();
        }

        EntityId resident = Spawn(sim, profession);
        ForbidAllWork(sim, resident);
        return resident;
    }

    /// <summary>The laborers' profession id (wave 1b): the pool "+" takes from.</summary>
    public const string Laborer = "builder";

    /// <summary>Sets every skill of <paramref name="resident"/> to <paramref name="level"/> (ties of "+" go to the distance, then the id).</summary>
    public static void SetSkills(Simulation sim, EntityId resident, int level)
    {
        ref Core.Residents.Resident r = ref sim.World!.Residents.Get(resident);
        r = r with { Skills = Core.Residents.SkillSet.From(Enumerable.Repeat(level, Core.Residents.SkillSet.Count).ToArray()) };
    }

    /// <summary>The tile index of (x, y).</summary>
    public static int TileIndex(Simulation sim, int x, int y) => (y * sim.World!.Size) + x;

    /// <summary>
    /// Every tile with a node of <paramref name="kind"/> that a resident standing on <paramref name="from"/> could work,
    /// in the job board's order: Chebyshev ring around it, then tile index (an independent scan of the whole map).
    /// </summary>
    public static List<int> NodesByRing(Simulation sim, ResourceKind kind, (int X, int Y) from)
    {
        GameWorld world = sim.World!;
        Pathfinder pathfinder = world.Pathfinder;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        int radius = territory.Radius + sim.Content.Economy.JobSearchMarginTiles;
        int component = pathfinder.Connectivity.GetComponent(from.X, from.Y);
        var nodes = new List<(int Ring, int Index)>();
        for (int y = 0; y < world.Size; y++)
        {
            for (int x = 0; x < world.Size; x++)
            {
                long dx = x - territory.CenterX;
                long dy = y - territory.CenterY;
                bool near = Enumerable.Range(0, PassabilityGrid.DirectionCount).Any(d =>
                    pathfinder.Grid.Contains(x + PassabilityGrid.DirectionX(d), y + PassabilityGrid.DirectionY(d))
                    && pathfinder.Connectivity.GetComponent(x + PassabilityGrid.DirectionX(d), y + PassabilityGrid.DirectionY(d)) == component);
                if (world.Tiles.GetEffectiveResource(x, y) == kind && (dx * dx) + (dy * dy) <= (long)radius * radius && near)
                {
                    nodes.Add((AgentMovement.Distance(x, y, from.X, from.Y), TileIndex(sim, x, y)));
                }
            }
        }

        return nodes.OrderBy(n => n.Ring).ThenBy(n => n.Index).Select(n => n.Index).ToList();
    }

    /// <summary>Runs until <paramref name="done"/> holds; fails after <paramref name="limit"/> ticks.</summary>
    /// <summary>
    /// Hires up to <paramref name="count"/> residents into garrison <paramref name="building"/> the way the bots do: the first
    /// recruit candidates the game accepts for <paramref name="profession"/>, one <see cref="RecruitSoldierCommand"/> each, then one
    /// step. Returns how many commands were queued.
    /// </summary>
    public static int Recruit(Simulation sim, EntityId building, int count, string profession = "guard")
    {
        int queued = 0;
        foreach (RecruitCandidate candidate in JobBoard.RecruitCandidates(sim, building))
        {
            if (queued >= count)
            {
                break;
            }

            if (JobBoard.RecruitCheck(sim, building, candidate.Resident, profession) == BuildResult.Ok)
            {
                sim.Enqueue(new RecruitSoldierCommand(building, candidate.Resident, profession));
                queued++;
            }
        }

        sim.Step();
        return queued;
    }

    public static int StepUntil(Simulation sim, Func<bool> done, int limit = 20_000) => Heroes.HeroTestWorld.StepUntil(sim, done, limit);

    /// <summary>Steps to the first tick of <paramref name="day"/> (the daily meal runs in it).</summary>
    public static void StepToDay(Simulation sim, long day) => Residents.ResidentTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(day, 0));
}
