using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// Top-right resource strip (FR-UI-01): one chip per item that the settlement has (wood and stone always), with a dot in the
/// item category's colour, the name, the amount available for building (hero's backpack plus the built, available storages,
/// <see cref="Construction.CountAvailable"/>) and, small, "+N" for what of it is in the backpack. The chip's tooltip splits
/// backpack and storages. Refreshed a few times per second; a chip's text changes only when its numbers or the language did.
/// </summary>
public partial class ResourceBar : PanelContainer
{
    private const int FramesPerRefresh = 6;

    // Shown even at zero: the two building materials of the first minutes.
    private static readonly string[] _alwaysShown = ["wood", "stone"];

    private readonly StringBuilder _text = new();
    private readonly List<Chip> _chips = [];
    private SimulationHost? _host;
    private HBoxContainer _row = null!;
    private DefId[] _items = [];
    private int[] _backpack = [];
    private int[] _total = [];
    private int _frame;
    private bool _dirty = true;

    /// <summary>The text currently shown, all chips in one line (for the smoke test).</summary>
    public string ShownText { get; private set; } = string.Empty;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.HudPanel;
        SetAnchorsPreset(LayoutPreset.TopRight);
        OffsetLeft = -UiTheme.SpaceL;
        OffsetRight = -UiTheme.SpaceL;
        OffsetTop = 12;
        OffsetBottom = 12;
        GrowHorizontal = GrowDirection.Begin;
        _row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 36) };
        _row.AddThemeConstantOverride("separation", UiTheme.SpaceL);
        AddChild(_row);
    }

    /// <summary>Connects the bar to the host; it follows simulation swaps (load) by itself.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _items = [];
        _dirty = true;
    }

    /// <summary>Recomputes the numbers now instead of waiting for the next refresh frame.</summary>
    public void RefreshNow()
    {
        _frame = FramesPerRefresh - 1;
        _Process(0);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _dirty = true;
        }
    }

    public override void _Process(double delta)
    {
        if (_host is not { IsRunning: true } || ++_frame % FramesPerRefresh != 0)
        {
            return;
        }

        Simulation sim = _host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        if (_items.Length != sim.Content.Items.Count)
        {
            Rebuild(sim.Content);
        }

        EntityId hero = world.HeroEntity;
        Inventory backpack = default;
        bool hasBackpack = hero != EntityId.None && world.Inventories.TryGet(hero, out backpack);
        for (int i = 0; i < _items.Length; i++)
        {
            int inBackpack = hasBackpack ? backpack.Count(_items[i]) : 0;
            int total = Construction.CountAvailable(sim, _items[i]);
            if (inBackpack != _backpack[i] || total != _total[i])
            {
                _backpack[i] = inBackpack;
                _total[i] = total;
                _dirty = true;
            }
        }

        if (_dirty)
        {
            UpdateChips(sim.Content);
        }
    }

    private void Rebuild(ContentCatalog content)
    {
        var ids = new List<DefId>(content.Items.Count);
        foreach (ItemDef item in content.Items)
        {
            if (content.TryGetId(item.Id, out DefId id))
            {
                ids.Add(id);
            }
        }

        _items = [.. ids];
        _backpack = new int[_items.Length];
        _total = new int[_items.Length];
        Array.Fill(_backpack, -1);
        Array.Fill(_total, -1);
        foreach (Chip chip in _chips)
        {
            chip.Root.QueueFree();
        }

        _chips.Clear();
        foreach (DefId id in _items)
        {
            ItemDef item = content.Get<ItemDef>(id);
            var chip = new Chip(item.Id, UiTheme.CategoryColor(item.Category));
            _chips.Add(chip);
            _row.AddChild(chip.Root);
        }

        _dirty = true;
    }

    private void UpdateChips(ContentCatalog content)
    {
        _dirty = false;
        _text.Clear();
        for (int i = 0; i < _items.Length; i++)
        {
            ItemDef item = content.Get<ItemDef>(_items[i]);
            Chip chip = _chips[i];
            bool shown = _total[i] > 0 || _alwaysShown.Contains(item.Id);
            chip.Root.Visible = shown;
            if (!shown)
            {
                continue;
            }

            string name = Tr(item.EffectiveNameKey);
            int stored = _total[i] - _backpack[i];
            chip.Name.Text = name;
            chip.Value.Text = _total[i].ToString(CultureInfo.InvariantCulture);
            chip.Carried.Visible = _backpack[i] > 0;
            chip.Carried.Text = "+" + _backpack[i].ToString(CultureInfo.InvariantCulture);
            chip.Root.TooltipText = BuildingText.Format(this, "ui.res.chip_tooltip", name, _backpack[i], stored);
            if (_text.Length > 0)
            {
                _text.Append("   ");
            }

            _text.Append(name).Append(' ')
                .Append(_backpack[i].ToString(CultureInfo.InvariantCulture)).Append(" | ")
                .Append(stored.ToString(CultureInfo.InvariantCulture));
        }

        ShownText = _text.ToString();
    }

    private sealed class Chip
    {
        internal Chip(string id, Color color)
        {
            Root = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop, Name = id };
            Root.AddThemeConstantOverride("separation", 6);
            Root.AddChild(UiTheme.Dot(color));
            Name = UiTheme.Label(string.Empty, UiTheme.Muted);
            Name.VerticalAlignment = VerticalAlignment.Center;
            Value = UiTheme.Label(string.Empty);
            Value.VerticalAlignment = VerticalAlignment.Center;
            Carried = UiTheme.Label(string.Empty, UiTheme.Small);
            Carried.VerticalAlignment = VerticalAlignment.Center;
            Carried.AddThemeColorOverride("font_color", UiTheme.AccentLight);
            Root.AddChild(Name);
            Root.AddChild(Value);
            Root.AddChild(Carried);
        }

        internal HBoxContainer Root { get; }

        internal Label Name { get; }

        internal Label Value { get; }

        internal Label Carried { get; }
    }
}
