using Core.Battle;
using Game.Battle;

namespace Game.Gameplay;

/// <summary>
/// «Доверить командиру» (UX-21, Б23): the key R of the battle mode. With fighters selected the squads they are in go to the commander
/// (<see cref="BattleDelegate.SquadCommands"/>); with nobody selected the whole battle does, or comes back to the player while it is
/// delegated (<see cref="BattleDelegate.Toggle"/>, the same as the HUD's button).
/// </summary>
public partial class CommandMode
{
    /// <summary>The key R in the battle: the selection's squads, or the whole battle without a selection. False outside a battle.</summary>
    public bool DelegateToCommander()
    {
        if (!Running || Theatre?.Invoke() is not { } theatre)
        {
            return false;
        }

        if (_selected.Count == 0)
        {
            return ToggleBattleDelegation(theatre);
        }

        IReadOnlyList<Core.Sim.BattleDelegateCommand> commands = BattleDelegate.SquadCommands(_host!.Simulation, theatre, _selected, out string? refusal);
        if (commands.Count == 0)
        {
            _host.ShowToast(Tr(BattleDelegate.RefusalKey(refusal ?? BattleDelegate.NoSquad)));
            return true;
        }

        foreach (Core.Sim.BattleDelegateCommand command in commands)
        {
            _host.Send(command);
        }

        _host.ShowToast(string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.battle2.delegate_squads"), commands.Count));
        ClearSelection();
        OrderSent?.Invoke();
        return true;
    }

    /// <summary>Gives <paramref name="theatre"/> to the commander or takes it back (the HUD's button and R without a selection).</summary>
    public bool ToggleBattleDelegation(BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        if (!Running)
        {
            return false;
        }

        bool giving = !theatre.Delegated;
        _host!.Send(BattleDelegate.Toggle(theatre));
        _host.ShowToast(Tr(giving ? "ui.battle2.delegate_given" : "ui.battle2.delegate_taken"));
        return true;
    }
}
