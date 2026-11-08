using Godot;

namespace Game.Gameplay;

/// <summary>
/// The keys of the army control in the battle mode (iteration 2, Б22 part 1, 03_combat_design §17.6, <c>data/ui/keys.json</c> context
/// <c>battle</c>): with fighters selected Esc drops the selection and H holds; the digits are squads as in the city; Tab switches the
/// field view (<see cref="World.WorldCamera.ToggleFieldView"/>); <c>[</c> and <c>]</c> step the speed within the battle's speeds
/// (<see cref="InputRules.BattleSpeeds"/>). The keys of the city (R, G, T, F, B and the windows' keys) mean nothing here: the city's
/// handlers are switched off while the mode lasts and this context does not know them. The squad orders of the battle (Q, X, E, T, F,
/// R) come with the squads as entities (wave 3b).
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
            case "squad":
                return mode.OnDigit(key);
            case "field_view" when plain && mode.View is { } view:
                view.Camera.ToggleFieldView();
                return true;
            case "slower" when plain:
                return StepSpeed(mode, -1);
            case "faster" when plain:
                return StepSpeed(mode, +1);
            default:
                return false;
        }
    }

    // A step of speed lifts the pause, like the HUD's buttons; ×4 waits for the commander (wave 3b).
    private static bool StepSpeed(CommandMode mode, int direction)
    {
        if (mode.Host is not { IsRunning: true } host)
        {
            return false;
        }

        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(InputRules.StepSpeed(host.Scheduler.Speed, direction, InputRules.BattleSpeeds));
        return true;
    }
}
