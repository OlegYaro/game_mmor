using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// Base of the big information windows (residents, storages; FR-UI-04): a centred panel with a title bar and a close cross
/// that takes its size from its interface root (<see cref="Kit.UiRoot"/>: the canvas at the interface scale; at most
/// <see cref="WindowSize"/>, at least window.edge away from the edges, and the HUD rows kept clear), stops the mouse, may open and
/// close with a key of its own (read by physical key code, so it works on every keyboard layout), closes with Esc, closes when the
/// simulation is replaced, and refreshes itself a few times per second while open. Content comes from the derived class; new
/// windows derive from <see cref="Kit.KitWindow"/>, which takes its width from the S/M/L tokens.
/// </summary>
public abstract partial class ToggleWindow : PanelContainer
{
    private const int FramesPerRefresh = 6;

    // Space kept free at the top: the top bar.
    private const int TopClear = TopBar.ClearBelow;

    private int _frame;
    private bool _built;
    private HBoxContainer _head = null!;

    /// <summary>True while the window is shown.</summary>
    public bool IsOpen => Visible;

    /// <summary>Raised when the window opens (the owner closes the other windows).</summary>
    public event Action? Opened;

    /// <summary>The host the window shows; null before <see cref="Bind"/>.</summary>
    protected SimulationHost? Host { get; private set; }

    /// <summary>
    /// The key that opens and closes the window itself, or <see cref="Key.None"/> (the default) for a page of a window of the dock, whose
    /// key belongs to the window (<see cref="HubKeys"/>, step 2 wave 2.7).
    /// </summary>
    protected virtual Key ToggleKey => Key.None;

    /// <summary>Largest size of the window in pixels (smaller screens get less).</summary>
    protected abstract Vector2 WindowSize { get; }

