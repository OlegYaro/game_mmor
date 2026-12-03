using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>How a slot answers the price under the pointer (<see cref="CostHighlight"/>).</summary>
public enum SlotNeed
{
    /// <summary>The price asks nothing of this slot.</summary>
    None = 0,

    /// <summary>The price asks for some of it and there is enough.</summary>
    Enough = 1,

    /// <summary>The price asks for more than there is.</summary>
    Lack = 2,
}

/// <summary>Which way a slot's daily change goes (its colour).</summary>
public enum SlotTrend
{
    /// <summary>Rising (good).</summary>
    Up = 0,

    /// <summary>Falling (bad).</summary>
    Down = 1,

    /// <summary>A neutral note («2 без дома», «82 %»).</summary>
    Muted = 2,
}

/// <summary>
/// One slot of the top bar (UI v2 wave 3, FINAL-SPEC §5.1), drawn in code: the group's icon 32 (the 16 px sprite ×2) flush left,
/// the value in the number type, a small «/28», the daily change («+18» green, «−2» red), a muted extra («· 9 дн.», «2 без
/// дома») or the storages' mini bar 24 × 4 with «82 %»; the pointer's hover fill, the open slot's tint and ring, the amber attention
/// diamond in the top right corner, and while a price is shown the «enough» tint or the «not enough» hatching with the tag hanging
/// under the bar («✓ 25», «✕ 8 из 15»). The slot only shows what <see cref="ResourceBar"/> sets.
/// </summary>
public partial class ResourceSlot : Control
{
    private string _value = string.Empty;
    private string _small = string.Empty;
    private string _delta = string.Empty;
    private string _extra = string.Empty;
    private string _tag = string.Empty;
    private SlotTrend _trend = SlotTrend.Muted;
    private SlotNeed _need;
    private float _fill = -1;
    private bool _attention;
    private bool _faded;
    private bool _compact;
    private bool _open;
    private bool _hover;

