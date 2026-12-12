using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;

namespace Game.Advice;

/// <summary>What the «Исправить» button of a problem does (<see cref="AdvisorFixes.Resolve"/>).</summary>
public enum FixIntent
{
    /// <summary>Nothing can be done by a button now (the next era is what helps); the button is off.</summary>
    None = 0,

    /// <summary>The command <see cref="FixAction.Command"/> goes to the simulation like any button's.</summary>
    Command = 1,

    /// <summary>The build mode opens with building <see cref="FixAction.Id"/>: the player places it.</summary>
    Place = 2,

    /// <summary>The hero is chosen and a hint says where to right-click for item <see cref="FixAction.Id"/>.</summary>
    Gather = 3,

    /// <summary>The card of building <see cref="FixAction.Target"/> opens: it says what is missing (a worker to pick, the cost of an upgrade).</summary>
    Select = 4,

    /// <summary>Step 3b, wave 3б.11 (A2-19): the board of the clues opens (the search for the camp that holds a resident).</summary>
    Search = 5,
}

/// <summary>What the «Исправить» button does now.</summary>
/// <param name="Intent">What kind of action.</param>
/// <param name="Command">The command for the simulation (<see cref="FixIntent.Command"/>).</param>
/// <param name="Id">The building to place (<see cref="FixIntent.Place"/>) or the item to gather (<see cref="FixIntent.Gather"/>).</param>
/// <param name="Target">The building whose card opens (<see cref="FixIntent.Select"/>).</param>
public sealed record FixAction(FixIntent Intent, ISimCommand? Command = null, string? Id = null, EntityId Target = default)
{
    /// <summary>Nothing to do.</summary>
    public static FixAction Nothing { get; } = new(FixIntent.None);
}

/// <summary>
/// The fixes of the advisor's problems (step 2 wave 2.5, <see cref="FixKind"/>): what the «Исправить» button does now — a ready
/// command for the simulation (a worker, an upgrade, the militia, the bell, a hold, a recruit), or an intent for the interface (the
/// build mode with a building, the hero and a hint where to gather, a building's card). Read only: it never changes the simulation;
/// the game sends the command through its host, the bot through its context, the tests enqueue it. Godot-free.
/// </summary>
public static class AdvisorFixes
{
    /// <summary>What the fix of <paramref name="problem"/> does now.</summary>
    public static FixAction Resolve(Simulation sim, ProblemState problem)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(problem);
        AdviceFix fix = problem.Def.Fix;
        if (sim.World is null)
        {
            return FixAction.Nothing;
        }

