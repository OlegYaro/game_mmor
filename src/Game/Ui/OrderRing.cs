using Game.Battle;
using Game.Gameplay;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The ring of orders at the cursor (UI v2 wave 6, FINAL-SPEC §5.7, scheme B B03, mockup 09): with fighters selected, Z or the right
/// button held opens the orders the key table gives the selection in the context (<see cref="CommandMode.RingActions"/>: hold H, attack Q,
/// onto the wall T, to the tower Y, fall back X, release R, follow the hero G; in a battle go round E instead of release and follow) as
/// medallions of 76 on a ring of 150 around the cursor, each with its name and key under it; the centre says how many and what they do
/// now («6 бойцов · сейчас: держат»). Pointing at an order lights its sector, lights its goal on the map (the overlay draws
/// <see cref="CommandMode.RingPreview"/>: the wall's places, the enemy, the hero) and shows the card beside the ring — what it does and,
/// when it cannot be given now, why. A click (or the right button let go over it, or its key) gives it with the command of its key
/// (<see cref="CommandMode.RunOrder"/>); Esc, Z, the centre or a click away close the ring. While it is open a line over the group panel
/// tells what the right button does on what and how to open the ring. Every hotkey keeps working without it.
/// </summary>
public partial class OrderRing : Control, IOrderRing
{
    private readonly List<string> _actions = [];
    private CommandMode? _mode;
    private PanelContainer _card = null!;
    private TextureRect _cardIcon = null!;
    private Label _cardTitle = null!;
    private KeyCap _cardKey = null!;
    private Label _cardText = null!;
    private Label _cardNote = null!;
    private PanelContainer _hint = null!;
    private Vector2 _centre;
    private int _hover = -1;
    private bool _byHold;
    private string _count = string.Empty;
    private string _now = string.Empty;

    /// <summary>True while the ring is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The orders on the ring now, in ring order.</summary>
    public IReadOnlyList<string> Actions => _actions;

    /// <summary>The order pointed at, or null.</summary>
    public string? Pointed => _hover >= 0 && _hover < _actions.Count ? _actions[_hover] : null;

    /// <summary>The centre's words as shown («6 бойцов» and «сейчас: держат»).</summary>
    public string CentreText => _count + " · " + _now;

    /// <summary>The card beside the ring.</summary>
    public Control Card => _card;

    /// <summary>The card's note as shown (the refusal, or where the order leads).</summary>
    public string CardNote => _cardNote.Text;

    /// <summary>The line over the group panel (what the right button does).</summary>
    public Control Hint => _hint;

    /// <summary>The panel the hint line stands over (the group panel of the selection), or null: then over the bottom edge.</summary>
    public Control? HintAnchor { get; set; }

