using Core.Content;
using Core.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The plate at the cursor while a building's ghost stands on the map (UI v2 wave 6, CONTROLS §4.5 A, mockup 03_build): the building's
/// icon and name with its price as chips (what the stores hold against the price: the warm tick or the red hatching), under them why Core
/// refuses the spot in red («Нельзя: место занято») or what a click does, and the keys of the mode («R повернуть», «Shift ещё одну»,
/// «ПКМ отмена»). It never takes the mouse; the build mode fills and moves it every time the ghost moves.
/// </summary>
public partial class GhostPlate : PanelContainer
{
    private TextureRect _icon = null!;
    private Label _name = null!;
    private HBoxContainer _costs = null!;
    private TextureRect _mark = null!;
    private Label _line = null!;
    private HBoxContainer _keys = null!;
    private string _keysShown = string.Empty;

    /// <summary>The line under the name as shown (the reason or the hint).</summary>
    public string LineText => _line.Text;

    /// <summary>True while the line is a refusal.</summary>
    public bool Refused { get; private set; }

    /// <summary>The keys shown («R|Shift|ПКМ»).</summary>
    public string KeysText => _keysShown;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.AlertPanel;
        Visible = false;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _icon = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _name = UiTheme.Label(string.Empty, UiTheme.Strong);
        _name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _costs = new HBoxContainer { Name = "Costs", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        head.AddChild(_icon);
        head.AddChild(_name);
        head.AddChild(_costs);
        column.AddChild(head);
        var reason = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _mark = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        _line = UiTheme.Label(string.Empty);
        _line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _line.CustomMinimumSize = new Vector2(Tok.TooltipWidth - Tok.IconXl, 0);
        reason.AddChild(_mark);
        reason.AddChild(_line);
        column.AddChild(reason);
        _keys = new HBoxContainer { Name = "Keys", MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_keys);
    }

    /// <summary>True while the plate says the site will wait (step 3a: a blueprint or trees to clear first; the clock mark).</summary>
    public bool Waits { get; private set; }

