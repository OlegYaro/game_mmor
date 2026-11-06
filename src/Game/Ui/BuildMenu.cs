using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// Bottom build panel (FR-BUILD-01, FR-UI-02; iteration 2, В4, 04_ui_design.md B1) on the Kit: seven tabs by what a building is
/// built for (<c>data/ui/build_menu.json</c>; keys 1 to 7), one <see cref="BuildingCard"/> per building type (art, price as chips,
/// what it gives, workers, the era badge «3/4»), and on the right the details of the card under the pointer: the description, the
/// price, the time, the requirements (met ones green, missing ones red), everything it gives, and the buttons Place, Rotate and
/// Cancel. A tab shows the cards in three groups: what can be built, what the stores lack (red chips), and under «Откроется
/// позже» the cards that are not open yet, dimmed with «Нужна ратуша ур. N»; a locked card cannot be chosen but still shows
/// everything in its tooltip and the details. Reasons that depend on the place (territory, water, ...) come from the Core
/// placement check while the player points at a tile, not from here. The panel does not handle keys:
/// <see cref="ToggleVisible"/> is called by the owner (key B). Choosing a building (a card click or Place) raises
/// <see cref="BuildingChosen"/> and closes the panel; the build mode takes over and turns the footprint
/// <see cref="PendingRotation"/> quarter turns. The panel stays left of the minimap column (<see cref="EdgeRight"/>) and is at most
/// as wide as a large window.
/// </summary>
public partial class BuildMenu : PanelContainer
{
    private const int FramesPerRefresh = 6;

    /// <summary>Distance kept from the left edge.</summary>
    public const int EdgeLeft = UiTheme.SpaceL;

    /// <summary>Right offset that keeps the panel clear of the minimap and inspector column.</summary>
    public const int EdgeRight = MinimapLayout.ColumnClear;

    /// <summary>Margin between the panel border and its content (the panel style's content margin).</summary>
    public const int ContentMargin = UiTheme.SpaceM;

    /// <summary>Highest a building card may be (04_ui_design.md B1).</summary>
    public const int CardHeightMax = 220;

    /// <summary>Width of the details column on the right.</summary>
    public const int DetailsWidth = 360;

    // Share of the viewport height the cards' scroll may take.
    private const float ScrollShare = 0.5f;

    private readonly Dictionary<string, Entry> _entries = [];
    private readonly List<string> _tabIds = [];
    private readonly StringBuilder _text = new();
    private BuildMenuFile _layout = null!;
    private SimulationHost? _host;
    private KitTabBar _tabs = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _cards = null!;
    private HFlowContainer _openRow = null!;
    private Label _laterHeader = null!;
    private HFlowContainer _laterRow = null!;
    private string _category = string.Empty;
    private string? _previewId;
    private string _arranged = string.Empty;
    private int _frame;
    private Details _details = null!;

    /// <summary>The player chose a building type (its id). The owner starts the build mode with it.</summary>
    public event Action<string>? BuildingChosen;

    /// <summary>The pointer entered the card of a building type (its id), or left it (null). Drives the vein highlight preview of a mine.</summary>
    public event Action<string?>? BuildingHovered;

    /// <summary>The Cancel button was pressed: the menu closed, the owner also leaves the build mode.</summary>
    public event Action? CancelRequested;

    /// <summary>True while the panel is open.</summary>
    public bool IsOpen => Visible;

    /// <summary>The wrapping row of the cards that are open (buildable now or short of materials).</summary>
    public HFlowContainer OpenRow => _openRow;

    /// <summary>The wrapping row of the locked cards, under «Откроется позже».</summary>
    public HFlowContainer LaterRow => _laterRow;

    /// <summary>The tab bar.</summary>
    public KitTabBar Tabs => _tabs;

    /// <summary>Id of the shown tab (empty before <see cref="Bind"/>).</summary>
    public string Category => _category;

    /// <summary>The tabs, in tab order.</summary>
    public IReadOnlyCollection<string> Categories => _tabIds;

    /// <summary>The building shown in the details column, or null.</summary>
    public string? PreviewId => _previewId;

    /// <summary>The description text in the details column (smoke tests read it).</summary>
    public string DetailsText => _details.Description.Text;

