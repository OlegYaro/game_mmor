using Core.Battle;
using Core.Sim;
using Game.Gameplay;

namespace Game.Battle;

/// <summary>
/// UX-21 (iteration 2, Б23, 03_combat_design §17.3): the fast run of a battle handed to the commander. The battle's speed switch
/// «[||][×½][×1][×2]» gets a fifth pace, <see cref="FastPace"/>, up to <c>data/ui/battle.json delegateMaxSpeed</c> (×4); it is open only while
/// the whole battle is the commander's (<see cref="BattleTheatre.Delegated"/>), and the run falls back to ×1 and pauses on what the player
/// must see (<see cref="BattleDelegation.StopReason"/>: a new phase, a broken squad, the chief down, a threat to the city, the end).
/// Godot-free for the tests; the same battle goes on by the same rules, only faster.
/// </summary>
public static class DelegateRun
{
    /// <summary>The pace of the fast run: the option after ×2 on the battle's speed switch.</summary>
    public const int FastPace = InputRules.BattlePaceCount;

    /// <summary>The number of options on the battle's speed switch with the fast run.</summary>
    public const int PaceCount = InputRules.BattlePaceCount + 1;

    /// <summary>The translation key of the reason «×4» is shut while the player leads the battle.</summary>
    public const string ShutKey = "ui.battle2.fast_shut";

    /// <summary>The translation key of the news when the fast run stops (with the reason's key <c>ui.battle2.stop.{reason}</c>).</summary>
    public const string StopKeyPrefix = "ui.battle2.stop.";

    /// <summary>
    /// The speed of the fast run for <paramref name="delegateMaxSpeed"/> (<c>battle.json</c>): the fastest player speed not above it, at least
    /// ×2 (so the pace is never slower than the one before it).
    /// </summary>
    public static GameSpeed FastSpeed(int delegateMaxSpeed)
    {
        GameSpeed best = GameSpeed.X2;
        foreach (GameSpeed speed in InputRules.PlayerSpeeds)
        {
            if ((int)speed <= delegateMaxSpeed && (int)speed > (int)best)
            {
                best = speed;
            }
        }

        return best;
    }

    /// <summary>The label of the fast pace on the switch («×4»).</summary>
    public static string Label(int delegateMaxSpeed) => "×" + ((int)FastSpeed(delegateMaxSpeed)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The pace the host runs at: <see cref="FastPace"/> above ×2, else <see cref="InputRules.BattlePaceOf"/>.</summary>
    public static int PaceOf(bool paused, GameSpeed speed, bool half) =>
        !paused && (int)speed > (int)GameSpeed.X2 ? FastPace : InputRules.BattlePaceOf(paused, speed, half);

    /// <summary>Whether the fast pace may be chosen in <paramref name="theatre"/>: only while the whole battle is the commander's.</summary>
    public static bool Allowed(BattleTheatre? theatre) => theatre is { IsOpen: true, Delegated: true };

    /// <summary>
    /// What the host must do with a running fast run (<paramref name="speed"/> above ×2) in <paramref name="theatre"/> after the combat event
    /// <paramref name="fromSequence"/>: null to go on; else the reason to stop (<see cref="BattleDelegation"/>'s, or <c>taken_back</c> when the
    /// player took the battle back) — the host then goes to ×1 and pauses.
    /// </summary>
    public static string? Stop(Simulation sim, BattleTheatre theatre, GameSpeed speed, long fromSequence)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if ((int)speed <= (int)GameSpeed.X2)
        {
            return null;
        }

        // Step 4, wave 4.11 (A3-05): the fast run of a siege day stops on a sortie and at the day's end.
        if (SiegeDayRun.Owns(sim, theatre))
        {
            return SiegeDayRun.StopOf(sim, fromSequence);
        }

        return !Allowed(theatre) && theatre.IsOpen ? TakenBack : BattleDelegation.StopReason(sim, theatre.Id, fromSequence);
    }

    /// <summary><see cref="Stop"/>'s reason when the player took the battle back from the commander.</summary>
    public const string TakenBack = "taken_back";
}
