using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Fog;
using Core.Logging;
using Core.Sim;
using Core.Tiles;

namespace Core.Buildings;

/// <summary>How one tile of a road order fares (<see cref="BuiltRoads.Plan"/>).</summary>
public enum RoadTileState
{
    /// <summary>The road is laid here (or, taking roads away, the built road goes).</summary>
    Lay,

    /// <summary>The tile would take the road, but the materials do not stretch that far; it is left.</summary>
    OverBudget,

    /// <summary>The tile cannot take a road (<see cref="RoadTile.Reason"/> tells why).</summary>
    Refused,

    /// <summary>The tile already has as good a built road (taking roads away: it has none); nothing changes.</summary>
    Same,
}

/// <summary>One tile of a road order and how it fares.</summary>
/// <param name="X">Column.</param>
/// <param name="Y">Row.</param>
/// <param name="State">What the order does to it.</param>
/// <param name="Reason">Why a <see cref="RoadTileState.Refused"/> tile is refused; <see cref="BuildResult.Ok"/> otherwise.</param>
public readonly record struct RoadTile(int X, int Y, RoadTileState State, BuildResult Reason);

/// <summary>
/// What a road order would do now (<see cref="BuiltRoads.Plan"/>): the tiles in order, the outcome, what it costs and how many trees and
/// rocks on its tiles go to the clearing orders.
/// </summary>
/// <param name="Tiles">The tiles of the line or the area in order.</param>
/// <param name="Class">The class ordered (the one taken away tiles had, when <paramref name="Remove"/>).</param>
/// <param name="Remove">True for an order that takes the built roads away.</param>
/// <param name="Reason">
/// <see cref="BuildResult.Ok"/> when a tile changes; otherwise <see cref="BuildResult.NotEnoughMaterials"/> when the materials stop it, the
/// first tile's refusal, <see cref="BuildResult.RoadExists"/> (or <see cref="BuildResult.NothingToCancel"/> taking away) when nothing is to do.
/// </param>
/// <param name="Cost">The items the order pays (none for taking away).</param>
/// <param name="Clearing">Trees, rocks and bushes on the tiles laid, marked for clearing as far as the orders' limit allows.</param>
public sealed record RoadPlan(IReadOnlyList<RoadTile> Tiles, RoadClass Class, bool Remove, BuildResult Reason, IReadOnlyList<ItemAmountDef> Cost, int Clearing)
{
    /// <summary>Tiles the order changes.</summary>
    public int Laid => Count(RoadTileState.Lay);

    /// <summary>Tiles the materials do not stretch to.</summary>
    public int OverBudget => Count(RoadTileState.OverBudget);

    /// <summary>Tiles that cannot take a road.</summary>
    public int Refused => Count(RoadTileState.Refused);

    private int Count(RoadTileState state) => Tiles.Count(t => t.State == state);
}

/// <summary>
/// Step 3a «Дороги, которые прокладываете вы» (A1-18, owner's decision 06.12.2026: roads yes, no quarters): the roads the player lays. A
/// built road is a class of the tile in the walk layer (<see cref="TileChanges.GetBuiltRoad"/>): a trail, a road or a paved road
/// (<see cref="RoadsBalanceDef.Built"/>: the price of a tile and the era it needs). The tile's class is the better of its built and its
/// trodden class, so walking and paths are faster on it exactly as on a trodden road (<see cref="TileChanges.GetCost"/>,
/// <see cref="TileChanges.GetStepPermille"/>); a built road never fades.
/// </summary>
/// <remarks>
/// <para><b>Order.</b> <see cref="BuildRoadCommand"/> lays a 4-connected line from one tile to another (<see cref="Line"/>, the wall
/// line's L) or fills a rectangle (<see cref="Area"/>: a square, a paved block). It is laid at once and paid at once: the tiles in order
/// while the materials last (a free trail has no limit). A tile takes a road when it is explored, dry, inside the territory, off foreign
/// land, under no building and on no ore vein; a tree, a rock or a bush on it is marked for the residents to clear
/// (<see cref="Clearing"/>, within <see cref="ConstructionBalanceDef.ClearOrderLimit"/>), a sapling is dug up. A better road goes over a
/// worse one (paid in full); the same or a worse one changes nothing. Taking roads away gives back
/// <see cref="ConstructionBalanceDef.DemolishRefundPermille"/> of their price.</para>
/// <para><b>Buildings.</b> No building but a gate stands on a built road (<see cref="BuildResult.OnRoad"/>); a wall line dragged over one
/// puts a gate there (<see cref="GateAcross"/>, <see cref="Siege.FortificationPlacement"/>).</para>
/// <para><b>State.</b> The built tiles are saved and hashed with the tiles (<see cref="TileChangesState.Roads"/>), only when there is one.</para>
/// </remarks>
public static class BuiltRoads
{
    /// <summary>The most tiles one line order looks at (an engine bound of the scan, like <see cref="Clearing.MaxAreaSide"/>): a longer line is cut.</summary>
    public const int MaxLength = 128;

