using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Core.Siege.Engines;

namespace Core.Siege.Assault;

/// <summary>A gun of a party and the fighters that crew it (concept rework step 4, wave 4.11, AX75, <see cref="Batteries.Crews"/>).</summary>
/// <param name="Gun">The engine that shoots (a catapult, a ballista).</param>
/// <param name="Crew">The melee fighters that stand by it, at most its <see cref="UnitDef.CrewMin"/>.</param>
internal sealed record Battery(EntityId Gun, IReadOnlyList<EntityId> Crew);

/// <summary>
/// The batteries of the player's campaign (concept rework step 4, wave 4.11; the cause of AX75): a gun — an engine that shoots (the ballista, the
/// catapult; not a ram, a mantlet or a wagon) — walks to a post within its reach of the front, short of it by <see cref="MarginTiles"/>, and its
/// <see cref="UnitDef.CrewMin"/> melee fighters stand on the tiles round it. Before the wave the commander sent a gun to the gate like a ram and
/// no fighter stood by it, so it never had the crew <see cref="EngineRules.MayShoot"/> asks for and never shot. A gun that already has a wall,
/// a tower or a gate in its reach stays where it is (<see cref="EngineRules.TryBombard"/> stopped it there). The crews are the last melee fighters
/// by entity (the reserve's end), the guns in entity order; a fighter with the player's own order keeps it. Integers only; nothing rolls.
/// </summary>
internal static class Batteries
{
    // A gun stands this many tiles short of its full reach (where it stands, not balance: the stone must reach the wall behind the front too).
    private const int MarginTiles = 2;

    // Rings searched round a post blocked by the ground or a building (an engine bound, not balance).
    private const int SearchRings = 3;

    // A post the one-in-a-tile rule moved is still the post given (as AssaultCommander's posts).
    private const int PostDriftTiles = 3;

    /// <summary>True when <paramref name="unit"/> is a gun: an engine that shoots, no mantlet and no wagon of the train.</summary>
    internal static bool IsGun(ContentCatalog content, UnitDef unit) =>
        unit.Engine is not null && unit.Engine != Mantlets.Kind && unit.IsRanged && !Raids.WagonRules.IsWagon(content, unit);

    /// <summary>The guns among <paramref name="members"/> (alive, on the map; in member order) with the crew of each.</summary>
    internal static List<Battery> Crews(Simulation sim, GameWorld world, IReadOnlyList<EntityId> members)
    {
        var guns = new List<(EntityId Gun, int Need)>();
        var melee = new List<EntityId>();
        foreach (EntityId member in members)
        {
            if (member == world.HeroEntity || !world.Combatants.TryGet(member, out Combatant c) || c.Hp <= 0 || !sim.Positions.Has(member)
                || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0)
            {
                continue;
            }

            UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
            if (IsGun(sim.Content, unit))
            {
                // A gun that cannot pay a shot (no stone in the train or the storages) gets no crew: they storm instead.
                if (EngineRules.HasAmmo(sim, world, member, unit))
                {
                    guns.Add((member, unit.CrewMin));
                }
            }
            else if (unit is { Engine: null, IsRanged: false, StructuresOnly: false, Flees: false } && !Squads.IsFleeing(c))
            {
                melee.Add(member);
            }
        }

        var batteries = new List<Battery>(guns.Count);
        int next = melee.Count - 1;
        foreach ((EntityId gun, int need) in guns)
        {
            var crew = new List<EntityId>();
            for (int k = 0; k < need && next >= 0; k++)
            {
                crew.Add(melee[next--]);
            }

            batteries.Add(new Battery(gun, crew));
        }

        return batteries;
    }

