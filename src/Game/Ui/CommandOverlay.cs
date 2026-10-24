using Core.Combat;
using Core.Entities;
using Game.Gameplay;
using Godot;

namespace Game.Ui;

/// <summary>
/// What command mode draws over the map (FR-UI-11, reworked 24.10.2026): a tinted frame along the screen edges and a banner at
/// the top that say the mode is on and how to leave it (Tab); a big bright ring under every selected fighter with its name and
/// health bar above it, a white ring under the fighter at the mouse, a faint ring under the others (yellow under the hero's
/// followers); a red ring under the enemy at the mouse while fighters are selected; the selection box; the order markers — a
/// dashed line to a tile marker for a move, to a cross-hair for an attack, a dotted line to the hero for a follower, a shield for
/// a hold, and "queued" at the goal of an order given on pause; a ring that spreads where the last order was given; and the
/// hint at the cursor (what a click there does). It sits in the UI layer under the panels, ignores the mouse and redraws every
/// frame while command mode is on.
/// </summary>
public partial class CommandOverlay : Control
{
    /// <summary>Top of the mode banner (under the HUD rows).</summary>
    public const int BannerTop = 124;

    /// <summary>At most this many selected fighters get a name over them (all of them get a health bar).</summary>
    public const int MaxNames = 10;

    private const float FrameWidth = 5f;
    private const int GlowBands = 10;

    private static readonly Color _selectedColor = new(0.45f, 1f, 0.55f);
    private static readonly Color _squadColor = new(0.45f, 1f, 0.55f, 0.45f);
    private static readonly Color _followerColor = new(UiTheme.Selection, 0.75f);
    private static readonly Color _hoverColor = new(1f, 1f, 1f, 0.95f);
    private static readonly Color _rimColor = new(0, 0, 0, 0.75f);
    private static readonly Color _frameColor = new(0.88f, 0.67f, 0.26f, 0.9f);
    private static readonly Color _moveColor = new(0.45f, 0.8f, 1f);
    private static readonly Color _attackColor = new(1f, 0.4f, 0.35f);
    private static readonly Color _holdColor = new(1f, 0.85f, 0.4f);
    private static readonly Color _followColor = new(UiTheme.Selection, 0.9f);

    private readonly List<OrderGhost> _ghosts = [];
    private readonly HashSet<Vector2> _queuedLabels = [];
    private readonly List<Rect2> _nameRects = [];
    private readonly List<(int Group, Vector2 At)> _badges = [];
    private CommandMode? _mode;
    private PanelContainer _banner = null!;
    private PanelContainer _hint = null!;
    private Label _hintText = null!;

    /// <summary>Number of order markers drawn last frame (smoke tests read it).</summary>
    public int GhostCount => _ghosts.Count;

    /// <summary>True while the mode banner shows.</summary>
    public bool BannerShown => _banner.Visible;

    /// <summary>The hint at the cursor as shown (empty when hidden).</summary>
    public string HintText => _hint.Visible ? _hintText.Text : string.Empty;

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