    /// <summary>
    /// Shows the plate of <paramref name="def"/> (or a building moved, <paramref name="moving"/>): <paramref name="line"/> under the name,
    /// red when <paramref name="refused"/>, with the clock instead of the tick when the site will wait (<paramref name="waits"/>, step 3a);
    /// the keys of the mode; the price is <paramref name="cost"/> (step 3a, A1-26: a house in the posad costs less at this spot, a house
    /// moved out of it pays the rest), else the data's level-1 price, left out for a move.
    /// </summary>
    public void ShowFor(Simulation sim, BuildingDef def, string line, bool refused, bool moving, bool dragging, bool waits = false,
        IReadOnlyList<ItemAmountDef>? cost = null)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        _icon.Texture = WorkshopUi.BuildingIcon(def.Id);
        _name.Text = Tr(BuildingText.NameKey(def.Id));
        ShowCosts(sim, cost ?? (moving ? [] : def.Levels[0].Cost));
        Refused = refused;
        Waits = waits && !refused;
        _line.Text = line;
        _line.ThemeTypeVariation = refused ? UiTheme.BadText : UiTheme.Muted;
        _mark.Texture = BuildIcons.State(refused ? "alert" : Waits ? "clock" : "check");
        ShowKeys(def.Rotatable, moving, dragging);
        Visible = true;
        ResetSize();
    }

    /// <summary>
    /// Step 3a (A1-16): the plate of the clearing tool («Расчистить участок»): <paramref name="line"/> (how many trees and rocks the area
    /// marks) under the tool's name, red when <paramref name="refused"/>; no price; the keys of the tool.
    /// </summary>
    public void ShowClear(string line, bool refused, bool dragging)
    {
        _icon.Texture = BuildIcons.Icon("job_chop");
        _name.Text = Tr("ui.build.clear");
        ShowCosts(null, []);
        Refused = refused;
        Waits = false;
        _line.Text = line;
        _line.ThemeTypeVariation = refused ? UiTheme.BadText : UiTheme.Muted;
        _mark.Texture = BuildIcons.State(refused ? "alert" : "check");
        ShowKeys(false, moving: true, dragging, clearing: true);
        Visible = true;
        ResetSize();
    }

    /// <summary>
    /// Step 3a (A1-18, A1-19): the plate of the road tool: the class (or «Убрать дорогу») as the name, <paramref name="cost"/> as the price
    /// (the whole line's while dragging, a tile's before), <paramref name="line"/> under it, red when <paramref name="refused"/>; the keys
    /// of the tool (R: another class).
    /// </summary>
    public void ShowRoad(Simulation sim, string nameKey, string icon, IReadOnlyList<ItemAmountDef> cost, string line, bool refused, bool dragging)
    {
        ArgumentNullException.ThrowIfNull(sim);
        _icon.Texture = BuildIcons.Icon(icon);
        _name.Text = Tr(nameKey);
        ShowCosts(sim, cost);
        Refused = refused;
        Waits = false;
        _line.Text = line;
        _line.ThemeTypeVariation = refused ? UiTheme.BadText : UiTheme.Muted;
        _mark.Texture = BuildIcons.State(refused ? "alert" : "check");
        ShowKeys(false, moving: true, dragging, road: true);
        Visible = true;
        ResetSize();
    }

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): the plate of the ring tool («Кольцо»): the tool's name, the price of the pieces that go up as chips,
    /// <paramref name="line"/> under it (the walls, towers and gates; the gaps; what the queue waits for), red when <paramref name="refused"/>,
    /// with the clock when the ring waits in the queue of blueprints (<paramref name="waits"/>); the keys of the tool.
    /// </summary>
    public void ShowRing(Simulation sim, IReadOnlyList<ItemAmountDef> cost, string line, bool refused, bool waits, bool dragging)
    {
        ArgumentNullException.ThrowIfNull(sim);
        _icon.Texture = BuildIcons.Icon("order_tower");
        _name.Text = Tr("ui.build.ring");
        ShowCosts(sim, cost);
        Refused = refused;
        Waits = waits && !refused;
        _line.Text = line;
        _line.ThemeTypeVariation = refused ? UiTheme.BadText : UiTheme.Muted;
        _mark.Texture = BuildIcons.State(refused ? "alert" : Waits ? "clock" : "check");
        ShowKeys(false, moving: true, dragging, ring: true);
        Visible = true;
        ResetSize();
    }

    /// <summary>Puts the plate right of and below the viewport point <paramref name="pointer"/>, turned back inside the canvas.</summary>
    public void Follow(Vector2 pointer)
    {
        if (GetParent() is not Control parent)
        {
            return;
        }

        Vector2 local = parent.GetGlobalTransformWithCanvas().AffineInverse() * pointer;
        Vector2 size = GetCombinedMinimumSize();
        Vector2 area = parent.Size;
        float x = local.X + Tok.SpaceXl;
        float y = local.Y + Tok.SpaceXl;
        if (x + size.X > area.X - Tok.SpaceS)
        {
            x = local.X - size.X - Tok.SpaceM;
        }

        if (y + size.Y > area.Y - Tok.SpaceS)
        {
            y = local.Y - size.Y - Tok.SpaceM;
        }

        Position = new Vector2(MathF.Round(Math.Max(Tok.SpaceS, x)), MathF.Round(Math.Max(Tok.SpaceS, y)));
    }

    // The price as the card's chips: the item's icon and the number, the tick when the stores hold it, the hatching and «−7» when not.
    private void ShowCosts(Simulation? sim, IReadOnlyList<ItemAmountDef> cost)
    {
        while (_costs.GetChildCount() > cost.Count)
        {
            Node last = _costs.GetChild(_costs.GetChildCount() - 1);
            _costs.RemoveChild(last);
            last.QueueFree();
        }

        for (int i = 0; i < cost.Count; i++)
        {
            if (i >= _costs.GetChildCount())
            {
                _costs.AddChild(new CostChip());
            }

            ItemAmountDef part = cost[i];
            long have = sim!.Content.TryGetId(part.Item, out DefId item) ? Core.Buildings.Construction.CountAvailable(sim, item) : 0;
            ((CostChip)_costs.GetChild(i)).Set(part.Item, BuildIcons.Item(sim.Content, part.Item), part.Count, have, string.Empty);
        }
    }

    // «R повернуть · Shift ещё одну · ПКМ отмена» (a drag: «Отпустить: построить»; the clearing tool: «ЛКМ тянуть: выделить», «Отпустить:
    // расчистить»; the road tool: «ЛКМ тянуть: проложить», «R другая дорога»).
    private void ShowKeys(bool rotatable, bool moving, bool dragging, bool clearing = false, bool road = false, bool ring = false)
    {
        var keys = new List<(string Key, string Word)>();
        if (clearing)
        {
            keys.Add((Tr("ui.build.keys.lmb"), dragging ? "ui.build.keys.release_clear" : "ui.build.keys.drag_area"));
        }
        else if (ring)
        {
            keys.Add((Tr("ui.build.keys.lmb"), dragging ? "ui.build.keys.release" : "ui.build.keys.drag_ring"));
        }
        else if (road)
        {
            keys.Add((Tr("ui.build.keys.lmb"), dragging ? "ui.build.keys.release" : "ui.build.keys.drag_road"));
            keys.Add(("R", "ui.build.keys.road_kind"));
        }
        else if (dragging)
        {
            keys.Add((Tr("ui.build.keys.lmb"), "ui.build.keys.release"));
        }
        else
        {
            if (rotatable)
            {
                keys.Add(("R", "ui.build.keys.rotate"));
            }

            if (!moving)
            {
                keys.Add(("Shift", "ui.build.keys.one_more"));
            }
        }

        keys.Add((Tr("ui.build.keys.rmb"), "ui.build.keys.cancel"));
        string shown = string.Join('|', keys.Select(k => k.Key + k.Word)) + TranslationServer.GetLocale();
        if (shown == _keysShown)
        {
            return;
        }

        _keysShown = shown;
        foreach (Node child in _keys.GetChildren())
        {
            _keys.RemoveChild(child);
            child.QueueFree();
        }

        foreach ((string key, string word) in keys)
        {
            var cap = new KeyCap("GhostKey", key) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            _keys.AddChild(cap);
            Label label = UiTheme.Label(word, UiTheme.Muted);
            label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _keys.AddChild(label);
        }
    }
}