    /// <summary>
    /// Where a gun of <paramref name="unit"/> stands to shoot at <paramref name="aim"/>: the tile its reach less <see cref="MarginTiles"/> (never
    /// under its least reach) from the aim towards <paramref name="from"/>, or the nearest open ground tile round it; -1 when there is none.
    /// </summary>
    internal static int PostFor(Simulation sim, GameWorld world, UnitDef unit, int aim, int from)
    {
        int size = world.Size;
        if (aim < 0 || from < 0)
        {
            return -1;
        }

        int reach = Math.Max(Math.Max(1, unit.MinRange), unit.Range - MarginTiles);
        (int x, int y) = Raids.CampaignRules.PointToward(size, aim % size, aim / size, from % size, from / size, reach);
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        for (int r = 0; r <= SearchRings; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty)
                        && world.SiegeHooks.RaiseAt((ty * size) + tx) == 0)
                    {
                        return (ty * size) + tx;
                    }
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// One look at the batteries (see the class remarks): every gun without a target in its reach walks to its post against
    /// <paramref name="aim"/> (from the side of <paramref name="from"/>), its crew to the tiles round the gun (round its post while it walks).
    /// At most <paramref name="budget"/> orders; returns the orders given.
    /// </summary>
    internal static int Lead(Simulation sim, GameWorld world, IReadOnlyList<Battery> batteries, int aim, int from, int budget)
    {
        int size = world.Size;
        int given = 0;
        foreach (Battery battery in batteries)
        {
            if (given >= budget)
            {
                break;
            }

            EntityId gun = battery.Gun;
            UnitDef unit = sim.Content.Get<UnitDef>(world.Combatants.Get(gun).Unit);
            bool has = world.CombatOrders.TryGet(gun, out CombatOrder order);
            if (!(has && order.ByPlayer) && !EngineRules.HasStructureInReach(sim, world, gun, unit))
            {
                int post = PostFor(sim, world, unit, aim, from);
                if (post >= 0 && !(has && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold && order.Tile >= 0
                    && Distance(order.Tile, post, size) <= PostDriftTiles))
                {
                    CombatRules.SetOrder(sim, gun, new CombatOrder(CombatOrderKind.Move, post, EntityId.None, CombatStance.Aggressive, sim.Tick));
                    has = world.CombatOrders.TryGet(gun, out order);
                    given++;
                }
            }

            Position at = sim.Positions.Get(gun);
            bool moving = world.Movers.TryGet(gun, out Mover mover) && mover.IsMoving;
            int stand = moving && has && order.Kind == CombatOrderKind.Move && order.Tile >= 0 ? order.Tile : (at.TileY * size) + at.TileX;
            List<int> round = Round(world, stand);
            for (int k = 0; k < battery.Crew.Count && round.Count > 0 && given < budget; k++)
            {
                EntityId hand = battery.Crew[k];
                bool hasOrder = world.CombatOrders.TryGet(hand, out CombatOrder own);
                if (hasOrder && own.ByPlayer)
                {
                    continue;
                }

                int tile = round[k % round.Count];
                if (hasOrder && own.Kind is CombatOrderKind.Move or CombatOrderKind.Hold && own.Tile >= 0 && Distance(own.Tile, stand, size) <= 1)
                {
                    continue;
                }

                CombatRules.SetOrder(sim, hand, new CombatOrder(CombatOrderKind.Move, tile, EntityId.None, CombatStance.Hold, sim.Tick));
                given++;
            }
        }

        return given;
    }

    /// <summary>The guns and crews of <paramref name="batteries"/> leave their posts (their orders are cleared, but the player's own).</summary>
    internal static void Recall(Simulation sim, GameWorld world, IReadOnlyList<Battery> batteries)
    {
        foreach (Battery battery in batteries)
        {
            foreach (EntityId member in (List<EntityId>)[battery.Gun, .. battery.Crew])
            {
                if (world.CombatOrders.TryGet(member, out CombatOrder order) && !order.ByPlayer && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold)
                {
                    CombatRules.ClearOrder(sim, member);
                }
            }
        }
    }

    // Chebyshev distance of two tiles.
    private static int Distance(int a, int b, int size) => Math.Max(Math.Abs((a % size) - (b % size)), Math.Abs((a / size) - (b / size)));

    // The open ground tiles round `tile` (Chebyshev 1), in a fixed order: the crew's places.
    private static List<int> Round(GameWorld world, int tile)
    {
        int size = world.Size;
        int x = tile % size;
        int y = tile / size;
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        var round = new List<int>(8);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int tx = x + dx;
                int ty = y + dy;
                if ((dx != 0 || dy != 0) && grid.Contains(tx, ty) && grid.IsPassable(tx, ty) && world.SiegeHooks.RaiseAt((ty * size) + tx) == 0)
                {
                    round.Add((ty * size) + tx);
                }
            }
        }

        return round;
    }
}