        // The overlay sits under the panels; the hint must not hide behind the command panel when the mouse is just above it.
        _hint = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 100 };
        _hint.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0.04f, 0.06f, 0.09f, 0.9f), new Color(UiTheme.AccentLight, 0.7f), 1, 6, 10, 4));
        _hintText = UiTheme.Label(string.Empty);
        _hint.AddChild(_hintText);
        AddChild(_hint);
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

        UpdateHint(on);
        if (on || _ghosts.Count > 0)
        {
            if (!on)
            {
                _ghosts.Clear();
            }

            QueueRedraw();
        }
    }

    // The hint follows the mouse while it is over the map; it hides over panels and while a box is dragged.
    private void UpdateHint(bool on)
    {
        string? text = null;
        Vector2 at = default;
        if (on && _mode is { DragRect: null, MouseOverWorld: { } mouse } mode && mode.HintAt(mouse) is { } key)
        {
            text = mode.HintText(key);
            at = mouse;
            if (mode.Paused && mode.Selected.Count > 0)
            {
                text += "\n" + Tr("ui.command.hint.paused");
            }
        }

        _hint.Visible = text is not null;
        if (text is null)
        {
            return;
        }

        if (_hintText.Text != text)
        {
            _hintText.Text = text;
            _hint.ResetSize();
        }

        // Right and below the cursor; flipped left or up near the screen edges.
        Vector2 size = _hint.GetCombinedMinimumSize();
        Vector2 pos = at + new Vector2(20, 22);
        if (pos.X + size.X > Size.X - 8)
        {
            pos.X = at.X - size.X - 12;
        }

        if (pos.Y + size.Y > Size.Y - 8)
        {
            pos.Y = at.Y - size.Y - 12;
        }

        _hint.Position = pos;
    }

    public override void _Draw()
    {
        if (_mode is not { Mode: InputMode.Command } mode)
        {
            return;
        }

        DrawFrame();
        mode.CollectGhosts(_ghosts);
        float zoom = mode.Zoom;
        EntityId hovered = mode.MouseOverWorld is { } mouse && mode.DragRect is null && mode.Tool == CommandTool.Select ? mode.PickFighter(mouse) : EntityId.None;
        foreach (SquadMember m in mode.Squad)
        {
            Vector2 foot = mode.WorldToScreen(mode.FeetOf(m));
            bool selected = mode.Selected.Contains(m.Entity);
            bool follower = m.Role != SquadRole.Hero && m.HasOrder && m.Order.Kind == CombatOrderKind.Follow;
            if (selected)
            {
                float radius = Math.Clamp(10f * zoom, 15f, 42f);
                DrawRing(foot, radius, _rimColor, 7f);
                DrawRing(foot, radius, _selectedColor, 3.5f);
            }
            else
            {
                float radius = Math.Clamp(8f * zoom, 11f, 32f);
                DrawRing(foot, radius, _rimColor, 4f);
                DrawRing(foot, radius, follower ? _followerColor : _squadColor, 1.6f);
            }

            if (m.Entity == hovered)
            {
                DrawRing(foot, Math.Clamp(11f * zoom, 17f, 46f), _hoverColor, 2f);
            }
        }

        DrawGhosts(mode);
        DrawEnemyHover(mode, zoom);
        DrawLabels(mode, hovered, zoom);
        DrawFlash(mode, zoom);
        if (mode.DragRect is { } box)
        {
            DrawRect(box, new Color(0.35f, 1f, 0.45f, 0.12f), filled: true);
            DrawRect(box, _selectedColor, filled: false, width: 1.5f);
        }
    }

    // Lines and markers of the orders; one "queued" word per goal of the orders given on pause.
    private void DrawGhosts(CommandMode mode)
    {
        _queuedLabels.Clear();
        Font font = GetThemeDefaultFont();
        foreach (OrderGhost g in _ghosts)
        {
            Color color = g.Kind switch
            {
                CombatOrderKind.Attack => _attackColor,
                CombatOrderKind.Hold => _holdColor,
                CombatOrderKind.Follow => _followColor,
                _ => _moveColor,
            };

            // Orders of the fighters not selected stay faint, so the selected ones read at a glance.
            color.A = g.Pending ? 0.8f : (g.Selected ? 0.95f : 0.35f);
            Vector2 from = mode.WorldToScreen(g.From);
            Vector2 to = mode.WorldToScreen(g.To);
            switch (g.Kind)
            {
                case CombatOrderKind.Hold:
                    DrawShield(from + new Vector2(0, 14), color);
                    break;
                case CombatOrderKind.Follow:
                    if (g.Selected || g.Pending)
                    {
                        DrawDashedLine(from, to, color, 1.5f, 3f);
                    }

                    break;
                case CombatOrderKind.Attack:
                    DrawDashedLine(from, to, color, 2f, 8f);
                    DrawCrosshair(to, color);
                    break;
                default:
                    DrawDashedLine(from, to, color, 2f, 8f);
                    DrawTileMarker(to, color);
                    break;
            }

            if (g.Pending && g.Kind != CombatOrderKind.Hold && _queuedLabels.Add(to.Round()))
            {
                string queued = Tr("ui.command.queued");
                Vector2 at = to + new Vector2(-(font.GetStringSize(queued, HorizontalAlignment.Left, -1, UiTheme.FontSmall).X / 2), -28);
                DrawStringOutline(font, at, queued, HorizontalAlignment.Left, -1, UiTheme.FontSmall, 5, new Color(0, 0, 0, 0.9f));
                DrawString(font, at, queued, HorizontalAlignment.Left, -1, UiTheme.FontSmall, UiTheme.Warn);
            }
        }
    }

    // The red ring under the enemy at the mouse, when a right click (or the attack button) would attack it.
    private void DrawEnemyHover(CommandMode mode, float zoom)
    {
        if (mode.MouseOverWorld is not { } mouse || mode.DragRect is not null || (mode.Selected.Count == 0 && mode.Tool != CommandTool.Attack))
        {
            return;
        }

        EntityId enemy = mode.PickEnemy(mouse);
        if (enemy != EntityId.None && mode.TryEnemyFeet(enemy, out Vector2 feet))
        {
            Vector2 at = mode.WorldToScreen(feet);
            float radius = Math.Clamp(10f * zoom, 15f, 42f);
            DrawRing(at, radius, _rimColor, 6f);
            DrawRing(at, radius, _attackColor, 3f);
        }
    }

    // Health over the selected fighters and the one at the mouse; names over the first few, never on top of another name
    // (fighters bunch up), and the one at the mouse always gets its name.
    private void DrawLabels(CommandMode mode, EntityId hovered, float zoom)
    {
        Font font = GetThemeDefaultFont();
        _nameRects.Clear();

        // The squad badges go first, so the names drawn later stay readable over them.
        DrawSquadBadges(mode, font, zoom);
        foreach (SquadMember m in mode.Squad)
        {
            bool selected = mode.Selected.Contains(m.Entity);
            if (!selected && m.Entity != hovered)
            {
                continue;
            }

            Vector2 head = HeadOf(mode, m, zoom);
            const float BarWidth = 44f;
            float permille = m.MaxHp > 0 ? (float)m.Hp / m.MaxHp : 0f;
            Color fill = permille < 0.35f ? UiTheme.Bad : permille < 0.7f ? UiTheme.Warn : UiTheme.Good;
            var bar = new Rect2(head + new Vector2(-BarWidth / 2, -6), new Vector2(BarWidth, 6));
            DrawRect(bar.Grow(1.5f), new Color(0, 0, 0, 0.8f));
            DrawRect(new Rect2(bar.Position, new Vector2(BarWidth * Math.Clamp(permille, 0f, 1f), bar.Size.Y)), fill);
        }

        // The hovered fighter first, so its name always fits; then the selected ones while names do not overlap.
        if (mode.TryGetMember(hovered, out SquadMember h))
        {
            DrawName(mode, font, h, HeadOf(mode, h, zoom), UiTheme.Ink);
        }

        foreach (SquadMember m in mode.Squad)
        {
            if (_nameRects.Count >= MaxNames)
            {
                break;
            }

            if (m.Entity != hovered && mode.Selected.Contains(m.Entity))
            {
                DrawName(mode, font, m, HeadOf(mode, m, zoom), _selectedColor.Lightened(0.3f));
            }
        }
    }

    /// <summary>The colour of squad <paramref name="number"/> (1 to 9): its badges over the fighters and in the strip by the minimap.</summary>
    public static Color SquadColor(int number) => _squadColors[Math.Clamp(number - 1, 0, _squadColors.Length - 1)];

    private static readonly Color[] _squadColors =
    [
        new(1f, 0.8f, 0.3f), new(0.45f, 0.8f, 1f), new(1f, 0.55f, 0.75f), new(0.6f, 1f, 0.5f), new(0.8f, 0.65f, 1f),
        new(1f, 0.6f, 0.35f), new(0.4f, 1f, 0.9f), new(0.95f, 0.95f, 0.55f), new(0.85f, 0.85f, 0.85f),
    ];

    /// <summary>Number of squad badges drawn over fighters last frame (smoke tests read it).</summary>
    public int BadgeCount { get; private set; }

    // A small disc with the squad's number over each member's head, left of its health bar (24.10.2026). Members of one squad
    // bunched together share one disc, so a crowd does not turn into a pile of digits.
    private void DrawSquadBadges(CommandMode mode, Font font, float zoom)
    {
        BadgeCount = 0;
        _badges.Clear();
        foreach (SquadMember m in mode.Squad)
        {
            int group = mode.GroupOf(m.Entity);
            if (group == 0)
            {
                continue;
            }

            Vector2 at = HeadOf(mode, m, zoom) + new Vector2(-35, -3);
            if (_badges.Any(b => b.Group == group && b.At.DistanceSquaredTo(at) < 18f * 18f))
            {
                continue;
            }

            _badges.Add((group, at));
            DrawCircle(at, 11.5f, new Color(0, 0, 0, 0.85f));
            DrawCircle(at, 10f, SquadColor(group));
            string digit = group.ToString(System.Globalization.CultureInfo.InvariantCulture);
            float width = font.GetStringSize(digit, HorizontalAlignment.Left, -1, UiTheme.FontSmall).X;
            // The baseline sits about a third of the ascent under the middle, so the digit's middle is the disc's.
            float baseline = at.Y + (0.36f * font.GetAscent(UiTheme.FontSmall));
            DrawString(font, new Vector2(at.X - (width / 2), baseline), digit, HorizontalAlignment.Left, -1, UiTheme.FontSmall, new Color(0.05f, 0.05f, 0.08f));
            BadgeCount++;
        }
    }

    private static Vector2 HeadOf(CommandMode mode, SquadMember m, float zoom) =>
        mode.WorldToScreen(mode.FeetOf(m) + new Vector2(0, -CommandMode.BodyHeight)) + new Vector2(0, -6 - (2 * zoom));

    private void DrawName(CommandMode mode, Font font, SquadMember m, Vector2 head, Color color)
    {
        string name = mode.NameOf(m);
        Vector2 size = font.GetStringSize(name, HorizontalAlignment.Left, -1, UiTheme.FontSmall);
        var rect = new Rect2(head + new Vector2(-size.X / 2, -12 - size.Y), size).Grow(2);
        foreach (Rect2 other in _nameRects)
        {
            if (other.Intersects(rect))
            {
                return;
            }
        }

        _nameRects.Add(rect);
        Vector2 at = head + new Vector2(-size.X / 2, -14);
        DrawStringOutline(font, at, name, HorizontalAlignment.Left, -1, UiTheme.FontSmall, 5, new Color(0, 0, 0, 0.9f));
        DrawString(font, at, name, HorizontalAlignment.Left, -1, UiTheme.FontSmall, color);
    }

    // A ring spreading from the point of the last order for a moment (the click "took").
    private void DrawFlash(CommandMode mode, float zoom)
    {
        (Vector2 world, CombatOrderKind? kind, ulong msec) = mode.LastOrder;
        ulong age = Time.GetTicksMsec() - msec;
        if (kind is not { } k || age > CommandMode.FlashMs)
        {
            return;
        }

        float t = age / (float)CommandMode.FlashMs;
        Color color = k switch
        {
            CombatOrderKind.Attack => _attackColor,
            CombatOrderKind.Follow => _followColor,
            _ => _moveColor,
        };
        color.A = 1f - t;
        DrawRing(mode.WorldToScreen(world), Mathf.Lerp(6f, 26f, t) * Math.Max(1f, zoom / 2f), color, 3f);
    }

    // A tile-shaped marker (a flat diamond) with a small flag: where a move leads.
    private void DrawTileMarker(Vector2 at, Color color)
    {
        Vector2[] diamond = [at + new Vector2(0, -9), at + new Vector2(18, 0), at + new Vector2(0, 9), at + new Vector2(-18, 0), at + new Vector2(0, -9)];
        DrawPolyline(diamond, new Color(0, 0, 0, color.A * 0.8f), 5f);
        DrawPolyline(diamond, color, 2.5f);
        DrawLine(at, at + new Vector2(0, -22), color, 2f);
        DrawColoredPolygon([at + new Vector2(0, -22), at + new Vector2(11, -18), at + new Vector2(0, -14)], color);
    }

    private void DrawCrosshair(Vector2 at, Color color)
    {
        DrawRing(at, 10f, new Color(0, 0, 0, color.A * 0.8f), 5f);
        DrawRing(at, 10f, color, 2.5f);
        DrawLine(at + new Vector2(-15, 0), at + new Vector2(-5, 0), color, 2f);
        DrawLine(at + new Vector2(5, 0), at + new Vector2(15, 0), color, 2f);
        DrawLine(at + new Vector2(0, -10), at + new Vector2(0, -3), color, 2f);
        DrawLine(at + new Vector2(0, 3), at + new Vector2(0, 10), color, 2f);
    }

    private void DrawShield(Vector2 at, Color color)
    {
        Vector2[] shield = [at + new Vector2(-6, -6), at + new Vector2(6, -6), at + new Vector2(6, 1), at + new Vector2(0, 7), at + new Vector2(-6, 1), at + new Vector2(-6, -6)];
        DrawPolyline(shield, new Color(0, 0, 0, color.A * 0.8f), 4f);
        DrawPolyline(shield, color, 2f);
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
        const int Segments = 32;
        var points = new Vector2[Segments + 1];
        for (int i = 0; i <= Segments; i++)
        {
            float a = Mathf.Tau * i / Segments;
            points[i] = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius * 0.5f);
        }

        DrawPolyline(points, color, width);
    }
}