    /// <summary>The centre of the ring in its own coordinates.</summary>
    public Vector2 Centre => _centre;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        BuildCard();
        BuildHint();
    }

    /// <summary>Connects the ring to the army control it orders through.</summary>
    public void Bind(CommandMode mode)
    {
        _mode = mode;
        mode.Ring = this;
    }

    /// <inheritdoc/>
    public void Open(Vector2 pointer, bool byHold)
    {
        if (_mode is null || _mode.Selected.Count == 0)
        {
            return;
        }

        _actions.Clear();
        _actions.AddRange(_mode.RingActions);
        Vector2 local = GetGlobalTransformWithCanvas().AffineInverse() * pointer;
        float reach = RingDraw.Radius + RingDraw.MedallionSize + Tok.SpaceL;
        (float x, float y) = RingMath.FitCentre(local.X, local.Y, Size.X, Size.Y, reach);
        _centre = new Vector2(x, y);
        _byHold = byHold;
        _hover = -1;
        IsOpen = true;
        Visible = true;
        _card.Visible = false;
        _mode.PreviewOrder(null);
        UpdateTexts();
        PlaceHint();
        QueueRedraw();
    }

    /// <inheritdoc/>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        Visible = false;
        _hover = -1;
        _card.Visible = false;
        _mode?.PreviewOrder(null);
    }

    /// <summary>Points at order <paramref name="index"/> of the ring (-1: none): its sector, its goal on the map and its card.</summary>
    public void Point(int index)
    {
        int hover = index >= 0 && index < _actions.Count ? index : -1;
        if (hover == _hover)
        {
            return;
        }

        _hover = hover;
        if (_mode is null || hover < 0)
        {
            _card.Visible = false;
            _mode?.PreviewOrder(null);
        }
        else
        {
            string action = _actions[hover];
            RingTarget? target = _mode.PreviewOrder(action);
            ShowCard(action, target);
        }

        QueueRedraw();
    }

    /// <summary>Gives the order pointed at and closes the ring; false when none is pointed at or it cannot be given now.</summary>
    public bool RunPointed()
    {
        if (_mode is null || Pointed is not { } action)
        {
            return false;
        }

        if (_mode.WhyNot(action) is { } why)
        {
            _mode.Toast(Tr(why));
            return false;
        }

        _mode.RunOrder(action);
        Close();
        return true;
    }

    public override void _Process(double delta)
    {
        if (IsOpen && _mode is not null)
        {
            UpdateTexts();
            PlaceHint();
            if (_card.Visible)
            {
                PlaceCard();
            }
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsOpen || _mode is null)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseMotion motion:
                Point(SlotAt(motion.Position));
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                Point(SlotAt(click.Position));
                if (!RunPointed())
                {
                    Close();
                }

                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Right } release when _byHold:
                // «Отпустить на приказе: выполнить» (mockup 09): the held button let go over an order gives it.
                Point(SlotAt(release.Position));
                if (!RunPointed())
                {
                    Close();
                }

                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
                Close();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right }:
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                OnKey(key);
                break;
        }
    }

    public override void _Draw()
    {
        if (!IsOpen || _mode is null)
        {
            return;
        }

        int count = _actions.Count;
        float medallion = RingDraw.MedallionSize / 2f;
        if (_hover >= 0)
        {
            RingDraw.Sector(this, _centre, RingMath.SlotAngle(_hover, count), MathF.PI / count, RingDraw.CentreSize / 2f, RingDraw.Radius + medallion + Tok.SpaceS);
        }

        RingDraw.Hub(this, _centre, RingDraw.CentreSize / 2f, _count, Tr("ui.ring.now"), _now);
        for (int i = 0; i < count; i++)
        {
            string action = _actions[i];
            (float x, float y) = RingMath.At(RingMath.SlotAngle(i, count), RingDraw.Radius);
            Vector2 at = _centre + new Vector2(x, y);
            bool enabled = _mode.WhyNot(action) is null;
            bool lit = i == _hover;
            RingDraw.Medallion(this, at, medallion, IconTextures.Of(IconAtlas.OrderIcon(RingOrders.IconOf(action))), lit && enabled, enabled);
            RingDraw.Caption(this, at + new Vector2(0, medallion - Tok.SpaceXs), Tr(RingOrders.LabelKey(action)), _mode.KeyOf(action), lit && enabled, enabled);
        }
    }

    // The order whose sector the viewport point falls in (between the centre and just beyond the medallions), or -1.
    private int SlotAt(Vector2 pointer)
    {
        Vector2 d = (GetGlobalTransformWithCanvas().AffineInverse() * pointer) - _centre;
        return RingMath.SlotAt(d.X, d.Y, _actions.Count, RingDraw.CentreSize / 2f, RingDraw.Radius + RingDraw.MedallionSize);
    }

    private void OnKey(InputEventKey key)
    {
        if (_mode is null)
        {
            return;
        }

        if (key.Keycode == Key.Escape)
        {
            Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        string name = KeyTable.NameOf(key.PhysicalKeycode);
        if (KeyTable.Shared.ActionOf(_mode.KeyContextNow, name, selection: true) == "order_ring")
        {
            Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        // An order's own key on the open ring gives it (the key would give it anyway; the ring closes with it).
        int index = _actions.FindIndex(a => _mode.KeyOf(a) == name);
        if (index >= 0 && !key.CtrlPressed && !key.MetaPressed)
        {
            _hover = -1;
            Point(index);
            RunPointed();
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void UpdateTexts()
    {
        if (_mode is null)
        {
            return;
        }

        string count = BuildingText.Format(this, "ui.ring.count", _mode.Selected.Count);
        string now = _mode.NowText();
        if (count != _count || now != _now)
        {
            _count = count;
            _now = now;
            QueueRedraw();
        }
    }

    // The card beside the ring: the order's picture, name and key, what it does, and why it cannot be given now (or where it leads).
    private void ShowCard(string action, RingTarget? target)
    {
        if (_mode is null)
        {
            return;
        }

        _cardIcon.Texture = IconTextures.Of(IconAtlas.OrderIcon(RingOrders.IconOf(action)));
        _cardTitle.Text = Tr(RingOrders.LabelKey(action));
        _cardKey.Key = _mode.KeyOf(action);
        _cardKey.Visible = _cardKey.Key.Length > 0;
        _cardText.Text = Tr(RingOrders.TipKey(action));
        string? why = _mode.WhyNot(action);
        _cardNote.Text = why is not null ? Tr(why) : target?.Label ?? string.Empty;
        _cardNote.ThemeTypeVariation = why is not null ? UiTheme.BadText : UiTheme.Muted;
        _cardNote.Visible = _cardNote.Text.Length > 0;
        _card.Visible = true;
        PlaceCard();
    }

    // The card right of the ring (left when the canvas ends there), level with the ring's centre; its size follows the text.
    private void PlaceCard()
    {
        _card.ResetSize();
        Vector2 size = _card.GetCombinedMinimumSize();
        float reach = RingDraw.Radius + RingDraw.MedallionSize;
        float x = _centre.X + reach;
        if (x + size.X > Size.X - Tok.SpaceS)
        {
            x = _centre.X - reach - size.X;
        }

        float y = Math.Clamp(_centre.Y - (size.Y / 2), Tok.TopBarHeight + Tok.SpaceS, Math.Max(Tok.TopBarHeight + Tok.SpaceS, Size.Y - size.Y - Tok.SpaceS));
        _card.Position = new Vector2(MathF.Round(Math.Max(Tok.SpaceS, x)), MathF.Round(y));
    }

    private void BuildCard()
    {
        _card = new PanelContainer { Name = "OrderCard", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.WindowPanel, Visible = false };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, CustomMinimumSize = new Vector2((Tok.BuildingCardWidth * 3 / 4) - (2 * Tok.SpaceXl), 0) };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _cardIcon = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _cardTitle = UiTheme.Label(string.Empty, UiTheme.Heading);
        _cardTitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _cardTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _cardKey = new KeyCap("OrderCardKey", string.Empty) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(_cardIcon);
        head.AddChild(_cardTitle);
        head.AddChild(_cardKey);
        float width = (Tok.BuildingCardWidth * 3 / 4) - (2 * Tok.SpaceXl);
        _cardText = UiTheme.Label(string.Empty);
        _cardText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _cardText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _cardText.CustomMinimumSize = new Vector2(width, 0);
        _cardNote = UiTheme.Label(string.Empty, UiTheme.Muted);
        _cardNote.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _cardNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _cardNote.CustomMinimumSize = new Vector2(width, 0);
        column.AddChild(head);
        column.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        column.AddChild(_cardText);
        column.AddChild(_cardNote);
        _card.AddChild(column);
        AddChild(_card);
    }

    // «ПКМ: по стене — на стену · по врагу — атака · по земле — идти · по башне — к башне» and «Z или держать ПКМ — кольцо · Esc снять выбор».
    private void BuildHint()
    {
        _hint = new PanelContainer { Name = "OrderHint", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.AlertPanel, Theme = UiTheme.Hud };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        var rmb = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rmb.AddChild(UiTheme.Label("ui.ring.hint.rmb_caps", UiTheme.Strong));
        rmb.AddChild(UiTheme.Label("ui.ring.hint.rmb", UiTheme.Muted));
        var keys = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        keys.AddChild(new KeyCap("RingKey", "Z") { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        keys.AddChild(UiTheme.Label("ui.ring.hint.open", UiTheme.Muted));
        keys.AddChild(new KeyCap("RingEsc", "Esc") { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        keys.AddChild(UiTheme.Label("ui.ring.hint.esc", UiTheme.Muted));
        column.AddChild(rmb);
        column.AddChild(keys);
        _hint.AddChild(column);
        AddChild(_hint);
    }

    // The hint line centred over the group panel (or over the bottom edge without one).
    private void PlaceHint()
    {
        Vector2 size = _hint.GetCombinedMinimumSize();
        _hint.Size = size;
        float bottom = Size.Y - Tok.SpaceM;
        float middle = Size.X / 2;
        if (HintAnchor is { Visible: true } anchor)
        {
            Rect2 rect = GetGlobalTransformWithCanvas().AffineInverse() * anchor.GetGlobalRect();
            bottom = rect.Position.Y - Tok.SpaceS;
            middle = rect.GetCenter().X;
        }

        _hint.Position = new Vector2(MathF.Round(Math.Clamp(middle - (size.X / 2), Tok.SpaceS, Math.Max(Tok.SpaceS, Size.X - size.X - Tok.SpaceS))), MathF.Round(bottom - size.Y));
    }
}
