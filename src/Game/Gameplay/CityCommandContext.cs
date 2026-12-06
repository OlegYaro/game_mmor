using Core.Combat;
using Game.Battle;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// The keys of the army control in the city (iteration 2, Б22; step 2 wave 2.7, UX-03: one meaning per key): with fighters or the chief
/// selected Esc drops the selection; with fighters selected H holds, Q attacks and X falls back (the squads the selection is in, as in the battle), T takes the nearest wall
/// (<see cref="CommandMode.RunOrder"/>) and Z opens the ring of orders at the cursor (H, Q, X, T and Z not with Ctrl or Cmd); the digits are
/// squads (<see cref="CommandMode.OnDigit"/>). Release, follow the hero and to the tower have no key any more: the ring of orders and the
/// group panel give them, the right click on the hero sends the selection after him. Which key means what comes from
/// <c>data/ui/keys.json</c>, context <c>city</c>; every other key goes on to its owner (R in the build mode turns the building).
/// </summary>
public sealed class CityCommandContext
{
    /// <summary>Handles a pressed key; true when it was the army control's.</summary>
    public bool OnKey(CommandMode mode, InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(key);
        bool any = mode.Selected.Count > 0;
        bool chosen = mode.HasSelection; // the fighters or the chief: Esc lets either go first
        bool plain = !key.CtrlPressed && !key.MetaPressed;
        switch (KeyTable.Shared.ActionOf(KeyContext.City, KeyTable.NameOf(key.PhysicalKeycode), chosen))
        {
            case "deselect" when chosen:
                mode.ClearSelection();
                return true;
            case "hold" when any && plain:
                mode.Hold();
                return true;
            case "attack" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Attack, key.ShiftPressed);
            case "retreat" when any && plain:
                return mode.OrderSquads(SquadOrderKind.Retreat, key.ShiftPressed);
            case "take_wall" when any && plain:
                return mode.RunOrder(RingOrders.Wall);
            case "order_ring" when any && plain:
                return mode.ToggleRing();
            case "squad":
                return mode.OnDigit(key);
            default:
                return false;
        }
    }
}
