using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Sim;
using Core.Tiles;

namespace Core.Buildings;

/// <summary>What a piece of a wall ring is (<see cref="Rings"/>).</summary>
public enum RingPieceKind
{
    /// <summary>A wall segment (one tile).</summary>
    Wall,

    /// <summary>A tower: at a corner, or along a side by <see cref="ConstructionBalanceDef.RingTowerEvery"/>.</summary>
    Tower,

    /// <summary>A gate: where the ring crosses a road the player built, or one on the side nearest the center.</summary>
    Gate,
}

/// <summary>One piece of a wall ring and Core's verdict for it (<see cref="Rings.Plan"/>).</summary>
/// <param name="Kind">Wall, tower or gate.</param>
/// <param name="X">Column of the footprint's top-left tile.</param>
/// <param name="Y">Row of the footprint's top-left tile.</param>
/// <param name="Rotation">Quarter turns (a gate across a side running along y is turned).</param>
/// <param name="Reason"><see cref="BuildResult.Ok"/> when the piece goes up, otherwise why it is left out (the ring keeps a gap there).</param>
/// <param name="Clearing">Trees, rocks and bushes under the piece that the residents clear before it starts.</param>
public readonly record struct RingPiece(RingPieceKind Kind, int X, int Y, int Rotation, BuildResult Reason, int Clearing)
{
    /// <summary>True when the piece goes up.</summary>
    public bool Ok => Reason == BuildResult.Ok;
}

/// <summary>
/// What a ring order would do now (<see cref="Rings.Plan"/>): the rectangle, the pieces in placing order (walls, then towers, then gates),
/// the outcome and what the pieces that go up cost together.
/// </summary>
/// <param name="Left">Column of the ring's west side.</param>
/// <param name="Top">Row of the ring's north side.</param>
/// <param name="Right">Column of the ring's east side.</param>
/// <param name="Bottom">Row of the ring's south side.</param>
/// <param name="Pieces">Every piece, those left out included.</param>
/// <param name="Reason"><see cref="BuildResult.Ok"/> when a piece goes up; otherwise why the whole ring is refused (or the first piece's refusal).</param>
/// <param name="Cost">The level-1 cost of the pieces that go up, per item.</param>
/// <param name="Affordable">True when the storages, the backpack and the treasury hold the whole cost now (else the queue waits for it).</param>
public sealed record RingPlan(int Left, int Top, int Right, int Bottom, IReadOnlyList<RingPiece> Pieces, BuildResult Reason,
    IReadOnlyList<ItemAmountDef> Cost, bool Affordable)
{
    /// <summary>Walls that go up.</summary>
    public int Walls => Count(RingPieceKind.Wall);

    /// <summary>Towers that go up.</summary>
    public int Towers => Count(RingPieceKind.Tower);

    /// <summary>Gates that go up.</summary>
    public int Gates => Count(RingPieceKind.Gate);

    /// <summary>Pieces that go up.</summary>
    public int Placed => Pieces.Count(p => p.Ok);

    /// <summary>Pieces left out (a gap in the ring each).</summary>
    public int Refused => Pieces.Count(p => !p.Ok);

    /// <summary>Trees, rocks and bushes under the pieces that go up.</summary>
    public int Clearing => Pieces.Where(p => p.Ok).Sum(p => p.Clearing);

    private int Count(RingPieceKind kind) => Pieces.Count(p => p.Ok && p.Kind == kind);
}

