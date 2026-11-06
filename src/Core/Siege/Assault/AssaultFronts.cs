using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;

namespace Core.Siege.Assault;

/// <summary>What kind of way in a front is (iteration 2, Б4, 03_combat_design §7.1; the tower's bridge is v1).</summary>
public enum AssaultFrontKind : byte
{
    /// <summary>A whole gate.</summary>
    Gate = 0,

    /// <summary>A stretch of wall with a free foot outside for ladders.</summary>
    Wall = 1,

    /// <summary>A breach: a broken gate.</summary>
    Breach = 2,
}

/// <summary>
/// A way into a settlement and what the commander sees of it (03_combat_design §7.1), all integers.
/// </summary>
/// <param name="Kind">Gate, stretch of wall or breach.</param>
/// <param name="Tile">The front's key: the gate's first tile, the stretch's first wall tile with a foot.</param>
/// <param name="Approach">Where the attackers stand: the gate tile, the foot of the stretch's first wall tile.</param>
/// <param name="Gate">The gate, or <see cref="EntityId.None"/> for a stretch of wall.</param>
/// <param name="Dist">Tiles from the raid's entry to <paramref name="Approach"/> (Chebyshev).</param>
/// <param name="Defenders">Defenders within <c>assault.json frontDefenderTiles</c> of <paramref name="Tile"/>.</param>
/// <param name="DefenderPower">Their power (<see cref="UnitDef.Power"/>).</param>
/// <param name="Towers">Towers that reach the front (<c>raids.json weakWall.towerRadiusTiles</c>).</param>
/// <param name="Cauldron">Gates with a ready cauldron at the front (<c>raids.json weakWall.cauldronRadiusTiles</c>).</param>
/// <param name="GateHp">The gate's health; 0 for a stretch of wall or a breach.</param>
/// <param name="Descend">True when the attackers get down inside from the wall top: a jump of at most <c>siege.json maxDropTiles</c> or stairs.</param>
/// <param name="Capacity">Fighters a second it lets through (<c>assault.json capacity</c>: a ladder each, the broken gate two abreast).</param>
/// <param name="Walls">The wall tiles of the stretch with a foot, ascending (empty for a gate or a breach).</param>
public sealed record AssaultFront(AssaultFrontKind Kind, int Tile, int Approach, EntityId Gate, int Dist, int Defenders, int DefenderPower, int Towers,
    int Cauldron, int GateHp, bool Descend, int Capacity, IReadOnlyList<int> Walls);

/// <summary>
/// The candidate fronts of an assault on a settlement (iteration 2, Б4, 03_combat_design §7.1): every gate (whole or broken) and every
/// stretch of <c>assault.json frontSegmentTiles</c> of wall (the wall tiles in one square of that side) that has a free foot outside, in
/// tile order. Rebuilt at every look of the commander (once in <c>evaluateTicks</c> and on its events), so a gate that falls or a
/// defender that runs is seen; nothing is kept between looks. No random roll.
/// </summary>
public static class AssaultFronts
{
    /// <summary>
    /// The fronts of <paramref name="settlement"/> held by <paramref name="defender"/>, seen from <paramref name="entryTile"/>; without
    /// <paramref name="rate"/> only where they are (no defenders counted: the orders of a tick between two looks).
    /// </summary>
    public static List<AssaultFront> Of(Simulation sim, int settlement, byte defender, int entryTile, bool rate = true) =>
        Of(sim, settlement, defender, entryTile, rate, jumps: defender != FactionIds.Player);

    /// <summary>
    /// <see cref="Of(Simulation, int, byte, int, bool)"/> with whether the attackers jump down from the wall top (<paramref name="jumps"/>:
    /// the player's campaign does, an AI raid's climbers do not yet, <see cref="AgentMovement.DropsOf"/>): without the jump a stretch lets
    /// them down inside only by the settlement's stairs.
    /// </summary>
    public static List<AssaultFront> Of(Simulation sim, int settlement, byte defender, int entryTile, bool rate, bool jumps)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var fronts = new List<AssaultFront>();
        if (sim.World is not { } world || world.Walls is not SiegeHooks hooks || !SiegeHooks.TryCenterOf(sim, settlement, out int cx, out int cy))
        {
            return fronts;
        }

        int size = world.Size;
        if (entryTile < 0 || entryTile >= size * size)
        {
            return fronts;
        }

