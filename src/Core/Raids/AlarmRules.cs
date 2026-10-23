using Core.Combat;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The settlement's alarm (FR-NPC-10, FR-HERO-12, ADR 0014). Slice C3 carries it out: the warning raises it, residents and
/// the hero take shelter, defenders go to their posts, it ends after a quiet while; the bell and the hero's shelter are
/// commands. In this build the alarm is never raised: <see cref="IsOn"/> reads the state, everything else does nothing.
/// </summary>
public static class AlarmRules
{
    /// <summary>True while the alarm is on.</summary>
    public static bool IsOn(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Combat.Alarm.On;
    }

    /// <summary>Raises the alarm for <paramref name="reason"/>; true when it went on. Slice C3; in this build it stays off (false).</summary>
    public static bool Raise(Simulation sim, AlarmReason reason)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return false;
    }

    /// <summary>Executes <see cref="SetAlarmCommand"/> (slice C3).</summary>
    internal static void SetManual(Simulation sim, bool on) =>
        M4CommandOutcome.NotYet(sim, SetAlarmCommand.KindName, "C3", on ? "on" : "off");

    /// <summary>Executes <see cref="HeroShelterCommand"/> (slice C3).</summary>
    internal static void HeroShelter(Simulation sim, bool on) =>
        M4CommandOutcome.NotYet(sim, HeroShelterCommand.KindName, "C3", on ? "on" : "off");
}
