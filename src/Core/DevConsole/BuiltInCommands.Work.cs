using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;

namespace Core.DevConsole;

/// <summary>
/// Console commands of the job board, the food and the tiles (NFR-07, FR-NPC-06, FR-NPC-07, FR-ECO-10, FR-WORLD-04,
/// FR-WORLD-15, FR-ECO-02): jobs, setprofession, setpriority, food, tile, order, assign, garrison, recruit, gather, recipe.
/// </summary>
internal static partial class BuiltInCommands
{
    private static void RegisterWork(DevConsole console)
    {
        console.Register("jobs", "jobs", "List every resident's job and load, the reservations and the banned targets.", JobList);
        console.Register("setprofession", "setprofession <resident> <profession>",
            "Give a resident another ordinary profession; its priorities reset (runs next tick; see 'jobs').", SetProfession);
        console.Register("setpriority", "setpriority <resident> <job> <0-4>",
            "Set a resident's priority for a job type: 1 highest, 4 lowest, 0 never (runs next tick; see 'jobs').", SetPriority);
        console.Register("food", "food", "Print the stored food, the daily need, the days it lasts, the shortage and the tax.", FoodInfo);
        console.Register("tile", "tile [x y]", "Print the stumps, saplings, trails and roads of the map, or one tile: node, flora, walk counter and class.", TileInfo);
        console.Register("order", "order [<workshop> <count|inf>]",
            "List the workshops (order, cycles left, inputs waiting, crew), or order one to run its recipe count times; inf keeps it running while there are inputs and room, 0 cancels (runs next tick).",
            WorkshopOrder);
        console.Register("assign", "assign <building> <+1|-1>",
            "Assign the nearest free resident to a field, mine or workshop (+1), or take the last assigned one off (-1) (runs next tick; see 'jobs' and 'buildings').",
            AssignWorker);
        console.Register("garrison", "garrison <building> <target> [auto|manual]",
            "Set how many soldiers a barracks or tower should hold (0..places, not fewer than now: soldiers are never disbanded) and whether free residents join by themselves (auto: as the garrison's first profession, a guard with a sword) or only by 'recruit' and 'assign' (manual, the default). Runs next tick.",
            Garrison);
        console.Register("recruit", "recruit <building> <resident> <profession>",
            "Recruit a resident into a barracks, outpost or tower as a soldier of that profession (guard: a sword, archer: a bow from a storage; a free soldier of it joins without one). It is for good: soldiers are never disbanded (runs next tick; see 'buildings').",
            RecruitSoldier);
        console.Register("limit", "limit [<limit> <hold>|none]",
            "List the stock limits 'hold N' with their stock, or set one (-1 or none: no limit, 0: gather none; a food limit is days of food; runs next tick).",
            Limit);
        console.Register("want", "want [<trade> <count>]",
            "List the trades with the player's 'want N' and how many residents have each, or set one (free laborers take a short trade; runs next tick).",
            Want);
        console.Register("recipe", "recipe <workshop> [recipe]",
            "List the recipes of a workshop, or switch it to another one (the order is cleared and the waiting inputs go back to the storages; runs next tick; see 'order').",
            Recipe);
    }

