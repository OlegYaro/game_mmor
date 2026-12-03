using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// How a fighter behaves right now (<c>docs/research/command-mode.md</c>, ADR 0014 b): where it looks for enemies, how far,
/// and whether it walks after them or back to a post.
/// </summary>
/// <param name="Engages">False: it never picks a target (a villager, a ram, a retreating raider).</param>
/// <param name="AnchorTile">Tile index the search radius is measured from; -1: from the fighter itself.</param>
/// <param name="Radius">Search radius in tiles (Chebyshev) around the anchor.</param>
/// <param name="Chases">True when it walks to a target out of reach; false when it fights only what comes in reach.</param>
/// <param name="ReturnTile">Tile index it walks back to without a target (a post, an objective, the hero); -1 for none.</param>
/// <param name="ReturnRange">How close to <paramref name="ReturnTile"/> is close enough (0: the tile itself).</param>
/// <param name="GuardTile">A second place it watches (the barracks of a garrison soldier); -1 for none.</param>
/// <param name="GuardRadius">Radius in tiles around <paramref name="GuardTile"/>.</param>
/// <param name="Searches">False: it picks no new target, it only fights back the one that attacked it (a fighter on the move, 25.10.2026).</param>
internal readonly record struct Conduct(bool Engages, int AnchorTile, int Radius, bool Chases, int ReturnTile, int ReturnRange = 0, int GuardTile = -1,
    int GuardRadius = 0, bool Searches = true)
{
    /// <summary>Never fights back on its own.</summary>
    public static Conduct Passive { get; } = new(false, -1, 0, false, -1);
}

/// <summary>
/// Stances and the behaviour without an order (<c>docs/research/command-mode.md</c>, table "Что делает боец без приказа"):
/// <list type="bullet">
/// <item>Hold (an order, or the hero by default): fights what comes within reach, does not move for it.</item>
/// <item>Defend (an order with a post): fights enemies within <see cref="CombatBalanceDef.LeashTiles"/> of the post and walks
/// back to it.</item>
/// <item>Aggressive (soldiers and raiders by default): chases the nearest enemy within its sight.</item>
/// </list>
/// Villagers (<see cref="Combatants.IsVillager"/>, 24.10.2026) fight with a club what comes within reach and never chase; a
/// unit that <see cref="UnitDef.Flees"/> never fights; a ram (<see cref="UnitDef.StructuresOnly"/>) only breaks structures
/// (slice C4). Residents arriving or leaving do not fight. The alarm posts and the shelters are slice C3.
/// </summary>
internal static class Stances
{
    /// <summary>The conduct of <paramref name="entity"/> fighting as <paramref name="unit"/> with reach <paramref name="reach"/> and sight <paramref name="sight"/>.</summary>
    public static Conduct Of(Simulation sim, GameWorld world, EntityId entity, in Combatant combatant, UnitDef unit, int reach, int sight, int ownTile)
    {
        // A peaceful figure of a faction settlement (a unit that flees, no resident) never fights (M5 slice C3).
        if (unit.Flees && !world.Residents.Has(entity))
        {
            return Conduct.Passive;
        }

        CombatBalanceDef balance = sim.Content.Combat;
        if (unit.StructuresOnly)
        {
            // Wave 5b-1: a ram only breaks structures. Under an order it walks the order's way (to its gate, after the hero) and
            // strikes the gate in front of it, but it never picks a fighter as its target; without an order it stands.
            return world.CombatOrders.TryGet(entity, out CombatOrder engineOrder)
                ? OfOrder(sim, world, engineOrder, reach, sight, ownTile, balance) with { Radius = 0, Chases = false, Searches = false }
                : Conduct.Passive;
        }

        if (world.CombatOrders.TryGet(entity, out CombatOrder order))
        {
            // 25.11.2026 (ADR 0034 «Возврат на пост»): a member of a rallied squad of the player whose order waits holds where it rallied
            // and fights what comes within reach, until the squad goes back to its posts (Morale.TryReturn).
            if (Morale.Waits(world, entity, order))
            {
                return new Conduct(true, -1, reach, false, -1);
            }

            Conduct ordered = OfOrder(sim, world, order, reach, sight, ownTile, balance);

            // Iteration 2 (Б7, 03 §3.2 п. 4): a member of a holding squad keeps its slot in the line: it fights within slotLeashTiles of it.
            if (order is { Kind: CombatOrderKind.Hold, Stance: CombatStance.Defend } && Squads.TryGet(world, entity, out SquadRecord squad)
                && squad.Order.Kind == SquadOrderKind.Hold)
            {
                ordered = ordered with { Radius = Math.Min(ordered.Radius, balance.SquadRules.SlotLeashTiles) };
            }

            // A shooter shoots whatever stands within its reach (command-mode.md: "в пределах дальности"): the leash of a post
            // and the contact of an objective only limit where a fighter walks, they must not shorten a bow (M4 balance).
            return unit.IsRanged && ordered.Engages && ordered.Radius < reach ? ordered with { Radius = reach } : ordered;
        }

        if (world.Heroes.Has(entity))
        {
            return new Conduct(true, -1, reach, false, -1);
        }

        if (world.Residents.TryGet(entity, out Resident resident))
        {
            if (unit.Flees || resident.State is ResidentState.Arriving or ResidentState.Leaving)
            {
                return Conduct.Passive;
            }

            if (string.Equals(unit.Id, balance.VillagerUnit, StringComparison.Ordinal))
            {
                // 24.10.2026: a villager fights with its club only what comes within reach where it stands (at its work,
                // its home), and never chases.
                return new Conduct(true, -1, reach, false, -1);
            }

            // A soldier of a garrison also watches its barracks: enemies within sight and leash of it (FR-NPC-09).
            int guardTile = GarrisonTile(sim, world, entity);
            return new Conduct(true, -1, unit.IsRanged ? reach : sight, !unit.IsRanged, -1, 0, guardTile,
                guardTile < 0 || unit.IsRanged ? 0 : sight + balance.LeashTiles);
        }

        // A fighter of an AI faction (or one spawned for the player without being a resident): it chases what it sees.
        bool chases = combatant.Faction != FactionIds.Player || !unit.IsRanged;
        return new Conduct(true, -1, chases ? sight : reach, chases, -1);
    }

