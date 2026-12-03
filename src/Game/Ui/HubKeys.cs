using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The keys of the hub pages that are no windows of their own since UI v2 wave 5 (H the chronicle in «Вождь», T the trade in «Склад и
/// торговля», O the factions and V the army in «Мир и войско»): a key opens its page, pressed on the page open now it closes the hub.
/// Read by physical key code, so it works on every keyboard layout; nothing happens while the host blocks input (a menu, the console)
/// or without a game. It reads unhandled input, so the city's orders with a selection (H holds) take the key first.
/// </summary>
public partial class HubKeys : Node
{
    private readonly Dictionary<Key, string> _pages = [];

    /// <summary>The hubs' router.</summary>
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
