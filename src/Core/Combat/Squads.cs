using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Combat;

/// <summary>A squad of the player (25.10.2026, format v14): its number and its fighters in the order they were given.</summary>
/// <param name="Number">1 to <see cref="Squads.Count"/>.</param>
/// <param name="Units">Its fighters (never empty in the state), each in no other squad.</param>
public sealed record Squad(int Number, IReadOnlyList<EntityId> Units) : IStateHashable
{
    /// <inheritdoc />
    public bool Equals(Squad? other) => other is not null && Number == other.Number && Units.SequenceEqual(other.Units);

    /// <inheritdoc />
    public override int GetHashCode() => (Number * 31) + Units.Count;

    /// <summary>Writes the number, the count, then each fighter.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Number);
        writer.WriteInt32(Units.Count);
        foreach (EntityId unit in Units)
        {
            unit.WriteState(writer);
        }
    }
}

/// <summary>
/// The player's squads 1…9 (25.10.2026, owner's decision «отряды в сохранении»; until then they lived in the game only): a
/// remembered selection of fighters, kept in <see cref="CombatState"/> (hash subsystem <c>combat</c>, the save's
/// <c>combat.squads</c>). Changed only by <see cref="SetSquadCommand"/> and <see cref="ClearSquadCommand"/>, so a replay
/// holds them too; the combat system drops fighters that are gone (dead, removed) in every tick. Nothing here rolls.
/// </summary>
public static class Squads
{
    /// <summary>The highest squad number (Ctrl+1 to Ctrl+9).</summary>
    public const int Count = 9;

    /// <summary>Rejection of a squad command: the number is not 1 to <see cref="Count"/>.</summary>
    public const string BadNumber = "bad_squad";

