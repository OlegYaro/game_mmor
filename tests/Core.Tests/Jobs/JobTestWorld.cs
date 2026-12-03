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
    /// The real data without arrivals (no free-place points, no raid points: chance 0), so only spawned residents live in
    /// the test settlements.
    /// </summary>
    private static readonly Lazy<ContentCatalog> _quiet = new(() => Residents.ResidentTestWorld.WithEconomy(json => json
        .Replace("\"arrivalFreeSlotPoints\": 25", "\"arrivalFreeSlotPoints\": 0", StringComparison.Ordinal)
        .Replace("\"arrivalFoodPoints\": 25", "\"arrivalFoodPoints\": 0", StringComparison.Ordinal)
        .Replace("\"arrivalNoRaidPoints\": 20", "\"arrivalNoRaidPoints\": 0", StringComparison.Ordinal)
        .Replace("\"arrivalEraPoints\": [ 0, 10, 20, 30 ]", "\"arrivalEraPoints\": [ 0, 0, 0, 0 ]", StringComparison.Ordinal)));

    /// <summary>The real data, except that nobody arrives on their own.</summary>
    public static ContentCatalog Quiet => _quiet.Value;

    private static readonly Lazy<ContentCatalog> _quietArmed = new(() => Core.Tests.Sim.SimTestData.WithFiles(
        ("balance/economy.json", json => json
            .Replace("\"arrivalFreeSlotPoints\": 25", "\"arrivalFreeSlotPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalFoodPoints\": 25", "\"arrivalFoodPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalNoRaidPoints\": 20", "\"arrivalNoRaidPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalEraPoints\": [ 0, 10, 20, 30 ]", "\"arrivalEraPoints\": [ 0, 0, 0, 0 ]", StringComparison.Ordinal)),
        ("balance/combat.json", json => json.Replace("\"baseTier\": 1,", "\"baseTier\": 3,", StringComparison.Ordinal))));

    /// <summary>
    /// <see cref="Quiet"/> where every forge arms by its level (wave 4: as if its smith were at it): the combat stands measure the
    /// weapon tier of a forge level, the smith's rule is the business of <c>SpecialistWorkTests</c>.
    /// </summary>
    public static ContentCatalog QuietArmed => _quietArmed.Value;

    private static readonly Lazy<ContentCatalog> _openPlanting = new(() => Core.Tests.Sim.SimTestData.WithFiles(
        ("balance/economy.json", json => json
            .Replace("\"arrivalFreeSlotPoints\": 25", "\"arrivalFreeSlotPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalFoodPoints\": 25", "\"arrivalFoodPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalNoRaidPoints\": 20", "\"arrivalNoRaidPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalEraPoints\": [ 0, 10, 20, 30 ]", "\"arrivalEraPoints\": [ 0, 0, 0, 0 ]", StringComparison.Ordinal)),
        ("balance/regrowth.json", json => json
            .Replace("\"plantEdgeTrees\": 1", "\"plantEdgeTrees\": 0", StringComparison.Ordinal)
            .Replace("\"plantOnForestGround\": true", "\"plantOnForestGround\": false", StringComparison.Ordinal)
            .Replace("\"plantFarRadius\": 40", "\"plantFarRadius\": 0", StringComparison.Ordinal)
            .Replace("\"plantBuildingDistance\": 12", "\"plantBuildingDistance\": 0", StringComparison.Ordinal))));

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

    /// <summary>Puts items straight into a storage (no command, no tick); gold into the treasury (wave 1b).</summary>
    public static void Fill(Simulation sim, EntityId storage, string item, int count)
    {
        if (IsGold(item))
        {
            sim.World!.Treasury += count;
            return;
        }

        DefId id = Item(sim, item);
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Add(id, count, sim.Content.Get<ItemDef>(id).StackSize, out int added);
        Assert.Equal(count, added);
    }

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
    /// Sets every priority of <paramref name="resident"/> to 0 through <see cref="SetWorkPriorityCommand"/> (one tick), which
    /// also ends its running job: it then never works (by default every job type has a priority, ADR 0009).
    /// </summary>
    public static void ForbidAllWork(Simulation sim, EntityId resident)
    {
        foreach (JobKind kind in JobKinds.TierOrder)
        {
            sim.Enqueue(new SetWorkPriorityCommand(resident, JobKinds.NameOf(kind), 0));
        }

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
    public static int StepUntil(Simulation sim, Func<bool> done, int limit = 20_000) => Heroes.HeroTestWorld.StepUntil(sim, done, limit);

    /// <summary>Steps to the first tick of <paramref name="day"/> (the daily meal runs in it).</summary>
    public static void StepToDay(Simulation sim, long day) => Residents.ResidentTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(day, 0));
}