/// <summary>
/// Step 3a, wave 3а.5 «Обвести кольцо: стена одним жестом» (A1-27): a wall ring set out in one order (<see cref="PlaceRingCommand"/>).
/// </summary>
/// <remarks>
/// <para><b>Shape.</b> The player drags a rectangle; the ring stands on its border tiles (sides from <see cref="MinSide"/> to
/// <see cref="ConstructionBalanceDef.RingMaxSide"/> tiles). A tower stands at each corner, its 2×2 footprint over the corner tile and outward
/// (the bot's ring of step 1 had the same shape); along a side another tower about every <see cref="ConstructionBalanceDef.RingTowerEvery"/>
/// tiles, evenly spread, also outward. Where the ring crosses a road the player built a gate goes across it (<see cref="BuiltRoads.GateAcross"/>);
/// with no road crossing, one gate goes in the middle of the side nearest the settlement center (ties: south, east, north, west). Every other
/// border tile is a wall. A tower that cannot stand (the land, the era's limit of towers) leaves its tiles of the ring to walls; a wall or a
/// gate that cannot stand leaves a gap.</para>
/// <para><b>Check.</b> Every piece is checked as a placement order (<see cref="Construction.CheckOrder"/>: trees and rocks under it are work,
/// missing materials are no refusal) with the pieces of the ring before it counted against the era's limit of their type; a gate counts the
/// ring's walls and towers as standing (<see cref="Siege.FortificationPlacement"/>). The whole ring is refused only for its size
/// (<see cref="BuildResult.RingSize"/>) or when the queue of blueprints is full (<see cref="BuildResult.BlueprintLimit"/>).</para>
/// <para><b>Payment.</b> The ring is a package of blueprints (<see cref="Blueprints"/>): every piece is a site that waits in the queue holding
/// nothing, under the ring's number (<see cref="Blueprint.Ring"/>), and the queue pays the sites in order as the materials come (what is in
/// store at once, the rest as it is made: the shortfall raises the hold). All the sites of one ring count as <b>one</b> blueprint against
/// <see cref="ConstructionBalanceDef.BlueprintLimit"/>, so the limit of eight keeps its meaning for single buildings. Cancelling a site that
/// waits gives back everything it holds (the cancel of a blueprint is free).</para>
/// <para><b>Order of the sites.</b> Walls first (along the border), then towers, then gates: a gate continues the walls it stands between, and
/// while the walls go in the gate's tiles are still open, so no wall of the ring closes the center in (<see cref="Enclosure"/>).</para>
/// </remarks>
public static class Rings
{
    /// <summary>The shortest side of a ring: a ring must hold at least one tile.</summary>
    public const int MinSide = 3;

    /// <summary>The types a ring is made of: the first buildable wall, tower and gate of the content (null when the content has none).</summary>
    public static (BuildingDef? Wall, BuildingDef? Tower, BuildingDef? Gate) Types(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return (Find(content, WallLines.WallKind), Find(content, "tower"), Find(content, "gate"));
    }

    /// <summary>
    /// What <see cref="PlaceRingCommand"/> would do now for the rectangle with corners (<paramref name="x0"/>, <paramref name="y0"/>) and
    /// (<paramref name="x1"/>, <paramref name="y1"/>) (in any order). The game previews with it, the command executes it.
    /// </summary>
    public static RingPlan Plan(Simulation sim, int x0, int y0, int x1, int y1)
    {
        ArgumentNullException.ThrowIfNull(sim);
        (int left, int right) = (Math.Min(x0, x1), Math.Max(x0, x1));
        (int top, int bottom) = (Math.Min(y0, y1), Math.Max(y0, y1));
        if (sim.World is not { } world)
        {
            return Refused(left, top, right, bottom, BuildResult.NoWorld);
        }

        (BuildingDef? wall, BuildingDef? tower, BuildingDef? gate) = Types(sim.Content);
        if (wall is null || tower is null || gate is null)
        {
            return Refused(left, top, right, bottom, BuildResult.NotBuildable);
        }

        long width = (long)right - left + 1;
        long height = (long)bottom - top + 1;
        if (Math.Min(width, height) < MinSide || Math.Max(width, height) > sim.Content.Construction.RingMaxSide)
        {
            return Refused(left, top, right, bottom, BuildResult.RingSize);
        }

        if (Blueprints.WaitingForMaterials(sim) >= sim.Content.Construction.BlueprintLimit)
        {
            return Refused(left, top, right, bottom, BuildResult.BlueprintLimit);
        }

        var planner = new Planner(sim, world, wall, tower, gate, left, top, right, bottom);
        List<RingPiece> pieces = planner.Run();
        List<ItemAmountDef> cost = CostOf(wall, tower, gate, pieces);
        BuildResult reason = pieces.Exists(p => p.Ok) ? BuildResult.Ok
            : pieces.Find(p => !p.Ok) is { Reason: not BuildResult.Ok } first ? first.Reason
            : BuildResult.NotBuildable;
        return new RingPlan(left, top, right, bottom, pieces, reason, cost, Construction.CanPay(sim, cost));
    }