        AssaultBalanceDef rules = sim.Content.Assault;
        WeakWallDef reach = sim.Content.Raids.WeakWall;
        var gates = new HashSet<EntityId>();
        var towers = new List<(EntityId Owner, int X, int Y)>();
        var cauldrons = new List<(int X, int Y)>();
        var stairs = new List<(int X, int Y)>();
        var stretches = new SortedDictionary<long, List<int>>();
        int segment = rules.FrontSegmentTiles;
        foreach ((int tile, WallTile entry) in hooks.LayerRaw.Tiles)
        {
            if (hooks.SettlementOf(entry.Owner) != settlement)
            {
                continue;
            }

            int x = tile % size;
            int y = tile / size;
            switch (entry.Kind)
            {
                case WallTileKind.Tower when !towers.Exists(t => t.Owner == entry.Owner):
                    towers.Add((entry.Owner, x, y));
                    break;
                case WallTileKind.Stairs:
                    stairs.Add((x, y));
                    break;
                case WallTileKind.Gate when gates.Add(entry.Owner) && SiegeWorks.HasReadyCauldron(world, entry.Owner, sim.Tick):
                    cauldrons.Add((x, y));
                    break;
                case WallTileKind.Wall when FootOf(sim, world, tile, cx, cy) >= 0:
                    long key = ((long)(y / segment) * size) + (x / segment);
                    if (!stretches.TryGetValue(key, out List<int>? walls))
                    {
                        stretches[key] = walls = [];
                    }

                    walls.Add(tile);
                    break;
            }
        }

        int ex = entryTile % size;
        int ey = entryTile / size;
        gates.Clear();
        foreach ((int tile, WallTile entry) in hooks.LayerRaw.Tiles)
        {
            if (entry.Kind != WallTileKind.Gate || hooks.SettlementOf(entry.Owner) != settlement || !gates.Add(entry.Owner))
            {
                continue;
            }

            bool whole = hooks.IsWhole(entry.Owner);
            int hp = whole && world.Durabilities.TryGet(entry.Owner, out Durability durability) ? durability.Hp : 0;
            fronts.Add(Rate(sim, whole ? AssaultFrontKind.Gate : AssaultFrontKind.Breach, tile, tile, entry.Owner, ex, ey, defender, towers, cauldrons,
                hp, descend: true, rules.Capacity.Gate, []));
        }

        foreach (List<int> walls in stretches.Values)
        {
            int anchor = walls[0];
            int foot = FootOf(sim, world, anchor, cx, cy);
            int ax = anchor % size;
            int ay = anchor / size;
            bool descend = jumps ? hooks.LayerRaw.RaiseAt(anchor) <= sim.Content.Siege.MaxDropTiles || stairs.Count > 0 : stairs.Count > 0;
            int capacity = rules.Capacity.Ladder * Math.Min(rules.MaxLaddersPerFront, walls.Count);
            fronts.Add(Rate(sim, AssaultFrontKind.Wall, anchor, foot, EntityId.None, ex, ey, defender, towers, cauldrons, 0, descend, capacity, walls));
        }

        fronts.Sort((a, b) => a.Tile.CompareTo(b.Tile));
        return fronts;

        AssaultFront Rate(Simulation s, AssaultFrontKind kind, int tile, int approach, EntityId gate, int fromX, int fromY, byte faction,
            List<(EntityId Owner, int X, int Y)> towerTiles, List<(int X, int Y)> cauldronTiles, int gateHp, bool descend, int capacity, IReadOnlyList<int> walls)
        {
            int tx = tile % size;
            int ty = tile / size;
            int power = 0;
            int defenders = rate ? Fortifications.DefendersNear(s, tile, faction, rules.FrontDefenderTiles, out power) : 0;
            int nearTowers = towerTiles.Count(t => AgentMovement.Distance(tx, ty, t.X, t.Y) <= reach.TowerRadiusTiles);
            int nearCauldrons = reach.CauldronRadiusTiles <= 0 ? 0 : cauldronTiles.Count(c => AgentMovement.Distance(tx, ty, c.X, c.Y) <= reach.CauldronRadiusTiles);
            int dist = AgentMovement.Distance(fromX, fromY, approach % size, approach / size);
            return new AssaultFront(kind, tile, approach, gate, dist, defenders, power, nearTowers, nearCauldrons, gateHp, descend, capacity, walls);
        }
    }

    // The foot of a ladder against `wall`: the one that leans there, else where one would stand (so a stretch keeps its tiles, and its key,
    // once its ladders take their feet); -1 when none can.
    private static int FootOf(Simulation sim, GameWorld world, int wall, int cx, int cy)
    {
        EntityId ladder = LadderOrders.LadderAt(world, wall);
        return ladder != EntityId.None ? world.Ladders.Get(ladder).FootTile : LadderRules.FootTileOf(sim, wall, cx, cy);
    }

    /// <summary>True when <paramref name="settlement"/> has a whole gate (the raid's plan buys a ram for it, Б6).</summary>
    public static bool HasWholeGate(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Walls is not SiegeHooks hooks)
        {
            return false;
        }

        foreach ((_, WallTile entry) in hooks.LayerRaw.Tiles)
        {
            if (entry.Kind == WallTileKind.Gate && hooks.SettlementOf(entry.Owner) == settlement && hooks.IsWhole(entry.Owner))
            {
                return true;
            }
        }

        return false;
    }
}
