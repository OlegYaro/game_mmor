using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// Writes the faction events of the strategic layer (ADR 0014 г) into <see cref="GameWorld.FactionEvents"/> and the log.
/// Events are presentation only: not saved, not hashed, so writing them never changes the simulation.
/// </summary>
public static class FactionEvents
{
    private const string Category = "factions";

    /// <summary>All events of <paramref name="world"/> after sequence <paramref name="sequence"/>, oldest first.</summary>
    public static IEnumerable<FactionEvent> Since(GameWorld world, long sequence)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.FactionEvents.Where(e => e.Sequence > sequence);
    }

    /// <summary>
    /// A modifier of <paramref name="reason"/> moved the relation between <paramref name="a"/> and <paramref name="b"/> by
    /// <paramref name="shift"/> to <paramref name="total"/>. The event's faction is the side that is not the player (the
    /// higher one between two races).
    /// </summary>
    internal static void RelationChanged(Simulation sim, GameWorld world, int a, int b, string reason, int shift, int total)
    {
        int faction = a == FactionIds.Player ? b : b == FactionIds.Player ? a : Math.Max(a, b);
        world.AddFactionEvent(sim.Tick, FactionEventKind.RelationChanged, (byte)faction, 0, reason, shift, total, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, Category, "Relation {a}-{b}: {reason} {shift}, now {total}",
            LogField.Of("a", FactionIds.NameOf(sim.Content, a)), LogField.Of("b", FactionIds.NameOf(sim.Content, b)), LogField.Of("reason", reason),
            LogField.Of("shift", shift), LogField.Of("total", total));
    }

    /// <summary>
    /// Settlement <paramref name="settlement"/> reached level <paramref name="level"/> (0-based): the event names the level
    /// id in <see cref="FactionEvent.Reason"/>, the levels gained in <see cref="FactionEvent.Shift"/> and the level number
    /// (from 1) in <see cref="FactionEvent.Total"/>.
    /// </summary>
    internal static void SettlementGrew(Simulation sim, GameWorld world, SettlementRecord settlement, int fromLevel)
    {
        string level = FactionIds.RaceOf(sim.Content, settlement.Faction).SettlementLevels[settlement.Level].Id;
        world.AddFactionEvent(sim.Tick, FactionEventKind.SettlementGrew, settlement.Faction, settlement.Id, level, settlement.Level - fromLevel,
            settlement.Level + 1, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, Category, "Settlement {id} of {faction} grew to {level}",
            LogField.Of("id", settlement.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, settlement.Faction)), LogField.Of("level", level));
    }
}
