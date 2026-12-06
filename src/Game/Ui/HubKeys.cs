using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The keys of the places that are no windows of their own (UI v2 wave 5; step 2 wave 2.6b: H the chronicle in «Летопись», T the trade
/// in «Город», O the embassies and V the army in «Мир»): a key opens the page that holds its place, pressed on that page it closes it.
/// Read by physical key code, so it works on every keyboard layout; nothing happens while the host blocks input (a menu, the console)
/// or without a game. It reads unhandled input, so the city's orders with a selection (H holds) take the key first.
/// </summary>
public partial class HubKeys : Node
{
    private readonly Dictionary<Key, string> _pages = [];

    /// <summary>The windows' router.</summary>
    public HubRouter? Router { get; set; }

    /// <summary>The host whose input state decides.</summary>
    public SimulationHost? Host { get; set; }

    /// <summary>Binds <paramref name="key"/> to the page <paramref name="pageId"/>.</summary>
    public void Bind(Key key, string pageId) => _pages[key] = pageId;

    /// <summary>A press of <paramref name="key"/> (the smoke tests press it): true when it opened or closed a page.</summary>
    public bool Press(Key key)
    {
        if (Router is not { } router || !_pages.TryGetValue(key, out string? id) || router.Page(id) is not { } page)
        {
            return false;
        }

        if (page.IsOpen())
        {
            page.Close();
            return true;
        }

        return router.Open(id);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Host is not { IsRunning: true, InputBlocked: false }
            || @event is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: var code, CtrlPressed: false, AltPressed: false, MetaPressed: false }
            || !_pages.ContainsKey(code))
        {
            return;
        }

        if (Press(code))
        {
            GetViewport().SetInputAsHandled();
        }
    }
}
