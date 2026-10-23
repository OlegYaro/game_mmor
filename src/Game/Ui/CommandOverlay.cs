using Core.Combat;
using Game.Gameplay;
using Godot;

namespace Game.Ui;

/// <summary>
/// What command mode draws over the map (FR-UI-11): a tinted frame along the screen edges and a banner at the top that say
/// the mode is on and how to leave it (Tab), a bold ring with a dark rim under every selected fighter (a thinner one under
/// the others), the selection box, and the "ghosts" of orders, a line and a marker from each fighter to its goal; an order
/// still waiting in the queue (given on pause) is dimmer. It sits in the UI layer under the panels, ignores the mouse and
/// redraws every frame while command mode is on.
/// </summary>
public partial class CommandOverlay : Control
{
    /// <summary>Top of the mode banner (under the HUD rows).</summary>
    public const int BannerTop = 124;

    private const float FrameWidth = 5f;
    private const int GlowBands = 10;

    private static readonly Color _selectedColor = new(0.4f, 1f, 0.5f);
    private static readonly Color _squadColor = new(0.4f, 1f, 0.5f, 0.6f);
    private static readonly Color _rimColor = new(0, 0, 0, 0.75f);
    private static readonly Color _frameColor = new(0.88f, 0.67f, 0.26f, 0.9f);
    private static readonly Color _moveColor = new(0.45f, 0.8f, 1f);
    private static readonly Color _attackColor = new(1f, 0.4f, 0.35f);
    private static readonly Color _holdColor = new(1f, 0.85f, 0.4f);

    private readonly List<OrderGhost> _ghosts = [];
    private CommandMode? _mode;
    private PanelContainer _banner = null!;

    /// <summary>Number of order markers drawn last frame (smoke tests read it).</summary>
    public int GhostCount => _ghosts.Count;

    /// <summary>True while the mode banner shows.</summary>
    public bool BannerShown => _banner.Visible;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _banner = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.HudPanel };
        _banner.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0.12f, 0.09f, 0.03f, 0.92f), _frameColor, 2, UiTheme.Radius, 20, 6));
        _banner.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        _banner.OffsetTop = BannerTop;
        _banner.OffsetBottom = BannerTop;
        _banner.GrowHorizontal = GrowDirection.Both;
        Label text = UiTheme.Label("ui.command.banner", UiTheme.Title);
        text.AddThemeColorOverride("font_color", UiTheme.Warn.Lightened(0.2f));
        _banner.AddChild(text);
        AddChild(_banner);
    }

    /// <summary>Connects the overlay to the mode it shows.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    public override void _Process(double delta)
    {
        bool on = _mode is { Mode: InputMode.Command };
        if (_banner.Visible != on)
        {
            _banner.Visible = on;
            QueueRedraw();
        }

        if (on || _ghosts.Count > 0)
        {
            if (!on)
            {
                _ghosts.Clear();
            }

            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_mode is not { Mode: InputMode.Command } mode)
        {
            return;
        }

        DrawFrame();
        mode.CollectGhosts(_ghosts);
        foreach (SquadMember m in mode.Squad)
        {
            Vector2 foot = mode.WorldToScreen(mode.BodyOf(m.Position) + new Vector2(0, CommandMode.BodyRise));
            bool selected = mode.Selected.Contains(m.Entity);
            float radius = selected ? 15f : 12f;
            float width = selected ? 3f : 2f;
            // A dark rim under the colour keeps the ring visible on grass, sand and snow alike.
            DrawRing(foot, radius, _rimColor, width + 3f);
            DrawRing(foot, radius, selected ? _selectedColor : _squadColor, width);
        }

        foreach (OrderGhost g in _ghosts)
        {
            Color color = g.Kind switch
            {
                CombatOrderKind.Attack => _attackColor,
                CombatOrderKind.Hold => _holdColor,
                _ => _moveColor,
            };
            color.A = g.Pending ? 0.55f : (g.Selected ? 0.95f : 0.5f);
            Vector2 from = mode.WorldToScreen(g.From);
            Vector2 to = mode.WorldToScreen(g.To);
            if (g.Kind == CombatOrderKind.Hold)
            {
                DrawRect(new Rect2(from + new Vector2(-4, 6), new Vector2(8, 8)), color, filled: false, width: 2f);
                continue;
            }

            if (g.Pending)
            {
                DrawDashedLine(from, to, color, 1.5f, 6f);
            }
            else
            {
                DrawLine(from, to, color, 1.5f);
            }

            if (g.Kind == CombatOrderKind.Attack)
            {
                DrawLine(to + new Vector2(-5, -5), to + new Vector2(5, 5), color, 2f);
                DrawLine(to + new Vector2(-5, 5), to + new Vector2(5, -5), color, 2f);
            }
            else
            {
                DrawRing(to, 5f, color, 2f);
            }
        }

        if (mode.DragRect is { } box)
        {
            DrawRect(box, new Color(0.35f, 1f, 0.45f, 0.12f), filled: true);
            DrawRect(box, _selectedColor, filled: false, width: 1.5f);
        }
    }

    // The tinted screen frame: a solid edge and a glow fading inwards.
    private void DrawFrame()
    {
        Vector2 size = Size;
        for (int i = 0; i < GlowBands; i++)
        {
            float inset = FrameWidth + (i * 4f);
            var glow = new Color(_frameColor, 0.16f * (1f - ((float)i / GlowBands)));
            DrawRect(new Rect2(new Vector2(inset, inset), size - new Vector2(2 * inset, 2 * inset)), glow, filled: false, width: 4f);
        }

        DrawRect(new Rect2(Vector2.Zero, size), _frameColor, filled: false, width: FrameWidth * 2f);
    }

    // A flattened circle (the ground is seen at an angle: 2:1).
    private void DrawRing(Vector2 center, float radius, Color color, float width)
    {
        const int Segments = 28;
        var points = new Vector2[Segments + 1];
        for (int i = 0; i <= Segments; i++)
        {
            float a = Mathf.Tau * i / Segments;
            points[i] = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius * 0.5f);
        }

        DrawPolyline(points, color, width);
    }
}
