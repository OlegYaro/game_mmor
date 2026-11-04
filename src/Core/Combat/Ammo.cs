using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// Arrows of the player's archers (wave 3, К10: the bow from wood no longer goes round the iron for free). A player's resident
/// fighting as a unit with <see cref="UnitDef.AmmoItem"/> shoots only while the main storages (no outpost) hold that item;
/// each shot uses one with a chance of 1 in <see cref="UnitDef.ShotsPerAmmo"/>, decided by a hash of the shooter and the
/// tick (no random numbers drawn, nothing saved). Raiders and the towns' fighters carry their own.
/// </summary>
public static class Ammo
{
    /// <summary>True when <paramref name="self"/> may shoot now: it needs no arrows, or the storages have some.</summary>
    public static bool HasFor(Simulation sim, GameWorld world, EntityId self, UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(unit);
        if (!Uses(sim, world, self, unit, out DefId item) || InStorages(sim, world, item) > 0)
        {
            return true;
        }

        // Once a game hour per shooter: the game tells the player the archers stand without arrows.
        if (sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) == sim.Tick && sim.Positions.TryGet(self, out Position at))
        {
            world.AddCombatEvent(sim.Tick, CombatEventKind.OutOfAmmo, self, EntityId.None, unit.AmmoItem!, string.Empty, at.TileX, at.TileY);
        }

        return false;
    }

    /// <summary>After a shot of <paramref name="self"/>: one arrow out of the storages when the hash says so (see the class remarks).</summary>
    public static void Spend(Simulation sim, GameWorld world, EntityId self, UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(unit);
        if (!Uses(sim, world, self, unit, out DefId item) || !Spends(self, sim.Tick, unit.ShotsPerAmmo))
        {
            return;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!IsMainStorage(sim, world, owners[i], buildings[i]))
            {
                continue;
            }

            ref Inventory stock = ref world.Inventories.Get(owners[i]);
            stock = stock.Remove(item, 1, out int removed);
            if (removed > 0)
            {
                world.Ledger.Add(LedgerFlow.Consumed, item, removed);
                return;
            }
        }
    }

    /// <summary>True when the shot of <paramref name="shooter"/> at <paramref name="tick"/> uses an arrow (1 in <paramref name="shots"/>).</summary>
    public static bool Spends(EntityId shooter, long tick, int shots)
    {
        if (shots <= 1)
        {
            return true;
        }

        unchecked
        {
            uint h = (((uint)shooter.Index * 2654435761u) + ((uint)shooter.Generation * 97u)) ^ ((uint)tick * 40503u);
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return h % (uint)shots == 0;
        }
    }

    // The arrows `self` needs: a player's resident of a unit with an ammo item.
    private static bool Uses(Simulation sim, GameWorld world, EntityId self, UnitDef unit, out DefId item)
    {
        item = default;
        return unit.AmmoItem is { } id && unit.ShotsPerAmmo > 0 && world.Residents.Has(self) && world.Combatants.TryGet(self, out Combatant c)
            && c.Faction == FactionIds.Player && sim.Content.TryGetId(id, out item);
    }

    private static long InStorages(Simulation sim, GameWorld world, DefId item)
    {
        long total = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsMainStorage(sim, world, owners[i], buildings[i]))
            {
                total += world.Inventories.Get(owners[i]).Count(item);
            }
        }

        return total;
    }

    private static bool IsMainStorage(Simulation sim, GameWorld world, EntityId owner, Building building) =>
        Construction.IsAvailableStorage(world, owner, building) && !Outposts.IsOutpost(Construction.DefOf(sim.Content, building));
}
