using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// A part of a hub window that was a window of its own before UI v2 wave 5 (the trade in «Склад и торговля», the army and the factions
/// in «Мир и войско», the chronicle in «Вождь»): it binds to the host like a window, refreshes itself a few times a second while it is
/// visible on the screen, and opens or closes through the hub that holds it (<see cref="OpenHub"/>, <see cref="CloseHub"/>), so smoke
/// tests and other windows still say «open the trade» and get the hub on the right place. Content comes from the derived class.
/// </summary>
public abstract partial class HubPane : VBoxContainer
{
    private const int FramesPerRefresh = 6;

    private int _frame;
    private bool _built;

    /// <summary>The host the pane shows; null before <see cref="Bind"/>.</summary>
    protected SimulationHost? Host { get; private set; }

    /// <summary>Opens the hub window on this pane (set by the window that holds it).</summary>
    public Action? OpenHub { get; set; }

    /// <summary>Closes the hub window that holds the pane (set by the window that holds it).</summary>
    public Action? CloseHub { get; set; }

    /// <summary>True while the pane is on the screen (its hub open on it).</summary>
    public bool IsOpen => IsVisibleInTree();

    /// <summary>Raised when the hub opens on the pane.</summary>
    public event Action? Opened;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Build();
        _built = true;
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree())
            {
                Refresh();
            }
        };
    }

    /// <summary>Connects the pane to the host.</summary>
    public void Bind(SimulationHost host)
    {
        Host = host;
        OnBound();
    }

    /// <summary>Opens the hub on this pane and fills it.</summary>
    public void Open()
    {
        OpenHub?.Invoke();
        Opened?.Invoke();
        Refresh();
    }

    /// <summary>Closes the hub that holds the pane.</summary>
    public void Close() => CloseHub?.Invoke();

    /// <summary>Recomputes what the pane shows now.</summary>
    public void Refresh()
    {
        _frame = 0;
        if (Host is { IsRunning: true } && _built)
        {
            Update(Host);
        }
    }

    public override void _Process(double delta)
    {
        if (++_frame >= FramesPerRefresh && IsVisibleInTree())
        {
            Refresh();
        }
    }

    /// <summary>Builds the controls, once.</summary>
    protected abstract void Build();

    /// <summary>Called by <see cref="Bind"/> after the host changed.</summary>
    protected virtual void OnBound()
    {
    }

    /// <summary>Refreshes the shown values; called a few times per second while visible.</summary>
    protected abstract void Update(SimulationHost host);
}
