using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The healer's work (wave 4, ECO-039, ECO-046, SIM-007, plan §2.G п. 4: «лекарь лечит раненых после боя»;
/// <see cref="SpecialistWorkDef"/>). Read-only rules: who is a healer, who counts as wounded, whom a healer walks to and how
/// much more a treated fighter heals. Nothing of it is saved: the healer's walk is its mover, the treatment a function of where
/// the healer stands.
/// </summary>
/// <remarks>
/// <para>A healer is a resident of the profession <see cref="SpecialistWorkDef.Healer"/>, alive, here (not arriving, leaving,
/// away, hiding or defending). A wounded one is a fighter of the player (the hero or a resident) within the settlement's
/// territory whose health is below <see cref="SpecialistWorkDef.WoundedPermille"/> of its maximum and that took no damage for
/// <see cref="CombatBalanceDef.HealDelayTicks"/> (the fight is over). An idle healer walks to the most wounded (the lowest share
/// of health, then the nearest, then the lower id; <see cref="PatientOf"/>) and stands next to it.</para>
/// <para>Every hour, a fighter that heals at all (<see cref="CombatRules"/>) and stands within <see cref="SpecialistWorkDef.HealRangeTiles"/>
/// (Chebyshev) of a healer regains <see cref="SpecialistWorkDef.TreatPermillePerHour"/> of its maximum on top of its own
/// healing (<see cref="TreatPerHour"/>), once, however many healers stand by.</para>
/// </remarks>
public static class Healing
{
    private const int Permille = 1000;

    /// <summary>True when <paramref name="entity"/> is a healer at work (see the class remarks).</summary>
    public static bool IsHealer(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && sim.Content.Combat.Specialists is { } work && sim.Content.TryGetId(work.Healer, out DefId healer)
            && world.Residents.TryGet(entity, out Resident resident) && resident.Profession == healer && IsHere(resident) && CombatRules.IsAlive(sim, entity);
    }

    /// <summary>The healers at work, in entity order.</summary>
    public static List<EntityId> Healers(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var found = new List<EntityId>();
        if (sim.World is not { } world || sim.Content.Combat.Specialists is not { } work || !sim.Content.TryGetId(work.Healer, out DefId healer))
        {
            return found;
        }

        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].Profession == healer && IsHere(residents[i]) && CombatRules.IsAlive(sim, owners[i]) && sim.Positions.Has(owners[i]))
            {
                found.Add(owners[i]);
            }
        }

        return found;
    }

    /// <summary>True when <paramref name="entity"/> is wounded (see the class remarks).</summary>
    public static bool IsWounded(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Combat.Specialists is not { } work || !world.Combatants.TryGet(entity, out Combatant c)
            || c.Faction != Factions.FactionIds.Player || c.Hp <= 0 || (c.Flags & CombatantConditions.Downed) != 0 || !sim.Positions.TryGet(entity, out Position p)
            || (c.LastDamageTick != Combatant.NeverDamaged && sim.Tick - c.LastDamageTick < sim.Content.Combat.HealDelayTicks))
        {
            return false;
        }

        int max = Combatants.MaxHp(sim, entity);
        return (long)c.Hp * Permille < (long)max * work.WoundedPermille && Construction.GetTerritory(sim) is { } land && land.Contains(p.TileX, p.TileY);
    }

    /// <summary>
    /// The wounded the healer <paramref name="healer"/> walks to (see the class remarks), or <see cref="EntityId.None"/> when
    /// nobody is wounded.
    /// </summary>
    public static EntityId PatientOf(Simulation sim, EntityId healer)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Positions.TryGet(healer, out Position at))
        {
            return EntityId.None;
        }

        EntityId best = EntityId.None;
        (long Share, long Distance) bestKey = (long.MaxValue, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (owners[i] == healer || values[i].Faction != Factions.FactionIds.Player || !IsWounded(sim, owners[i]))
            {
                continue;
            }

            Position p = sim.Positions.Get(owners[i]);
            long share = (long)values[i].Hp * Permille / Math.Max(1, Combatants.MaxHp(sim, owners[i]));
            (long, long) key = (share, Math.Max(Math.Abs(p.TileX - at.TileX), Math.Abs(p.TileY - at.TileY)));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    /// <summary>
    /// The health <paramref name="entity"/> (maximum <paramref name="max"/>) regains from treatment this hour: the treatment's share
    /// when a healer other than itself stands within range, else 0 (see the class remarks). <paramref name="healers"/> are
    /// the positions of the healers at work; <paramref name="by"/> is the healer that treats (the first in range).
    /// </summary>
    public static int TreatPerHour(Simulation sim, EntityId entity, int max, IReadOnlyList<(EntityId Healer, int X, int Y)> healers, out EntityId by)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(healers);
        by = EntityId.None;
        if (sim.Content.Combat.Specialists is not { } work || healers.Count == 0 || !sim.Positions.TryGet(entity, out Position p)
            || sim.World is not { } world || !world.Combatants.TryGet(entity, out Combatant c) || c.Faction != Factions.FactionIds.Player)
        {
            return 0;
        }

        foreach ((EntityId healer, int x, int y) in healers)
        {
            if (healer != entity && Math.Max(Math.Abs(p.TileX - x), Math.Abs(p.TileY - y)) <= work.HealRangeTiles)
            {
                by = healer;
                return (int)Math.Max(1, (long)max * work.TreatPermillePerHour / Permille);
            }
        }

        return 0;
    }

    // Here and able to work: not arriving, leaving, away, hiding or defending.
    private static bool IsHere(Resident resident) =>
        resident.State is not (ResidentState.Arriving or ResidentState.Leaving or ResidentState.Travelling or ResidentState.Sheltering or ResidentState.Sheltered
            or ResidentState.Defending);
}
