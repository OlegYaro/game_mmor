using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// The fortifications of a world (ADR 0014 b, slice C4; <c>docs/research/siege-walls.md</c>): the raise layer
/// (<see cref="Layer"/>), the two path grids (<see cref="PathfinderFor"/>) and the answers of <see cref="ISiegeHooks"/> to
/// the fight and the raids. Derived state only: everything here follows from the buildings, the gates' durability and the
/// ladders, and is rebuilt after a load.
/// </summary>
/// <remarks>
/// <para><b>Two grids.</b> Both sides walk by the same rules over the same raised tiles; they differ only in what a gate
/// costs (<see cref="BreachCostLayer"/>). So the grid of the AI side is a twin of the player's (shared masks, raise and
/// blocker, another cost layer), and both pathfinders share the connectivity map and the A* node arrays: a raise or a
/// changed tile is pushed once. A whole gate of the other side is passable for A* (a breach tile with its price); the
/// walker stops in front of it (<see cref="CanEnter"/>) and strikes it (<see cref="Fortifications"/>).</para>
/// <para><b>Keeping in step.</b> The building and ladder rules call <see cref="Refresh"/> after every change that can
/// move the layer (a fortification finished, upgraded, moved, demolished; a ladder up or gone); a load marks the layer
/// dirty and the first query rebuilds it. As a safety net every query also rebuilds it when the number of buildings or
/// ladders changed since the last build. The rebuild is a pure function of the state and the grid answers do not depend on
/// the order of the raise updates (the masks of a tile read only its 3×3 neighbourhood), so a game continued after a load
/// walks exactly like one that was never saved.</para>
/// </remarks>
public sealed class SiegeHooks : ISiegeHooks
{
    private readonly GameWorld _world;
    private readonly ComponentStore<Position> _positions;
    private ContentCatalog? _content;
    private Simulation? _sim;
    private Pathfinder? _player;
    private Pathfinder? _ai;
    private bool _dirty = true;
    private int _syncedBuildings = -1;
    private int _syncedLadders = -1;

    internal SiegeHooks(GameWorld world, ComponentStore<Position> positions)
    {
        _world = world;
        _positions = positions;
        LayerRaw = new WallLayer(world.Size);
    }

    /// <summary>The raise layer (wall tops, towers, stairs, gates, ladder feet).</summary>
    public WallLayer Layer
    {
        get
        {
            EnsureSynced();
            return LayerRaw;
        }
    }

    /// <summary>Times the layer was rebuilt (tests: a query after a change rebuilds it once).</summary>
    public long Rebuilds { get; private set; }

    // The layer without the sync (the cost layers read it during a search).
    internal WallLayer LayerRaw { get; }

    /// <summary>Walking cost of a step onto a ladder foot in thousandths of the normal one; null before the content is known.</summary>
    internal int? ClimbStepPermille => _content?.Siege.ClimbStepPermille;

    /// <summary>Path cost of a gate with no health left (the base of the breach cost).</summary>
    internal int BreachBaseCost => _content?.Siege.BreachBaseCost ?? PathCosts.Straight;

    /// <summary>The raise of the tile <paramref name="x"/>, <paramref name="y"/> of <paramref name="world"/> (renderers lift the walkers on it).</summary>
    public static int RaiseAt(GameWorld world, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Walls.Layer.RaiseAt(x, y);
    }

    /// <summary>
    /// The path search of <paramref name="side"/> (ADR 0014 b): built on first use over the world's map, with the tile
    /// changes as the blocker (except the fortifications walked through) and the side's cost layer.
    /// </summary>
    internal Pathfinder PathfinderFor(PathSide side)
    {
        EnsureSynced();
        Pathfinder player = Player();
        return side == PathSide.Player ? player : _ai ??= CreateAi(player);
    }

    /// <summary>The layer is rebuilt at the next query (wave 4a: a wall or a tower broken through, or whole again).</summary>
    internal void MarkDirty() => _dirty = true;

    /// <summary>Takes the content from <paramref name="sim"/> and brings the layer and the grids in step with the state now.</summary>
    internal void Refresh(Simulation sim)
    {
        Bind(sim);
        _dirty = true;
        EnsureSynced();
    }

