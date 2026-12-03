using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The build ring (UI v2 wave 6, CONTROLS §4.5 B, FINAL-SPEC §1 «Меню стройки: полка / кольцо», scheme B B02): B opens the seven
/// categories of the shelf as medallions around the cursor; pointing at a category (or its digit) spreads its buildings on an arc
/// beyond it, the speed of the mouse first; pointing at a building shows the shelf's hover card beside the ring and lights its price in
/// the top bar; a click chooses it (the build mode puts the ghost on the map, as from the shelf). Esc, B, the right button or a click
/// in the middle close it. It reads and chooses through the <see cref="BuildMenu"/> (the same entries and refusals), and draws in code
/// from the HUD tokens (<see cref="RingDraw"/>).
/// </summary>
public partial class BuildRing : Control
{
    private readonly List<(float X, float Y)> _arc = [];
    private readonly List<string> _arcIds = [];
    private BuildMenu? _menu;
    private BuildTipCard _card = null!;
    private Vector2 _centre;
    private int _category = -1;
    private int _hoverCategory = -1;
    private int _hoverBuilding = -1;

    /// <summary>True while the ring is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The category whose arc is spread, or -1.</summary>
    public int OpenCategory => _category;

    /// <summary>The building ids on the spread arc.</summary>
    public IReadOnlyList<string> ArcIds => _arcIds;

    /// <summary>The building pointed at on the arc, or null.</summary>
    public string? PointedBuilding => _hoverBuilding >= 0 && _hoverBuilding < _arcIds.Count ? _arcIds[_hoverBuilding] : null;

    /// <summary>The hover card beside the ring.</summary>
    public BuildTipCard Card => _card;

    /// <summary>The centre of the ring in the ring's coordinates.</summary>
    public Vector2 Centre => _centre;

