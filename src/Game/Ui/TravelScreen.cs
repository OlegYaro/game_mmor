using Core.Travel;
using Game.Sim;
using Game.Ui.Kit;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The screen "В пути" (M5 slice C5, FR-WORLD-16, owner's decision 29.10.2026: the time runs fast without drawing the world):
/// while the player's party travels it covers the whole screen with an opaque panel (the world is hidden and not drawn), shows
/// the target, a progress bar, the time left in game hours and minutes and the button "Отменить" (<see cref="Core.Sim.TravelCancelCommand"/>).
/// The host runs the ticks in batches meanwhile (<see cref="SimulationHost.RunTravelFrame"/>). It also turns the travel events
/// into toasts (set out, arrived, stopped by the alarm or a raid, cancelled, refused), read by sequence like the trade window.
/// </summary>
public partial class TravelScreen : Control
{
    private Label _target = null!;
    private Label _eta = null!;
    private Label _paused = null!;
    private ProgressBar _progress = null!;
    private Button _cancel = null!;
    private CoreSimulation? _seen;
    private long _lastEvent;
    private bool _cancelSent;

    /// <summary>The host whose simulation the screen follows.</summary>
    public SimulationHost? Host { get; set; }

    /// <summary>Raised when the screen appears (true) or goes (false); the game root hides the world meanwhile.</summary>
    public event Action<bool>? ShownChanged;

    /// <summary>True while the screen is shown (a party travels).</summary>
    public bool IsShown => Visible;

    /// <summary>The progress shown, 0 to 100.</summary>
    public double ProgressPercent => _progress?.Value ?? 0;

    /// <summary>The time-left text.</summary>
    public string EtaText => _eta?.Text ?? string.Empty;

    /// <summary>The "Отменить" button.</summary>
    public Button CancelButton => _cancel;

    public override void _Ready()
    {
        Visible = false;
        TopLevel = true;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 60;

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        // UI v2 wave 7: a window of the menus' family (the Kit window frame, the head with the map's icon), the theme's spacing.
        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.WindowPanel, CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.S), 0), MouseFilter = MouseFilterEnum.Stop };
        center.AddChild(panel);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        panel.AddChild(column);
        column.AddChild(new Game.Menu.MenuIcon("win_map", Tok.IconL) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
        column.AddChild(UiTheme.Label("ui.travel.title", UiTheme.WindowTitle, HorizontalAlignment.Center));
        _target = UiTheme.Label(string.Empty, null, HorizontalAlignment.Center);
        column.AddChild(_target);
        _progress = new ProgressBar { MinValue = 0, MaxValue = 100, Step = 0.1, ShowPercentage = true, CustomMinimumSize = new Vector2(0, Tok.SpaceXl) };
        column.AddChild(_progress);
        _eta = UiTheme.Label(string.Empty, null, HorizontalAlignment.Center);
        column.AddChild(_eta);
        Label hint = UiTheme.Label("ui.travel.hint", UiTheme.Muted, HorizontalAlignment.Center);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(hint);
        _paused = UiTheme.Label("ui.travel.paused", UiTheme.Muted, HorizontalAlignment.Center);
        column.AddChild(_paused);
        _cancel = new KitButton("TravelCancel", ButtonKind.Secondary, "ui.travel.cancel") { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _cancel.Pressed += Cancel;
        column.AddChild(_cancel);
    }

    // Opaque: the world behind is hidden (and the game root stops drawing it); the HUD's darkest tone, then the style's scrim.
    public override void _Draw()
    {
        var all = new Rect2(Vector2.Zero, Size);
        DrawRect(all, Tok.Of(ThemeConfig.Active.Colors.Hud.BgEnd) with { A = 1f });
        DrawRect(all, Tok.Scrim);
    }

    public override void _Process(double delta) => Sync();

    /// <summary>Shows or hides the screen for the current simulation, refreshes the numbers and toasts the new travel events.</summary>
    public void Sync()
    {
        CoreSimulation? sim = Host is { IsRunning: true } host ? host.Simulation : null;
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastEvent = sim?.World?.LastTravelEventSequence ?? 0;
        }

        TravelRecord? travel = sim?.World?.Factions.Travel;
        bool show = travel is not null;
        if (show != Visible)
        {
            Visible = show;
            _cancelSent = false;
            ShownChanged?.Invoke(show);
        }

        if (sim is not null)
        {
            CollectEvents(sim);
        }

        if (travel is null || sim is null)
        {
            return;
        }

        int size = sim.World!.Size;
        long total = Math.Max(1, travel.ArriveTick - travel.StartTick);
        long gone = Math.Clamp(sim.Tick - travel.StartTick, 0, total);
        _progress.Value = gone * 100.0 / total;
        _target.Text = BuildingText.Format(this, "ui.travel.target", travel.TargetTile % size, travel.TargetTile / size, travel.Members.Count - 1);
        (long hours, long minutes) = TravelPanel.GameTime(sim, total - gone);
        _eta.Text = BuildingText.Format(this, "ui.travel.eta", hours, minutes);
        _paused.Visible = Host!.Scheduler.IsPaused;
        _cancel.Disabled = _cancelSent;
    }

    private void Cancel()
    {
        if (Host is { IsTravelling: true } host && !_cancelSent)
        {
            host.Send(new Core.Sim.TravelCancelCommand());
            _cancelSent = true;
            _cancel.Disabled = true;
        }
    }

    private void CollectEvents(CoreSimulation sim)
    {
        Core.Sim.GameWorld world = sim.World!;
        if (world.LastTravelEventSequence == _lastEvent)
        {
            return;
        }

        foreach (TravelEvent e in world.TravelEvents)
        {
            if (e.Sequence > _lastEvent && Host is { } host)
            {
                host.ShowToast(Describe(sim, e));
            }
        }

        _lastEvent = world.LastTravelEventSequence;
    }

    /// <summary>The toast text of a travel event.</summary>
    public string Describe(CoreSimulation sim, TravelEvent e)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(e);
        (long hours, long minutes) = TravelPanel.GameTime(sim, e.Ticks);
        return e.Kind switch
        {
            TravelEventKind.Started => BuildingText.Format(this, "event.travel.started", hours, minutes),
            TravelEventKind.Arrived => Tr("event.travel.arrived"),
            TravelEventKind.Interrupted => Tr("event.travel.interrupted." + e.Reason),
            TravelEventKind.Cancelled => Tr("event.travel.cancelled"),
            _ => Tr("event.travel.refused." + e.Reason),
        };
    }
}
