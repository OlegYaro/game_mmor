using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// The peaceful figures' day (slice 1d; ADR 0015, «1d»): each has a work place by its entity index, goes there, stays a while,
/// now and then goes home, and goes home at night. No new component and no save change: everything follows from the entity
/// index, the tick and the settlement's buildings.
/// </summary>
public static partial class SettlementMaterializer
{
    /// <summary>
    /// Where a peaceful figure with entity index <paramref name="index"/> walks to in its decision number
    /// <paramref name="cycle"/> (<c>(tick + 37 × index) / wanderTicks</c>), or -1 to stay where it is.
    /// </summary>
    /// <remarks>
    /// While the player's raid is engaged on the settlement (<paramref name="gathering"/>) a spot around the hall
    /// (<c>(7919 × cycle + 104729 × index) mod n</c>). At night (<paramref name="night"/>) its home spot. By day its role is
    /// work place <c>index mod roles</c> (<see cref="SettlementSpots.Work"/>: one per kind of building and the posts), and the
    /// phase <c>(cycle + index) mod 3</c> decides: 0 to its work spot <c>(7 × index + round) mod n</c> of the role
    /// (<c>round = cycle / 3</c>), 1 stay (at work), 2 home when <c>(round + index)</c> is even, else to the next work spot.
    /// The home spot is spot <c>13 × index mod n</c> around the homes (<see cref="SettlementSpots.Home"/>). A spot is taken
    /// only when it is passable on the ground; else the next of its list, and -1 when none is.
    /// </remarks>
    internal static int NextSpot(PassabilityGrid grid, GameWorld world, SettlementSpots spots, int index, long cycle, bool night, bool gathering)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(spots);
        if (gathering)
        {
            ulong hash = (7919UL * (ulong)cycle) + (104729UL * (ulong)index);
            return FirstOpen(grid, world, spots.Hall, spots.Hall.Length == 0 ? 0 : (int)(hash % (ulong)spots.Hall.Length));
        }

        if (night)
        {
            return HomeSpot(grid, world, spots, index);
        }

