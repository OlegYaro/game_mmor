using Core.Combat;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>"Everyone to the defence" (24.10.2026, save format v11): the villagers fight instead of hiding while the alarm lasts.</summary>
public static partial class AlarmRules
{
    /// <summary>True while everyone is called to arms: the villagers stand at the posts instead of the shelters.</summary>
    public static bool IsCallToArms(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Combat.Alarm.CallToArms;
    }

    /// <summary>
    /// Executes <see cref="CallToArmsCommand"/>: on raises the alarm when it is off (as the bell) and keeps the villagers out
    /// of the shelters: in the next <c>raid</c> tick they leave them and take posts with the soldiers; off sends them back to
    /// the shelters while the alarm goes on. Refused when it is already so (off: also without an alarm). The alarm's end
    /// turns it off (<see cref="End"/>).
    /// </summary>
    internal static void CallToArms(Simulation sim, bool on)
    {
        if (sim.World is not { } world)
        {
            Refuse(sim, CallToArmsCommand.KindName, "the simulation has no world");
            return;
        }

        if (world.Combat.Alarm.CallToArms == on)
        {
            Refuse(sim, CallToArmsCommand.KindName, on ? "everyone is already called to arms" : "nobody is called to arms");
            return;
        }

        if (on && !world.Combat.Alarm.On)
        {
            Raise(sim, AlarmReason.Manual);
        }

        world.Combat.Alarm = world.Combat.Alarm with { CallToArms = on };
        ReportArms(sim, world, on ? "on" : "off", CombatNames.AlarmReasons[(int)AlarmReason.Manual]);
    }

    private static void ReportArms(Simulation sim, GameWorld world, string state, string why)
    {
        world.AddCombatEvent(sim.Tick, CombatEventKind.CallToArmsChanged, EntityId.None, EntityId.None, state, why, -1, -1);
        sim.Log.Write(sim.Tick, LogLevel.Warning, CombatRules.LogCategory, "Everyone to the defence: {state} ({why})", LogField.Of("state", state),
            LogField.Of("why", why));
    }
}
