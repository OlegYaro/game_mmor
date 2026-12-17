using System.Globalization;
using Core.Entities;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Assignments;

/// <summary>What is carried while a face is dragged (or held after a click): the resident and where it came from.</summary>
/// <param name="Resident">The resident.</param>
/// <param name="From">The workplace it leaves, or <see cref="EntityId.None"/>.</param>
public sealed record CarriedFace(EntityId Resident, EntityId From);

/// <summary>A drag of a face: Godot carries it as a wrapped object.</summary>
public partial class FaceDrag : RefCounted
{
    /// <summary>What is carried.</summary>
    public CarriedFace? Face { get; set; }
}

/// <summary>
/// A face of «Назначения» that can be taken: a <see cref="PortraitSlot"/> in a column of the board or a card of the free residents. A
/// drag carries the resident (its face 64 «в руке» follows the pointer); a click picks it up for click-then-place.
/// </summary>
public partial class DragFace : PortraitSlot
{
    /// <summary>A face of <paramref name="diameter"/>.</summary>
    public DragFace(int diameter, bool named)
        : base(diameter, named)
    {
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public DragFace()
        : this(Tok.IconXl, true)
    {
    }

    /// <summary>The workplace the face sits at (none in the free column).</summary>
    public EntityId Workplace { get; set; }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Empty || Resident == EntityId.None)
        {
            return default;
        }

        var preview = new PortraitSlot(Tok.IconXl + Tok.SpaceL, named: false) { Modulate = Colors.White with { A = 0.9f } };
        preview.Show(PortraitId, string.Empty, -1, chosen: true);
        SetDragPreview(preview);
        return new FaceDrag { Face = new CarriedFace(Resident, Workplace) };
    }

    /// <summary>The portrait id shown (set by the owner with the face).</summary>
    public string? PortraitId { get; set; }
}

/// <summary>
/// One workplace on the board of «Назначения» (FINAL-SPEC §5.6: 126 wide): its medal (the building's icon in a ring), its name, its
/// state in two short lines (green tick when it works, red when it stands), the portrait slots of its crew (skill in a circle) and empty
/// places «+», and at the foot its recipe and progress. A click chooses the place; a face dropped on it is placed there.
/// </summary>
public partial class WorkColumn : PanelContainer
{
    private readonly TextureRect _medal;
    private readonly Label _name;
    private readonly Label _state;
    private readonly GridContainer _faces;
    private readonly Label _foot;
    private readonly Bar _bar;
    private readonly Label _percent;
    private readonly List<DragFace> _slots = [];
    private readonly KitButton _pin;
    private bool _chosen;
    private bool _alert;
    private bool _target;