    /// <summary>A slot of <paramref name="id"/> (a group of <c>ItemUiGroups</c>, <c>residents</c> or <c>storage</c>).</summary>
    public ResourceSlot(string id)
    {
        Id = id;
        Name = id;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public ResourceSlot()
        : this("food")
    {
    }

    /// <summary>The slot's id.</summary>
    public string Id { get; }

    /// <summary>The main number with its small part («30/28»; smoke tests read it).</summary>
    public string ValueText => _value + _small;

    /// <summary>The daily change as shown (empty when none).</summary>
    public string DeltaText => _delta;

    /// <summary>The muted extra as shown («· 9 дн.», «2 без дома», «82 %»).</summary>
    public string ExtraText => _extra;

    /// <summary>The tag hanging under the bar while a price is shown («25», «8 из 15»), or empty.</summary>
    public string TagText => _need == SlotNeed.None ? string.Empty : _tag;

    /// <summary>How the slot answers the price under the pointer.</summary>
    public SlotNeed Need => _need;

    /// <summary>True while the amber diamond shows.</summary>
    public bool Attention => _attention;

    /// <summary>True while the pointer is on the slot.</summary>
    public bool Hovered => _hover;

    /// <summary>The full text of what the slot means (the card shows it; smoke tests read it).</summary>
    public string Tip { get; set; } = string.Empty;

    /// <summary>The icon drawn (an icon atlas id).</summary>
    public string? Icon { get; set; }

    /// <summary>Raised when the pointer enters (true) or leaves (false).</summary>
    public event Action<bool>? HoverChanged;

    /// <summary>Sets the texts; a change lays the bar out again.</summary>
    public void SetTexts(string value, string small, string delta, SlotTrend trend, string extra)
    {
        if (value == _value && small == _small && delta == _delta && trend == _trend && extra == _extra)
        {
            return;
        }

        (_value, _small, _delta, _trend, _extra) = (value, small, delta, trend, extra);
        UpdateMinimumSize();
        QueueRedraw();
    }

    /// <summary>The storages' fill 0..1 for the mini bar (negative: no bar).</summary>
    public float Fill
    {
        get => _fill;
        set
        {
            if (!Mathf.IsEqualApprox(_fill, value))
            {
                bool layout = (_fill < 0) != (value < 0);
                _fill = value;
                if (layout)
                {
                    UpdateMinimumSize();
                }

                QueueRedraw();
            }
        }
    }

    /// <summary>The amber attention diamond.</summary>
    public bool Attentive
    {
        get => _attention;
        set => Redraw(ref _attention, value);
    }

    /// <summary>Drawn faded (the settlement never had anything of this group).</summary>
    public bool Faded
    {
        get => _faded;
        set => Redraw(ref _faded, value);
    }

    /// <summary>The narrow bar: the change and the extra hide (the card still has them).</summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            if (_compact != value)
            {
                _compact = value;
                UpdateMinimumSize();
                QueueRedraw();
            }
        }
    }

    /// <summary>The slot whose card is open (tint and ring).</summary>
    public bool Open
    {
        get => _open;
        set => Redraw(ref _open, value);
    }

    /// <summary>Shows the price's answer for this slot with the tag's text.</summary>
    public void SetNeed(SlotNeed need, string tag)
    {
        if (need == _need && tag == _tag)
        {
            return;
        }

        _need = need;
        _tag = tag;
        QueueRedraw();
    }

    /// <summary>The width the change and the extra add (what <see cref="Compact"/> saves).</summary>
    public float TrendWidth
    {
        get
        {
            Font? caption = UiTheme.FontOf(Tok.Caption);
            float width = 0;
            if (_delta.Length > 0)
            {
                width += Gap + HudDraw.Width(caption, Tok.Caption.Size, _delta);
            }

            if (_extra.Length > 0)
            {
                width += Gap + HudDraw.Width(caption, Tok.Caption.Size, _extra);
            }

            return width;
        }
    }

    // The gap between the parts (FINAL-SPEC: 4).
    private static int Gap => Tok.SpaceXs;

    public override Vector2 _GetMinimumSize()
    {
        Font? number = UiTheme.FontOf(Tok.Strong);
        Font? caption = UiTheme.FontOf(Tok.Caption);
        float width = Tok.IconM + Gap + HudDraw.Width(number, Tok.Strong.Size, _value) + HudDraw.Width(caption, Tok.Caption.Size, _small);
        if (_fill >= 0)
        {
            width += Gap + BarWidth;
        }

        if (!_compact)
        {
            width += TrendWidth;
        }

        return new Vector2(MathF.Ceiling(width + Tok.SpaceS), Tok.SlotHeight);
    }

    private static float BarWidth => Tok.SpaceXl;

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        float radius = Tok.Grid - 1;
        DrawBack(box, radius);
        Color white = _faded ? Colors.White with { A = 0.4f } : Colors.White;
        IconAtlas.Draw(this, Icon, new Rect2(0, (Size.Y - Tok.IconM) / 2, Tok.IconM, Tok.IconM), white);

        Font? number = UiTheme.FontOf(Tok.Strong);
        Font? caption = UiTheme.FontOf(Tok.Caption);
        float middle = Size.Y / 2;
        float x = Tok.IconM + Gap;
        x += HudDraw.Text(this, number, Tok.Strong.Size, _value, x, middle, _faded ? HudDraw.Hud.Muted : HudDraw.Hud.Text);
        x += HudDraw.Text(this, caption, Tok.Caption.Size, _small, x, middle + 1, HudDraw.Hud.Muted);
        if (_fill >= 0)
        {
            x += Gap;
            var well = new Rect2(x, middle - 2, BarWidth, Tok.SpaceXs);
            HudDraw.Round(this, well, HudDraw.Hud.Well, 2);
            HudDraw.Ring(this, well, HudDraw.Hud.Line, 2);
            HudDraw.Round(this, well with { Size = new Vector2(BarWidth * Math.Clamp(_fill, 0, 1), Tok.SpaceXs) }, _trend == SlotTrend.Down ? HudDraw.Hud.Bad : HudDraw.Hud.Warn, 2);
            x += BarWidth;
        }

        if (!_compact)
        {
            if (_delta.Length > 0)
            {
                x += Gap;
                Color tint = _trend switch
                {
                    SlotTrend.Up => HudDraw.Hud.Good,
                    SlotTrend.Down => HudDraw.Hud.Bad,
                    _ => HudDraw.Hud.Muted,
                };
                x += HudDraw.Text(this, caption, Tok.Caption.Size, _delta, x, middle + 1, _fill >= 0 ? HudDraw.Hud.Muted : tint);
            }

            if (_extra.Length > 0)
            {
                x += Gap;
                HudDraw.Text(this, caption, Tok.Caption.Size, _extra, x, middle + 1, HudDraw.Hud.Muted);
            }
        }

        if (_attention && _need == SlotNeed.None)
        {
            // The amber diamond 5 × 5 in the top right corner (2 and 4 from the edges).
            HudDraw.Diamond(this, new Vector2(Size.X - 2 - 2.5f, 4 + 2.5f), 3.5f, HudDraw.Hud.Warn);
        }

        if (_need != SlotNeed.None && _tag.Length > 0)
        {
            DrawTag(caption);
        }
    }

    // Hover, open, «enough» and «not enough» fills with their rings.
    private void DrawBack(Rect2 box, float radius)
    {
        switch (_need)
        {
            case SlotNeed.Enough:
                HudDraw.Round(this, box, HudDraw.Hud.AccentTint, radius);
                HudDraw.Ring(this, box, HudDraw.Hud.Accent, radius);
                return;
            case SlotNeed.Lack:
                bool parchment = UiTheme.Style == UiStyleId.Parchment;
                HudDraw.Hatch(this, box, HudDraw.Hud.Bad with { A = 0.28f }, HudDraw.Hud.Bad with { A = 0.06f }, radius, Tok.Grid - 1, rising: parchment);
                HudDraw.Ring(this, box, HudDraw.Hud.Bad, radius);
                return;
        }

        if (_open)
        {
            HudDraw.Round(this, box, HudDraw.Hud.AccentTint, radius);
            HudDraw.Ring(this, box, HudDraw.Hud.Accent, radius);
        }
        else if (_hover)
        {
            HudDraw.Round(this, box, HudDraw.Hud.Hover, radius);
        }
    }

    // The tag under the bar: 24 high, its top at 38 of the bar (the slot sits 4 under the bar's top), an arrow 7 × 7 up to the slot.
    private void DrawTag(Font? caption)
    {
        if (caption is null)
        {
            return;
        }

        int size = Tok.Caption.Size;
        bool lack = _need == SlotNeed.Lack;
        bool parchment = UiTheme.Style == UiStyleId.Parchment;
        float mark = Tok.SpaceS + 1;
        float width = Tok.SpaceS + mark + Gap + HudDraw.Width(caption, size, _tag) + Tok.SpaceS;
        float top = Tok.TopBarHeight - 2 - ((Tok.TopBarHeight - Size.Y) / 2);
        var box = new Rect2(MathF.Round((Size.X - width) / 2), top, MathF.Ceiling(width), Tok.SpaceXl);
        Color line = lack ? HudDraw.Hud.Bad : HudDraw.Hud.Accent;
        Color ink;
        Vector2 tip = new(box.Position.X + (box.Size.X / 2), box.Position.Y);
        Color arrow;
        if (lack)
        {
            Color back = parchment ? HudDraw.Hud.Badge.Darkened(0.2f) : HudDraw.Hud.Bg.Lerp(HudDraw.Hud.Bad, 0.22f) with { A = 1f };
            arrow = back;
            HudDraw.Diamond(this, tip, 4.5f, line);
            if (parchment)
            {
                HudDraw.Hatch(this, box, HudDraw.Hud.Badge.Darkened(0.32f), back, 3, Tok.Grid - 1, rising: true);
            }
            else
            {
                HudDraw.Round(this, box, back, 3);
            }

            ink = parchment ? HudDraw.Hud.BadgeText : Colors.White;
        }
        else
        {
            HudDraw.Diamond(this, tip, 4.5f, line);
            if (parchment)
            {
                HudDraw.Gradient(this, box, HudDraw.Hud.AccentLight, HudDraw.Hud.Accent, 3);
                arrow = HudDraw.Hud.AccentLight;
                ink = HudDraw.Hud.AccentInk;
            }
            else
            {
                Color back = HudDraw.Hud.Bg.Lerp(HudDraw.Hud.Accent, 0.12f) with { A = 1f };
                HudDraw.Round(this, box, back, 3);
                arrow = back;
                ink = HudDraw.Hud.AccentLight;
            }
        }

        HudDraw.Diamond(this, tip + new Vector2(0, 1.5f), 3.5f, arrow);
        HudDraw.Ring(this, box, line, 3);
        float middle = box.Position.Y + (box.Size.Y / 2);
        float x = box.Position.X + Tok.SpaceS;
        Vector2 c = new(x + (mark / 2), middle);
        float h = mark / 2;
        if (lack)
        {
            DrawLine(c + new Vector2(-h + 1, -h + 1), c + new Vector2(h - 1, h - 1), ink, 2f, antialiased: true);
            DrawLine(c + new Vector2(-h + 1, h - 1), c + new Vector2(h - 1, -h + 1), ink, 2f, antialiased: true);
        }
        else
        {
            DrawPolyline([c + new Vector2(-h + 0.5f, 0), c + new Vector2(-1.5f, h - 1.5f), c + new Vector2(h, -h + 1.5f)], ink, 2f, antialiased: true);
        }

        HudDraw.Text(this, caption, size, _tag, x + mark + Gap, middle, ink);
    }

    private void SetHover(bool hover)
    {
        _hover = hover;
        QueueRedraw();
        HoverChanged?.Invoke(hover);
    }

    private void Redraw(ref bool field, bool value)
    {
        if (field != value)
        {
            field = value;
            QueueRedraw();
        }
    }
}
