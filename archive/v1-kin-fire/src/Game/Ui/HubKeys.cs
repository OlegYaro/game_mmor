using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The keys of the windows (step 2 wave 2.7, UX-03, <c>data/ui/keys.json</c>: one key per window, the one its dock button shows): K «Город»,
/// C «Летопись» (M «Мир» is the minimap's own). A key does what the dock button does (<see cref="HubRouter.Press"/>): it opens the window
/// on its main page, and pressed while any page of that window is open it closes the window. The pages inside a window have no keys of their
/// own; the window's page bar switches them. Read by physical key code, so it works on every keyboard layout; nothing happens while the host
/// blocks input (a menu, the console) or without a game. It reads unhandled input, so the city's orders with a selection take a key first.
/// </summary>
public partial class HubKeys : Node
{
    private readonly Dictionary<Key, Hub> _windows = [];

    /// <summary>The windows' router.</summary>
    public HubRouter? Router { get; set; }

    /// <summary>The host whose input state decides.</summary>
    public SimulationHost? Host { get; set; }

    /// <summary>Binds <paramref name="key"/> to the window <paramref name="hub"/>.</summary>
    public void Bind(Key key, Hub hub) => _windows[key] = hub;

    /// <summary>A press of <paramref name="key"/> (the smoke tests press it): true when it opened or closed a window.</summary>
    public bool Press(Key key)
    {
        if (Router is not { } router || !_windows.TryGetValue(key, out Hub hub))
        {
            return false;
        }

        router.Press(hub);
        return true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Host is not { IsRunning: true, InputBlocked: false }
            || @event is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: var code, CtrlPressed: false, AltPressed: false, MetaPressed: false }
            || !_windows.ContainsKey(code))
        {
            return;
        }

        if (Press(code))
        {
            GetViewport().SetInputAsHandled();
        }
    }
}