    /// <summary>The longest side of an area order (an engine bound): a larger area is cut from its first corner.</summary>
    public const int MaxAreaSide = 16;

    /// <summary>
    /// The 4-connected line from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>): first along
    /// the longer axis, then along the other (an L), both ends included, cut to <see cref="MaxLength"/> tiles.
    /// </summary>
    public static List<(int X, int Y)> Line(int x0, int y0, int x1, int y1)
    {
        List<(int X, int Y)> tiles = [(x0, y0)];
        int x = x0;
        int y = y0;
        bool horizontalFirst = Math.Abs((long)x1 - x0) >= Math.Abs((long)y1 - y0);
        for (int pass = 0; pass < 2; pass++)
        {
            bool horizontal = (pass == 0) == horizontalFirst;
            int step = horizontal ? Math.Sign(x1 - x) : Math.Sign(y1 - y);
            while ((horizontal ? x != x1 : y != y1) && tiles.Count < MaxLength)
            {
                x += horizontal ? step : 0;
                y += horizontal ? 0 : step;
                tiles.Add((x, y));
            }
        }

        return tiles;
    }

    /// <summary>
    /// The rectangle with corners (<paramref name="x0"/>, <paramref name="y0"/>) and (<paramref name="x1"/>, <paramref name="y1"/>), a side
    /// longer than <see cref="MaxAreaSide"/> cut from the first corner; row by row from its top-left tile.
    /// </summary>
    public static List<(int X, int Y)> Area(int x0, int y0, int x1, int y1)
    {
        (int left, int right) = Side(x0, x1);
        (int top, int bottom) = Side(y0, y1);
        List<(int X, int Y)> tiles = [];
        for (long y = top; y <= bottom; y++)
        {
            for (long x = left; x <= right; x++)
            {
                tiles.Add(((int)x, (int)y));
            }
        }

        return tiles;
    }