    /// <summary>
    /// Executes <see cref="PlaceRingCommand"/>: the pieces of <see cref="Plan"/> that go up, checked again in order, become sites of one ring
    /// in the queue of <see cref="Blueprints"/>. One building event: the outcome, the sites placed (<see cref="BuildingEvent.Upgraded"/>) and
    /// the pieces left out (<see cref="BuildingEvent.Missing"/>).
    /// </summary>
    internal static void Order(Simulation sim, int x0, int y0, int x1, int y1)
    {
        if (sim.World is not { } world)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, BuildingRules.LogCategory, "{kind} ignored: the simulation has no world",
                LogField.Of("kind", PlaceRingCommand.KindName));
            return;
        }

        RingPlan plan = Plan(sim, x0, y0, x1, y1);
        (BuildingDef? wall, BuildingDef? tower, BuildingDef? gate) = Types(sim.Content);
        int placed = 0;
        int refused = plan.Refused;
        BuildResult first = BuildResult.Ok;
        if (plan.Reason == BuildResult.Ok)
        {
            int ring = Blueprints.NextRing(world);
            foreach (RingPiece piece in plan.Pieces.Where(p => p.Ok))
            {
                BuildingDef def = piece.Kind switch { RingPieceKind.Wall => wall!, RingPieceKind.Tower => tower!, _ => gate! };

                // The ring's own sites count as one blueprint: the limit was checked for the whole ring.
                BuildResult again = Construction.CheckOrder(sim, def.Id, piece.X, piece.Y, piece.Rotation).Reason;
                if (again is not (BuildResult.Ok or BuildResult.BlueprintLimit))
                {
                    refused++;
                    first = first == BuildResult.Ok ? again : first;
                    continue;
                }

                (int width, int height) = Construction.FootprintOf(def, piece.Rotation);
                bool keepTrees = Clearing.CountUnder(world, piece.X, piece.Y, width, height) > 0;
                BuildingRules.PlaceRingSite(sim, world, def, piece.X, piece.Y, piece.Rotation, keepTrees, ring);
                placed++;
            }
        }

        BuildResult result = placed > 0 ? BuildResult.Ok : plan.Reason != BuildResult.Ok ? plan.Reason : first;
        world.AddBuildingEvent(sim.Tick, PlaceRingCommand.KindName, result, EntityId.None, wall?.Id ?? string.Empty, plan.Left, plan.Top, [],
            upgraded: placed, missing: refused);
        sim.Log.Write(sim.Tick, LogLevel.Info, BuildingRules.LogCategory, "{command} {x0},{y0} to {x1},{y1}: {result}, {placed} sites, {refused} left out",
            LogField.Of("command", PlaceRingCommand.KindName), LogField.Of("x0", plan.Left), LogField.Of("y0", plan.Top), LogField.Of("x1", plan.Right),
            LogField.Of("y1", plan.Bottom), LogField.Of("result", Construction.NameOf(result)), LogField.Of("placed", placed), LogField.Of("refused", refused));
    }

    private static BuildingDef? Find(ContentCatalog content, string kind) =>
        content.Buildings.FirstOrDefault(b => b.PlayerBuildable && string.Equals(b.Levels[0].Defense?.Kind, kind, StringComparison.Ordinal));

    private static RingPlan Refused(int left, int top, int right, int bottom, BuildResult reason) =>
        new(left, top, right, bottom, [], reason, [], false);

    // The level-1 cost of the pieces that go up, per item in the order the items first appear.
    private static List<ItemAmountDef> CostOf(BuildingDef wall, BuildingDef tower, BuildingDef gate, List<RingPiece> pieces)
    {
        var cost = new List<ItemAmountDef>();
        foreach (RingPiece piece in pieces.Where(p => p.Ok))
        {
            BuildingDef def = piece.Kind switch { RingPieceKind.Wall => wall, RingPieceKind.Tower => tower, _ => gate };
            foreach (ItemAmountDef entry in def.Levels[0].Cost)
            {
                int index = cost.FindIndex(c => string.Equals(c.Item, entry.Item, StringComparison.Ordinal));
                if (index < 0)
                {
                    cost.Add(entry);
                }
                else
                {
                    cost[index] = cost[index] with { Count = (int)Math.Min(int.MaxValue, (long)cost[index].Count + entry.Count) };
                }
            }
        }

        return cost;
    }

    // One ring's plan: the sides, the gates, the towers and the walls, each piece checked as an order.
    private sealed class Planner(Simulation sim, GameWorld world, BuildingDef wall, BuildingDef tower, BuildingDef gate, int left, int top, int right, int bottom)
    {
        private readonly HashSet<(int X, int Y)> _covered = [];
        private readonly HashSet<(int X, int Y)> _standing = [];
        private readonly Dictionary<string, int> _counted = new(StringComparer.Ordinal);

        public List<RingPiece> Run()
        {
            // Sides between the corners: north and south from west to east, east and west from north to south.
            List<(int X, int Y)>[] sides =
            [
                [.. Enumerable.Range(left + 1, right - left - 1).Select(x => (x, top))],
                [.. Enumerable.Range(top + 1, bottom - top - 1).Select(y => (right, y))],
                [.. Enumerable.Range(left + 1, right - left - 1).Select(x => (x, bottom))],
                [.. Enumerable.Range(top + 1, bottom - top - 1).Select(y => (left, y))],
            ];
            List<(int X, int Y, int Rotation)> gates = PlanGates(sides);
            List<RingPiece> towers = PlanTowers(sides);
            var walls = new List<RingPiece>();
            foreach ((int x, int y) in Border())
            {
                if (_covered.Contains((x, y)))
                {
                    continue;
                }

                RingPiece piece = Check(wall, RingPieceKind.Wall, x, y, 0, planned: null);
                walls.Add(piece);
                if (piece.Ok)
                {
                    _standing.Add((x, y));
                }
            }

            var pieces = new List<RingPiece>(walls.Count + towers.Count + gates.Count);
            pieces.AddRange(walls);
            pieces.AddRange(towers);
            foreach ((int x, int y, int rotation) in gates)
            {
                // A gate continues the ring's walls and towers that go up before it.
                pieces.Add(Check(gate, RingPieceKind.Gate, x, y, rotation, (px, py) => _standing.Contains((px, py))));
            }

            return pieces;
        }

        // The border tiles in a closed loop from the north-west corner, clockwise.
        private IEnumerable<(int X, int Y)> Border()
        {
            for (int x = left; x <= right; x++)
            {
                yield return (x, top);
            }

            for (int y = top + 1; y <= bottom; y++)
            {
                yield return (right, y);
            }

            for (int x = right - 1; x >= left; x--)
            {
                yield return (x, bottom);
            }

            for (int y = bottom - 1; y > top; y--)
            {
                yield return (left, y);
            }
        }

        // Gates across the roads the player built on the sides; with none, one in the middle of the side nearest the center.
        private List<(int X, int Y, int Rotation)> PlanGates(List<(int X, int Y)>[] sides)
        {
            var gates = new List<(int X, int Y, int Rotation)>();
            if (world.Tiles.BuiltRoadTiles > 0)
            {
                foreach (List<(int X, int Y)> side in sides)
                {
                    for (int i = 0; i < side.Count; i++)
                    {
                        (int x, int y) = side[i];
                        if (_covered.Contains(side[i]) || !Inside(x, y) || world.Tiles.GetBuiltRoad(x, y) == RoadClass.None)
                        {
                            continue;
                        }

                        List<(int X, int Y)> line = side;
                        if (BuiltRoads.GateAcross(gate, line, i, j => _covered.Contains(line[j])) is { } at)
                        {
                            Cover(line, at.First, at.Last);
                            gates.Add((at.X, at.Y, at.Rotation));
                        }
                    }
                }
            }

            if (gates.Count > 0)
            {
                return gates;
            }

            foreach (int s in SidesByDistance())
            {
                List<(int X, int Y)> side = sides[s];
                int middle = s is 0 or 2 ? ((left + right) / 2) - (left + 1) : ((top + bottom) / 2) - (top + 1);
                if (side.Count == 0 || BuiltRoads.GateAcross(gate, side, Math.Clamp(middle, 0, side.Count - 1), _ => false) is not { } at)
                {
                    continue;
                }

                // The default gate takes the first side where it can stand (the rest of the border counted as the ring's walls).
                (int gw, int gh) = Construction.FootprintOf(gate, at.Rotation);
                bool Ring(int px, int py) => IsBorder(px, py) && !(px >= at.X && py >= at.Y && px < at.X + gw && py < at.Y + gh);
                if (Construction.CheckOrder(sim, gate.Id, at.X, at.Y, at.Rotation, Ring).Reason is BuildResult.Ok or BuildResult.BlueprintLimit)
                {
                    Cover(side, at.First, at.Last);
                    gates.Add((at.X, at.Y, at.Rotation));
                    break;
                }
            }

            return gates;
        }

        // The sides in order of the distance from the center's middle tile to their middle (ties: south, east, north, west); the south first
        // without a center.
        private IEnumerable<int> SidesByDistance()
        {
            int[] order = [2, 1, 0, 3];
            EntityId center = Construction.FindCenter(sim);
            if (center == EntityId.None)
            {
                return order;
            }

            Building c = world.Buildings.Get(center);
            (int cw, int ch) = Construction.FootprintOf(Construction.DefOf(sim.Content, c), c.Rotation);
            long cx = c.X + ((cw - 1) / 2);
            long cy = c.Y + ((ch - 1) / 2);
            long mx = (left + right) / 2;
            long my = (top + bottom) / 2;
            long[] distance = [Squared(mx - cx, top - cy), Squared(right - cx, my - cy), Squared(mx - cx, bottom - cy), Squared(left - cx, my - cy)];
            return order.OrderBy(s => distance[s]);
        }

        // Towers at the corners and along the sides; a tower that cannot stand leaves its tiles of the ring to walls.
        private List<RingPiece> PlanTowers(List<(int X, int Y)>[] sides)
        {
            var towers = new List<RingPiece>();
            (int Dx, int Dy)[] corners = [(left - 1, top - 1), (right, top - 1), (left - 1, bottom), (right, bottom)];
            (int X, int Y)[] cornerTiles = [(left, top), (right, top), (left, bottom), (right, bottom)];
            for (int k = 0; k < corners.Length; k++)
            {
                RingPiece piece = Check(tower, RingPieceKind.Tower, corners[k].Dx, corners[k].Dy, 0, planned: null);
                towers.Add(piece);
                if (piece.Ok)
                {
                    _covered.Add(cornerTiles[k]);
                    _standing.Add(cornerTiles[k]);
                }
            }

            int every = sim.Content.Construction.RingTowerEvery;
            if (every <= 0)
            {
                return towers;
            }

            for (int s = 0; s < sides.Length; s++)
            {
                List<(int X, int Y)> side = sides[s];
                int span = side.Count + 1; // from corner tile to corner tile
                int count = Math.Max(0, ((span + (every / 2)) / every) - 1);
                for (int k = 1; k <= count; k++)
                {
                    int at = (span * k / (count + 1)) - 1; // index of the tower's first tile of the side
                    if (at < 0 || at + 1 >= side.Count || _covered.Contains(side[at]) || _covered.Contains(side[at + 1]))
                    {
                        continue;
                    }

                    (int x, int y) = side[at];
                    (int tx, int ty) = s switch
                    {
                        0 => (x, y - 1),
                        1 => (x, y),
                        2 => (x, y),
                        _ => (x - 1, y),
                    };
                    RingPiece piece = Check(tower, RingPieceKind.Tower, tx, ty, 0, planned: null);
                    towers.Add(piece);
                    if (piece.Ok)
                    {
                        Cover(side, at, at + 1);
                        _standing.Add(side[at]);
                        _standing.Add(side[at + 1]);
                    }
                }
            }

            return towers;
        }

        // The piece checked as a placement order, its type's era limit counted with the ring's pieces before it.
        private RingPiece Check(BuildingDef def, RingPieceKind kind, int x, int y, int rotation, Func<int, int, bool>? planned)
        {
            PlacementResult result = Construction.CheckOrder(sim, def.Id, x, y, rotation, planned);
            BuildResult reason = result.Reason == BuildResult.BlueprintLimit ? BuildResult.Ok : result.Reason;
            int counted = _counted.GetValueOrDefault(def.Id);
            if (reason == BuildResult.Ok && Construction.EraLimitOf(sim, def) is >= 0 and var limit && Construction.CountOwned(sim, def.Id) + counted >= limit)
            {
                reason = BuildResult.EraLimit;
            }

            if (reason == BuildResult.Ok)
            {
                _counted[def.Id] = counted + 1;
            }

            int clearing = result.Clearing;
            if (reason == BuildResult.Ok && result.Reason == BuildResult.BlueprintLimit)
            {
                (int width, int height) = Construction.FootprintOf(def, rotation);
                clearing = Clearing.CountUnder(world, x, y, width, height);
            }

            return new RingPiece(kind, x, y, rotation, reason, clearing);
        }

        private void Cover(List<(int X, int Y)> line, int first, int last)
        {
            for (int i = first; i <= last; i++)
            {
                _covered.Add(line[i]);
            }
        }

        private bool IsBorder(int x, int y) =>
            x >= left && x <= right && y >= top && y <= bottom && (x == left || x == right || y == top || y == bottom);

        private bool Inside(int x, int y) => (uint)x < (uint)world.Size && (uint)y < (uint)world.Size;
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