    /// <summary>True while the art in the details column is mirrored (an odd <see cref="PendingRotation"/>).</summary>
    public bool DetailsPictureFlipped => _details.PictureFlipped;

    /// <summary>The tab that holds the campfire: the one the menu opens on while the settlement has no center.</summary>
    public string CenterTab => _layout.CenterTab;

    /// <summary>Quarter turns asked with the Rotate button for the next placement (0..3); the owner applies and clears it.</summary>
    public int PendingRotation { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        SetAnchorsPreset(LayoutPreset.BottomWide);
        OffsetLeft = EdgeLeft;
        OffsetRight = -EdgeRight;
        OffsetBottom = -UiTheme.SpaceL;
        OffsetTop = -UiTheme.SpaceL;
        GrowVertical = GrowDirection.Begin;
        _layout = LoadLayout();

        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _tabs = new KitTabBar("Tabs") { NumberKeys = true };
        _tabs.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tabs.TabChosen += index => SelectCategory(_tabIds[index]);
        foreach (BuildTabDef tab in _layout.Tabs)
        {
            _tabIds.Add(tab.Id);
            _tabs.Add(tab.Id, "ui.build.tab." + tab.Id, BuildIcons.Icon(tab.Icon, Tok.IconM));
        }

        var close = new KitButton("Close", ButtonKind.Ghost, "×") { TooltipText = "ui.build.close" };
        close.Pressed += ToggleVisible;
        header.AddChild(_tabs);
        header.AddChild(close);
        root.AddChild(header);

        var body = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Tok.CardWidth, CardHeightMax),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _cards = new VBoxContainer { Name = "Cards", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _openRow = new HFlowContainer { Name = "OpenRow", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _laterHeader = UiTheme.Label("ui.build.later", UiTheme.ListHeader);
        _laterHeader.Name = "LaterHeader";
        _laterRow = new HFlowContainer { Name = "LaterRow", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cards.AddChild(_openRow);
        _cards.AddChild(_laterHeader);
        _cards.AddChild(_laterRow);
        _cards.MinimumSizeChanged += FitScroll;
        _scroll.AddChild(_cards);
        body.AddChild(_scroll);
        body.AddChild(new VSeparator());
        _details = new Details(this);
        body.AddChild(_details.Root);
        root.AddChild(body);
        AddChild(root);
        SetLaterVisible(false);
    }

    /// <summary>Builds the cards from the loaded content.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        foreach (Entry entry in _entries.Values)
        {
            entry.Card.GetParent()?.RemoveChild(entry.Card);
            entry.Card.QueueFree();
        }

        _entries.Clear();
        _arranged = string.Empty;
        _previewId = null;
        // Buildings the player cannot place (faction camps, M4 buildings before their slice) are not offered; a building the
        // layout does not list lands on the last tab, so none is lost.
        BuildingDef[] defs = [.. host.Content.Buildings.Where(d => d.PlayerBuildable)];
        string last = _tabIds[^1];
        foreach (BuildTabDef tab in _layout.Tabs)
        {
            foreach (string id in tab.Buildings)
            {
                if (defs.FirstOrDefault(d => d.Id == id) is { } def)
                {
                    AddEntry(def, tab.Id, _entries.Count(e => e.Value.Tab == tab.Id));
                }
            }
        }

        foreach (BuildingDef def in defs.Where(d => !_entries.ContainsKey(d.Id)))
        {
            AddEntry(def, last, _entries.Count(e => e.Value.Tab == last));
        }

        SelectCategory(_layout.CenterTab);
    }

    /// <summary>Opens the panel when closed, closes it when open (key B, wired by the owner).</summary>
    public void ToggleVisible()
    {
        if (Visible)
        {
            Visible = false;
            BuildingHovered?.Invoke(null);
            return;
        }

        if (_host is not { IsRunning: true })
        {
            return;
        }

        // Without a center only the center can be placed: open on its tab. Otherwise the tab last used stays.
        if (Construction.FindCenter(_host.Simulation) == EntityId.None)
        {
            SelectCategory(_layout.CenterTab);
        }

        FitWidth();
        Visible = true;
        PendingRotation = 0;
        Refresh();
    }

    /// <summary>Shows the buildings of tab <paramref name="category"/> (an unknown tab changes nothing); the details show the first of them unless one of the tab is shown.</summary>
    public void SelectCategory(string category)
    {
        if (!_tabIds.Contains(category))
        {
            return;
        }

        _category = category;
        _tabs.Select(_tabIds.IndexOf(category));
        foreach (Entry entry in _entries.Values)
        {
            entry.Card.Visible = entry.Tab == category;
        }

        SetLaterVisible(_entries.Values.Any(e => e.Tab == category && e.Locked));
        if (_previewId is null || !_entries.TryGetValue(_previewId, out Entry? shown) || shown.Tab != category)
        {
            PreviewFirst();
        }
    }

    /// <summary>Shows the first card of the shown tab (as arranged) in the details column.</summary>
    public void PreviewFirst()
    {
        Preview(OrderedIds().FirstOrDefault());
    }

    /// <summary>Shows <paramref name="buildingId"/> in the details column (null clears it), on its tab, and marks its card.</summary>
    public void Preview(string? buildingId)
    {
        if (buildingId is not null && !_entries.ContainsKey(buildingId))
        {
            return;
        }

        if (buildingId is not null && _entries[buildingId].Tab != _category)
        {
            SelectCategory(_entries[buildingId].Tab);
        }

        if (buildingId != _previewId)
        {
            PendingRotation = 0;
        }

        _previewId = buildingId;
        foreach ((string id, Entry entry) in _entries)
        {
            entry.Card.SetPressedNoSignal(id == buildingId);
        }

        if (_host is { IsRunning: true })
        {
            _details.Show(_host.Simulation, buildingId is null ? null : _entries[buildingId]);
        }
    }

    /// <summary>True when the tab exists.</summary>
    public bool HasTab(string category) => _tabIds.Contains(category);

    /// <summary>The id of the tab that holds the card of <paramref name="buildingId"/>, or null when the type is unknown.</summary>
    public string? TabOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.Tab : null;

    /// <summary>The card of a building type, or null when the type is unknown.</summary>
    public BuildingCard? ButtonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.Card : null;

    /// <summary>Why a building type cannot be placed or is short of materials (the full reason, shown in the details); empty when it is available.</summary>
    public string ReasonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.FullReason : string.Empty;

    /// <summary>The line on the card of a locked building («Нужна ратуша ур. 2»); empty otherwise.</summary>
    public string CardReasonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) && entry.Locked ? entry.Brief : string.Empty;

