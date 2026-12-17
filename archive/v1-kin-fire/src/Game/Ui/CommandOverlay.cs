using Core.Combat;
using Core.Entities;
using Game.Gameplay;
using Godot;

namespace Game.Ui;

/// <summary>
/// What the army control draws over the map (FR-UI-11, reworked 24.10.2026; since 30.10.2026 without a command mode, so without
/// the mode's banner and screen frame). Always: a white ring under the fighter at the mouse with its name and health, the
/// selection box, a ring that spreads where the last order was given, and the hint at the cursor (what a click there does).
/// While something is selected or the alarm is on (<see cref="CommandMode.MarkersShown"/>) also: a big bright ring under every
/// selected fighter with its name and health bar above it, a faint ring under the other fighters (yellow under the hero's
/// followers), the squad numbers over their heads, a red ring under the enemy at the mouse while fighters are selected, and the
/// order markers — a dashed line to a tile marker for a move, to a cross-hair for an attack, a dotted line to the hero for a
/// follower, a shield for a hold, and "queued" at the goal of an order given on pause. It sits in the UI layer under the
/// panels, ignores the mouse and redraws every frame while a game runs.
/// </summary>
public partial class CommandOverlay : Control
{
    /// <summary>At most this many selected fighters get a name over them (all of them get a health bar).</summary>
    public const int MaxNames = 10;

    // The colours of the marks over the world: the HUD's tokens of the style in use (UI v2 wave 6 moved them off the one-off colours).
    private static Color _selectedColor => Kit.Tok.HudGood;
    private static Color _squadColor => Kit.Tok.HudGood with { A = 0.45f };
    private static Color _followerColor => Kit.Tok.HudAccent with { A = 0.75f };
    private static Color _hoverColor => Colors.White with { A = 0.95f };
    private static Color _rimColor => Colors.Black with { A = 0.75f };
    private static Color _moveColor => Kit.Tok.StateInfo;
    private static Color _attackColor => Kit.Tok.HudBad;
    private static Color _holdColor => Kit.Tok.HudWarn;
    private static Color _followColor => Kit.Tok.HudAccent with { A = 0.9f };

    private readonly List<OrderGhost> _ghosts = [];
    private readonly HashSet<Vector2> _queuedLabels = [];
    private readonly List<Rect2> _nameRects = [];
    private readonly List<(int Group, Vector2 At)> _badges = [];
    private readonly List<(Rect2 Rect, int Group)> _banners = [];
    private readonly Dictionary<int, Texture2D?> _bannerArt = [];
    private readonly List<SquadMember> _cluster = [];
    private readonly List<SquadMember> _linked = [];
    private CommandMode? _mode;
    private PanelContainer _hint = null!;
    private Label _hintText = null!;

    /// <summary>Number of order markers drawn last frame (smoke tests read it).</summary>
    public int GhostCount => _ghosts.Count;