    /// <summary>Translation key of the window title.</summary>
    protected abstract string TitleKey { get; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        // The frame of a window (UI v2 wave 1): bigger corners than a panel, gold ticks of 28 or leather corners of 36.
        ThemeTypeVariation = UiTheme.WindowPanel;
        SetAnchorsPreset(LayoutPreset.Center);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Both;
        FitToScreen();
        GetViewport().SizeChanged += FitToScreen;
        UiScale.Changed += FitToScreen;

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Column" };
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Head" };
        _head = top;
        BuildHead(top);
        CloseButton = new Button
        {
            Name = "Close",
            Text = "×",
            FocusMode = FocusModeEnum.None,
            ThemeTypeVariation = UiTheme.FlatButton,
            TooltipText = "ui.window.close",
            CustomMinimumSize = new Vector2(Tok.ButtonHeight, Tok.ButtonHeight),
        };
        CloseButton.Pressed += Close;
        top.AddChild(CloseButton);
        column.AddChild(top);
        column.AddChild(new HSeparator());
        AddChild(column);
        VBoxContainer content = column;
        if (ScrollsContent)
        {
            // The window keeps its box on the canvas of the interface scale: content wider or taller than the box scrolls
            // under the head instead of pushing the window off the screen (the older windows until they move to KitWindow).
            var scroll = new ScrollContainer { Name = "Content", SizeFlagsVertical = SizeFlags.ExpandFill };
            content = new VBoxContainer { Name = "Inner", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
            scroll.AddChild(content);
            column.AddChild(scroll);
        }

        BuildContent(content);
        _built = true;
    }

    /// <summary>True (the default) when the content scrolls inside the window's box; <see cref="Kit.KitWindow"/> scrolls its own body.</summary>
    protected virtual bool ScrollsContent => true;

    /// <summary>Fills the title bar before the close cross: the title by default (<see cref="Kit.KitWindow"/> adds icon, tabs and «?»).</summary>
    protected virtual void BuildHead(HBoxContainer head)
    {
        ArgumentNullException.ThrowIfNull(head);
        Label title = UiTheme.Label(TitleKey, UiTheme.WindowTitle);
        title.Name = "Title";
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
    }

    /// <summary>The close cross in the title bar.</summary>
    public Button CloseButton { get; private set; } = null!;

    /// <summary>The bar of the window's pages put into the head by <see cref="AdoptPageBar"/>, or null.</summary>
    public WindowPageBar? PageBar { get; private set; }

    /// <summary>
    /// Puts <paramref name="bar"/> into the head right after the title and its key cap (step 2 wave 2.6b: a surface that is one page of a
    /// window of several shows the window's page tabs there).
    /// </summary>
    public void AdoptPageBar(WindowPageBar bar)
    {
        ArgumentNullException.ThrowIfNull(bar);
        int at = _head.GetChildCount();
        if (_head.GetNodeOrNull<Control>("Title") is { } title)
        {
            at = title.GetIndex() + 1;
            if (at < _head.GetChildCount() && _head.GetChild(at) is KeyCap)
            {
                at++;
            }
        }

        PageBar = bar;
        _head.AddChild(bar);
        _head.MoveChild(bar, at);
    }

    /// <summary>Sizes the window for its interface root: at most <see cref="WindowSize"/>, centred below the HUD rows.</summary>
    public void FitToScreen()
    {
        // The root's canvas (the viewport divided by the interface scale), not the viewport: the root scales what it holds.
        Vector2 screen = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
        if (HubFrame)
        {
            FitHub(screen);
            return;
        }

        int edge = Tok.WindowEdge;
        float width = Math.Min(WindowSize.X, screen.X - (2 * edge));
        float height = Math.Min(WindowSize.Y, screen.Y - TopClear - edge);
        // Centred, but pushed down when the centred box would reach into the HUD rows.
        float shift = Math.Max(0, TopClear - ((screen.Y - height) / 2));
        OffsetLeft = -width / 2;
        OffsetRight = width / 2;
        OffsetTop = (-height / 2) + shift;
        OffsetBottom = (height / 2) + shift;
        CustomMinimumSize = new Vector2(width, height);
    }

    /// <summary>
    /// True for a hub window (UI v2 wave 5, FINAL-SPEC §5.2–5.3): it stands right of the dock and under the top bar, as wide as
    /// <see cref="WindowSize"/> allows and the canvas has, so the map stays visible at its right and bottom edges.
    /// </summary>
    protected virtual bool HubFrame => false;

    // A hub: x from the dock's satellites plus a gap, y from under the top bar; the rest of the canvas minus a margin, at most WindowSize.
    private void FitHub(Vector2 screen)
    {
        float left = Hud.SatelliteLeft + Tok.SpaceS;
        float top = Hud.SatelliteTop;
        float width = Math.Max(Tok.CardWidth, Math.Min(WindowSize.X, screen.X - left - Tok.SpaceS));
        float height = Math.Max(Tok.CardWidth, Math.Min(WindowSize.Y, screen.Y - top - Tok.SpaceM));
        AnchorLeft = 0;
        AnchorTop = 0;
        AnchorRight = 0;
        AnchorBottom = 0;
        OffsetLeft = left;
        OffsetTop = top;
        OffsetRight = left + width;
        OffsetBottom = top + height;
        CustomMinimumSize = new Vector2(width, height);
    }

    /// <summary>Connects the window to the host; the window closes when the simulation is replaced.</summary>
    public void Bind(SimulationHost host)
    {
        if (Host is not null)
        {
            Host.SimulationChanged -= Close;
        }

        Host = host;
        host.SimulationChanged += Close;
        Close();
        OnBound();
    }

    public override void _ExitTree()
    {
        if (Host is not null)
        {
            Host.SimulationChanged -= Close;
        }

        UiScale.Changed -= FitToScreen;
        if (GetViewport() is { } viewport)
        {
            viewport.SizeChanged -= FitToScreen;
        }
    }

    /// <summary>Opens the window (when a game is running) and fills it.</summary>
    public void Open()
    {
        if (Host is not { IsRunning: true } || !_built)
        {
            return;
        }

        Visible = true;
        Opened?.Invoke();
        Refresh();
    }

    /// <summary>Closes the window.</summary>
    public void Close() => Visible = false;

    /// <summary>Opens a closed window, closes an open one.</summary>
    public void Toggle()
    {
        if (Visible)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Recomputes what the window shows now.</summary>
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
        if (Visible && ++_frame >= FramesPerRefresh)
        {
            Refresh();
        }
    }

    // Esc is taken before the unhandled input, so the pause menu does not open on the same press.
    public override void _Input(InputEvent @event)
    {
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (ToggleKey == Key.None || Host is not { IsRunning: true, InputBlocked: false }
            || @event is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: var code, CtrlPressed: false, AltPressed: false, MetaPressed: false }
            || code != ToggleKey)
        {
            return;
        }

        Toggle();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Builds the controls into <paramref name="column"/>, once.</summary>
    protected abstract void BuildContent(VBoxContainer column);

    /// <summary>Called by <see cref="Bind"/> after the host changed.</summary>
    protected virtual void OnBound()
    {
    }

    /// <summary>Refreshes the shown values; called a few times per second while open. Must not allocate when nothing changed.</summary>
    protected abstract void Update(SimulationHost host);
}
