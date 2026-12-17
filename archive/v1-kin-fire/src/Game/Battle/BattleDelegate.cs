using Core.Battle;
using Core.Combat;
using Core.Entities;
using Core.Sim;

namespace Game.Battle;

/// <summary>
/// «Доверить командиру» in the battle mode (UX-21, iteration 2 Б23; Core: <see cref="BattleDelegation"/>), Godot-free so the tests check it:
/// the key R with fighters selected hands the squads they are in to the commander (one <see cref="BattleDelegateCommand"/> per squad,
/// without the battle's mark); the HUD button gives the whole battle to the commander or takes it back.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
    Justification = "«Delegate» is the game's word for handing a battle to the commander (battle_delegate), not a .NET delegate.")]
public static class BattleDelegate
{
    /// <summary>Refusal of <see cref="SquadCommands"/>: none of the selected fighters is in a squad.</summary>
    public const string NoSquad = "no_squad";

    /// <summary>
    /// The commands that hand every squad of the player that <paramref name="selected"/> are in, and that fights in <paramref name="theatre"/>,
    /// to the commander. A squad Core would refuse (<see cref="BattleDelegation.WhyNot"/>) is left out; when none is left,
    /// <paramref name="refusal"/> says why (the first squad's reason, or <see cref="NoSquad"/>).
    /// </summary>
    public static IReadOnlyList<BattleDelegateCommand> SquadCommands(Simulation sim, BattleTheatre theatre, IEnumerable<EntityId> selected, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        ArgumentNullException.ThrowIfNull(selected);
        refusal = null;
        if (sim.World is not { } world)
        {
            refusal = BattleDelegation.NoTheatre;
            return [];
        }

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsOf(world, selected);
        var commands = new List<BattleDelegateCommand>(squads.Count);
        foreach (SquadRecord squad in squads)
        {
            if (BattleDelegation.WhyNot(sim, theatre.Id, squad.Id) is { } why)
            {
                refusal ??= why;
                continue;
            }

            commands.Add(new BattleDelegateCommand(theatre.Id, squad.Id));
        }

        if (commands.Count > 0)
        {
            refusal = null;
        }
        else
        {
            refusal ??= NoSquad;
        }

        return commands;
    }

    /// <summary>The HUD button's command: gives <paramref name="theatre"/> to the commander, or takes it back while it is delegated.</summary>
    public static BattleDelegateCommand Toggle(BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        return new BattleDelegateCommand(theatre.Id, 0, !theatre.Delegated);
    }

    /// <summary>The locale key of the HUD button's text for <paramref name="theatre"/>.</summary>
    public static string ButtonKey(BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre.Delegated ? "ui.battle2.delegate_back" : "ui.battle2.delegate";
    }

    /// <summary>The locale key of the toast that says why <see cref="SquadCommands"/> sent nothing.</summary>
    public static string RefusalKey(string refusal) => "ui.battle2.delegate_refused." + refusal;
}