    private static ConsoleResult Limit(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: limit [<limit> <hold>|none]";
        if (args.Count is not (0 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        if (args.Count == 0)
        {
            return ConsoleResult.Ok(StockLimits.Capture(sim).Select(v => string.Create(CultureInfo.InvariantCulture,
                $"{v.Def.Id} hold {(v.Hold < 0 ? "none" : v.Hold.ToString(CultureInfo.InvariantCulture))}{(v.Def.IsFoodDays ? " days" : string.Empty)}: {v.Stored} of {(v.Target < 0 ? "-" : v.Target.ToString(CultureInfo.InvariantCulture))}{(v.Reached ? ", reached" : string.Empty)}")).ToArray());
        }

        if (sim.Content.Labor.LimitIndexOf(args[0]) < 0)
        {
            return ConsoleResult.Fail($"'{args[0]}' is not a stock limit: {string.Join(", ", sim.Content.Labor.StockLimits.Select(l => l.Id))}.");
        }

        int hold;
        if (args[1] == "none")
        {
            hold = LaborBalanceDef.Unlimited;
        }
        else if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hold))
        {
            return ConsoleResult.Fail(UsageText);
        }

        PendingCommand pending = sim.Enqueue(new SetStockLimitCommand(args[0], hold));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"limit {args[0]} {args[1]} queued for tick {pending.ExecuteTick} (see 'limit' for the result)"));
    }

    private static ConsoleResult Want(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: want [<trade> <count>]";
        if (args.Count is not (0 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        if (args.Count == 0)
        {
            return ConsoleResult.Ok(Wants.Capture(sim).Select(v => string.Create(CultureInfo.InvariantCulture,
                $"{v.Profession}: want {v.Want}, have {v.Have}")).ToArray());
        }

        if (sim.Content.Labor.WantIndexOf(args[0]) < 0 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
        {
            return ConsoleResult.Fail($"{UsageText}; trades: {string.Join(", ", sim.Content.Labor.Wants.Select(w => w.Profession))}.");
        }

        PendingCommand pending = sim.Enqueue(new SetWantCommand(args[0], count));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"want {args[0]} {count} queued for tick {pending.ExecuteTick} (see 'want' for the result)"));
    }

    private static ConsoleResult Recipe(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: recipe <workshop> [recipe]";
        if (args.Count is not (1 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        if (!TryGetBuildingArg(context, args[0], out _, out EntityId workshop, out ConsoleResult failure))
        {
            return failure;
        }

        Simulation sim = context.Simulation.Current;
        if (!world.Workshops.TryGet(workshop, out Workshop shop))
        {
            return ConsoleResult.Fail($"'{args[0]}' is not a finished workshop. Type 'order' for a list.");
        }

        IReadOnlyList<RecipeDef> recipes = sim.Content.RecipesOf(sim.Content.Get(world.Buildings.Get(workshop).Def).Id);
        if (args.Count == 1)
        {
            string current = sim.Content.Get(shop.Recipe).Id;
            return ConsoleResult.Ok(recipes.Select(r => $"{(r.Id == current ? "* " : "  ")}{r.Id}: "
                + string.Join(" + ", r.Inputs.Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Count} {i.Item}")))
                + string.Create(CultureInfo.InvariantCulture, $" -> {r.Output.Count} {r.Output.Item}")).ToArray());
        }

        if (!recipes.Any(r => r.Id == args[1]))
        {
            return ConsoleResult.Fail($"'{args[1]}' is not a recipe of this workshop: {string.Join(", ", recipes.Select(r => r.Id))}.");
        }

        PendingCommand pending = sim.Enqueue(new SetWorkshopRecipeCommand(workshop, args[1]));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"recipe {args[1]} at {workshop} queued for tick {pending.ExecuteTick} (see 'order' for the result)"));
    }

    private static ConsoleResult RecruitSoldier(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: recruit <building> <resident> <profession>";
        if (args.Count != 3)
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetBuildingArg(context, args[0], out _, out EntityId building, out ConsoleResult failure)
            || !TryGetResidentArg(context, args[1], out EntityId resident, out failure))
        {
            return failure;
        }

        Simulation sim = context.Simulation.Current;
        if (sim.Content.Combat.SoldierRules.WeaponFor(args[2]) is null)
        {
            return ConsoleResult.Fail($"'{args[2]}' is no role to recruit for: {string.Join(", ", sim.Content.Combat.SoldierRules.Recruits.Select(r => r.Profession))}.");
        }

        PendingCommand pending = sim.Enqueue(new RecruitSoldierCommand(building, resident, args[2]));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"recruit {resident} as {args[2]} at {building} queued for tick {pending.ExecuteTick} (see 'buildings' for the result)"));
    }

    private static ConsoleResult Garrison(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: garrison <building> <target> [auto|manual]";
        if (args.Count is not (2 or 3) || (args.Count == 3 && args[2] is not ("auto" or "manual")))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetBuildingArg(context, args[0], out _, out EntityId building, out ConsoleResult failure))
        {
            return failure;
        }

        if (!TryParseInt(args[1], out int target) || target < 0)
        {
            return ConsoleResult.Fail($"The target must be a whole number, 0 or more. {UsageText}");
        }

        bool auto = args.Count == 3 && args[2] == "auto";
        PendingCommand pending = context.Simulation.Current.Enqueue(new SetGarrisonCommand(building, target, auto));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"garrison {target} {(auto ? "auto" : "manual")} at {building} queued for tick {pending.ExecuteTick} (see 'buildings' for the result)"));
    }

    private static ConsoleResult AssignWorker(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: assign <building> <+1|-1>";
        if (args.Count != 2)
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetBuildingArg(context, args[0], out _, out EntityId building, out ConsoleResult failure))
        {
            return failure;
        }

        if (!TryParseInt(args[1], out int delta) || delta is not (1 or -1))
        {
            return ConsoleResult.Fail($"The change must be +1 or -1. {UsageText}");
        }

        PendingCommand pending = context.Simulation.Current.Enqueue(new AssignWorkerCommand(building, delta));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"assign {(delta > 0 ? "+1" : "-1")} at {building} queued for tick {pending.ExecuteTick} (see 'buildings' for the result)"));
    }

    private static ConsoleResult WorkshopOrder(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: order [<workshop> <count|inf>]";
        if (args.Count is not (0 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 0)
        {
            List<string> lines = [string.Create(inv, $"workshops {world.Workshops.Count}")];
            foreach (ComponentEntry<Workshop> entry in world.Workshops.GetEntries())
            {
                Workshop shop = entry.Value;
                string buffer = string.Join(", ", shop.Buffer.Backpack.Where(s => !s.IsEmpty).Select(s => string.Create(inv, $"{s.Count} {sim.Content.Get(s.Item).Id}")));
                string order = shop.IsUnlimited ? "ordered inf" : string.Create(inv, $"ordered {shop.Ordered}, left {shop.Remaining}");
                IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entry.Entity);
                lines.Add(string.Create(inv,
                    $"{entry.Entity} {sim.Content.Get(world.Buildings.Get(entry.Entity).Def).Id} {sim.Content.Get(shop.Recipe).Id}: {order} | inputs {(buffer.Length == 0 ? "none" : buffer)} | crew {(crew.Count == 0 ? "none" : string.Join(" ", crew))}"));
            }

            return ConsoleResult.Ok(lines);
        }

        if (!TryGetBuildingArg(context, args[0], out _, out EntityId workshop, out ConsoleResult failure))
        {
            return failure;
        }

        if (!world.Workshops.Has(workshop))
        {
            return ConsoleResult.Fail($"'{args[0]}' is not a finished workshop. Type 'order' for a list.");
        }

        bool unlimited = string.Equals(args[1], "inf", StringComparison.OrdinalIgnoreCase);
        int count = Workshop.Unlimited;
        if (!unlimited && (!TryParseInt(args[1], out count) || count < 0))
        {
            return ConsoleResult.Fail($"The count must be a whole number, 0 or more, or inf. {UsageText}");
        }

        PendingCommand pending = sim.Enqueue(new SetWorkshopOrderCommand(workshop, count));
        return ConsoleResult.Ok(string.Create(inv,
            $"order {(unlimited ? "inf" : count.ToString(inv))} at {workshop} queued for tick {pending.ExecuteTick} (see 'order' for the result)"));
    }

    private static ConsoleResult JobList(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: jobs");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        ReservationManager reservations = world.Reservations;
        int busy = world.Jobs.Values.ToArray().Count(j => j.Kind != JobKind.None);
        List<string> lines =
        [
            string.Create(inv, $"residents {world.Residents.Count} | with a job {busy} | reservations {reservations.Reservations.Count} | bans {reservations.Bans.Count}"),
        ];

        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = world.Residents.Values[i];
            ResidentJob job = world.Jobs.Get(owners[i]);
            string what = job.Kind == JobKind.None
                ? string.Create(inv, $"no job{DescribeRefusal(JobBoard.LoadRefusal(sim, owners[i]))}{DescribeIdleRefusal(JobBoard.IdleRefusal(sim, owners[i]))} (looks again at tick {job.NextThinkTick})")
                : $"{JobKinds.NameOf(job.Kind)} {JobKinds.PhaseNames[(int)job.Phase]} {DescribeJobTarget(world, job)}";
            string carry = job.IsCarrying ? string.Create(inv, $"{job.CarryCount} {sim.Content.Get(job.CarryItem).Id}") : "nothing";
            string priorities = string.Join(" ", JobKinds.WorkTypes.Select(k => string.Create(inv, $"{JobKinds.NameOf(k)}={resident.Priorities.Get(k)}")));
            EntityId workplace = WorkCrews.WorkplaceOf(world, owners[i]);
            string assigned = workplace == EntityId.None ? string.Empty : $" | assigned to {workplace}";
            lines.Add(string.Create(inv,
                $"{owners[i]} {ResidentRules.NameOf(sim.Content, resident)} {sim.Content.Get(resident.Profession).Id} {SaveMapper.ResidentStateNames[(int)resident.State]}: {what} | carries {carry} | {priorities}{assigned}"));
        }

        foreach (Reservation r in reservations.Reservations)
        {
            string item = r.Item == default ? string.Empty : " " + sim.Content.Get(r.Item).Id;
            lines.Add(string.Create(inv, $"reserved {DescribeTarget(world, r.Target)} by {r.Holder}: {r.Amount}{item}"));
        }

        foreach (JobBan b in reservations.Bans)
        {
            lines.Add(string.Create(inv, $"banned {DescribeTarget(world, b.Target)} for {b.Holder} until tick {b.UntilTick}"));
        }

        return ConsoleResult.Ok(lines);
    }

    // Why an idle resident still holds its load, for the jobs listing.
    private static string DescribeRefusal(StorageRefusal refusal) => refusal switch
    {
        StorageRefusal.Filtered => ", nowhere to put the load: no storage filter allows it",
        StorageRefusal.Full => ", nowhere to put the load: the storages are full",
        StorageRefusal.NoStorage => ", nowhere to put the load: there is no storage",
        StorageRefusal.Unreachable => ", nowhere to put the load: it cannot reach a storage that takes it",
        _ => string.Empty,
    };

    // Why an idle resident with empty hands does not do its own work, for the jobs listing.
    private static string DescribeIdleRefusal(StorageRefusal refusal) => refusal switch
    {
        StorageRefusal.Full => ", no room in the storages for its work",
        StorageRefusal.Filtered => ", no storage filter allows what its work yields",
        StorageRefusal.NoStorage => ", there is no storage for what its work yields",
        StorageRefusal.LimitReached => ", the stock of what its work yields reached its limit",
        _ => string.Empty,
    };

    private static ConsoleResult SetProfession(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 2)
        {
            return ConsoleResult.Fail("Usage: setprofession <resident> <profession>");
        }

        if (!TryGetResidentArg(context, args[0], out EntityId resident, out ConsoleResult failure))
        {
            return failure;
        }

        Simulation sim = context.Simulation.Current;
        string profession = args[1].ToLowerInvariant();
        if (!sim.Content.TryGet(profession, out ProfessionDef def) || !string.Equals(def.Kind, "ordinary", StringComparison.Ordinal))
        {
            return ConsoleResult.Fail($"'{args[1]}' is not an ordinary profession. Ordinary professions: "
                + string.Join(", ", sim.Content.Professions.Where(p => p.Kind == "ordinary" && !WorkPriorities.IsSoldier(p)).Select(p => p.Id)) + ".");
        }

        if (WorkPriorities.IsSoldier(def))
        {
            return ConsoleResult.Fail($"'{args[1]}' is a soldier's profession: soldiers are recruited into a garrison with a sword or a bow ('recruit').");
        }

        if (sim.World is { } world && JobRules.ProfessionRefusal(sim, world, resident, profession) is { } refusal)
        {
            return ConsoleResult.Fail($"{refusal}.");
        }

        PendingCommand pending = sim.Enqueue(new SetProfessionCommand(resident, profession));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"profession {profession} for {resident} queued for tick {pending.ExecuteTick} (see 'jobs' for the result)"));
    }

    private static ConsoleResult SetPriority(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: setpriority <resident> <job> <0-4>";
        if (args.Count != 3)
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetResidentArg(context, args[0], out EntityId resident, out ConsoleResult failure))
        {
            return failure;
        }

        string job = args[1].ToLowerInvariant();
        if (!JobKinds.TryParseWorkType(job, out _))
        {
            return ConsoleResult.Fail($"Unknown job type '{args[1]}'. Job types: {string.Join(", ", JobKinds.WorkTypes.Select(JobKinds.NameOf))}.");
        }

        if (!TryParseInt(args[2], out int priority) || priority < 0 || priority > WorkPriorities.Max)
        {
            return ConsoleResult.Fail($"The priority must be a whole number from 0 to {WorkPriorities.Max}. {UsageText}");
        }

        PendingCommand pending = context.Simulation.Current.Enqueue(new SetWorkPriorityCommand(resident, job, priority));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"priority {job}={priority} for {resident} queued for tick {pending.ExecuteTick} (see 'jobs' for the result)"));
    }

    private static ConsoleResult FoodInfo(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: food");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        long need = FoodSupply.DailyNeed(sim);
        long days = FoodSupply.DaysLeft(sim);
        string lasts = days < 0 ? "nobody eats" : string.Create(inv, $"lasts {days} days");
        string shortage = world.DaysWithoutFood == 0
            ? "no shortage"
            : string.Create(inv, $"SHORTAGE {world.DaysWithoutFood} days (work at {sim.Content.Economy.ShortageSlowdownPermille}‰, last left on day {(world.LastLeaveDay < 0 ? "-" : world.LastLeaveDay.ToString(inv))})");
        List<string> lines =
        [
            string.Create(inv, $"food {FoodSupply.Stored(sim)} units in storages | {FoodSupply.Eaters(world)} residents eat {need} a day | {lasts} | {shortage}"),
            string.Create(inv, $"tax {FoodSupply.TaxPerDay(sim)} {FoodSupply.TaxItem} a day ({sim.Content.Economy.TaxPerResidentPerDay} x residents x center level {FoodSupply.CenterLevel(sim)})"),
        ];
        if (world.EconomyEvents.Count > 0)
        {
            EconomyEvent last = world.EconomyEvents[^1];
            lines.Add(string.Create(inv, $"last event (tick {last.Tick}): {last.Kind} amount {last.Amount} lost {last.Lost} days {last.DaysLeft}"));
        }

        return ConsoleResult.Ok(lines);
    }

    private static ConsoleResult TileInfo(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: tile [x y]";
        if (args.Count is not (0 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Tiles.TileChanges tiles = world.Tiles;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 0)
        {
            return ConsoleResult.Ok(string.Create(inv,
                $"flora {tiles.FloraTiles} tiles (stumps, saplings, grown trees) | walked {tiles.WalkedTiles} tiles | trails {tiles.TrailTiles} | roads {tiles.RoadTiles}"));
        }

        if (!TryParseInt(args[0], out int x) || !TryParseInt(args[1], out int y))
        {
            return ConsoleResult.Fail($"Coordinates must be whole numbers. {UsageText}");
        }

        if (!world.Map.Terrain.Contains(x, y))
        {
            return ConsoleResult.Fail(string.Create(inv, $"Tile {x},{y} is outside the map (0..{world.Size - 1})."));
        }

        Tiles.FloraState flora = tiles.GetFlora(x, y);
        EntityId occupant = tiles.GetOccupant(x, y);
        string since = flora == Tiles.FloraState.None ? string.Empty : string.Create(inv, $" since tick {tiles.GetFloraTick(x, y)}");
        return ConsoleResult.Ok(string.Create(inv,
            $"tile {x},{y}: node {tiles.GetEffectiveResource(x, y)} ({tiles.GetEffectiveAmount(x, y)}) | flora {Tiles.TileStateNames.Flora[(int)flora]}{since} | "
            + $"walk {tiles.GetWalkCounter(x, y)} ({Tiles.TileStateNames.RoadClasses[(int)tiles.GetRoadClass(x, y)]}) | occupant {(occupant == EntityId.None ? "none" : occupant.ToString())}"));
    }

    // A resident argument: "#5v1", "5v1" or just the index "5".
    private static bool TryGetResidentArg(DevConsoleContext context, string text, out EntityId entity, out ConsoleResult failure)
    {
        entity = EntityId.None;
        if (!TryGetWorld(context, out GameWorld? world))
        {
            failure = NoWorld();
            return false;
        }

        string trimmed = text.TrimStart('#');
        int v = trimmed.IndexOf('v', StringComparison.OrdinalIgnoreCase);
        if (v >= 0)
        {
            if (TryParseInt(trimmed[..v], out int index) && TryParseInt(trimmed[(v + 1)..], out int generation))
            {
                entity = new EntityId(index, generation);
            }
        }
        else if (TryParseInt(trimmed, out int index))
        {
            foreach (EntityId owner in world.Residents.Entities)
            {
                entity = owner.Index == index ? owner : entity;
            }
        }

        if (entity == EntityId.None || !world.Residents.Has(entity))
        {
            failure = ConsoleResult.Fail($"'{text}' is not a resident. Type 'residents' for a list.");
            return false;
        }

        failure = ConsoleResult.Ok();
        return true;
    }

    private static string DescribeJobTarget(GameWorld world, ResidentJob job)
    {
        if (job.Phase == JobPhase.ToStorage)
        {
            return $"-> storage {job.Storage}";
        }

        if (job.Phase == JobPhase.ToSource)
        {
            return $"at {job.Building} <- storage {job.Storage}";
        }

        return job.Building != EntityId.None
            ? $"at {job.Building}"
            : string.Create(CultureInfo.InvariantCulture, $"at node {job.TargetTile % world.Size},{job.TargetTile / world.Size}");
    }

    private static string DescribeTarget(GameWorld world, ReservationTarget target) => target.Layer == ReservationLayer.Tile
        ? string.Create(CultureInfo.InvariantCulture, $"tile {target.Index % world.Size},{target.Index / world.Size}")
        : $"{ReservationManager.LayerNames[(int)target.Layer]} of {target.Building}";
}
