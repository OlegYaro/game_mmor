using Core.Combat;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// The keys of the army control in the battle mode (iteration 2, Б22, 03_combat_design §17.6, <c>data/ui/keys.json</c> context
/// <c>battle</c>): with fighters selected Esc drops the selection, H holds, and the squads the selection is in take the orders of the squad
/// panel — Q attacks and E goes round the nearest enemy squad, X falls back to the rally point, T takes the nearest wall or tower
/// (<see cref="CommandMode.OrderSquads"/>; Shift queues the order), Y mans the nearest tower and Z opens the ring of orders (UI v2 wave 6);
/// the digits are squads as in the city; Tab switches the field view
/// (<see cref="World.WorldCamera.ToggleFieldView"/>); <c>[</c> and <c>]</c> step the pace among ×0,5, ×1 and ×2
/// (<see cref="InputRules.StepBattlePace"/>). The keys of the city (R, G, B and the windows' keys) mean nothing here: the city's handlers
/// are switched off while the mode lasts and this context does not know them. R is «Доверить командиру» (UX-21, Б23): the selection's
/// squads, or the whole battle with nobody selected (<see cref="CommandMode.DelegateToCommander"/>).
/// </summary>
public sealed class BattleCommandContext
{
    /// <summary>Handles a pressed key; true when it was the battle's.</summary>
    public bool OnKey(CommandMode mode, InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(key);
        bool any = mode.Selected.Count > 0;
        bool plain = !key.CtrlPressed && !key.MetaPressed && !key.AltPressed;
        switch (KeyTable.Shared.ActionOf(KeyContext.Battle, KeyTable.NameOf(key.PhysicalKeycode), any))
        {
            case "deselect" when any:
                mode.ClearSelection();
                return true;
            case "hold" when any && plain:
                mode.Hold();
                return true;
            case "attack" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Attack, key.ShiftPressed);
            case "retreat" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Retreat, key.ShiftPressed);
            case "flank" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Flank, key.ShiftPressed);
            case "take_wall" when any && plain:
                return mode.OrderSquads(SquadOrderKind.TakeWall, key.ShiftPressed);
            case "tower" when any && plain:
                return mode.RunOrder(Game.Battle.RingOrders.Tower);
            case "order_ring" when any && plain:
                return mode.ToggleRing();
            case "delegate" when plain:
                return mode.DelegateToCommander();
            case "squad":
                return mode.OnDigit(key);
            case "field_view" when plain && mode.View is { } view:
                view.Camera.ToggleFieldView();
                return true;
            case "slower" when plain:
                return StepPace(mode, -1);
            case "faster" when plain:
                return StepPace(mode, +1);
            default:
                return false;
        }
    }

    // A step of pace lifts the pause, like the HUD's buttons; ×4 waits for the commander (Б23).
    private static bool StepPace(CommandMode mode, int direction)
    {
        if (mode.Host is not { IsRunning: true } host)
        {
            return false;
        }

        bool half = host.TimeScalePermille < Sim.SimulationHost.FullTimeScale;
        int pace = InputRules.StepBattlePace(InputRules.BattlePaceOf(host.Scheduler.IsPaused, host.Scheduler.Speed, half), direction);
        (_, Core.Sim.GameSpeed speed, bool slow) = InputRules.BattlePace(pace);
        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(speed);
        host.TimeScalePermille = slow ? Sim.SimulationHost.FullTimeScale / 2 : Sim.SimulationHost.FullTimeScale;
        mode.PaceChanged();
        return true;
    }
}