    /// <summary>The squads of the player, by ascending number (empty without a world).</summary>
    public static IReadOnlyList<Squad> Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? world.Combat.SquadsList : [];
    }

    /// <summary>The fighters of squad <paramref name="number"/> (empty when there is none).</summary>
    public static IReadOnlyList<EntityId> Members(Simulation sim, int number)
    {
        foreach (Squad squad in Of(sim))
        {
            if (squad.Number == number)
            {
                return squad.Units;
            }
        }

        return [];
    }

    /// <summary>The number of the squad <paramref name="entity"/> is in, or 0.</summary>
    public static int NumberOf(Simulation sim, EntityId entity)
    {
        foreach (Squad squad in Of(sim))
        {
            foreach (EntityId unit in squad.Units)
            {
                if (unit == entity)
                {
                    return squad.Number;
                }
            }
        }

        return 0;
    }

    /// <summary>Executes <see cref="SetSquadCommand"/> (see there).</summary>
    internal static void Set(Simulation sim, int number, UnitSelection units)
    {
        const string Kind = SetSquadCommand.KindName;
        if (!TryBegin(sim, Kind, number, out GameWorld world))
        {
            return;
        }

        if (units.Count > sim.Content.Combat.MaxCommandUnits)
        {
            Reject(sim, world, Kind, CommandOrders.TooManyUnits);
            return;
        }

        var kept = new List<EntityId>(units.Count);
        foreach (EntityId unit in units)
        {
            string? why = WhyNot(sim, world, unit);
            if (why is null && kept.Contains(unit))
            {
                why = CommandOrders.Duplicate;
            }

            if (why is not null)
            {
                world.AddCombatEvent(sim.Tick, CombatEventKind.OrderSkipped, unit, EntityId.None, Kind, why, -1, -1);
                continue;
            }

            kept.Add(unit);
        }

        List<Squad> squads = world.Combat.SquadsList;
        for (int i = squads.Count - 1; i >= 0; i--)
        {
            Squad squad = squads[i];
            EntityId[] left = [.. squad.Units.Where(u => !kept.Contains(u))];
            if (squad.Number == number || left.Length == 0)
            {
                squads.RemoveAt(i);
            }
            else if (left.Length != squad.Units.Count)
            {
                squads[i] = squad with { Units = left };
            }
        }

        if (kept.Count > 0)
        {
            int at = squads.FindIndex(s => s.Number > number);
            squads.Insert(at < 0 ? squads.Count : at, new Squad(number, kept));
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Squad {number}: {count} fighters", LogField.Of("number", number),
            LogField.Of("count", kept.Count));
    }

    /// <summary>Executes <see cref="ClearSquadCommand"/> (see there).</summary>
    internal static void Clear(Simulation sim, int number)
    {
        if (TryBegin(sim, ClearSquadCommand.KindName, number, out GameWorld world) && world.Combat.SquadsList.RemoveAll(s => s.Number == number) > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Squad {number} is forgotten", LogField.Of("number", number));
        }
    }

    /// <summary>Drops the fighters that are gone from every squad (the combat system, every tick); a squad left empty is gone.</summary>
    internal static void Prune(Simulation sim, GameWorld world)
    {
        List<Squad> squads = world.Combat.SquadsList;
        for (int i = squads.Count - 1; i >= 0; i--)
        {
            Squad squad = squads[i];
            bool gone = false;
            foreach (EntityId unit in squad.Units)
            {
                gone |= !IsMember(sim, world, unit);
            }

            if (!gone)
            {
                continue;
            }

            EntityId[] left = [.. squad.Units.Where(u => IsMember(sim, world, u))];
            if (left.Length == 0)
            {
                squads.RemoveAt(i);
            }
            else
            {
                squads[i] = squad with { Units = left };
            }
        }
    }

    /// <summary>
    /// Checks saved squads: numbers 1 to <see cref="Count"/> ascending without repeats, each with fighters, none in two
    /// squads, at most <paramref name="maxUnits"/> each. The first problem, or null.
    /// </summary>
    internal static string? Check(IReadOnlyList<Squad> squads, int maxUnits)
    {
        var seen = new HashSet<EntityId>();
        int previous = 0;
        foreach (Squad squad in squads)
        {
            if (squad.Number <= previous || squad.Number > Count || squad.Units.Count == 0 || squad.Units.Count > maxUnits || !squad.Units.All(seen.Add))
            {
                return $"squad {squad.Number} is out of order, empty, too large or shares a fighter";
            }

            previous = squad.Number;
        }

        return null;
    }

    // A fighter of the player that still exists (alive or down: the hero stays in its squad while it is down).
    private static bool IsMember(Simulation sim, GameWorld world, EntityId unit) =>
        sim.Entities.IsAlive(unit) && world.Combatants.TryGet(unit, out Combatant c) && c.Faction == FactionIds.Player && c.Hp > 0;

    // Why a fighter cannot be in a squad: a stale id, no fighter, another faction's (or an ally's guard), dead.
    private static string? WhyNot(Simulation sim, GameWorld world, EntityId unit)
    {
        if (!sim.Entities.IsAlive(unit))
        {
            return CommandOrders.Stale;
        }

        if (!world.Combatants.TryGet(unit, out Combatant c))
        {
            return CommandOrders.NotAFighter;
        }

        // Wave 6: an ally's guard is no fighter of the player's squads.
        return c.Faction != FactionIds.Player || Raids.AllyHelpRules.IsGuard(world, unit) ? CommandOrders.Foreign : c.Hp <= 0 ? CommandOrders.Dead : null;
    }

    private static bool TryBegin(Simulation sim, string kind, int number, out GameWorld world)
    {
        if (sim.World is not { } w)
        {
            world = null!;
            sim.Log.Write(sim.Tick, LogLevel.Warning, CommandOrders.LogCategory, "{kind} ignored: {reason}", LogField.Of("kind", kind),
                LogField.Of("reason", CommandOrders.NoWorld));
            return false;
        }

        world = w;
        if (number is < 1 or > Count)
        {
            Reject(sim, world, kind, BadNumber);
            return false;
        }

        return true;
    }

    private static void Reject(Simulation sim, GameWorld world, string kind, string reason)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, CommandOrders.LogCategory, "{kind} turned down: {reason}", LogField.Of("kind", kind), LogField.Of("reason", reason));
        world.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, reason, -1, -1);
    }
}