    /// <summary>The hint at the cursor as shown (empty when hidden).</summary>
    public string HintText => _hint.Visible ? _hintText.Text : string.Empty;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // The overlay sits under the panels; the hint must not hide behind the selection bar when the mouse is just above it.
        _hint = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 100 };
        _hint.Theme = UiTheme.Hud;
        _hint.ThemeTypeVariation = UiTheme.AlertPanel;
        _hintText = UiTheme.Label(string.Empty);
        _hint.AddChild(_hintText);
        AddChild(_hint);
        _sheet = new KeySheetPanel();
        AddChild(_sheet);
    }

    public override void _ExitTree() => ApplyVerb(CursorVerb.Plain);

    private KeySheetPanel _sheet = null!;
    private CursorVerb _verb = CursorVerb.Plain;

    /// <summary>Q13: the cursor's verb set last frame (smoke tests read it).</summary>
    public CursorVerb Verb => _verb;

    /// <summary>Q13: the key sheet (F1 held).</summary>
    public KeySheetPanel KeySheetPanel => _sheet;

    /// <summary>Q13 (smoke tests): shows the key sheet as if F1 were held, until set back to false.</summary>
    public bool ForceKeySheet { get; set; }

    /// <summary>Step 2 wave 2.6c (CUT-33): the pointer is on «?» of the top bar, which shows the same sheet as F1 (no list of its own).</summary>
    public bool HelpHovered { get; set; }

    // Q13 (UX-05): the sheet shows while F1 is held (or the pointer is on «?») and the game is not behind a modal window.
    private void UpdateSheet(bool on)
    {
        bool held = ForceKeySheet || (on && (HelpHovered || Input.IsKeyPressed(KeySheetPanel.HoldKey)));
        if (held && _mode is { } mode)
        {
            _sheet.Present(true, mode.SheetContext, mode.Selected.Count > 0, mode.BuildModeOn, Size);
        }
        else
        {
            _sheet.Present(false, default, false, false, Size);
        }
    }

    // Q13 (UX-06): the cursor over the world tells what a click there does; elsewhere (and over the panels, which set their own
    // shapes) it is the plain arrow again.
    private void ApplyVerb(CursorVerb verb)
    {
        if (verb == _verb)
        {
            return;
        }

        _verb = verb;
        Input.SetDefaultCursorShape(verb switch
        {
            CursorVerb.Select or CursorVerb.Join => Input.CursorShape.PointingHand,
            CursorVerb.Move => Input.CursorShape.Move,
            CursorVerb.Attack => Input.CursorShape.Cross,
            CursorVerb.Climb => Input.CursorShape.Vsize,
            CursorVerb.Forbidden => Input.CursorShape.Forbidden,
            _ => Input.CursorShape.Arrow,
        });
    }

    /// <summary>Connects the overlay to the mode it shows; a click on a banner selects its squad.</summary>
    public void Bind(CommandMode mode)
    {
        _mode = mode;
        mode.BannerAt = BannerAt;
    }

    /// <summary>The squad whose banner is drawn at <paramref name="screen"/> (the topmost), or 0.</summary>
    public int BannerAt(Vector2 screen)
    {
        for (int i = _banners.Count - 1; i >= 0; i--)
        {
            if (_banners[i].Rect.Grow(2).HasPoint(screen))
            {
                return _banners[i].Group;
            }
        }

        return 0;
    }

    /// <summary>The banners drawn last frame (screen rectangle, squad), for the smoke tests.</summary>
    public IReadOnlyList<(Rect2 Rect, int Group)> Banners => _banners;

    /// <summary>True when the sentinel's marker on the weak wall was drawn last frame (wave 2b).</summary>
    public bool SentinelShown { get; private set; }

    public override void _Process(double delta)
    {
        bool on = _mode is { Simulation: not null };
        UpdateHint(on);
        UpdateSheet(on);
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
        string? hint = null;
        bool overWorld = on && _mode is { DragRect: null, MouseOverWorld: not null, InputAllowed: true };
        if (overWorld)
        {
            hint = _mode!.HintAt(_mode.MouseOverWorld!.Value);
        }

        ApplyVerb(overWorld ? CursorVerbs.Of(hint, _mode!.HasSelection) : CursorVerb.Plain);
        if (hint is { } key && _mode is { MouseOverWorld: { } mouse } mode)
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
        if (_mode is not { Simulation: not null } mode)
        {
            return;
        }

        float zoom = mode.Zoom;
        EntityId hovered = mode.MouseOverWorld is { } mouse && mode.DragRect is null && mode.InputAllowed ? mode.PickFighter(mouse) : EntityId.None;
        DrawSentinel(mode);
        DrawChief(mode, zoom, hovered);
        if (!mode.MarkersShown)
        {
            // Peace and nobody selected: only the fighter at the mouse (a click selects it), the squads' banners, the box and the
            // last order's flash.
            _ghosts.Clear();
            DrawSquadBadges(mode, GetThemeDefaultFont(), zoom);
            if (mode.TryGetMember(hovered, out SquadMember h))
            {
                DrawRing(mode.WorldToScreen(mode.FeetOf(h)), Math.Clamp(11f * zoom, 17f, 46f), _hoverColor, 2f);
                _nameRects.Clear();
                DrawName(mode, GetThemeDefaultFont(), h, HeadOf(mode, h, zoom), Kit.Tok.HudText);
            }

            DrawFlash(mode, zoom);
            DrawBox(mode);
            return;
        }

        mode.CollectGhosts(_ghosts);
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
        DrawBox(mode);
        DrawRingTarget(mode);
        DrawFaceDrag(mode);
    }

    /// <summary>True when the arrow of the right button's drag (the line facing) was drawn last frame (wave 4.7, A3-24).</summary>
    public bool FaceDragShown { get; private set; }

    // Wave 4.7 (A3-24): the right button dragged on the ground — a line from where it was pressed to the cursor with an arrowhead: the army
    // stands there facing the way the arrow points.
    private void DrawFaceDrag(CommandMode mode)
    {
        FaceDragShown = false;
        if (mode.FaceDrag is not { } drag)
        {
            return;
        }

        Vector2 dir = (drag.To - drag.From).Normalized();
        Vector2 side = new(-dir.Y, dir.X);
        Vector2 tip = drag.To;
        Vector2[] head = [tip, tip - (dir * 16f) + (side * 8f), tip - (dir * 16f) - (side * 8f)];
        DrawLine(drag.From, tip, _rimColor, 6f);
        DrawLine(drag.From, tip, Kit.Tok.HudAccent, 3f);
        DrawColoredPolygon(head, Kit.Tok.HudAccent);
        DrawPolyline([.. head, head[0]], _rimColor, 2f);
        FaceDragShown = true;
    }

    // Step 2 wave 2.7 (P-257): the chief is selected like a fighter — the same bright ring under him while selected, the white one while
    // the mouse is on him (a left click selects him); none while he sits in the shelter.
    private void DrawChief(CommandMode mode, float zoom, EntityId hovered)
    {
        EntityId hero = mode.Hero;
        if (hero == EntityId.None || mode.HeroSheltered || mode.DrawnFeet?.Invoke(hero) is not { } feet)
        {
            return;
        }

        Vector2 foot = mode.WorldToScreen(feet);
        if (mode.ChiefSelected)
        {
            float radius = Math.Clamp(10f * zoom, 15f, 42f);
            DrawRing(foot, radius, _rimColor, 7f);
            DrawRing(foot, radius, _selectedColor, 3.5f);
        }

        if (hovered == EntityId.None && mode.MouseOverWorld is { } mouse && mode.DragRect is null && mode.InputAllowed && mode.IsHeroAt(mouse))
        {
            DrawRing(foot, Math.Clamp(11f * zoom, 17f, 46f), _hoverColor, 2f);
        }
    }

    /// <summary>True when the goal of the order pointed at on the ring of orders was drawn last frame (UI v2 wave 6).</summary>
    public bool RingTargetShown { get; private set; }

    // UI v2 wave 6 (mockup 09): the goal of the order pointed at on the ring — a dashed line from the selection's middle, the places
    // of the wall or the tower as pulsing diamonds, the enemy's cross-hair, and the words at the goal («Стена · мест 6 из 6»).
    private void DrawRingTarget(CommandMode mode)
    {
        RingTargetShown = false;
        if (mode.RingPreview is not { } target || mode.SelectionMiddle() is not { } from)
        {
            return;
        }

        Vector2 to = mode.WorldToScreen(target.To);
        Color color = target.Kind switch
        {
            CombatOrderKind.Attack => _attackColor,
            CombatOrderKind.Follow => _followColor,
            _ => Kit.Tok.HudAccent,
        };
        float pulse = 0.7f + (0.3f * Mathf.Sin((float)Time.GetTicksMsec() / 280f));
        DrawDashedLine(from, to, _rimColor, 5f, 10f);
        DrawDashedLine(from, to, color, 2.5f, 10f);
        foreach (Vector2 place in target.Places)
        {
            Vector2 at = mode.WorldToScreen(place);
            const float Half = 7f;
            Vector2[] diamond = [at + new Vector2(0, -Half), at + new Vector2(Half, 0), at + new Vector2(0, Half), at + new Vector2(-Half, 0)];
            DrawColoredPolygon(diamond, color with { A = 0.35f * pulse });
            DrawPolyline([.. diamond, diamond[0]], _rimColor, 4f);
            DrawPolyline([.. diamond, diamond[0]], color with { A = pulse }, 2f);
        }

        if (target.Kind == CombatOrderKind.Attack)
        {
            DrawCrosshair(to, color);
        }

        if (target.Label.Length > 0)
        {
            Font font = GetThemeDefaultFont();
            int size = Kit.Tok.Caption.Size;
            float width = Kit.HudDraw.Width(font, size, target.Label);
            var pill = new Rect2(MathF.Round(to.X - (width / 2) - Kit.Tok.SpaceS), MathF.Round(to.Y - Kit.Tok.IconL - Kit.Tok.SpaceXl), width + (2 * Kit.Tok.SpaceS), Kit.Tok.SpaceXl + 4);
            Kit.HudDraw.Round(this, pill, Kit.HudDraw.Hud.Bg, 3);
            Kit.HudDraw.Ring(this, pill, Kit.HudDraw.Hud.Accent, 3);
            Kit.HudDraw.Text(this, font, size, target.Label, pill.Position.X + Kit.Tok.SpaceS, pill.Position.Y + (pill.Size.Y / 2), Kit.HudDraw.Hud.Text);
        }

        RingTargetShown = true;
    }

    private void DrawBox(CommandMode mode)
    {
        if (mode.DragRect is { } box)
        {
            DrawRect(box, _selectedColor with { A = 0.12f }, filled: true);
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
                DrawStringOutline(font, at, queued, HorizontalAlignment.Left, -1, UiTheme.FontSmall, 5, Colors.Black with { A = 0.9f });
                DrawString(font, at, queued, HorizontalAlignment.Left, -1, UiTheme.FontSmall, UiTheme.Warn);
            }
        }
    }

    // The red ring under the enemy at the mouse, when a right click would attack it.
    private void DrawEnemyHover(CommandMode mode, float zoom)
    {
        if (mode.MouseOverWorld is not { } mouse || mode.DragRect is not null || mode.Selected.Count == 0)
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
            DrawRect(bar.Grow(1.5f), Colors.Black with { A = 0.8f });
            DrawRect(new Rect2(bar.Position, new Vector2(BarWidth * Math.Clamp(permille, 0f, 1f), bar.Size.Y)), fill);
        }

        // The hovered fighter first, so its name always fits; then the selected ones while names do not overlap.
        if (mode.TryGetMember(hovered, out SquadMember h))
        {
            DrawName(mode, font, h, HeadOf(mode, h, zoom), Kit.Tok.HudText);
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

    /// <summary>
    /// The colour of squad <paramref name="number"/> (1 to 9): its banner over the formation and its badge in the strip by the
    /// minimap (<see cref="UiAtlasLayout.SquadColors"/>, shared with ArtGen).
    /// </summary>
    public static Color SquadColor(int number)
    {
        int rgb = UiAtlasLayout.SquadColors[Math.Clamp(number - 1, 0, UiAtlasLayout.SquadColors.Count - 1)];
        return Color.Color8((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    /// <summary>Number of squad banners drawn over the formations last frame (smoke tests read it).</summary>
    public int BadgeCount { get; private set; }

    /// <summary>
    /// Members of one squad linked within this many screen pixels of one another (at the middle zoom; it scales with the zoom)
    /// march under one banner.
    /// </summary>
    public const float BannerReach = 70f;

    // Wave 2b (06_siege_research §4.1, 07_critic_siege С23): the squad's banner — its colour and number, drawn by ArtGen — over its
    // formation, always, not only while something is selected. The members of a squad standing together share one banner, carried
    // by the member nearest to their middle; a squad split up gets one over each group. A click on a banner selects the squad
    // (CommandMode.SelectAt). Before the wave: a small disc with the number over every bunch.
    private void DrawSquadBadges(CommandMode mode, Font font, float zoom)
    {
        foreach ((int group, Vector2 head) in PlanBanners(mode))
        {
            DrawBanner(group, head, font);
        }
    }

    /// <summary>
    /// Lays the squads' banners out for this frame (and for <see cref="BannerAt"/>): for each squad, each group of its members
    /// linked within <see cref="BannerReach"/> pixels of one another gets one banner over the member nearest to the group's middle. Returns
    /// (squad, the bearer's head on screen); smoke tests call it without drawing.
    /// </summary>
    public IReadOnlyList<(int Group, Vector2 Head)> PlanBanners(CommandMode mode)
    {
        ArgumentNullException.ThrowIfNull(mode);
        BadgeCount = 0;
        _badges.Clear();
        _banners.Clear();
        float zoom = mode.Zoom;
        for (int group = 1; group <= CommandMode.GroupCount; group++)
        {
            _cluster.Clear();
            foreach (SquadMember m in mode.Squad)
            {
                if (mode.GroupOf(m.Entity) == group)
                {
                    _cluster.Add(m);
                }
            }

            // Members linked within the reach of one another (a line, a column) march under one banner.
            float reach = BannerReach * Math.Clamp(zoom / 3f, 0.5f, 1.5f);
            while (_cluster.Count > 0)
            {
                _linked.Clear();
                _linked.Add(_cluster[0]);
                _cluster.RemoveAt(0);
                for (int k = 0; k < _linked.Count; k++)
                {
                    Vector2 at = mode.WorldToScreen(mode.FeetOf(_linked[k]));
                    for (int j = _cluster.Count - 1; j >= 0; j--)
                    {
                        if (mode.WorldToScreen(mode.FeetOf(_cluster[j])).DistanceTo(at) <= reach)
                        {
                            _linked.Add(_cluster[j]);
                            _cluster.RemoveAt(j);
                        }
                    }
                }

                Vector2 sum = Vector2.Zero;
                foreach (SquadMember m in _linked)
                {
                    sum += mode.WorldToScreen(mode.FeetOf(m));
                }

                Vector2 middle = sum / _linked.Count;
                SquadMember bearer = _linked[0];
                float best = float.MaxValue;
                foreach (SquadMember m in _linked)
                {
                    float d = mode.WorldToScreen(mode.FeetOf(m)).DistanceSquaredTo(middle);
                    if (d < best || (d == best && m.Entity.Index < bearer.Entity.Index))
                    {
                        (best, bearer) = (d, m);
                    }
                }

                Vector2 head = HeadOf(mode, bearer, zoom);
                Vector2 size = BannerArt(group)?.GetSize() ?? new Vector2(24, 40);
                _banners.Add((new Rect2(head + new Vector2(-3, -size.Y - 2), size), group));
                _badges.Add((group, head));
                BadgeCount++;
            }
        }

        return _badges;
    }

    private Texture2D? BannerArt(int group)
    {
        if (!_bannerArt.TryGetValue(group, out Texture2D? art))
        {
            art = UiTheme.Piece(UiAtlasLayout.BannerId(group));
            _bannerArt[group] = art;
        }

        return art;
    }

    // One banner with its pole's foot just over `head`; the atlas piece when there is one, else a drawn flag with the number.
    private void DrawBanner(int group, Vector2 head, Font font)
    {
        Texture2D? art = BannerArt(group);
        Vector2 size = art?.GetSize() ?? new Vector2(24, 40);
        var rect = new Rect2(head + new Vector2(-3, -size.Y - 2), size);
        if (art is not null)
        {
            DrawTextureRect(art, rect, tile: false);
            return;
        }

        DrawRect(new Rect2(rect.Position + new Vector2(2, 2), new Vector2(2, size.Y - 2)), Kit.Tok.LineDark);
        DrawRect(new Rect2(rect.Position + new Vector2(4, 6), new Vector2(18, 22)), SquadColor(group));
        string digit = group.ToString(System.Globalization.CultureInfo.InvariantCulture);
        DrawString(font, rect.Position + new Vector2(8, 22), digit, HorizontalAlignment.Left, -1, UiTheme.FontSmall, Colors.Black);
    }

    // Wave 2b: the sentinel's marker on the wall an announced «weak wall» raid looks at (RaidPanel.SentinelSpot): a pulsing amber
    // diamond with «!» and a short word — a hint where guards would help, never an order.
    private void DrawSentinel(CommandMode mode)
    {
        SentinelShown = false;
        if (mode.Simulation is not { } sim || RaidPanel.SentinelSpot(sim) is not { } spot || sim.World is not { } world)
        {
            return;
        }

        int half = Core.Entities.Position.UnitsPerTile / 2;
        var tile = new Core.Entities.Position(((spot.WallTile % world.Size) * Core.Entities.Position.UnitsPerTile) + half,
            ((spot.WallTile / world.Size) * Core.Entities.Position.UnitsPerTile) + half);
        Vector2 at = mode.WorldToScreen(mode.FeetOf(tile)) + new Vector2(0, -26);
        float pulse = 0.65f + (0.35f * Mathf.Sin((float)Time.GetTicksMsec() / 260f));
        var amber = UiTheme.Warn with { A = pulse };
        Vector2[] diamond = [at + new Vector2(0, -14), at + new Vector2(14, 0), at + new Vector2(0, 14), at + new Vector2(-14, 0), at + new Vector2(0, -14)];
        DrawColoredPolygon(diamond[..4], Colors.Black with { A = 0.55f });
        DrawPolyline(diamond, _rimColor, 5f);
        DrawPolyline(diamond, amber, 2.5f);
        Font font = GetThemeDefaultFont();
        DrawString(font, at + new Vector2(-3, 6), "!", HorizontalAlignment.Left, -1, UiTheme.FontNormal, amber);
        string word = Tr("ui.raid.sentinel_mark");
        float width = font.GetStringSize(word, HorizontalAlignment.Left, -1, UiTheme.FontSmall).X;
        Vector2 label = at + new Vector2(-width / 2, -20);
        DrawStringOutline(font, label, word, HorizontalAlignment.Left, -1, UiTheme.FontSmall, 5, Colors.Black with { A = 0.9f });
        DrawString(font, label, word, HorizontalAlignment.Left, -1, UiTheme.FontSmall, UiTheme.Warn);
        SentinelShown = true;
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
        DrawStringOutline(font, at, name, HorizontalAlignment.Left, -1, UiTheme.FontSmall, 5, Colors.Black with { A = 0.9f });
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
        DrawPolyline(diamond, Colors.Black with { A = color.A * 0.8f }, 5f);
        DrawPolyline(diamond, color, 2.5f);
        DrawLine(at, at + new Vector2(0, -22), color, 2f);
        DrawColoredPolygon([at + new Vector2(0, -22), at + new Vector2(11, -18), at + new Vector2(0, -14)], color);
    }

    private void DrawCrosshair(Vector2 at, Color color)
    {
        DrawRing(at, 10f, Colors.Black with { A = color.A * 0.8f }, 5f);
        DrawRing(at, 10f, color, 2.5f);
        DrawLine(at + new Vector2(-15, 0), at + new Vector2(-5, 0), color, 2f);
        DrawLine(at + new Vector2(5, 0), at + new Vector2(15, 0), color, 2f);
        DrawLine(at + new Vector2(0, -10), at + new Vector2(0, -3), color, 2f);
        DrawLine(at + new Vector2(0, 3), at + new Vector2(0, 10), color, 2f);
    }

    private void DrawShield(Vector2 at, Color color)
    {
        Vector2[] shield = [at + new Vector2(-6, -6), at + new Vector2(6, -6), at + new Vector2(6, 1), at + new Vector2(0, 7), at + new Vector2(-6, 1), at + new Vector2(-6, -6)];
        DrawPolyline(shield, Colors.Black with { A = color.A * 0.8f }, 4f);
        DrawPolyline(shield, color, 2f);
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