    /// <summary>
    /// Takes the simulation: its content (the definitions of the fortifications; the next query rebuilds the layer after a
    /// load) and its relations, which open the gates of a friendly settlement (<see cref="IsOpenTo"/>).
    /// </summary>
    internal void Bind(Simulation sim)
    {
        _sim = sim;
        if (!ReferenceEquals(_content, sim.Content))
        {
            _content = sim.Content;
            _dirty = true;
        }
    }

    /// <summary>Path cost of the gate or ladder foot (<paramref name="x"/>, <paramref name="y"/>) for <paramref name="side"/>; <paramref name="cost"/> is its ground cost.</summary>
    internal int SiegeCost(PathSide side, int x, int y, int cost)
    {
        if (_content is null)
        {
            return cost;
        }

        SiegeBalanceDef balance = _content.Siege;
        int tile = (y * _world.Size) + x;
        WallTile entry = LayerRaw.At(tile);
        if (entry.Kind == WallTileKind.Gate)
        {
            int hp = _world.Durabilities.TryGet(entry.Owner, out Durability durability) ? durability.Hp : 0;
            return entry.Side == side || hp <= 0 || IsOpenTo(side, entry.Owner) ? cost : BreachCost(balance, hp);
        }

        return entry.Kind == WallTileKind.Ladder
            ? Math.Clamp((int)((long)cost * balance.ClimbStepPermille / 1000), cost, PathCosts.MaxTileCost)
            : cost;
    }

    /// <summary>The path cost of a whole gate of <paramref name="hp"/> health for the other side: <c>base + hp / divisor</c>, at most the maximum.</summary>
    public static int BreachCost(SiegeBalanceDef balance, int hp)
    {
        ArgumentNullException.ThrowIfNull(balance);
        return (int)Math.Min(balance.BreachMaxCost, balance.BreachBaseCost + ((long)Math.Max(0, hp) / balance.BreachHpDivisor));
    }

    /// <inheritdoc />
    public bool CanEnter(PathSide side, int fromTile, int toTile)
    {
        WallLayer layer = Layer;
        if (layer.LadderTiles != 0 && layer.LadderAt(fromTile) is { } ladder && ladder != EntityId.None && _world.Ladders.TryGet(ladder, out Ladder l)
            && l.WallTile == toTile && IsHeldBy(side, toTile))
        {
            return false; // wave 5b-1: a defender stands on the top of the ladder: the climber waits on the rungs
        }

        if (layer.GateTiles == 0 || !layer.TryGetGate(toTile, out EntityId gate, out PathSide gateSide) || gateSide == side)
        {
            return true;
        }

        // Already inside the gate (a 2-wide gate is crossed along its line), or it is broken or open to the side: go on.
        return (layer.TryGetGate(fromTile, out EntityId fromGate, out _) && fromGate == gate) || !Bars(side, gate, gateSide);
    }

