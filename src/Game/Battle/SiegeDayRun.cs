using Core.Battle;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Battle;

/// <summary>
/// Concept rework step 4, wave 4.11 (A3-05): the pace of a siege day. Once the order of the day is given (<see cref="SiegeDayRules"/>) the day
/// runs at <see cref="Speed"/> (×8) in the battle mode — no fight goes on before the storm — and the run stops (×1 and a pause) on what the
/// player must see: a sortie of the garrison, or the day's end (the order settled, a new one may be given) and a storm sounded. Godot-free for
/// the tests; nothing here touches the state.
/// </summary>
public static class SiegeDayRun
{
    /// <summary>The speed of a siege day: the player's fast time.</summary>
    public const GameSpeed Speed = TimeWarp.FastSpeed;

    /// <summary>The stop when the garrison sorties.</summary>
    public const string Sortie = "sortie";

    /// <summary>The stop when the siege day is over (or the order of the day ended otherwise: a storm, a withdrawal).</summary>
    public const string DayOver = "siege_day";

    /// <summary>True while an order of the day runs: the player's campaign stands in its field camp with today's order.</summary>
    public static bool Running(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && CampaignRules.TryGet(world, out PartyRecord party) && party.Phase == CampaignPhase.Camp
            && SiegeDayRules.Of(sim) is { Order: not SiegeOrder.None };
    }

    /// <summary>
    /// True when the fast run of <paramref name="theatre"/> is a siege day's (its approaches, not handed to the commander, the campaign with
    /// days of the siege): <see cref="StopOf"/> judges it then instead of <see cref="DelegateRun"/>.
    /// </summary>
    public static bool Owns(Simulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre is { Kind: BattleKind.Assault, Delegated: false } && sim.World is { } world && CampaignRules.TryGet(world, out PartyRecord party)
            && party.Siege is not null;
    }

    /// <summary>The reason a siege day's fast run stops after the combat event <paramref name="fromSequence"/>, or null to go on.</summary>
    public static string? StopOf(Simulation sim, long fromSequence)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return DayOver;
        }

        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > fromSequence && e.Kind == CombatEventKind.Sortie)
            {
                return Sortie;
            }
        }

        return Running(sim) ? null : DayOver;
    }
}