    /// <summary>The built road of the class, null when the player cannot build it.</summary>
    public static BuiltRoadDef? DefOf(ContentCatalog content, RoadClass kind)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Roads.BuiltOf(kind);
    }

    /// <summary>True when the settlement may build roads of the class now (the class is in the data and its era is reached).</summary>
    public static bool IsAvailable(Simulation sim, RoadClass kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return DefOf(sim.Content, kind) is { } def && EraReached(sim, def);
    }

    /// <summary>The first tile with a built road in the <paramref name="width"/> × <paramref name="height"/> area at (<paramref name="x"/>, <paramref name="y"/>), row by row; null when none.</summary>
    public static (int X, int Y)? FirstIn(GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Tiles.BuiltRoadTiles == 0)
        {
            return null;
        }

        for (int ty = Math.Max(0, y); ty < Math.Min(world.Size, y + height); ty++)
        {
            for (int tx = Math.Max(0, x); tx < Math.Min(world.Size, x + width); tx++)
            {
                if (world.Tiles.GetBuiltRoad(tx, ty) != RoadClass.None)
                {
                    return (tx, ty);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Step 3a (A1-19 «Площадь»): the middle tile of the settlement's square, or null when it has none. A square is a block of
    /// <see cref="RoadsBalanceDef.SquareMinSide"/> × that many tiles inside the center's territory, every tile a built road of at least
    /// <see cref="RoadsBalanceDef.SquareMinClass"/> or a tile of the player's finished <paramref name="furniture"/> building (the well in
    /// the middle of the square, which stands on no road). Of all such blocks the one whose middle tile is nearest the center's
    /// (squared distance; ties: the upper row, then the left column). Worked out from the tiles on every call, never saved; nothing
    /// random.
    /// </summary>
    public static (int X, int Y)? Square(Simulation sim, string? furniture = null)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int side = sim.Content.Roads.SquareMinSide;
        if (sim.World is not { } world || side <= 0 || world.Tiles.BuiltRoadTiles < (side * side) - 1 || Construction.GetTerritory(sim) is not { } land)
        {
            return null;
        }

        RoadClass least = sim.Content.Roads.SquareClass();
        DefId furnitureId = default;
        bool hasFurniture = furniture is not null && sim.Content.TryGetId(furniture, out furnitureId);
        int left = Math.Max(0, land.CenterX - land.Radius);
        int top = Math.Max(0, land.CenterY - land.Radius);
        int right = Math.Min(world.Size - 1, land.CenterX + land.Radius);
        int bottom = Math.Min(world.Size - 1, land.CenterY + land.Radius);
        int width = right - left + 1;
        if (width < side || bottom - top + 1 < side)
        {
            return null;
        }

        // run[x]: how many rows in a row, ending at the current one, column x has had `side` paved tiles ending at it.
        int[] rows = new int[width];
        (int X, int Y)? best = null;
        long bestDistance = long.MaxValue;
        for (int y = top; y <= bottom; y++)
        {
            int run = 0;
            for (int x = left; x <= right; x++)
            {
                run = IsSquareTile(sim, world, x, y, least, hasFurniture, furnitureId) ? run + 1 : 0;
                int column = x - left;
                rows[column] = run >= side ? rows[column] + 1 : 0;
                if (rows[column] < side)
                {
                    continue;
                }

                // The block's bottom-right tile is (x, y).
                int mx = x - side + 1 + ((side - 1) / 2);
                int my = y - side + 1 + ((side - 1) / 2);
                long distance = ((long)(mx - land.CenterX) * (mx - land.CenterX)) + ((long)(my - land.CenterY) * (my - land.CenterY));
                if (distance < bestDistance)
                {
                    (best, bestDistance) = ((mx, my), distance);
                }
            }
        }

        return best;
    }

    // A tile of a square: a built road good enough, or the player's finished furniture building (the well).
    private static bool IsSquareTile(Simulation sim, GameWorld world, int x, int y, RoadClass least, bool hasFurniture, DefId furniture)
    {
        if (world.Tiles.GetBuiltRoad(x, y) >= least)
        {
            return true;
        }

        if (!hasFurniture)
        {
            return false;
        }

        EntityId owner = world.Tiles.GetOccupant(x, y);
        return owner != EntityId.None && world.Buildings.TryGet(owner, out Building b) && b.Def == furniture
            && b.Settlement == Building.PlayerSettlement && b.State is BuildingState.Active or BuildingState.Upgrading;
    }

    /// <summary>
    /// What <see cref="BuildRoadCommand"/> would do now: the line (or, with <paramref name="area"/>, the rectangle) between the two tiles,
    /// each tile checked, the ones laid within what the player can pay (<see cref="Construction.CountAvailable"/>); with
    /// <paramref name="remove"/> the built roads on it go instead. The game previews with it, the command executes it.
    /// </summary>
    public static RoadPlan Plan(Simulation sim, int x0, int y0, int x1, int y1, bool area, RoadClass kind, bool remove)
    {
        ArgumentNullException.ThrowIfNull(sim);
        List<(int X, int Y)> shape = area ? Area(x0, y0, x1, y1) : Line(x0, y0, x1, y1);
        if (sim.World is not { } world)
        {
            return Uniform(shape, kind, remove, BuildResult.NoWorld);
        }

        if (remove)
        {
            return PlanRemoval(world, shape);
        }

        if (DefOf(sim.Content, kind) is not { } def)
        {
            return Uniform(shape, kind, remove, BuildResult.NotBuildable);
        }

        if (!EraReached(sim, def))
        {
            return Uniform(shape, kind, remove, BuildResult.RequirementNotMet);
        }

        int budget = Affordable(sim, def);
        int laid = 0;
        int clearing = 0;
        var tiles = new List<RoadTile>(shape.Count);
        foreach ((int x, int y) in shape)
        {
            BuildResult reason = TileReason(sim, world, x, y);
            RoadTileState state = reason != BuildResult.Ok ? RoadTileState.Refused
                : world.Tiles.GetBuiltRoad(x, y) >= kind ? RoadTileState.Same
                : laid < budget ? RoadTileState.Lay
                : RoadTileState.OverBudget;
            if (state == RoadTileState.Lay)
            {
                laid++;
                clearing += Clearing.IsClearable(world.Tiles.GetEffectiveResource(x, y)) ? 1 : 0;
            }

            tiles.Add(new RoadTile(x, y, state, reason));
        }

        var cost = def.Cost.Select(c => new ItemAmountDef(c.Item, c.Count * laid)).Where(c => c.Count > 0).ToArray();
        return new RoadPlan(tiles, kind, false, Outcome(tiles, BuildResult.RoadExists), cost, clearing);
    }

    /// <summary>
    /// Step 3a (A1-18): where a gate goes over the road on tile <paramref name="index"/> of a wall line <paramref name="line"/> (top-left tile
    /// and rotation): along the line at that tile, over it and the next line tiles while the gate is longer than one tile, else over the tiles
    /// before it; never over a tile <paramref name="taken"/> names (another gate's) and never round the line's corner. Null when the gate does
    /// not fit.
    /// </summary>
    public static (int X, int Y, int Rotation, int First, int Last)? GateAcross(BuildingDef gate, IReadOnlyList<(int X, int Y)> line, int index, Func<int, bool> taken)
    {
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(taken);
        if (index < 0 || index >= line.Count)
        {
            return null;
        }

        bool horizontal = line.Count == 1 || (index + 1 < line.Count ? line[index + 1].Y == line[index].Y : line[index - 1].Y == line[index].Y);
        (int width, int height) = Construction.FootprintOf(gate, 0);
        int rotation = (width >= height) == horizontal || !gate.Rotatable ? 0 : 1;
        (int w, int h) = Construction.FootprintOf(gate, rotation);
        int length = horizontal ? w : h;
        for (int shift = 0; shift < length; shift++)
        {
            int first = index - shift;
            int last = first + length - 1;
            if (first < 0 || last >= line.Count || !Straight(line, first, last, horizontal))
            {
                continue;
            }

            bool free = true;
            for (int i = first; i <= last && free; i++)
            {
                free = !taken(i);
            }

            if (free)
            {
                int left = Math.Min(line[first].X, line[last].X);
                int top = Math.Min(line[first].Y, line[last].Y);
                return (left, top, rotation, first, last);
            }
        }

        return null;
    }

    /// <summary>
    /// Executes <see cref="BuildRoadCommand"/>: the tiles of <see cref="Plan"/> marked <see cref="RoadTileState.Lay"/> get the road (paid at
    /// once, trees and rocks marked for clearing, saplings dug up), or lose it with <paramref name="remove"/> (part of its price back). One
    /// building event: the outcome, the tiles changed (<see cref="BuildingEvent.Upgraded"/>) and the tiles the materials did not reach
    /// (<see cref="BuildingEvent.Missing"/>).
    /// </summary>
    internal static void Order(Simulation sim, int x0, int y0, int x1, int y1, bool area, RoadClass kind, bool remove)
    {
        if (sim.World is not { } world)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, BuildingRules.LogCategory, "{kind} ignored: the simulation has no world",
                LogField.Of("kind", BuildRoadCommand.KindName));
            return;
        }

        RoadPlan plan = Plan(sim, x0, y0, x1, y1, area, kind, remove);
        IReadOnlyList<ItemAmountDef> lost = [];
        if (remove)
        {
            lost = TakeAway(sim, world, plan);
        }
        else if (plan.Laid > 0)
        {
            BuildingRules.Spend(sim, plan.Cost);
            int room = sim.Content.Construction.ClearOrderLimit - world.ClearOrderList.Count;
            foreach (RoadTile tile in plan.Tiles.Where(t => t.State == RoadTileState.Lay))
            {
                world.Tiles.SetBuiltRoad(tile.X, tile.Y, kind);
                world.Tiles.ClearSapling(tile.X, tile.Y);
                int index = (tile.Y * world.Size) + tile.X;
                if (room > 0 && Clearing.IsClearable(world.Tiles.GetEffectiveResource(tile.X, tile.Y)) && world.ClearOrderList.BinarySearch(index) is < 0 and var at)
                {
                    world.ClearOrderList.Insert(~at, index);
                    room--;
                }
            }
        }

        string className = TileStateNames.RoadClasses[(int)kind];
        world.AddBuildingEvent(sim.Tick, BuildRoadCommand.KindName, plan.Reason, EntityId.None, className, x0, y0, lost, upgraded: plan.Laid, missing: plan.OverBudget);
        sim.Log.Write(sim.Tick, LogLevel.Info, BuildingRules.LogCategory, "{command} {what} {class} {x0},{y0} to {x1},{y1}: {result}, {laid} tiles, {missing} short",
            LogField.Of("command", BuildRoadCommand.KindName), LogField.Of("what", remove ? "remove" : area ? "area" : "line"), LogField.Of("class", className),
            LogField.Of("x0", x0), LogField.Of("y0", y0), LogField.Of("x1", x1), LogField.Of("y1", y1), LogField.Of("result", Construction.NameOf(plan.Reason)),
            LogField.Of("laid", plan.Laid), LogField.Of("missing", plan.OverBudget));
    }

    // Taking roads away: every built tile on the shape goes; the refund is DemolishRefundPermille of the price of what went.
    private static RoadPlan PlanRemoval(GameWorld world, List<(int X, int Y)> shape)
    {
        var tiles = new List<RoadTile>(shape.Count);
        foreach ((int x, int y) in shape)
        {
            bool inside = (uint)x < (uint)world.Size && (uint)y < (uint)world.Size;
            RoadTileState state = !inside ? RoadTileState.Refused : world.Tiles.GetBuiltRoad(x, y) != RoadClass.None ? RoadTileState.Lay : RoadTileState.Same;
            tiles.Add(new RoadTile(x, y, state, inside ? BuildResult.Ok : BuildResult.OutOfMap));
        }

        return new RoadPlan(tiles, RoadClass.None, true, Outcome(tiles, BuildResult.NothingToCancel), [], 0);
    }

    private static List<ItemAmountDef> TakeAway(Simulation sim, GameWorld world, RoadPlan plan)
    {
        var paid = new List<ItemAmountDef>();
        foreach (RoadTile tile in plan.Tiles.Where(t => t.State == RoadTileState.Lay))
        {
            if (DefOf(sim.Content, world.Tiles.GetBuiltRoad(tile.X, tile.Y)) is { } def)
            {
                foreach (ItemAmountDef item in def.Cost)
                {
                    int index = paid.FindIndex(p => string.Equals(p.Item, item.Item, StringComparison.Ordinal));
                    if (index < 0)
                    {
                        paid.Add(item);
                    }
                    else
                    {
                        paid[index] = paid[index] with { Count = paid[index].Count + item.Count };
                    }
                }
            }

            world.Tiles.SetBuiltRoad(tile.X, tile.Y, RoadClass.None);
        }

        int permille = sim.Content.Construction.DemolishRefundPermille;
        var refund = paid.Select(p => p with { Count = (int)((long)p.Count * permille / 1000) }).Where(p => p.Count > 0).ToList();
        foreach (ItemAmountDef entry in refund)
        {
            sim.Content.TryGetId(entry.Item, out DefId item);
            world.Ledger.Add(LedgerFlow.Refunded, item, entry.Count);
        }

        return BuildingRules.Deliver(sim, refund);
    }

    // Why a tile cannot take a road, or Ok.
    private static BuildResult TileReason(Simulation sim, GameWorld world, int x, int y)
    {
        if ((uint)x >= (uint)world.Size || (uint)y >= (uint)world.Size)
        {
            return BuildResult.OutOfMap;
        }

        if (world.Fog.GetState(x, y) == FogState.Unknown)
        {
            return BuildResult.NotExplored;
        }

        if (world.Map.Terrain.IsWater(x, y) || world.Map.Terrain.IsRiver(x, y))
        {
            return BuildResult.Water;
        }

        if (world.Tiles.IsOccupied(x, y))
        {
            return BuildResult.Occupied;
        }

        if (WorldGen.WorldNames.IsVein(world.Tiles.GetEffectiveResource(x, y)))
        {
            return BuildResult.ResourceInTheWay;
        }

        if (Construction.IsForeignSite(sim, x, y))
        {
            return BuildResult.ForeignTerritory;
        }

        return Construction.IsInTerritory(sim, x, y, 1, 1) ? BuildResult.Ok : BuildResult.OutsideTerritory;
    }

    // Ok when a tile changes; else the materials, the first refusal, or `nothing` when nothing is to do.
    private static BuildResult Outcome(List<RoadTile> tiles, BuildResult nothing)
    {
        if (tiles.Exists(t => t.State == RoadTileState.Lay))
        {
            return BuildResult.Ok;
        }

        if (tiles.Exists(t => t.State == RoadTileState.OverBudget))
        {
            return BuildResult.NotEnoughMaterials;
        }

        return tiles.Find(t => t.State == RoadTileState.Refused) is { State: RoadTileState.Refused } refused ? refused.Reason : nothing;
    }

    private static RoadPlan Uniform(List<(int X, int Y)> shape, RoadClass kind, bool remove, BuildResult reason) =>
        new([.. shape.Select(t => new RoadTile(t.X, t.Y, RoadTileState.Refused, reason))], kind, remove, reason, [], 0);

    // How many tiles of the class the player can pay for: the smallest quotient over the cost items; no limit for a free class.
    private static int Affordable(Simulation sim, BuiltRoadDef def)
    {
        int count = int.MaxValue;
        foreach (ItemAmountDef item in def.Cost)
        {
            count = !sim.Content.TryGetId(item.Item, out DefId id) ? 0 : Math.Min(count, Construction.CountAvailable(sim, id) / item.Count);
        }

        return count;
    }

    private static bool EraReached(Simulation sim, BuiltRoadDef def) =>
        def.Era is not { } id || (sim.Content.TryGet(id, out EraDef era) && Construction.CurrentEra(sim).Order >= era.Order);

    // True when line[first..last] runs straight along the axis, one tile a step.
    private static bool Straight(IReadOnlyList<(int X, int Y)> line, int first, int last, bool horizontal)
    {
        for (int i = first; i < last; i++)
        {
            (int ax, int ay) = line[i];
            (int bx, int by) = line[i + 1];
            bool step = horizontal ? ay == by && Math.Abs(bx - ax) == 1 : ax == bx && Math.Abs(by - ay) == 1;
            if (!step)
            {
                return false;
            }
        }

        return true;
    }

    // One side of an area: from the first corner towards the second, at most MaxAreaSide tiles, as (low, high).
    private static (int Low, int High) Side(int from, int to)
    {
        long end = to >= from ? Math.Min(to, (long)from + MaxAreaSide - 1) : Math.Max(to, (long)from - MaxAreaSide + 1);
        return ((int)Math.Min(from, end), (int)Math.Max(from, end));
    }
}