    // Wave 5b-1: a fighter of the other side than `side` (alive, standing, a unit that fights) stands on `tile`.
    private bool IsHeldBy(PathSide side, int tile)
    {
        int size = _world.Size;
        int x = tile % size;
        int y = tile / size;
        ReadOnlySpan<EntityId> owners = _world.Combatants.Entities;
        Span<Combatant> values = _world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (PathSides.Of(c.Faction) != side && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && _positions.TryGet(owners[i], out Position p) && p.TileX == x && p.TileY == y
                && (_content is null || _content.Get(c.Unit) is UnitDef { Flees: false, StructuresOnly: false }))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="gate"/> still stands (health above 0; a gate without durability counts as whole).</summary>
    public bool IsWhole(EntityId gate) => !_world.Durabilities.TryGet(gate, out Durability durability) || durability.Hp > 0;

    /// <summary>
    /// True when <paramref name="gate"/> (of <paramref name="gateSide"/>) stops a walker of <paramref name="side"/>: a whole
    /// gate of the other side that is not open to it (<see cref="IsOpenTo"/>). The walker waits in front of such a gate and a
    /// fighter strikes it (<see cref="Fortifications"/>).
    /// </summary>
    public bool Bars(PathSide side, EntityId gate, PathSide gateSide) => gateSide != side && IsWhole(gate) && !IsOpenTo(side, gate);

    /// <summary>
    /// True when the gate <paramref name="gate"/> of an AI settlement lets the player's side through like its own: the
    /// settlement's faction is not hostile to the player (<see cref="FactionRules.IsHostile"/>: relation above the hostile
    /// line and no party of either side on the map against the other) or the player holds it subjugated (wave 6), and the player's raid
    /// does not go for it. The hero
    /// and the residents walk into a friendly town to its market; a hostile or raided settlement keeps its gates shut. The
    /// AI side never passes the player's gates. Read live from the state (the relation of the tick), so a loaded game opens
    /// the same gates.
    /// </summary>
    public bool IsOpenTo(PathSide side, EntityId gate)
    {
        if (side != PathSide.Player || _sim is null || !_world.Buildings.TryGet(gate, out Building building)
            || building.Settlement == Building.PlayerSettlement)
        {
            return false;
        }

        foreach (SettlementRecord settlement in _world.Factions.Settlements)
        {
            if (settlement.Id == building.Settlement)
            {
                return (settlement.IsSubjugated || !FactionRules.IsHostile(_sim, FactionIds.Player, settlement.Faction)) && !PlayerRaidRules.IsTargeted(_world, settlement.Id);
            }
        }

        return false;
    }

    /// <inheritdoc />
    public bool LineOfFire(int fromTile, int toTile)
    {
        WallLayer layer = Layer;
        if (layer.RaisedTiles == 0)
        {
            return true;
        }

        int size = _world.Size;
        int shooter = layer.RaiseAt(fromTile);
        int x0 = fromTile % size;
        int y0 = fromTile / size;
        int x1 = toTile % size;
        int y1 = toTile / size;
        int dx = Math.Abs(x1 - x0);
        int dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        int x = x0;
        int y = y0;
        while (x != x1 || y != y1)
        {
            int e2 = 2 * error;
            if (e2 >= dy)
            {
                error += dy;
                x += sx;
            }

            if (e2 <= dx)
            {
                error += dx;
                y += sy;
            }

            if ((x != x1 || y != y1) && layer.RaiseAt(x, y) > shooter)
            {
                return false; // a wall between, and the shooter stands below its top
            }
        }

        return true;
    }

    /// <inheritdoc />
    public int CoverPermille(EntityId shooter, EntityId target)
    {
        WallLayer layer = Layer;
        if (layer.RaisedTiles == 0 || _content is null || !TryTileOf(target, out int targetTile))
        {
            return 0;
        }

        WallTile entry = layer.At(targetTile);
        if (entry.Raise == 0 || entry.Kind is not (WallTileKind.Wall or WallTileKind.Tower))
        {
            return 0;
        }

        int shooterRaise = TryTileOf(shooter, out int shooterTile) ? layer.RaiseAt(shooterTile) : 0;
        return shooterRaise < entry.Raise ? DefenseOf(entry.Owner)?.CoverPermille ?? 0 : 0;
    }

    /// <inheritdoc />
    public int HeightDefenseBonus(EntityId attacker, EntityId target)
    {
        WallLayer layer = Layer;
        if (layer.RaisedTiles == 0 || _content is null || !TryTileOf(target, out int targetTile))
        {
            return 0;
        }

        int attackerRaise = TryTileOf(attacker, out int attackerTile) ? layer.RaiseAt(attackerTile) : 0;
        return layer.RaiseAt(targetTile) > attackerRaise ? _content.Siege.HeightDefenseBonus : 0;
    }

    /// <inheritdoc />
    public bool IsClimbing(EntityId entity)
    {
        WallLayer layer = Layer;
        return layer.LadderTiles != 0 && TryTileOf(entity, out int tile) && layer.LadderAt(tile) != EntityId.None;
    }

    /// <inheritdoc />
    public int RaiseAt(int tile) => Layer.RaiseAt(tile);

    /// <inheritdoc />
    public int RangeBonus(EntityId shooter)
    {
        WallLayer layer = Layer;
        if (layer.RaisedTiles == 0 || _content is null || !TryTileOf(shooter, out int tile))
        {
            return 0;
        }

        WallTile entry = layer.At(tile);
        return entry.Kind == WallTileKind.Tower ? DefenseOf(entry.Owner)?.RangeBonus ?? 0 : 0;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The wall and tower tops of <paramref name="settlement"/> that its defenders can walk to (in the component of the
    /// ground around its center), the ones facing <paramref name="direction"/> first: by the projection of the tile on the
    /// direction from the center (largest first), then by tile index. With a known <paramref name="threatTile"/> and a gate
    /// (wave 2): the tops nearest to the gate nearest to the threat first (Chebyshev), the projection breaking ties — the
    /// defenders expect the raid where a raid that storms straight («direct») strikes; one of the habit «weak wall» puts its
    /// ladders elsewhere. With a <paramref name="breachTile"/> (an enemy ladder stands): the tops nearest to it first. Empty
    /// without a reachable wall: the center.
    /// </remarks>
    public IReadOnlyList<int> DefenderPosts(Simulation sim, int settlement, CompassDirection direction, int threatTile = -1, int breachTile = -1)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Bind(sim);
        EnsureSynced();
        if (LayerRaw.RaisedTiles == 0 || !TryCenterOf(sim, settlement, out int cx, out int cy))
        {
            return [];
        }

        PathSide side = SideOfSettlement(settlement);
        Pathfinder pathfinder = PathfinderFor(side);
        HashSet<int> components = ComponentsAround(pathfinder, cx, cy);
        (int vx, int vy) = Vector(direction);
        int size = _world.Size;
        var posts = new List<(int Score, int Tile)>();
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind is not (WallTileKind.Wall or WallTileKind.Tower) || entry.Raise < 2 || SettlementOf(entry.Owner) != settlement
                || !components.Contains(pathfinder.Connectivity.GetComponent(tile)))
            {
                continue;
            }

            posts.Add(((((tile % size) - cx) * vx) + (((tile / size) - cy) * vy), tile));
        }

        int gate = breachTile >= 0 && breachTile < size * size ? breachTile
            : threatTile >= 0 && threatTile < size * size ? NearestGate(settlement, threatTile % size, threatTile / size) : -1;
        if (gate >= 0)
        {
            int gx = gate % size;
            int gy = gate / size;
            posts.Sort((a, b) =>
            {
                int da = AgentMovement.Distance(a.Tile % size, a.Tile / size, gx, gy);
                int db = AgentMovement.Distance(b.Tile % size, b.Tile / size, gx, gy);
                return da != db ? da.CompareTo(db) : a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Tile.CompareTo(b.Tile);
            });
        }
        else
        {
            posts.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Tile.CompareTo(b.Tile));
        }

