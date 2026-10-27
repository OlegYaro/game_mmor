using Core.Content;
using Core.Entities;
using Core.Siege;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// "Upgrade the wall line" (<see cref="UpgradeWallLineCommand"/>, FR-BUILD-09): which wall segments one order takes and what
/// they cost. Read-only; the order (<see cref="BuildingRules.OrderUpgradeWallLine"/>) and the inspector use the same plan.
/// </summary>
/// <remarks>
/// <para>The line is what the view draws as joined (<see cref="FortificationConnections"/>): pieces of the same settlement
/// next to each other on the four sides, walls and towers on every side, a gate only through its two ends. Both tiles of a
/// step must take each other (a wall beside a gate's long side does not join it). Stairs and other buildings end the
/// line.</para>
/// <para>Only walls of the chosen segment's type and level that are active are upgraded; towers, gates, walls of another
/// level and walls that are busy (built, upgraded or moved) are not, but the line runs on through them: a ring with a gate
/// and towers is one line, and a ring half of which is already stone is finished from any wooden segment.</para>
/// <para>Order: breadth-first from the chosen segment over tiles, the sides in the fixed order +x, +y, −x, −y, so the
/// nearest segments come first and the same world always gives the same list. At most
/// <see cref="ConstructionBalanceDef.WallLineMaxSegments"/> segments, the chosen one included.</para>
/// </remarks>
public static class WallLines
{
    /// <summary><see cref="DefenseDef.Kind"/> of a wall segment.</summary>
    public const string WallKind = "wall";

    /// <summary>True when buildings of <paramref name="def"/> are wall segments (the defense kind of the first level).</summary>
    public static bool IsWall(BuildingDef def) => string.Equals(def?.Levels[0].Defense?.Kind, WallKind, StringComparison.Ordinal);

    /// <summary>
    /// What an upgrade-the-line order for <paramref name="start"/> would do right now. <see cref="WallLinePlan.Result"/> is
    /// the answer for the chosen segment itself (<see cref="BuildResult.NotABuilding"/>, <see cref="BuildResult.ForeignTerritory"/>,
    /// <see cref="BuildResult.NotAWall"/>, then the single upgrade's check); the segments are listed whenever the chosen
    /// one is an active wall of the player below its last level.
    /// </summary>
    public static WallLinePlan Plan(Simulation sim, EntityId start)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(start, out Building building))
        {
            return WallLinePlan.Refused(BuildResult.NotABuilding);
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            return WallLinePlan.Refused(BuildResult.ForeignTerritory);
        }

        if (!IsWall(def))
        {
            return WallLinePlan.Refused(BuildResult.NotAWall);
        }

        // Busy and last level come first, as in the single upgrade; there is no line to show then.
        BuildResult result = Construction.CheckUpgrade(sim, start);
        if (result is BuildResult.Busy or BuildResult.MaxLevel)
        {
            return WallLinePlan.Refused(result);
        }

        BuildingLevelDef next = def.Levels[building.Level];
        List<EntityId> segments = Collect(sim, world, start, building, def, sim.Content.Construction.WallLineMaxSegments);
        int affordable = result == BuildResult.RequirementNotMet ? 0 : Affordable(sim, next.Cost, segments.Count);
        return new WallLinePlan(result, segments, next.Cost, next.BuildTicks, affordable);
    }

    // How many segments, up to `count`, the player can pay one after another: the smallest share of the available amount
    // over the per-segment amount among the cost's items (entries of the same item added up, as in Construction.CanPay).
    private static int Affordable(Simulation sim, IReadOnlyList<ItemAmountDef> cost, int count)
    {
        int affordable = count;
        foreach (ItemAmountDef entry in WallLinePlan.Merge(cost, 1))
        {
            int have = sim.Content.TryGetId(entry.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
            affordable = Math.Min(affordable, have / entry.Count);
        }

        return affordable;
    }

    private static List<EntityId> Collect(Simulation sim, GameWorld world, EntityId start, Building first, BuildingDef def, int max)
    {
        int size = world.Size;
        var segments = new List<EntityId>(Math.Min(max, 64)) { start };
        var taken = new HashSet<EntityId> { start };
        var seen = new HashSet<int>();
        var queue = new Queue<int>();
        (int width, int height) = Construction.FootprintOf(def, first.Rotation);
        for (int ty = first.Y; ty < first.Y + height; ty++)
        {
            for (int tx = first.X; tx < first.X + width; tx++)
            {
                int tile = (ty * size) + tx;
                seen.Add(tile);
                queue.Enqueue(tile);
            }
        }

        while (queue.Count > 0 && segments.Count < max)
        {
            int tile = queue.Dequeue();
            int x = tile % size;
            int y = tile / size;
            EntityId here = world.Tiles.GetOccupant(x, y);
            for (int side = 0; side < 4 && segments.Count < max; side++)
            {
                int nx = x + FortificationConnections.SideX(side);
                int ny = y + FortificationConnections.SideY(side);
                if ((uint)nx >= (uint)size || (uint)ny >= (uint)size)
                {
                    continue;
                }

                int neighbour = (ny * size) + nx;
                if (seen.Contains(neighbour) || !Joined(sim, world, here, x, y, nx, ny, side, first.Settlement))
                {
                    continue;
                }

                seen.Add(neighbour);
                queue.Enqueue(neighbour);
                EntityId owner = world.Tiles.GetOccupant(nx, ny);
                if (!taken.Contains(owner) && world.Buildings.TryGet(owner, out Building other)
                    && other.Def == first.Def && other.Level == first.Level && other.State == BuildingState.Active && other.Settlement == first.Settlement)
                {
                    taken.Add(owner);
                    segments.Add(owner);
                }
            }
        }

        return segments;
    }

    // True when the step from tile (x, y) of `here` to the neighbouring (nx, ny) in direction `side` stays on the line: the
    // same building (a tower's or a gate's other tile), or two connectors that take each other.
    private static bool Joined(Simulation sim, GameWorld world, EntityId here, int x, int y, int nx, int ny, int side, int settlement)
    {
        EntityId there = world.Tiles.GetOccupant(nx, ny);
        if (there == EntityId.None)
        {
            return false;
        }

        if (there == here)
        {
            return true;
        }

        return FortificationConnections.IsConnector(sim, world, nx, ny, side, settlement)
            && FortificationConnections.IsConnector(sim, world, x, y, (side + 2) % 4, settlement);
    }
}