        return fix.Kind switch
        {
            FixKind.Gather => new FixAction(FixIntent.Gather, Id: fix.Id),
            FixKind.Build => Build(sim, fix.Id!),
            FixKind.Upgrade => Upgrade(sim, fix.Id!),
            FixKind.Staff => Staff(sim, fix.Id!),
            FixKind.Militia => new FixAction(FixIntent.Command, new CallMilitiaCommand(true)),
            FixKind.Alarm => new FixAction(FixIntent.Command, new SetAlarmCommand(true)),
            FixKind.Soldier => Soldier(sim, fix.Id!),
            FixKind.Hold => Hold(sim, fix.Id!, problem),
            FixKind.Prosperity => LiftProsperity(sim),
            FixKind.Search => new FixAction(FixIntent.Search),
            _ => FixAction.Nothing,
        };
    }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): what lifts the town's prosperity most simply now, in this order — the first building of the prosperity's
    /// lifts (<c>prosperity.json</c> <c>lifts</c>: the well first) the town has none of and may build; a road from the first house without a
    /// trail or road by its door to the center (a road while the town pays for every tile, else a free trail); the next lifts the town lacks.
    /// Nothing when none of these is possible (the button is off: the town grows into it).
    /// </summary>
    public static FixAction LiftProsperity(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is null)
        {
            return FixAction.Nothing;
        }

        IReadOnlyList<string> lifts = sim.Content.Prosperity.Lifts;
        for (int i = 0; i < lifts.Count; i++)
        {
            if (Construction.CountOwned(sim, lifts[i]) == 0 && CanPlaceNew(sim, lifts[i]))
            {
                return new FixAction(FixIntent.Place, Id: lifts[i]);
            }

            if (i == 0 && RoadToCenter(sim) is { } road)
            {
                return new FixAction(FixIntent.Command, road);
            }
        }

        return lifts.Count == 0 && RoadToCenter(sim) is { } only ? new FixAction(FixIntent.Command, only) : FixAction.Nothing;
    }

    // A new building of the type may go up now: its first level's requirements hold and the era's limit leaves room.
    private static bool CanPlaceNew(Simulation sim, string id) =>
        sim.Content.TryGet(id, out BuildingDef def) && Construction.MeetsRequirements(sim, def.Levels[0]) && !AtLimit(sim, id);

    // The road from the first finished house (entity order) without a trail or road by its door to the center's middle: a road while the
    // treasury and the storages pay for all of it, else a trail; null when every house has one or no tile would take a road.
    private static BuildRoadCommand? RoadToCenter(Simulation sim)
    {
        GameWorld world = sim.World!;
        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None)
        {
            return null;
        }

        Building hall = world.Buildings.Get(center);
        (int hw, int hh) = Construction.FootprintOf(Construction.DefOf(sim.Content, hall), hall.Rotation);
        int cx = hall.X + ((hw - 1) / 2);
        int cy = hall.Y + ((hh - 1) / 2);
        foreach (Building house in world.Buildings.Values)
        {
            if (house.Settlement != Building.PlayerSettlement || house.State == BuildingState.Constructing || Core.Residents.Housing.CapacityOf(sim.Content, house) <= 0)
            {
                continue;
            }

            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, house), house.Rotation);
            if (Amenities.BestAround(world, house.X, house.Y, w, h, built: false) != Core.Tiles.RoadClass.None)
            {
                continue;
            }

            int x = house.X + ((w - 1) / 2);
            int y = house.Y + ((h - 1) / 2);
            foreach (Core.Tiles.RoadClass kind in new[] { Core.Tiles.RoadClass.Road, Core.Tiles.RoadClass.Trail })
            {
                if (!BuiltRoads.IsAvailable(sim, kind))
                {
                    continue;
                }

                RoadPlan plan = BuiltRoads.Plan(sim, x, y, cx, cy, area: false, kind, remove: false);
                if (plan.Laid > 0 && plan.OverBudget == 0)
                {
                    return new BuildRoadCommand(x, y, cx, cy, kind);
                }
            }
        }

        return null;
    }

    /// <summary>True when the player owns as many buildings of type <paramref name="buildingId"/> as the era allows.</summary>
    public static bool AtLimit(Simulation sim, string buildingId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.TryGet(buildingId, out BuildingDef def) && Construction.EraLimitOf(sim, def) is >= 0 and var limit
            && Construction.CountOwned(sim, buildingId) >= limit;
    }

    /// <summary>
    /// The «держать N» of stock limit <paramref name="limitId"/> that covers what <paramref name="problem"/> asks (the largest target of
    /// its conditions that fail, in the limit's units: items, or days of the daily food need), rounded up to the limit's step and at
    /// most its maximum; -1 for an unknown limit.
    /// </summary>
    public static int HoldFor(Simulation sim, string limitId, ProblemState problem)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(problem);
        int index = sim.Content.Labor.LimitIndexOf(limitId);
        if (index < 0)
        {
            return -1;
        }

        StockLimitDef def = sim.Content.Labor.StockLimits[index];
        long units = problem.Conditions.Where(c => !c.Met).Select(c => c.Target).DefaultIfEmpty(0).Max();
        long need = Math.Max(FoodSupply.DailyNeed(sim), sim.Content.Economy.FoodPerResidentPerDay);
        long hold = def.IsFoodDays ? (units + need - 1) / Math.Max(1, need) : units;
        long step = Math.Max(1, def.Step);
        hold = (hold + step - 1) / step * step;
        return (int)Math.Clamp(hold, 0, def.Max);
    }

    /// <summary>True when the hold of <paramref name="limitId"/> already covers what <paramref name="problem"/> asks (or there is no limit).</summary>
    public static bool HoldCovers(Simulation sim, string limitId, ProblemState problem)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = sim.Content.Labor.LimitIndexOf(limitId);
        if (index < 0)
        {
            return false;
        }

        int hold = StockLimits.HoldOf(sim, index);
        return hold < 0 || hold >= HoldFor(sim, limitId, problem);
    }

    // A building: its placement below the era's limit; at the limit (a limit of 0 too) the build menu would refuse a new one, so the
    // lowest one goes up instead, and with none to raise the button is off (only the next era helps).
    private static FixAction Build(Simulation sim, string id) =>
        AtLimit(sim, id) ? Upgrade(sim, id) : new FixAction(FixIntent.Place, Id: id);

    // The lowest-level finished building of the type whose next level the settlement may build: its upgrade when the game would take it
    // now, else its card (it names what is missing).
    private static FixAction Upgrade(Simulation sim, string id)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGet(id, out BuildingDef def) || !sim.Content.TryGetId(id, out DefId type))
        {
            return FixAction.Nothing;
        }

        EntityId best = EntityId.None;
        int bestLevel = int.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Def == type && b.Settlement == Building.PlayerSettlement && b.State == BuildingState.Active && b.Level < def.Levels.Count
                && b.Level < bestLevel && Construction.MeetsRequirements(sim, def.Levels[b.Level]))
            {
                (best, bestLevel) = (owners[i], b.Level);
            }
        }

        return best == EntityId.None ? FixAction.Nothing
            : Construction.CheckUpgrade(sim, best) == BuildResult.Ok ? new FixAction(FixIntent.Command, new UpgradeBuildingCommand(best))
            : new FixAction(FixIntent.Select, Target: best);
    }

    // One more worker at the first finished building of the type with a free slot: «+» when a laborer is free, else its card (the picker);
    // with every slot taken, another building of the type.
    private static FixAction Staff(Simulation sim, string id)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGetId(id, out DefId type))
        {
            return FixAction.Nothing;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Def != type || b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active
                || !WorkCrews.TryGetWork(sim.Content, b, out _, out int slots) || WorkCrews.Of(world, owners[i]).Count >= slots)
            {
                continue;
            }

            return JobBoard.FreeWorkerFor(sim, owners[i]) != EntityId.None
                ? new FixAction(FixIntent.Command, new AssignWorkerCommand(owners[i], 1))
                : new FixAction(FixIntent.Select, Target: owners[i]);
        }

        return Build(sim, id);
    }

    // A soldier at the barracks: the recruit when a weapon lies in a storage and somebody may take it; else what is missing — the
    // barracks, the workshop that makes a weapon, or the barracks' card (its picker says why).
    private static FixAction Soldier(Simulation sim, string barracksId)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGetId(barracksId, out DefId type))
        {
            return FixAction.Nothing;
        }

        EntityId barracks = EntityId.None;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && barracks == EntityId.None; i++)
        {
            barracks = buildings[i].Def == type && buildings[i].Settlement == Building.PlayerSettlement && buildings[i].State == BuildingState.Active ? owners[i] : EntityId.None;
        }

        if (barracks == EntityId.None)
        {
            return Build(sim, barracksId);
        }

        IReadOnlyList<RecruitDef> roles = sim.Content.Combat.SoldierRules.Recruits ?? [];
        bool armed = false;
        foreach (RecruitDef role in roles)
        {
            if (!sim.Content.TryGetId(role.Weapon, out DefId weapon) || Construction.CountAvailable(sim, weapon) <= 0)
            {
                continue;
            }

            armed = true;
            foreach (RecruitCandidate candidate in JobBoard.RecruitCandidates(sim, barracks))
            {
                if (!candidate.IsSoldier && JobBoard.RecruitCheck(sim, barracks, candidate.Resident, role.Profession) == BuildResult.Ok)
                {
                    return new FixAction(FixIntent.Command, new RecruitSoldierCommand(barracks, candidate.Resident, role.Profession));
                }
            }
        }

        if (armed)
        {
            return new FixAction(FixIntent.Select, Target: barracks);
        }

        // No weapon: the workshop that makes one (the forge's bow out of boards), placed or opened.
        foreach (BuildingDef def in sim.Content.Buildings)
        {
            if (!sim.Content.RecipesOf(def.Id).Any(r => roles.Any(role => string.Equals(role.Weapon, r.Output.Item, StringComparison.Ordinal))))
            {
                continue;
            }

            for (int i = 0; i < owners.Length; i++)
            {
                if (sim.Content.Get(buildings[i].Def).Id == def.Id && buildings[i].Settlement == Building.PlayerSettlement && buildings[i].State == BuildingState.Active)
                {
                    return new FixAction(FixIntent.Select, Target: owners[i]);
                }
            }

            return Build(sim, def.Id);
        }

        return new FixAction(FixIntent.Select, Target: barracks);
    }

    // The limit's hold up to what the problem asks; when it covers it already but nobody gathers (the problem stands), the hero brings
    // the limit's first item.
    private static FixAction Hold(Simulation sim, string limitId, ProblemState problem)
    {
        int hold = HoldFor(sim, limitId, problem);
        if (hold < 0)
        {
            return FixAction.Nothing;
        }

        return !HoldCovers(sim, limitId, problem) ? new FixAction(FixIntent.Command, new SetStockLimitCommand(limitId, hold))
            : new FixAction(FixIntent.Gather, Id: sim.Content.Labor.StockLimits[sim.Content.Labor.LimitIndexOf(limitId)].Items[0]);
    }
}