    /// <summary>Raised when the ring opened or closed.</summary>
    public event Action<bool>? OpenChanged;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        TextureFilter = TextureFilterEnum.Nearest;
        _card = new BuildTipCard { Name = "HoverCard" };
        AddChild(_card);
    }

    /// <summary>Connects the ring to the shelf whose entries it shows and through which it chooses.</summary>
    public void Bind(BuildMenu menu) => _menu = menu;

    /// <summary>Opens the ring around the viewport point <paramref name="pointer"/> (moved in so it fits the canvas), or closes it when open.</summary>
    public void Toggle(Vector2 pointer)
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open(pointer);
        }
    }

    /// <summary>Opens the ring around the viewport point <paramref name="pointer"/>.</summary>
    public void Open(Vector2 pointer)
    {
        if (_menu is null)
        {
            return;
        }

        _menu.Refresh();
        Vector2 local = GetGlobalTransformWithCanvas().AffineInverse() * pointer;
        float reach = RingDraw.Radius + (RingDraw.MedallionSize * 2) + Tok.SpaceXl;
        (float x, float y) = RingMath.FitCentre(local.X, local.Y, Size.X, Size.Y, reach);
        _centre = new Vector2(x, y);
        _category = -1;
        _hoverCategory = -1;
        _hoverBuilding = -1;
        _arc.Clear();
        _arcIds.Clear();
        IsOpen = true;
        Visible = true;
        _card.HideCard();
        QueueRedraw();
        OpenChanged?.Invoke(true);
    }

    /// <summary>Closes the ring.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        Visible = false;
        _card.HideCard();
        _menu?.Hover(null);
        OpenChanged?.Invoke(false);
    }

    /// <summary>Spreads the arc of category <paramref name="index"/> (as pointing at it does).</summary>
    public void ShowCategory(int index)
    {
        if (_menu is null || index < 0 || index >= _menu.Categories.Count)
        {
            return;
        }

        if (_category != index)
        {
            _category = index;
            _hoverBuilding = -1;
            _card.HideCard();
            _menu.Hover(null);
            LayArc();
        }

        QueueRedraw();
    }

    /// <summary>Points at building <paramref name="index"/> of the arc: its hover card and its price (smoke tests and shots call it).</summary>
    public void PointBuilding(int index)
    {
        if (_menu is null || index == _hoverBuilding)
        {
            return;
        }

        _hoverBuilding = index >= 0 && index < _arcIds.Count ? index : -1;
        if (_hoverBuilding < 0)
        {
            _card.HideCard();
            _menu.Hover(null);
        }
        else
        {
            string id = _arcIds[_hoverBuilding];
            _menu.FillCard(_card, id);
            _menu.Hover(id);
            PlaceCard();
        }

        QueueRedraw();
    }

    /// <summary>Chooses the building pointed at (a locked one is refused); true when the build mode starts.</summary>
    public bool ChoosePointed()
    {
        if (_menu is null || PointedBuilding is not { } id || !_menu.Choose(id))
        {
            return false;
        }

        Close();
        return true;
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsOpen || _menu is null)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseMotion motion:
                Point(GetGlobalTransformWithCanvas().AffineInverse() * motion.Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                Point(GetGlobalTransformWithCanvas().AffineInverse() * click.Position);
                if (!ChoosePointed() && _hoverCategory >= 0)
                {
                    ShowCategory(_hoverCategory);
                }
                else if (_hoverCategory < 0 && _hoverBuilding < 0)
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
        if (!IsOpen || _menu is null)
        {
            return;
        }

        int count = _menu.Categories.Count;
        float medallion = RingDraw.MedallionSize / 2f;
        if (_hoverCategory >= 0 || _category >= 0)
        {
            int lit = _hoverCategory >= 0 ? _hoverCategory : _category;
            RingDraw.Sector(this, _centre, RingMath.SlotAngle(lit, count), MathF.PI / count, RingDraw.CentreSize / 2f, RingDraw.Radius + medallion + Tok.SpaceS);
        }

        string centreTitle = _category >= 0 ? Tr("ui.build.tab." + _menu.Categories[_category]) : Tr("ui.build.ring.title");
        RingDraw.Hub(this, _centre, RingDraw.CentreSize / 2f - Tok.SpaceL, centreTitle, Tr("ui.build.ring.hint"), string.Empty);
        for (int i = 0; i < count; i++)
        {
            (float x, float y) = RingMath.At(RingMath.SlotAngle(i, count), RingDraw.Radius);
            Vector2 at = _centre + new Vector2(x, y);
            bool lit = i == _hoverCategory || i == _category;
            RingDraw.Medallion(this, at, medallion, BuildIcons.Icon(_menu.IconOf(_menu.Categories[i]), Tok.IconL), lit, true);
            if (lit)
            {
                RingDraw.Caption(this, at + new Vector2(0, medallion + Tok.SpaceXs), Tr("ui.build.tab." + _menu.Categories[i]),
                    (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), true, true);
            }
        }

        float small = medallion - Tok.SpaceXs;
        for (int i = 0; i < _arc.Count; i++)
        {
            Vector2 at = _centre + new Vector2(_arc[i].X, _arc[i].Y);
            string id = _arcIds[i];
            bool locked = _menu.IsLocked(id);
            bool lit = i == _hoverBuilding;
            RingDraw.Medallion(this, at, small, BuildingArt.Frame(id), lit && !locked, !locked, !locked && _menu.ReasonOf(id).Length > 0);
        }

        // The pointed building's name last, over its neighbours.
        if (_hoverBuilding >= 0 && _hoverBuilding < _arc.Count)
        {
            string id = _arcIds[_hoverBuilding];
            bool locked = _menu.IsLocked(id);
            Vector2 at = _centre + new Vector2(_arc[_hoverBuilding].X, _arc[_hoverBuilding].Y);
            RingDraw.Caption(this, at + new Vector2(0, small + Tok.SpaceXs), Tr(BuildingText.NameKey(id)), string.Empty, !locked, !locked);
        }
    }

    // The buildings of the spread category on an arc beyond its medallion, spaced so the medallions never touch.
    private void LayArc()
    {
        _arc.Clear();
        _arcIds.Clear();
        if (_menu is null || _category < 0)
        {
            return;
        }

        _arcIds.AddRange(_menu.IdsOf(_menu.Categories[_category]));
        float radius = RingDraw.Radius + RingDraw.MedallionSize + Tok.SpaceM;
        float[] angles = RingMath.ArcAngles(RingMath.SlotAngle(_category, _menu.Categories.Count), _arcIds.Count, radius, RingDraw.MedallionSize);
        foreach (float angle in angles)
        {
            _arc.Add(RingMath.At(angle, radius));
        }
    }

    // What the pointer at a local point points at: a building of the arc first, else a category (by its angle within the ring).
    private void Point(Vector2 local)
    {
        if (_menu is null)
        {
            return;
        }

        Vector2 d = local - _centre;
        int building = RingMath.DiscAt(d.X, d.Y, _arc, (RingDraw.MedallionSize / 2f) + Tok.SpaceXs);
        if (building >= 0)
        {
            _hoverCategory = -1;
            PointBuilding(building);
            return;
        }

        PointBuilding(-1);
        int category = RingMath.SlotAt(d.X, d.Y, _menu.Categories.Count, RingDraw.CentreSize / 2f - Tok.SpaceL, RingDraw.Radius + (RingDraw.MedallionSize / 2f) + Tok.SpaceS);
        if (category != _hoverCategory)
        {
            _hoverCategory = category;
            if (category >= 0)
            {
                // The speed of the mouse first: pointing at a category spreads it.
                ShowCategory(category);
            }

            QueueRedraw();
        }
    }

    private void OnKey(InputEventKey key)
    {
        if (_menu is null)
        {
            return;
        }

        if (key.Keycode == Key.Escape || key.PhysicalKeycode == Key.B)
        {
            Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.PhysicalKeycode >= Key.Key1 && key.PhysicalKeycode <= Key.Key9 && !key.CtrlPressed && !key.MetaPressed && !key.ShiftPressed)
        {
            int index = (int)(key.PhysicalKeycode - Key.Key1);
            if (index < _menu.Categories.Count)
            {
                ShowCategory(index);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public override void _Process(double delta)
    {
        if (IsOpen && _card.Visible)
        {
            PlaceCard();
        }
    }

    // The hover card beside the ring, on the side away from the spread arc (or the other one when the canvas ends there); level with
    // the ring's centre.
    private void PlaceCard()
    {
        _card.ResetSize();
        Vector2 size = _card.GetCombinedMinimumSize();
        _card.Size = size;
        float reach = RingDraw.Radius + (RingDraw.MedallionSize * 2) + Tok.SpaceL;
        bool arcRight = _category >= 0 && _menu is not null && MathF.Cos(RingMath.SlotAngle(_category, _menu.Categories.Count)) > 0.1f;
        float right = _centre.X + reach;
        float left = _centre.X - reach - size.X;
        float x = arcRight ? (left >= Tok.SpaceS ? left : right) : (right + size.X <= Size.X - Tok.SpaceS ? right : left);

        float y = Math.Clamp(_centre.Y - (size.Y / 2), Tok.TopBarHeight + Tok.SpaceS, Math.Max(Tok.TopBarHeight + Tok.SpaceS, Size.Y - size.Y - Tok.SpaceS));
        _card.Position = new Vector2(MathF.Round(Math.Max(Tok.SpaceS, x)), MathF.Round(y));
    }
}