/// <summary>
/// Answer of <see cref="WallLines.Plan"/>: the chosen segment's check and the line's segments with their cost.
/// </summary>
/// <param name="Result">
/// The check of the chosen segment: <see cref="BuildResult.Ok"/> when the order would upgrade at least it, otherwise why the
/// order would be refused (the single upgrade's reasons, <see cref="BuildResult.NotAWall"/>, <see cref="BuildResult.ForeignTerritory"/>).
/// </param>
/// <param name="Segments">The segments the order would take, the chosen one first, nearest first; empty when there is no line.</param>
/// <param name="SegmentCost">Cost of upgrading one segment (all segments are of one type and level).</param>
/// <param name="SegmentTicks">Build ticks of one segment's upgrade (the segments upgrade at the same time).</param>
/// <param name="Affordable">How many of the segments the available materials pay for, in order; 0 while a requirement is unmet.</param>
public sealed record WallLinePlan(
    BuildResult Result,
    IReadOnlyList<EntityId> Segments,
    IReadOnlyList<ItemAmountDef> SegmentCost,
    int SegmentTicks,
    int Affordable)
{
    /// <summary>Number of segments in the line.</summary>
    public int Count => Segments.Count;

    /// <summary>Segments the order would upgrade now: the affordable ones when the chosen segment can be upgraded, else 0.</summary>
    public int Upgradable => Result == BuildResult.Ok ? Math.Min(Affordable, Count) : 0;

    /// <summary>Segments that would stay at their level for lack of materials (when the requirements are met).</summary>
    public int Missing => Result is BuildResult.Ok or BuildResult.NotEnoughMaterials ? Count - Upgradable : 0;

    /// <summary>Cost of upgrading the whole line.</summary>
    public IReadOnlyList<ItemAmountDef> TotalCost => CostOf(Count);

    /// <summary>Cost of upgrading <paramref name="segments"/> segments (per item, in the cost's order).</summary>
    public IReadOnlyList<ItemAmountDef> CostOf(int segments) => segments <= 0 ? [] : Merge(SegmentCost, segments);

    internal static WallLinePlan Refused(BuildResult result) => new(result, [], [], 0, 0);

    // The cost entries per item (first-appearance order, same items added up), multiplied by `times`.
    internal static List<ItemAmountDef> Merge(IReadOnlyList<ItemAmountDef> cost, int times)
    {
        var merged = new List<ItemAmountDef>(cost.Count);
        foreach (ItemAmountDef entry in cost)
        {
            int index = merged.FindIndex(m => string.Equals(m.Item, entry.Item, StringComparison.Ordinal));
            if (index < 0)
            {
                merged.Add(new ItemAmountDef(entry.Item, entry.Count));
            }
            else
            {
                merged[index] = merged[index] with { Count = merged[index].Count + entry.Count };
            }
        }

        for (int i = 0; i < merged.Count; i++)
        {
            merged[i] = merged[i] with { Count = (int)Math.Min(int.MaxValue, (long)merged[i].Count * times) };
        }

        return merged;
    }
}