    /// <summary>A column of the board's width.</summary>
    public WorkColumn()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.InsetPanel;
        CustomMinimumSize = new Vector2((Tok.CardWidth * 3 / 4) + Tok.SpaceXl, 0);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        _medal = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };

        // Step 3a, wave 3а.6 (UX-09): the medal in the middle, the pin of the crew at the right (a workshop only).
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.ButtonCompactHeight, 0) });
        _medal.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(_medal);
        _pin = new KitButton("ColumnPin", ButtonKind.Ghost, string.Empty, BuildIcons.State("lock"))
        {
            ToggleMode = true,
            ExpandIcon = true,
            CustomMinimumSize = new Vector2(Tok.ButtonCompactHeight, Tok.ButtonCompactHeight),
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            Visible = false,
        };
        _pin.Pressed += () => PinPressed?.Invoke(this);
        top.AddChild(_pin);
        column.AddChild(top);
        _name = Line(UiTheme.Strong);
        _name.ClipText = true;
        column.AddChild(_name);
        _state = Line(UiTheme.Muted);
        _state.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_state);
        column.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill });
        _faces = new GridContainer { MouseFilter = MouseFilterEnum.Ignore, Columns = 2, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        column.AddChild(_faces);
        column.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill });
        _foot = Line(UiTheme.Small);
        _foot.ClipText = true;
        column.AddChild(_foot);
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _bar = new Bar("ColumnProgress", BarKind.Good) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        _percent = Line(UiTheme.Strong);
        _percent.HorizontalAlignment = HorizontalAlignment.Right;
        bar.AddChild(_bar);
        bar.AddChild(_percent);
        column.AddChild(bar);
    }

    /// <summary>The workplace shown.</summary>
    public EntityId Building { get; private set; }

    /// <summary>The building's name as shown.</summary>
    public string NameText => _name.Text;

    /// <summary>The state lines as shown.</summary>
    public string StateText => _state.Text;

    /// <summary>The faces and empty places shown.</summary>
    public IReadOnlyList<DragFace> Slots => [.. _slots.Where(s => s.Visible)];

    /// <summary>A click chose the column (or one of its empty places).</summary>
    public event Action<WorkColumn>? Chosen;

    /// <summary>A face was clicked (to pick it up).</summary>
    public event Action<DragFace>? FacePressed;

    /// <summary>A face was dropped on the column.</summary>
    public event Action<WorkColumn, CarriedFace>? Dropped;

    /// <summary>The pin of the crew was pressed (step 3a, wave 3а.6, UX-09).</summary>
    public event Action<WorkColumn>? PinPressed;

    /// <summary>The pin of the crew (shown for a workshop only).</summary>
    public KitButton Pin => _pin;

    /// <summary>Shows the pin: <paramref name="visible"/> for a workshop, <paramref name="pinned"/> by the player.</summary>
    public void ShowPin(bool visible, bool pinned, bool stewardActive)
    {
        _pin.Visible = visible;
        _pin.SetPressedNoSignal(pinned);
        _pin.Modulate = pinned ? Colors.White : UiTheme.LockedTint;
        _pin.TooltipText = StewardText.PinTipKey(pinned, stewardActive, building: true);
    }

    /// <summary>Shows a workplace.</summary>
    public void Show(EntityId building, Texture2D? icon, string name, string state, StatusKind kind, string foot, int permille, string percent, bool chosen)
    {
        Building = building;
        _medal.Texture = icon;
        Set(_name, name);
        Set(_state, state);
        _state.ThemeTypeVariation = kind switch
        {
            StatusKind.Bad => UiTheme.BadText,
            StatusKind.Warn => UiTheme.WarnText,
            StatusKind.Good => UiTheme.GoodText,
            _ => UiTheme.Muted,
        };
        Set(_foot, foot);
        _bar.Visible = permille >= 0;
        _bar.Set(Math.Max(0, permille), 1000);
        Set(_percent, percent);
        bool alert = kind == StatusKind.Bad;
        if (_chosen != chosen || _alert != alert)
        {
            (_chosen, _alert) = (chosen, alert);
            QueueRedraw();
        }
    }

    /// <summary>Slot <paramref name="index"/> (made on first use); the rest are hidden by <see cref="HideFrom"/>.</summary>
    public DragFace Slot(int index)
    {
        while (_slots.Count <= index)
        {
            var slot = new DragFace(Tok.IconXl, named: true) { Name = "Face" + _slots.Count.ToString(CultureInfo.InvariantCulture) };
            slot.Pressed += () =>
            {
                if (slot.Empty)
                {
                    Chosen?.Invoke(this);
                }
                else
                {
                    FacePressed?.Invoke(slot);
                }
            };
            _slots.Add(slot);
            _faces.AddChild(slot);
        }

        _slots[index].Visible = true;
        _slots[index].Workplace = Building;
        return _slots[index];
    }

    /// <summary>Hides the slots from <paramref name="index"/> on; one face stands alone, more two by two.</summary>
    public void HideFrom(int index)
    {
        _faces.Columns = index > 1 ? 2 : 1;
        for (int i = index; i < _slots.Count; i++)
        {
            _slots[i].Visible = false;
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            Chosen?.Invoke(this);
            AcceptEvent();
        }
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        bool can = data.Obj is FaceDrag { Face: not null };
        if (can != _target)
        {
            _target = can;
            QueueRedraw();
        }

        return can;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        _target = false;
        QueueRedraw();
        if (data.Obj is FaceDrag { Face: { } face })
        {
            Dropped?.Invoke(this, face);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationDragEnd && _target)
        {
            _target = false;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        if (_alert)
        {
            DrawRect(new Rect2(0, 0, Size.X, Tok.SpaceXs - 1), Tok.StateBad);
            HudDraw.Round(this, box, Tok.StateBad with { A = 0.06f }, 3);
        }

        if (_chosen || _target)
        {
            HudDraw.Round(this, box, Tok.AccentGold with { A = 0.10f }, 3);
            HudDraw.Ring(this, box, _target ? Tok.AccentGoldLight : Tok.AccentGold, 3, _target ? 2f : 1.5f);
            DrawRect(new Rect2(Size.X * .2f, 0, Size.X * .6f, Tok.SpaceXs - 1), Tok.AccentGold);
        }
    }

    private static Label Line(string variation)
    {
        Label label = UiTheme.Label(string.Empty, variation, HorizontalAlignment.Center);
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        label.MouseFilter = MouseFilterEnum.Ignore;
        return label;
    }

    private static void Set(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }
}

/// <summary>
/// A card of a free resident in the right column of «Назначения» (56 high): the face, the name, «Разнорабочий · навык 1 · 4 кл.». A
/// click places it on the chosen place (or picks it up), a drag carries it.
/// </summary>
public partial class FaceCard : Button
{
    private readonly DragFace _face;
    private readonly Label _name;
    private readonly Label _sub;

    /// <summary>A card of the column's width.</summary>
    public FaceCard()
    {
        FocusMode = FocusModeEnum.None;
        ThemeTypeVariation = UiTheme.CardButton;
        CustomMinimumSize = new Vector2(Tok.CardWidth, Tok.IconL + Tok.SpaceS);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(row);
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = Tok.SpaceXs;
        _face = new DragFace(Tok.IconL, named: false) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(_face);
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name = UiTheme.Label(string.Empty, UiTheme.Strong);
        _name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _name.ClipText = true;
        _sub = UiTheme.Label(string.Empty, UiTheme.Muted);
        _sub.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _sub.ClipText = true;
        words.AddChild(_name);
        words.AddChild(_sub);
        row.AddChild(words);
    }

    /// <summary>The resident shown.</summary>
    public EntityId Resident { get; private set; }

    /// <summary>The name as shown.</summary>
    public string NameText => _name.Text;

    /// <summary>Shows a resident.</summary>
    public void Show(EntityId resident, string? portrait, string name, string sub, bool held, bool hurt)
    {
        Resident = resident;
        _face.Resident = resident;
        _face.PortraitId = portrait;
        _face.Workplace = EntityId.None;
        _face.Show(portrait, string.Empty, -1, held, hurt);
        if (_name.Text != name)
        {
            _name.Text = name;
        }

        if (_sub.Text != sub)
        {
            _sub.Text = sub;
        }

        _sub.ThemeTypeVariation = hurt ? UiTheme.BadText : UiTheme.Muted;
        Modulate = held ? Colors.White with { A = 0.55f } : Colors.White;
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Resident == EntityId.None)
        {
            return default;
        }

        var preview = new PortraitSlot(Tok.IconXl + Tok.SpaceL, named: false);
        preview.Show(_face.PortraitId, string.Empty, -1, chosen: true);
        SetDragPreview(preview);
        return new FaceDrag { Face = new CarriedFace(Resident, EntityId.None) };
    }
}