        long round = cycle / 3;
        return ((cycle + index) % 3) switch
        {
            0 => WorkSpot(grid, world, spots, index, round),
            1 => -1,
            _ => (round + index) % 2 == 0 ? HomeSpot(grid, world, spots, index) : WorkSpot(grid, world, spots, index, round + 1),
        };
    }

    /// <summary>
    /// The walking spots of materialized settlement <paramref name="settlement"/> by role (see <see cref="SettlementSpots"/>),
    /// from the cache while its buildings are the same.
    /// </summary>
    internal static SettlementSpots SpotsOf(Simulation sim, GameWorld world, SettlementRecord settlement)
    {
        ulong key = KeyOf(world, settlement.Id);
        if (world.SettlementSpots.TryGetValue(settlement.Id, out SettlementSpots? cached) && cached.Key == key)
        {
            return cached;
        }

        SettlementSpots spots = BuildSpots(sim, world, settlement, key);
        world.SettlementSpots[settlement.Id] = spots;
        return spots;
    }

    // Peaceful figures standing still walk on (see NextSpot). Nothing to do without a materialized settlement that has them.
    private static void Wander(Simulation sim, GameWorld world)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        bool any = false;
        foreach (SettlementRecord s in settlements)
        {
            any |= s.State == SettlementState.Active && TemplateOf(sim.Content, s) is { Civilians: > 0 };
        }

        if (!any)
        {
            return;
        }

        bool night = sim.Now.IsNight;
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        var spotsOf = new Dictionary<int, SettlementSpots>();
        var moves = new List<(EntityId Figure, int Spot)>();
        long radius = (long)sim.Content.Factions.MaterializeTiles * sim.Content.Factions.MaterializeTiles;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            EntityId figure = owners[i];
            if (c.Hp <= 0 || !FactionIds.IsAi(sim.Content, c.Faction) || !sim.Content.Get<UnitDef>(c.Unit).Flees || world.PartyMembers.Has(figure)
                || world.Residents.Has(figure) || !sim.Positions.TryGet(figure, out Position p) || !world.Movers.TryGet(figure, out Mover mover) || mover.IsMoving)
            {
                continue;
            }

            int home = NearestActive(world, c.Faction, p.TileX, p.TileY);
            if (home == 0 || !StrategicSettlements.TryGet(world, home, out SettlementRecord s) || Squared(p.TileX - s.X, p.TileY - s.Y) > radius
                || TemplateOf(sim.Content, s) is not { Civilians: > 0 } template || (sim.Tick + (37L * figure.Index)) % template.CivilianWanderTicks != 0)
            {
                continue;
            }

            if (!spotsOf.TryGetValue(home, out SettlementSpots? spots))
            {
                spots = SpotsOf(sim, world, s);
                spotsOf[home] = spots;
            }

            bool gathering = Raids.PlayerRaidRules.TryGetParty(world, out PartyRecord party) && party.Target == home && party.State == PartyState.Engaged;
            long cycle = (sim.Tick + (37L * figure.Index)) / template.CivilianWanderTicks;
            int spot = NextSpot(grid, world, spots, figure.Index, cycle, night, gathering);
            if (spot >= 0 && spot != (p.TileY * world.Size) + p.TileX)
            {
                moves.Add((figure, spot));
            }
        }

        foreach ((EntityId figure, int spot) in moves)
        {
            world.Movers.Get(figure) = AgentMovement.TryPlan(sim, world, figure, spot, 0, sprint: false, out Mover planned) ? planned : Mover.Idle;
        }
    }

    private static int HomeSpot(PassabilityGrid grid, GameWorld world, SettlementSpots spots, int index) =>
        FirstOpen(grid, world, spots.Home, spots.Home.Length == 0 ? 0 : (int)((13L * index) % spots.Home.Length));

    private static int WorkSpot(PassabilityGrid grid, GameWorld world, SettlementSpots spots, int index, long round)
    {
        if (spots.Work.Count == 0)
        {
            return HomeSpot(grid, world, spots, index);
        }

        int[] tiles = spots.Work[index % spots.Work.Count];
        return FirstOpen(grid, world, tiles, tiles.Length == 0 ? 0 : (int)(((7L * index) + round) % tiles.Length));
    }

    // The first tile of `tiles` from `start` on (wrapping) that is passable on the ground; -1 when none is.
    private static int FirstOpen(PassabilityGrid grid, GameWorld world, int[] tiles, int start)
    {
        for (int k = 0; k < tiles.Length; k++)
        {
            int tile = tiles[(start + k) % tiles.Length];
            if (grid.IsPassable(tile) && world.SiegeHooks.RaiseAt(tile) == 0)
            {
                return tile;
            }
        }

        return -1;
    }

    // A fingerprint of the settlement's buildings (their entity ids in entity order): the spots stay valid while it holds.
    private static ulong KeyOf(GameWorld world, int settlement)
    {
        const ulong Prime = 1099511628211UL;
        ulong key = 14695981039346656037UL;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> values = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Settlement == settlement)
            {
                key = (key ^ (uint)owners[i].Index) * Prime;
                key = (key ^ (uint)owners[i].Generation) * Prime;
            }
        }

        return key;
    }

    // The spots by role from the settlement's buildings in entity order (see SettlementSpots).
    private static SettlementSpots BuildSpots(Simulation sim, GameWorld world, SettlementRecord settlement, ulong key)
    {
        ContentCatalog content = sim.Content;
        (int cx, int cy) = CenterOf(sim, world, settlement);
        string? homeId = TemplateOf(content, settlement)?.CivilianHome;
        var groups = new List<(DefId Def, List<int> Tiles)>();
        var posts = new List<int>();
        var homes = new List<int>();
        var hall = new List<int>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != settlement.Id)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(content, b);
            string? kind = Construction.LevelOf(content, b).Defense?.Kind;
            (int width, int height) = Construction.FootprintOf(def, b.Rotation);
            if (string.Equals(kind, "wall", StringComparison.Ordinal))
            {
                continue;
            }

            if (kind is not null && !string.Equals(kind, Raids.PlunderRules.HallKind, StringComparison.Ordinal))
            {
                // A gate, stairs or a tower: the tiles next to it on the inner side.
                int own = int.MaxValue;
                for (int y = b.Y; y < b.Y + height; y++)
                {
                    for (int x = b.X; x < b.X + width; x++)
                    {
                        own = Math.Min(own, AgentMovement.Distance(x, y, cx, cy));
                    }
                }

                AddRing(world, posts, b.X, b.Y, width, height, (x, y) => AgentMovement.Distance(x, y, cx, cy) < own);
                continue;
            }

            if (kind is not null)
            {
                AddRing(world, hall, b.X, b.Y, width, height, null);
            }

            if (string.Equals(def.Id, homeId, StringComparison.Ordinal))
            {
                AddRing(world, homes, b.X, b.Y, width, height, null);
                continue;
            }

            int g = groups.FindIndex(e => e.Def == b.Def);
            if (g < 0)
            {
                groups.Add((b.Def, []));
                g = groups.Count - 1;
            }

            AddRing(world, groups[g].Tiles, b.X, b.Y, width, height, null);
        }

        List<int[]> work = groups.Select(e => e.Tiles.ToArray()).ToList();
        if (posts.Count > 0)
        {
            work.Add([.. posts]);
        }

        return new SettlementSpots(key, work, homes.Count > 0 ? [.. homes] : [.. hall], [.. hall]);
    }

    // Appends the on-map tiles of the ring around a footprint (row by row) that `keep` accepts and the list lacks.
    private static void AddRing(GameWorld world, List<int> tiles, int bx, int by, int width, int height, Func<int, int, bool>? keep)
    {
        for (int y = by - 1; y <= by + height; y++)
        {
            for (int x = bx - 1; x <= bx + width; x++)
            {
                bool ring = x == bx - 1 || x == bx + width || y == by - 1 || y == by + height;
                int tile = (y * world.Size) + x;
                if (ring && world.Map.Terrain.Contains(x, y) && (keep is null || keep(x, y)) && !tiles.Contains(tile))
                {
                    tiles.Add(tile);
                }
            }
        }
    }
}

/// <summary>
/// The walking spots of one materialized settlement by role (slice 1d): the tiles around its buildings, unchecked (whether a
/// tile is passable is asked when a figure picks it). Derived from the buildings and cached in
/// <see cref="GameWorld.SettlementSpots"/> while they stay the same (<see cref="Key"/>); not state.
/// </summary>
internal sealed class SettlementSpots
{
    internal SettlementSpots(ulong key, IReadOnlyList<int[]> work, int[] home, int[] hall)
    {
        Key = key;
        Work = work;
        Home = home;
        Hall = hall;
    }

    /// <summary>Fingerprint of the buildings the spots were taken from.</summary>
    public ulong Key { get; }

    /// <summary>
    /// The work places: per kind of building that is no fortification and no home, in the order of their first building (the
    /// hall, the market, a storage, the fields, wells, workshops, fires), the tiles around its buildings; then the posts (the
    /// tiles inside next to the gate, stairs and towers).
    /// </summary>
    public IReadOnlyList<int[]> Work { get; }

    /// <summary>The tiles around the homes (<see cref="SettlementTemplateDef.CivilianHome"/>), else around the hall.</summary>
    public int[] Home { get; }

    /// <summary>The tiles around the hall (where the figures gather while the player's raid is engaged).</summary>
    public int[] Hall { get; }
}