        return posts.Select(p => p.Tile).ToArray();
    }

    // The gate tile of `settlement` nearest to (x, y) (Chebyshev, then entity order, then tile index); -1 without a gate.
    private int NearestGate(int settlement, int x, int y)
    {
        int size = _world.Size;
        int best = -1;
        (int Distance, int Owner) bestKey = (int.MaxValue, int.MaxValue);
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind != WallTileKind.Gate || SettlementOf(entry.Owner) != settlement)
            {
                continue;
            }

            (int, int) key = (AgentMovement.Distance(x, y, tile % size, tile / size), entry.Owner.Index);
            if (key.CompareTo(bestKey) < 0 || (key == bestKey && tile < best))
            {
                (best, bestKey) = (tile, key);
            }
        }

        return best;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Against a settlement with a finished gate or wall: the objective is the gate nearest to the entry tile (Chebyshev,
    /// then entity order) — for a faction's raid (wave 5b-1) the weakest gate instead: the lowest sum of the
    /// <see cref="WeakWallDef"/> points of the soldiers, towers and cauldrons near it and its distance from the entry, ties to the
    /// nearer, then entity order; a party with a unit that places ladders also gets one wall tile per
    /// <see cref="SiegeBalanceDef.FightersPerLadder"/> fighters (<see cref="SiegeBalanceDef.MinLadders"/>..<see cref="SiegeBalanceDef.MaxLadders"/>),
    /// nearest to the entry first, each with a free ground tile outside at its foot and at least
    /// <see cref="SiegeBalanceDef.LadderSpacingTiles"/> from the others. No random roll: the keys are total.
    /// Without a gate the objective is the foot of the first ladder. <see cref="AssaultPlan.None"/> against a settlement
    /// without fortifications. A party of the habit «weak wall» (wave 2) with its stretch chosen
    /// (<see cref="PartyRecord.AssaultTile"/>, <see cref="WeakestWall"/>) and ladders to carry takes the walls nearest to that
    /// stretch instead and heads for the foot of the first ladder, not the gate.
    /// </remarks>
    public AssaultPlan PlanAssault(Simulation sim, int party, int entryTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Bind(sim);
        EnsureSynced();
        PartyRecord? record = _world.Factions.Parties.FirstOrDefault(p => p.Id == party);
        int size = _world.Size;
        if (record is null || entryTile < 0 || entryTile >= size * size || !TryCenterOf(sim, record.Target, out int cx, out int cy))
        {
            return AssaultPlan.None;
        }

        int ex = entryTile % size;
        int ey = entryTile / size;
        EntityId gate = EntityId.None;
        int gateTile = -1;
        long best = long.MaxValue;
        int bestDistance = int.MaxValue;
        GateRating? rating = record.Kind == PartyKind.Player ? null : RateGates(sim, record.Target);
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind != WallTileKind.Gate || SettlementOf(entry.Owner) != record.Target)
            {
                continue;
            }

            // Wave 5b-1: a faction's raid takes the weakest gate (defenders, towers, a cauldron, then the distance), the player's the nearest.
            int distance = AgentMovement.Distance(ex, ey, tile % size, tile / size);
            long score = rating is null ? distance : rating.Score(tile, distance);
            if (score < best || (score == best && (distance < bestDistance || (distance == bestDistance && entry.Owner.Index < gate.Index))))
            {
                best = score;
                bestDistance = distance;
                gate = entry.Owner;
                gateTile = tile;
            }
        }

        bool weak = record.Habit == RaidHabit.WeakWall && record.AssaultTile >= 0 && PlacesLadders(sim, record);
        (int rx, int ry) = weak ? (record.AssaultTile % size, record.AssaultTile / size) : (ex, ey);
        List<int> ladders = PlacesLadders(sim, record) ? LadderWalls(sim, record, rx, ry, cx, cy) : [];
        if (weak && ladders.Count > 0)
        {
            return new AssaultPlan(LadderRules.FootTileOf(sim, ladders[0], cx, cy), EntityId.None, ladders);
        }

        if (gate == EntityId.None && ladders.Count == 0)
        {
            bool walled = LayerRaw.Tiles.Any(t => t.Value.Kind == WallTileKind.Wall && SettlementOf(t.Value.Owner) == record.Target);
            return walled ? new AssaultPlan(-1, EntityId.None, []) : AssaultPlan.None;
        }

        int objective = gateTile >= 0 ? gateTile : LadderRules.FootTileOf(sim, ladders[0], cx, cy);
        return new AssaultPlan(objective, gate, ladders);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Every wall tile of the settlement with a free ground tile at its foot is rated (<see cref="WeakWallDef"/>): the soldiers of
    /// the settlement's side within <see cref="WeakWallDef.DefenderRadiusTiles"/> of the foot (fighters that do not flee, no
    /// villager), the towers (by building) within <see cref="WeakWallDef.TowerRadiusTiles"/>, the gates with a ready cauldron within
    /// <see cref="WeakWallDef.CauldronRadiusTiles"/> (wave 5b-1), the wall's raise, and the distance from the entry; the lowest wins,
    /// ties to the lower tile index. No random roll.
    /// </remarks>
    public int WeakestWall(Simulation sim, int settlement, int entryTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Bind(sim);
        EnsureSynced();
        int size = _world.Size;
        if (entryTile < 0 || entryTile >= size * size || !TryCenterOf(sim, settlement, out int cx, out int cy))
        {
            return -1;
        }

        WeakWallDef rules = sim.Content.Raids.WeakWall;
        byte side = settlement == Building.PlayerSettlement ? FactionIds.Player
            : StrategicSettlements.TryGet(_world, settlement, out SettlementRecord record) ? record.Faction : FactionIds.Player;
        List<(int X, int Y)> defenders = Defenders(sim, side);
        var towers = new List<(EntityId Owner, int X, int Y)>();
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind == WallTileKind.Tower && SettlementOf(entry.Owner) == settlement && !towers.Exists(t => t.Owner == entry.Owner))
            {
                towers.Add((entry.Owner, tile % size, tile / size));
            }
        }

        List<(int X, int Y)> cauldrons = CauldronTiles(sim, settlement);
        int ex = entryTile % size;
        int ey = entryTile / size;
        int best = -1;
        long bestScore = long.MaxValue;
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind != WallTileKind.Wall || SettlementOf(entry.Owner) != settlement)
            {
                continue;
            }

            int foot = LadderRules.FootTileOf(sim, tile, cx, cy);
            if (foot < 0)
            {
                continue;
            }

            int fx = foot % size;
            int fy = foot / size;
            long score = ((long)entry.Raise * rules.RaisePoints) + (AgentMovement.Distance(ex, ey, fx, fy) / rules.TilesPerPoint);
            foreach ((int x, int y) in defenders)
            {
                score += AgentMovement.Distance(fx, fy, x, y) <= rules.DefenderRadiusTiles ? rules.DefenderPoints : 0;
            }

            foreach ((_, int x, int y) in towers)
            {
                score += AgentMovement.Distance(fx, fy, x, y) <= rules.TowerRadiusTiles ? rules.TowerPoints : 0;
            }

            foreach ((int x, int y) in cauldrons)
            {
                score += AgentMovement.Distance(fx, fy, x, y) <= rules.CauldronRadiusTiles ? rules.CauldronPoints : 0;
            }

            if (score < bestScore || (score == bestScore && tile < best))
            {
                (best, bestScore) = (tile, score);
            }
        }

        return best;
    }

    // Wave 5b-1: one tile of every gate of `settlement` that has a ready cauldron.
    private List<(int X, int Y)> CauldronTiles(Simulation sim, int settlement)
    {
        var tiles = new List<(int X, int Y)>();
        var seen = new HashSet<EntityId>();
        int size = _world.Size;
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind == WallTileKind.Gate && SettlementOf(entry.Owner) == settlement && SiegeWorks.HasReadyCauldron(_world, entry.Owner, sim.Tick)
                && seen.Add(entry.Owner))
            {
                tiles.Add((tile % size, tile / size));
            }
        }

        return tiles;
    }

    // Wave 5b-1: what makes a gate of `settlement` strong for a faction's raid (the weak-wall numbers, read once per plan).
    private GateRating RateGates(Simulation sim, int settlement)
    {
        byte side = settlement == Building.PlayerSettlement ? FactionIds.Player
            : StrategicSettlements.TryGet(_world, settlement, out SettlementRecord record) ? record.Faction : FactionIds.Player;
        var towers = new List<(int X, int Y)>();
        int size = _world.Size;
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind == WallTileKind.Tower && SettlementOf(entry.Owner) == settlement)
            {
                towers.Add((tile % size, tile / size));
            }
        }

        return new GateRating(sim.Content.Raids.WeakWall, size, Defenders(sim, side), towers, CauldronTiles(sim, settlement));
    }

    // The weak-wall rating of a gate tile: soldiers, tower tiles and cauldron gates near it, plus the distance from the entry.
    private sealed class GateRating(WeakWallDef rules, int size, List<(int X, int Y)> defenders, List<(int X, int Y)> towers, List<(int X, int Y)> cauldrons)
    {
        public long Score(int tile, int distance)
        {
            int gx = tile % size;
            int gy = tile / size;
            long score = distance / rules.TilesPerPoint;
            foreach ((int x, int y) in defenders)
            {
                score += AgentMovement.Distance(gx, gy, x, y) <= rules.DefenderRadiusTiles ? rules.DefenderPoints : 0;
            }

            score += towers.Exists(t => AgentMovement.Distance(gx, gy, t.X, t.Y) <= rules.TowerRadiusTiles) ? rules.TowerPoints : 0;
            foreach ((int x, int y) in cauldrons)
            {
                score += AgentMovement.Distance(gx, gy, x, y) <= rules.CauldronRadiusTiles ? rules.CauldronPoints : 0;
            }

            return score;
        }
    }

    /// <summary>The level whose numbers a building works with now (the old one while upgrading); null while it is built or moved.</summary>
    internal static BuildingLevelDef? WorkingLevel(ContentCatalog content, Building building)
    {
        BuildingDef def = Construction.DefOf(content, building);
        return building.State switch
        {
            BuildingState.Active => def.Levels[building.Level - 1],
            BuildingState.Upgrading => def.Levels[building.Level - 2],
            _ => null,
        };
    }

    /// <summary>The side whose own gates the settlement's are: the player for settlement 1, the AI factions for every other.</summary>
    internal static PathSide SideOfSettlement(int settlement) => settlement == Building.PlayerSettlement ? PathSide.Player : PathSide.Ai;

    /// <summary>The settlement of building <paramref name="building"/>; 0 when it is none.</summary>
    internal int SettlementOf(EntityId building) => _world.Buildings.TryGet(building, out Building b) ? b.Settlement : 0;

    /// <summary>The fortification numbers of building <paramref name="building"/>'s working level, or null.</summary>
    internal DefenseDef? DefenseOf(EntityId building) =>
        _content is not null && _world.Buildings.TryGet(building, out Building b) ? WorkingLevel(_content, b)?.Defense : null;

    /// <summary>The centre tile of settlement <paramref name="settlement"/>: the player's center building, a faction's site.</summary>
    internal static bool TryCenterOf(Simulation sim, int settlement, out int x, out int y)
    {
        x = -1;
        y = -1;
        GameWorld world = sim.World!;
        if (settlement == Building.PlayerSettlement)
        {
            EntityId center = Construction.FindCenter(sim);
            if (center == EntityId.None)
            {
                return false;
            }

            Building building = world.Buildings.Get(center);
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
            x = building.X + ((width - 1) / 2);
            y = building.Y + ((height - 1) / 2);
            return true;
        }

        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord record))
        {
            return false;
        }

        (x, y) = (record.X, record.Y);
        return true;
    }

    /// <summary>The unit vector (−1..1 per axis) of a compass direction; north is towards smaller y.</summary>
    internal static (int X, int Y) Vector(CompassDirection direction) => direction switch
    {
        CompassDirection.North => (0, -1),
        CompassDirection.NorthEast => (1, -1),
        CompassDirection.East => (1, 0),
        CompassDirection.SouthEast => (1, 1),
        CompassDirection.South => (0, 1),
        CompassDirection.SouthWest => (-1, 1),
        CompassDirection.West => (-1, 0),
        _ => (-1, -1),
    };

    private bool TryTileOf(EntityId entity, out int tile)
    {
        tile = -1;
        if (!_positions.TryGet(entity, out Position p) || (uint)p.TileX >= (uint)_world.Size || (uint)p.TileY >= (uint)_world.Size)
        {
            return false;
        }

        tile = (p.TileY * _world.Size) + p.TileX;
        return true;
    }

    private Pathfinder Player()
    {
        if (_player is null)
        {
            var grid = new PassabilityGrid(_world.Map.Terrain, new SiegeBlocker(_world.Tiles, LayerRaw), new BreachCostLayer(PathSide.Player, _world.Tiles, this));
            _player = new Pathfinder(grid);
            _world.Tiles.AttachPathfinder(_player);
            LayerRaw.ApplyTo(_player);
        }

        return _player;
    }

    private Pathfinder CreateAi(Pathfinder player) =>
        new(new PassabilityGrid(player.Grid, new BreachCostLayer(PathSide.Ai, _world.Tiles, this)), player);

    private void EnsureSynced()
    {
        if (_content is null || (!_dirty && _syncedBuildings == _world.Buildings.Count && _syncedLadders == _world.Ladders.Count))
        {
            return;
        }

        Sync(_content);
    }

    // Rebuilds the layer from the finished fortifications and the standing ladders and pushes the differences into the grids.
    private void Sync(ContentCatalog content)
    {
        var desired = new Dictionary<int, WallTile>();
        int size = _world.Size;
        ReadOnlySpan<EntityId> owners = _world.Buildings.Entities;
        Span<Building> buildings = _world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (WorkingLevel(content, building)?.Defense is not { } defense)
            {
                continue;
            }

            WallTileKind kind = defense.Kind switch
            {
                "wall" => WallTileKind.Wall,
                "tower" => WallTileKind.Tower,
                "stairs" => WallTileKind.Stairs,
                "gate" => WallTileKind.Gate,
                _ => WallTileKind.None,
            };
            if (kind == WallTileKind.None)
            {
                continue; // a camp's hall is an ordinary building
            }

            // Wave 4a (Б14): a wall or a tower with no health left is a breach on the ground, passable for both sides.
            bool breached = kind is WallTileKind.Wall or WallTileKind.Tower && _world.Durabilities.TryGet(owners[i], out Durability durability) && durability.Hp == 0;
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
            var entry = breached
                ? new WallTile(WallTileKind.Breach, 0, owners[i], SideOfSettlement(building.Settlement))
                : new WallTile(kind, defense.Raise, owners[i], SideOfSettlement(building.Settlement));
            for (int ty = building.Y; ty < building.Y + height; ty++)
            {
                for (int tx = building.X; tx < building.X + width; tx++)
                {
                    desired[(ty * size) + tx] = entry;
                }
            }
        }

        ReadOnlySpan<EntityId> ladders = _world.Ladders.Entities;
        Span<Ladder> values = _world.Ladders.Values;
        for (int i = 0; i < ladders.Length; i++)
        {
            Ladder ladder = values[i];
            if (ladder.State == LadderState.Up && ladder.FootTile >= 0 && ladder.FootTile < size * size && !desired.ContainsKey(ladder.FootTile))
            {
                desired[ladder.FootTile] = new WallTile(WallTileKind.Ladder, 1, ladders[i], PathSide.Ai);
            }
        }

        LayerRaw.Replace(desired, _player);
        _dirty = false;
        _syncedBuildings = _world.Buildings.Count;
        _syncedLadders = _world.Ladders.Count;
        Rebuilds++;
    }

    private static HashSet<int> ComponentsAround(Pathfinder pathfinder, int cx, int cy)
    {
        var components = new HashSet<int>();
        PassabilityGrid grid = pathfinder.Grid;
        for (int y = cy - 3; y <= cy + 3; y++)
        {
            for (int x = cx - 3; x <= cx + 3; x++)
            {
                if (grid.Contains(x, y) && grid.IsPassable(x, y))
                {
                    components.Add(pathfinder.Connectivity.GetComponent(grid.Index(x, y)));
                }
            }
        }

        components.Remove(ConnectivityMap.NoComponent);
        return components;
    }

    // Where the fighters of `faction` that defend stand: alive, on the map, not sheltered or down, a unit that does not flee
    // and no villager (a soldier, a guard of a camp).
    private List<(int X, int Y)> Defenders(Simulation sim, byte faction)
    {
        var defenders = new List<(int X, int Y)>();
        ReadOnlySpan<EntityId> owners = _world.Combatants.Entities;
        Span<Combatant> values = _world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction != faction || c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
                || sim.Content.Get<UnitDef>(c.Unit).Flees || Combatants.IsVillager(sim, owners[i]) || !_positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            defenders.Add((p.TileX, p.TileY));
        }

        return defenders;
    }

    private static bool PlacesLadders(Simulation sim, PartyRecord record) =>
        record.Composition.Any(c => sim.Content.Get(c.Unit) is UnitDef { PlacesLadders: true });

    // One wall tile per FightersPerLadder fighters, nearest to the entry first (Chebyshev of the foot, then tile index), spaced apart.
    private List<int> LadderWalls(Simulation sim, PartyRecord record, int ex, int ey, int cx, int cy)
    {
        SiegeBalanceDef balance = sim.Content.Siege;
        int fighters = record.InitialCount > 0 ? record.InitialCount : record.Composition.Sum(c => c.Count);
        int wanted = Math.Clamp(fighters / balance.FightersPerLadder, balance.MinLadders, balance.MaxLadders);
        int size = _world.Size;
        var candidates = new List<(int Distance, int Wall)>();
        foreach ((int tile, WallTile entry) in LayerRaw.Tiles)
        {
            if (entry.Kind != WallTileKind.Wall || SettlementOf(entry.Owner) != record.Target)
            {
                continue;
            }

            int foot = LadderRules.FootTileOf(sim, tile, cx, cy);
            if (foot >= 0)
            {
                candidates.Add((AgentMovement.Distance(ex, ey, foot % size, foot / size), tile));
            }
        }

        candidates.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Wall.CompareTo(b.Wall));
        var chosen = new List<int>();
        foreach ((int _, int wall) in candidates)
        {
            if (chosen.Count >= wanted)
            {
                break;
            }

            if (chosen.TrueForAll(c => AgentMovement.Distance(c % size, c / size, wall % size, wall / size) >= balance.LadderSpacingTiles))
            {
                chosen.Add(wall);
            }
        }

        return chosen;
    }
}
