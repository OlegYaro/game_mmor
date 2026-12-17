using Core.Battle;
using Core.Sim;

namespace Game.Battle;

/// <summary>What the raid block's battle button shows (step 4, wave 4.3, CUT-20): whether it is visible, its text and its tooltip.</summary>
/// <param name="Visible">True while the button is offered.</param>
/// <param name="TextKey">«К обороне» (<c>ui.battle.prepare</c>) or, against a small raid, «К бою» (<c>ui.battle.expand</c>).</param>
/// <param name="TooltipKey">The tooltip's key that goes with the text.</param>
public readonly record struct RaidButtonView(bool Visible, string TextKey, string TooltipKey);

/// <summary>What a press of the raid block's battle button does: the small theatre to expand (or <see cref="BattleSetup.None"/>) and «К обороне».</summary>
/// <param name="Expand">The id of the small theatre «К бою» expands into the battle mode; <see cref="BattleSetup.None"/> for none.</param>
/// <param name="Prepare">True when the press sends <see cref="PrepareBattleCommand"/> (the defence is in its threat).</param>
public readonly record struct RaidButtonPress(int Expand, bool Prepare);

/// <summary>
/// The rules of the raid block's battle button (iteration 2, Б22 part 1, 03_combat_design §17.2; step 4, wave 4.3, CUT-20, Р15), Godot-free so the
/// tests check them: «К обороне» while the city's full defence is in its threat; against a small raid «К бою» from its threat to the end of its fight
/// until the player expands it. <c>RaidBattleButton</c> only shows them and sends what they say.
/// </summary>
public static class RaidButtonRules
{
    /// <summary>The key of «К обороне».</summary>
    public const string PrepareKey = "ui.battle.prepare";

    /// <summary>The key of «К бою» of a small raid.</summary>
    public const string ExpandKey = "ui.battle.expand";

    /// <summary>True when «К обороне» may be sent in <paramref name="sim"/>: the city's defence is in its threat.</summary>
    public static bool Offered(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && BattleRules.CityTheatre(world) is { Phase: BattlePhase.Threat };
    }

    /// <summary>What the button shows in <paramref name="sim"/> with the small theatre <paramref name="expanded"/> already expanded.</summary>
    public static RaidButtonView ViewOf(Simulation sim, int expanded)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return new RaidButtonView(false, PrepareKey, PrepareKey + "_tooltip");
        }

        bool small = BattleRules.CityTheatre(world) is { } city && BattleModeRules.IsSmall(city);
        return small
            ? new RaidButtonView(BattleModeRules.Expandable(world, expanded) is not null, ExpandKey, ExpandKey + "_tooltip")
            : new RaidButtonView(Offered(sim), PrepareKey, PrepareKey + "_tooltip");
    }

    /// <summary>
    /// A press in <paramref name="sim"/>: a small raid not expanded yet is expanded (a switch of the game, no command); in the threat «К обороне» is
    /// sent too, so the villagers take shelter now and the deployment comes at once.
    /// </summary>
    public static RaidButtonPress Press(Simulation sim, int expanded)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int expand = sim.World is { } world && BattleModeRules.Expandable(world, expanded) is { } small ? small.Id : BattleSetup.None;
        return new RaidButtonPress(expand, Offered(sim));
    }
}

/// <summary>
/// The small raids the player expanded with «К бою» (step 4, wave 4.3, CUT-20; review of 12.12.2026): a switch of the game, never a command, so Core
/// and the save know nothing of it. A theatre is named by the game's seed, its id and its opening tick, so the switch follows the very theatre: a
/// load of a save of the same game in the middle of that raid opens the battle mode again (the expansion is restored from the loaded state), while
/// a new theatre, a new game or a save of another game is never expanded by it. It lasts for the session; after a restart of the game «К бою» is
/// offered again.
/// </summary>
public sealed class SmallRaidExpansion
{
    private readonly HashSet<(ulong Seed, int Theatre, long StartTick)> _expanded = [];

    /// <summary>
    /// «К бою»: the city's small defence <paramref name="theatre"/> of <paramref name="sim"/> is expanded from now on. False (nothing changes) when
    /// it is not the city's open small defence.
    /// </summary>
    public bool Expand(Simulation sim, int theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || BattleRules.CityTheatre(world) is not { } city || city.Id != theatre || !BattleModeRules.IsSmall(city))
        {
            return false;
        }

        _expanded.Add(KeyOf(sim, city));
        return true;
    }

    /// <summary>The id of the city's open defence in <paramref name="sim"/> when the player expanded it, else <see cref="BattleSetup.None"/>.</summary>
    public int Of(Simulation? sim) =>
        sim?.World is { } world && BattleRules.CityTheatre(world) is { } city && _expanded.Contains(KeyOf(sim, city)) ? city.Id : BattleSetup.None;

    /// <summary>Forgets every expansion.</summary>
    public void Clear() => _expanded.Clear();

    private static (ulong, int, long) KeyOf(Simulation sim, BattleTheatre theatre) => (sim.Seed, theatre.Id, theatre.Setup.StartTick);
}

/// <summary>
/// The city's small defence the battle mode does not show, watched to its end (step 4, wave 4.3, CUT-20): its result is told as one line in the raid
/// block with «Подробнее». An expanded one is the mode's, which shows its own card; another simulation (a load, a new game) starts the watch afresh.
/// </summary>
public sealed class SmallRaidWatch
{
    private Simulation? _sim;
    private BattleTheatre? _watched;

    /// <summary>The small theatre watched now, or null.</summary>
    public BattleTheatre? Watched => _watched;

    /// <summary>
    /// One frame of <paramref name="sim"/> while the mode shows <paramref name="shown"/> (null: the city): the watched small raid's theatre and
    /// result once it ended unshown, else null.
    /// </summary>
    public (BattleTheatre Theatre, BattleResult Result)? Step(Simulation sim, BattleTheatre? shown)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!ReferenceEquals(sim, _sim))
        {
            _sim = sim;
            _watched = null;
        }

        if (sim.World is not { } world)
        {
            _watched = null;
            return null;
        }

        if (_watched is { } watched)
        {
            if (ReferenceEquals(watched, shown))
            {
                _watched = null;
            }
            else if (BattleModeRules.Ended(world, watched))
            {
                _watched = null;
                if (BattleRules.ResultOf(sim, watched) is { } result)
                {
                    return (watched, result);
                }
            }

            return null;
        }

        if (BattleRules.CityTheatre(world) is { } city && BattleModeRules.IsSmall(city) && !ReferenceEquals(city, shown))
        {
            _watched = city;
        }

        return null;
    }
}