    /// <summary>The line of a mine («Руда из жилы»); empty for other types.</summary>
    public string HintOf(string buildingId) =>
        _entries.TryGetValue(buildingId, out Entry? entry) && Mines.IsMine(entry.Def) ? Tr("ui.build.short.vein") : string.Empty;

    /// <summary>Recomputes every card and the details now.</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true })
        {
            return;
        }

        Simulation sim = _host.Simulation;
        foreach (Entry entry in _entries.Values)
        {
            Evaluate(sim, entry);
        }

        Arrange();
        foreach (Entry entry in _entries.Values)
        {
            Fill(sim, entry);
        }

        SetLaterVisible(_entries.Values.Any(e => e.Tab == _category && e.Locked));
        if (_previewId is not null && _entries.TryGetValue(_previewId, out Entry? shown))
        {
            _details.Show(sim, shown);
        }
    }

    public override void _Process(double delta)
    {
        if (Visible && ++_frame % FramesPerRefresh == 0)
        {
            FitWidth();
            Refresh();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && Visible)
        {
            Refresh();
        }
    }

    // The layout file from the data folder (the root data/ in a dev run, res://data in an export). It ships with the game and the
    // tests check it, so a missing or broken file is a bug and throws with the reason.
    private static BuildMenuFile LoadLayout()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{BuildMenuFile.Folder}/{BuildMenuFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            throw new InvalidDataException($"The build menu layout {path} cannot be read.");
        }

        return BuildMenuFile.Parse(text);
    }

    // At most as wide as a large window, left of the minimap column.
    private void FitWidth()
    {
        float viewport = GetViewportRect().Size.X;
        float width = Math.Min(viewport - EdgeLeft - EdgeRight, Tok.WindowWidth(WindowClass.L));
        OffsetRight = -(viewport - EdgeLeft - width);
    }

    // The cards' scroll is as high as its content, from one row of cards to a share of the viewport.
    private void FitScroll()
    {
        float most = Math.Max(CardHeightMax, (GetViewportRect().Size.Y * ScrollShare) - Tok.TabHeight);
        float height = Math.Clamp(_cards.GetCombinedMinimumSize().Y, CardHeightMax, most);
        if (!Mathf.IsEqualApprox(_scroll.CustomMinimumSize.Y, height))
        {
            _scroll.CustomMinimumSize = new Vector2(_scroll.CustomMinimumSize.X, height);
        }
    }

    private void SetLaterVisible(bool visible)
    {
        _laterHeader.Visible = visible;
        _laterRow.Visible = visible;
    }

    // The ids of the shown tab in the order of the cards: the open row, then the locked one.
    private IEnumerable<string> OrderedIds() =>
        _openRow.GetChildren().Concat(_laterRow.GetChildren()).OfType<BuildingCard>()
            .Select(card => _entries.First(e => e.Value.Card == card).Key)
            .Where(id => _entries[id].Tab == _category);

    // Puts the cards into the open row and the locked row in the order of the groups; moves a card only when the order changed.
    // A card that changes its row is made anew: a node added to the tree again would be wired twice by the click sound.
    private void Arrange()
    {
        IEnumerable<string> ordered = _tabIds.SelectMany(tab =>
            BuildMenuRules.Arrange([.. _entries.Values.Where(e => e.Tab == tab).OrderBy(e => e.Index).Select(e => e.Def.Id)], id => _entries[id].Group));
        string[] ids = [.. ordered];
        string signature = string.Join('|', ids.Select(id => id + (_entries[id].Locked ? "!" : string.Empty)));
        if (signature == _arranged)
        {
            return;
        }

        _arranged = signature;
        foreach (string id in ids)
        {
            Entry entry = _entries[id];
            HFlowContainer row = entry.Locked ? _laterRow : _openRow;
            if (entry.Card.GetParent() != row)
            {
                entry.Card.GetParent()?.RemoveChild(entry.Card);
                entry.Card.QueueFree();
                entry.Card = MakeCard(id);
                entry.Card.Visible = entry.Tab == _category;
                entry.Card.SetPressedNoSignal(id == _previewId);
                entry.Filled = false;
                row.AddChild(entry.Card);
            }
        }

        // Inside a row the cards follow the arrangement.
        int open = 0;
        int later = 0;
        foreach (string id in ids)
        {
            bool locked = _entries[id].Locked;
            (locked ? _laterRow : _openRow).MoveChild(_entries[id].Card, locked ? later++ : open++);
        }
    }

    // Decides what the building can do now: locked (with the short reason of the card), short of materials, or open.
    private void Evaluate(Simulation sim, Entry entry)
    {
        BuildingDef def = entry.Def;
        entry.Locked = true;
        entry.Short = false;
        entry.Brief = string.Empty;
        entry.FullReason = string.Empty;
        bool hasCenter = Construction.FindCenter(sim) != EntityId.None;
        if (Construction.IsCenter(def))
        {
            // A center that replaces the finished one (the town hall the campfire) stays available.
            if (hasCenter && Construction.ReplacedCenter(sim, def) == EntityId.None)
            {
                entry.Brief = Tr("ui.build.card.center_exists");
                entry.FullReason = Tr("ui.build.reason.center_exists");
                return;
            }
        }
        else if (!hasCenter)
        {
            entry.Brief = Tr("ui.build.card.no_center");
            entry.FullReason = Tr("ui.build.reason.no_center");
            return;
        }

        BuildingLevelDef first = def.Levels[0];
        if (Construction.FirstUnmetRequirement(sim, first) is { } requirement)
        {
            entry.Brief = BriefOf(sim, requirement);
            entry.FullReason = BuildingText.RequirementText(this, sim, requirement);
            return;
        }

        // Wave 3 (MOT-003): the era's limit, with the count and the era that raises it.
        int limit = Construction.EraLimitOf(sim, def);
        int owned = Construction.CountOwned(sim, def.Id);
        if (limit >= 0 && owned >= limit)
        {
            entry.Brief = BuildingText.Format(this, "ui.build.card.limit", owned, limit);
            entry.FullReason = Construction.EraRaisingLimit(sim.Content, def, owned) is { } next
                ? BuildingText.Format(this, "ui.build.reason.era_limit", owned, limit, Tr(BuildingText.EraKey(Construction.CurrentEra(sim).Id)), Tr(BuildingText.EraKey(next.Id)),
                    def.LimitIn(next.Order))
                : BuildingText.Format(this, "ui.build.reason.era_limit_max", owned, limit);
            return;
        }

        entry.Locked = false;
        if (Construction.CanPay(sim, first.Cost))
        {
            return;
        }

        entry.Short = true;
        _text.Clear();
        foreach (ItemAmountDef cost in first.Cost)
        {
            int missing = cost.Count - (sim.Content.TryGetId(cost.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0);
            if (missing <= 0)
            {
                continue;
            }

            if (_text.Length > 0)
            {
                _text.Append(", ");
            }

            _text.Append(BuildingText.ItemName(this, sim.Content, cost.Item)).Append(' ').Append(missing.ToString(CultureInfo.InvariantCulture));
        }

        entry.FullReason = BuildingText.Format(this, "ui.build.reason.materials", _text.ToString());
    }

    // The short line of a locked card: the town hall level that opens the era, the residents a center needs, or the requirement.
    private string BriefOf(Simulation sim, RequirementDef requirement)
    {
        if (requirement.Kind == Construction.EraRequirement)
        {
            return BuildingText.Format(this, "ui.build.card.hall_level", BuildMenuRules.HallLevelFor(sim.Content, requirement.Value));
        }

        if (requirement.Kind == Construction.PopulationRequirement && sim.Content.TryGet(requirement.Value, out EraDef era))
        {
            return BuildingText.Format(this, "ui.build.card.population", era.MinPopulation);
        }

        return BuildingText.Format(this, "ui.build.card.needs", BuildingText.RequirementName(this, sim.Content, requirement));
    }

    // Writes the card when something it shows changed (a price, a stock, the state, the count of the era, the language).
    private void Fill(Simulation sim, Entry entry)
    {
        BuildingDef def = entry.Def;
        BuildingLevelDef first = def.Levels[0];
        var hash = new HashCode();
        hash.Add(entry.Group);
        hash.Add(entry.Brief);
        hash.Add(entry.FullReason);
        hash.Add(TranslationServer.GetLocale());
        int limit = Construction.EraLimitOf(sim, def);
        int owned = Construction.CountOwned(sim, def.Id);
        hash.Add(limit);
        hash.Add(owned);
        var costs = new CardCost[first.Cost.Count];
        for (int i = 0; i < costs.Length; i++)
        {
            ItemAmountDef cost = first.Cost[i];
            long have = sim.Content.TryGetId(cost.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
            costs[i] = new CardCost(BuildIcons.Item(sim.Content, cost.Item), cost.Count, have);
            hash.Add(have);
        }

        int key = hash.ToHashCode();
        if (entry.Filled && entry.FillKey == key)
        {
            return;
        }

        entry.Filled = true;
        entry.FillKey = key;
        string name = Tr(BuildingText.NameKey(def.Id));
        string gives = BuildingText.GivesShort(this, sim.Content, def);
        entry.Card.Tip = TipOf(sim, entry, name, costs);
        entry.Card.SetState(entry.Locked ? CardState.Locked : entry.Short ? CardState.Short : CardState.Available, entry.Locked ? entry.Brief : null);
        entry.Card.Fill(name, BuildingArt.Frame(def.Id), costs, gives, first.Work?.Slots ?? 0, BuildIcons.State("worker"), owned, limit);
        entry.Card.MouseDefaultCursorShape = entry.Locked ? CursorShape.Arrow : CursorShape.PointingHand;
    }

    // The tooltip of a card: the description and, when the card is locked or short, why; the price as chips.
    private TipContent TipOf(Simulation sim, Entry entry, string name, CardCost[] costs)
    {
        string descKey = BuildingText.DescKey(entry.Def.Id);
        string desc = Tr(descKey);
        string text = desc == descKey ? string.Empty : desc;
        if (entry.FullReason.Length > 0)
        {
            text = text.Length > 0 ? text + "\n" + entry.FullReason : entry.FullReason;
        }

        var prices = new List<TipChip>();
        foreach (CardCost cost in costs)
        {
            prices.Add(new TipChip(cost.Icon, cost.Need.ToString(CultureInfo.InvariantCulture)));
        }

        string gives = BuildingText.Gives(this, sim.Content, entry.Def);
        return new TipContent(name, text.Length > 0 ? text : null, prices.Count > 0 ? [prices] : null, gives == "-" ? null : gives);
    }

    private void Choose(string id)
    {
        if (_entries.TryGetValue(id, out Entry? entry) && entry.Locked)
        {
            return;
        }

        BuildingChosen?.Invoke(id);
        Visible = false;
        BuildingHovered?.Invoke(null);
    }

    private void Rotate()
    {
        if (_previewId is not null && _entries.TryGetValue(_previewId, out Entry? entry) && entry.Def.Rotatable)
        {
            PendingRotation = (PendingRotation + 1) % 4;
            Refresh();
        }
    }

    private void Cancel()
    {
        if (Visible)
        {
            ToggleVisible();
        }

        CancelRequested?.Invoke();
    }

    private void AddEntry(BuildingDef def, string tab, int index)
    {
        BuildingCard card = MakeCard(def.Id);
        card.Visible = false;
        _openRow.AddChild(card);
        _entries[def.Id] = new Entry(def, tab, index, card);
    }

    // A card of building type <paramref name="id"/> with its pointer and click wiring.
    private BuildingCard MakeCard(string id)
    {
        var card = new BuildingCard("Card_" + id.Replace(':', '_'));
        card.MouseEntered += () =>
        {
            Preview(id);
            BuildingHovered?.Invoke(id);
        };
        card.MouseExited += () => BuildingHovered?.Invoke(null);
        // The card is a toggle only to show the shown state; a press chooses the building.
        card.Pressed += () => Choose(id);
        card.GuiInput += e =>
        {
            // A locked card cannot be pressed, but a click still shows it in the details.
            if (card.Disabled && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Preview(id);
            }
        };

        return card;
    }

    /// <summary>One card of a building type with what the menu knows about it now.</summary>
    private sealed class Entry(BuildingDef def, string tab, int index, BuildingCard card)
    {
        public BuildingDef Def { get; } = def;

        public string Tab { get; } = tab;

        public int Index { get; } = index;

        public BuildingCard Card { get; set; } = card;

        public bool Locked { get; set; }

        public bool Short { get; set; }

        public string Brief { get; set; } = string.Empty;

        public string FullReason { get; set; } = string.Empty;

        public bool Filled { get; set; }

        public int FillKey { get; set; }

        public int Group => BuildMenuRules.GroupOf(Locked, Short);
    }

    /// <summary>The details column: art, name, description, price, time, requirements, what it gives, and the buttons.</summary>
    private sealed class Details
    {
        private readonly BuildMenu _menu;
        private readonly TextureRect _picture;
        private readonly Label _name;
        private readonly Label _meta;
        private readonly Label _status;
        private readonly HFlowContainer _cost;
        private readonly ResourceChip _workers;
        private readonly Label _time;
        private readonly VBoxContainer _requirements;
        private readonly Label _gives;
        private readonly KitButton _place;
        private readonly KitButton _rotate;
        private string _key = string.Empty;
        private string _requirementsKey = string.Empty;

        internal Details(BuildMenu menu)
        {
            _menu = menu;
            Root = new VBoxContainer { CustomMinimumSize = new Vector2(DetailsWidth, 0), MouseFilter = MouseFilterEnum.Ignore };
            var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            _picture = BuildingArt.Icon(new Vector2(Tok.IconXl, Tok.IconXl));
            top.AddChild(_picture);
            var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
            _name = UiTheme.Label(string.Empty, UiTheme.Title);
            _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _meta = UiTheme.Label(string.Empty, UiTheme.Muted);
            _meta.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _status = UiTheme.Label(string.Empty, UiTheme.GoodText);
            _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _status.CustomMinimumSize = new Vector2(DetailsWidth - Tok.IconXl - Tok.SpaceM, 0);
            titles.AddChild(_name);
            titles.AddChild(_meta);
            titles.AddChild(_status);
            top.AddChild(titles);
            Root.AddChild(top);

            Description = UiTheme.Label(string.Empty);
            Description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Description.MaxLinesVisible = 3;
            Description.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            Description.CustomMinimumSize = new Vector2(DetailsWidth, 0);
            Root.AddChild(Description);

            var grid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
            grid.AddChild(GridKey("ui.build.details.cost"));
            var prices = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _cost = new HFlowContainer { Name = "Cost", MouseFilter = MouseFilterEnum.Ignore };
            _workers = new ResourceChip("Workers", ChipKind.Stock) { Visible = false };
            prices.AddChild(_cost);
            prices.AddChild(_workers);
            grid.AddChild(prices);
            grid.AddChild(GridKey("ui.build.details.time"));
            _time = UiTheme.Label(string.Empty);
            grid.AddChild(_time);
            grid.AddChild(GridKey("ui.build.details.requires"));
            _requirements = new VBoxContainer { Name = "Requirements", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            grid.AddChild(_requirements);
            grid.AddChild(GridKey("ui.build.details.gives"));
            _gives = UiTheme.Label(string.Empty, UiTheme.Small);
            _gives.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _gives.CustomMinimumSize = new Vector2(DetailsWidth - Tok.IconXl - Tok.SpaceXl, 0);
            grid.AddChild(_gives);
            Root.AddChild(grid);

            var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            _place = new KitButton("Place", ButtonKind.Primary, "ui.build.place") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _place.Pressed += () =>
            {
                if (_menu._previewId is { } id)
                {
                    _menu.Choose(id);
                }
            };
            _rotate = new KitButton("Rotate", ButtonKind.Secondary, "ui.build.rotate");
            _rotate.Pressed += _menu.Rotate;
            var cancel = new KitButton("Cancel", ButtonKind.Ghost, "ui.build.cancel");
            cancel.Pressed += _menu.Cancel;
            buttons.AddChild(_place);
            buttons.AddChild(_rotate);
            buttons.AddChild(cancel);
            Root.AddChild(buttons);
        }

        internal VBoxContainer Root { get; }

        internal Label Description { get; }

        internal bool PictureFlipped => _picture.FlipH;

        // A muted key of the details grid, aligned to the top of its (possibly multi-line) value.
        private static Label GridKey(string key)
        {
            Label label = UiTheme.Label(key, UiTheme.Muted);
            label.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            return label;
        }

        internal void Show(Simulation sim, Entry? entry)
        {
            if (entry is null)
            {
                _key = string.Empty;
                _requirementsKey = string.Empty;
                _picture.Texture = null;
                _picture.FlipH = false;
                _name.Text = string.Empty;
                _meta.Text = string.Empty;
                _status.Text = string.Empty;
                Description.Text = _menu.Tr("ui.build.details.empty");
                _time.Text = string.Empty;
                _workers.Visible = false;
                ClearChildren(_cost);
                ClearChildren(_requirements);
                _gives.Text = string.Empty;
                _place.Disable(_menu.Tr("ui.build.details.empty"));
                _rotate.Disabled = true;
                return;
            }

            BuildingDef def = entry.Def;
            BuildingLevelDef first = def.Levels[0];
            (int w, int h) = _menu.PendingRotation % 2 == 1 ? (def.Footprint.Height, def.Footprint.Width) : (def.Footprint.Width, def.Footprint.Height);
            if (entry.Locked)
            {
                _place.Disable(entry.FullReason);
            }
            else
            {
                _place.Enable();
            }

            _rotate.Disabled = !def.Rotatable;

            // The art turns with the footprint: a quarter turn mirrors it, as on the map (ADR 0010, «Поворот зданий: картинка»).
            _picture.FlipH = def.Rotatable && _menu.PendingRotation % 2 == 1;
            ShowCost(sim, first);
            ShowRequirements(sim, first);
            int limit = Construction.EraLimitOf(sim, def);
            int owned = Construction.CountOwned(sim, def.Id);
            string key = string.Join('|', def.Id, entry.FullReason, w, h, TranslationServer.GetLocale(), owned, limit);
            if (key == _key)
            {
                return;
            }

            _key = key;
            BuildingArt.SetIcon(_picture, def.Id);
            _name.Text = _menu.Tr(BuildingText.NameKey(def.Id));
            _meta.Text = BuildingText.SizeText(w, h)
                + (def.Levels.Count > 1 ? "  ·  " + BuildingText.Format(_menu, "ui.build.details.levels", def.Levels.Count) : string.Empty)
                + (limit > 0 || (limit == 0 && owned > 0) ? "  ·  " + BuildingText.Format(_menu, "ui.build.details.limit", owned, limit) : string.Empty);
            _status.ThemeTypeVariation = entry.FullReason.Length > 0 ? UiTheme.BadText : UiTheme.GoodText;
            _status.Text = entry.FullReason.Length > 0 ? entry.FullReason : _menu.Tr("ui.build.details.can_build");
            string descKey = BuildingText.DescKey(def.Id);
            string desc = _menu.Tr(descKey);
            Description.Text = desc == descKey ? string.Empty : desc;
            _time.Text = BuildingText.Format(_menu, "ui.build.details.seconds", BuildingText.Seconds(sim.Content, first.BuildTicks));
            _gives.Text = BuildingText.Gives(_menu, sim.Content, def);
            int workers = first.Work?.Slots ?? 0;
            _workers.Visible = workers > 0;
            _workers.SetIcon(BuildIcons.State("worker"));
            _workers.SetStock(workers);
        }

        // The price as chips (red where the stores hold less); «бесплатно» for none.
        private void ShowCost(Simulation sim, BuildingLevelDef level)
        {
            while (_cost.GetChildCount() > Math.Max(level.Cost.Count, 1))
            {
                Node last = _cost.GetChild(_cost.GetChildCount() - 1);
                _cost.RemoveChild(last);
                last.QueueFree();
            }

            if (level.Cost.Count == 0)
            {
                ClearChildren(_cost);
                _cost.AddChild(UiTheme.Label("ui.build.details.free", UiTheme.Muted));
                return;
            }

            if (_cost.GetChildCount() > 0 && _cost.GetChild(0) is not ResourceChip)
            {
                ClearChildren(_cost);
            }

            for (int i = 0; i < level.Cost.Count; i++)
            {
                if (i >= _cost.GetChildCount())
                {
                    _cost.AddChild(new ResourceChip("Cost" + i.ToString(CultureInfo.InvariantCulture), ChipKind.Cost));
                }

                ItemAmountDef cost = level.Cost[i];
                var chip = (ResourceChip)_cost.GetChild(i);
                chip.SetIcon(BuildIcons.Item(sim.Content, cost.Item));
                chip.SetCost(cost.Count, sim.Content.TryGetId(cost.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0);
            }
        }

        // One line per requirement of the first level ("Era: Village"), green when met, red when missing.
        private void ShowRequirements(Simulation sim, BuildingLevelDef level)
        {
            var met = new bool[level.Requirements.Count];
            for (int i = 0; i < met.Length; i++)
            {
                met[i] = Construction.FirstUnmetRequirement(sim, level with { Requirements = [level.Requirements[i]] }) is null;
            }

            string key = string.Join('|', level.Requirements.Select((r, i) => r.Kind + r.Value + r.Count + met[i])) + TranslationServer.GetLocale();
            if (key == _requirementsKey)
            {
                return;
            }

            _requirementsKey = key;
            ClearChildren(_requirements);
            if (met.Length == 0)
            {
                _requirements.AddChild(UiTheme.Label("ui.build.details.none", UiTheme.Muted));
                return;
            }

            for (int i = 0; i < met.Length; i++)
            {
                Label line = UiTheme.Label(BuildingText.RequirementName(_menu, sim.Content, level.Requirements[i]), met[i] ? UiTheme.GoodText : UiTheme.BadText);
                line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _requirements.AddChild(line);
            }
        }

        private static void ClearChildren(Container parent)
        {
            foreach (Node child in parent.GetChildren())
            {
                parent.RemoveChild(child);
                child.QueueFree();
            }
        }
    }
}