    private static Conduct OfOrder(Simulation sim, GameWorld world, CombatOrder order, int reach, int sight, int ownTile, CombatBalanceDef balance)
    {
        switch (order.Kind)
        {
            case CombatOrderKind.Move:
                // 25.10.2026: a fighter on the move fights back whoever attacks it within its reach, without looking for
                // targets or chasing; it walks on to its tile afterwards (CombatRules.FinishMove).
                return new Conduct(true, -1, reach, false, order.Tile, Searches: false);
            case CombatOrderKind.Retreat:
                return Conduct.Passive;
            case CombatOrderKind.Objective:
                return new Conduct(true, -1, Math.Min(sight, balance.ContactTiles), true, order.Tile);
            case CombatOrderKind.Follow:
                int hero = HeroTile(sim, world);
                return hero < 0
                    ? new Conduct(true, -1, reach, false, -1)
                    : new Conduct(true, hero, balance.LeashTiles, true, hero, balance.FollowTiles);
            case CombatOrderKind.Attack:
                return new Conduct(true, -1, sight, true, -1);
            case CombatOrderKind.Raze:
                // Wave 5b-2: to the hut and work there; it fights what comes within its reach and does not chase (a sortie meets it at
                // the hut, it is not drawn into the camp's gate).
                return new Conduct(true, -1, Math.Max(1, reach), false, order.Tile);
            case CombatOrderKind.Ladder:
                // Wave 5b-1: to the ladder's foot, up onto the wall once it stands; on the way it fights only what comes within reach.
                return new Conduct(true, -1, Math.Max(1, reach), false, Siege.LadderOrders.StandTileOf(sim, world, order));
        }

        int post = order.Tile >= 0 ? order.Tile : ownTile;
        return order.Stance switch
        {
            CombatStance.Defend => new Conduct(true, post, balance.LeashTiles, true, post),
            CombatStance.Aggressive => new Conduct(true, -1, sight, true, -1),
            _ => new Conduct(true, -1, reach, false, -1),
        };
    }

    // The centre tile of the garrison building `entity` is assigned to, or -1.
    private static int GarrisonTile(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId building = Jobs.WorkCrews.WorkplaceOf(world, entity);
        if (building == EntityId.None || !world.Buildings.TryGet(building, out Buildings.Building b)
            || !Jobs.WorkCrews.TryGetGarrison(sim.Content, b, out _, out _))
        {
            return -1;
        }

        (int width, int height) = Buildings.Construction.FootprintOf(Buildings.Construction.DefOf(sim.Content, b), b.Rotation);
        return ((b.Y + (height / 2)) * world.Size) + b.X + (width / 2);
    }

    private static int HeroTile(Simulation sim, GameWorld world)
    {
        // M5 slice C5: a hero travelling across the world map is nowhere on the map; who follows it waits where it stands.
        EntityId hero = world.HeroEntity;
        return hero != EntityId.None && world.Factions.Travel is null && sim.Positions.TryGet(hero, out Entities.Position p) ? (p.TileY * world.Size) + p.TileX : -1;
    }
}
