using Core.Combat;
using Game.Battle;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// The keys of the army control in the city (iteration 2, Б22: the peaceful part of the former <see cref="CommandMode"/> key handler): with
/// fighters selected Esc drops the selection, H holds, R releases, G follows the hero; since UI v2 wave 6 (FINAL-SPEC §5.7, the ring of
/// orders) also Q attacks and X falls back (the squads the selection is in, as in the battle), T takes the nearest wall and Y the nearest
/// tower (<see cref="CommandMode.RunOrder"/>), and Z opens the ring of orders at the cursor (H, R, G, Q, X, T, Y and Z not with Ctrl or
/// Cmd); the digits are squads (<see cref="CommandMode.OnDigit"/>). Which key means what comes from <c>data/ui/keys.json</c>, context
/// <c>city</c>; every other key goes on to its owner (H without a selection opens the chronicle, T the trade, R in the build mode turns
/// the building).
/// </summary>
public sealed class CityCommandContext
{
    /// <summary>Handles a pressed key; true when it was the army control's.</summary>
    public bool OnKey(CommandMode mode, InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(key);
        bool any = mode.Selected.Count > 0;
        bool plain = !key.CtrlPressed && !key.MetaPressed;
        switch (KeyTable.Shared.ActionOf(KeyContext.City, KeyTable.NameOf(key.PhysicalKeycode), any))
        {
            case "deselect" when any:
                mode.ClearSelection();
                return true;
            case "hold" when any && plain:
                mode.Hold();
                return true;
            case "release" when any && plain:
                mode.Release();
                return true;
            case "follow" when any && plain:
                mode.Follow();
                return true;
            case "attack" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Attack, key.ShiftPressed);
            case "retreat" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Retreat, key.ShiftPressed);
            case "take_wall" when any && plain:
                return mode.RunOrder(RingOrders.Wall);
            case "tower" when any && plain:
                return mode.RunOrder(RingOrders.Tower);
            case "order_ring" when any && plain:
                return mode.ToggleRing();
            case "squad":
                return mode.OnDigit(key);
            default:
                return false;
        }
    }
}
