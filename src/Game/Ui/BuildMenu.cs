using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// Bottom build panel (FR-BUILD-01, FR-UI-02, mock-up "build screen"): category tabs, one card per building type (picture,
/// name, size, the first level's cost with missing amounts in red, and the reason in red when the building cannot be
/// started: no center yet, the center exists, a requirement is missing, materials are short), and on the right the details
/// of the card under the pointer (or the last one pointed at): a big picture, the description, size, cost, build time,
/// requirements (era, residents, specialist, buildings; met ones green, missing ones red) and what the building gives, with
/// the buttons Place, Rotate and Cancel. Reasons that depend on the place (territory, water, ...) come from the Core
/// placement check while the player points at a tile, not from here. The panel does not handle keys:
/// <see cref="ToggleVisible"/> is called by the owner (key B). Choosing a building (a card click or Place) raises
/// <see cref="BuildingChosen"/> and closes the panel; the build mode takes over and turns the footprint
/// <see cref="PendingRotation"/> quarter turns. The panel stays left of the minimap column (<see cref="EdgeRight"/>).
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

    /// <summary>Width of a building card.</summary>
    public const int ButtonWidth = 220;

    /// <summary>Height of a building card.</summary>
    public const int CardHeight = 148;

    /// <summary>Width of the details column on the right.</summary>
    public const int DetailsWidth = 420;

    // Order of the tabs; a category without building types gets no tab, an unknown category gets one at the end.
    private static readonly string[] _categoryOrder =
        ["settlement_center", "housing", "storage", "food", "extraction", "crafting", "luxury", "defense", "military", "territory"];

    private readonly Dictionary<string, Entry> _entries = [];
    private readonly Dictionary<string, Button> _tabs = [];
    private readonly StringBuilder _text = new();
    private SimulationHost? _host;
    private HBoxContainer _tabRow = null!;
    private HFlowContainer _buildingRow = null!;
    private string _category = string.Empty;
    private string? _previewId;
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

    /// <summary>The wrapping row that holds the building cards of the shown tab.</summary>
    public HFlowContainer BuildingRow => _buildingRow;

    /// <summary>Id of the shown category tab (empty before <see cref="Bind"/>).</summary>
    public string Category => _category;

    /// <summary>The categories that have a tab, in tab order.</summary>
    public IReadOnlyCollection<string> Categories => _tabs.Keys;

    /// <summary>The building shown in the details column, or null.</summary>
    public string? PreviewId => _previewId;

    /// <summary>The description text in the details column (smoke tests read it).</summary>
    public string DetailsText => _details.Description.Text;

    /// <summary>True while the big picture in the details column is mirrored (an odd <see cref="PendingRotation"/>).</summary>
    public bool DetailsPictureFlipped => _details.PictureFlipped;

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

        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        root.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        header.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        header.AddChild(UiTheme.Label("ui.build.title", UiTheme.Title));
        Label keys = UiTheme.Label("ui.build.keys", UiTheme.Muted);
        keys.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        keys.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        header.AddChild(keys);
        var close = new Button { Text = "×", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.build.close", CustomMinimumSize = new Vector2(40, 36) };
        close.Pressed += ToggleVisible;
        header.AddChild(close);
        root.AddChild(header);

        var body = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        var left = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        left.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _tabRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _tabRow.AddThemeConstantOverride("separation", 4);
        left.AddChild(_tabRow);
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, CardHeight + UiTheme.SpaceS),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _buildingRow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _buildingRow.AddThemeConstantOverride("h_separation", UiTheme.SpaceS);
        _buildingRow.AddThemeConstantOverride("v_separation", UiTheme.SpaceS);
        scroll.AddChild(_buildingRow);
        left.AddChild(scroll);
        body.AddChild(left);
        body.AddChild(new VSeparator());
        _details = new Details(this);
        body.AddChild(_details.Root);
        root.AddChild(body);
        AddChild(root);
    }

    /// <summary>Builds the tabs and cards from the loaded content.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        foreach (Node child in _tabRow.GetChildren())
        {
            child.QueueFree();
        }

        foreach (Node child in _buildingRow.GetChildren())
        {
            child.QueueFree();
        }

        _entries.Clear();
        _tabs.Clear();
        _previewId = null;
        // Buildings the player cannot place (faction camps, M4 buildings before their slice) are not offered.
        BuildingDef[] defs = [.. host.Content.Buildings.Where(d => d.PlayerBuildable)];
        IEnumerable<string> categories = _categoryOrder.Concat(defs.Select(d => d.Category).Where(c => !_categoryOrder.Contains(c)).Distinct());
        foreach (string category in categories)
        {
            if (!defs.Any(d => d.Category == category))
            {
                continue;
            }

            string captured = category;
            var tab = new Button
            {
                Text = BuildingText.CategoryKey(category),
                ToggleMode = true,
                CustomMinimumSize = new Vector2(0, 38),
                FocusMode = FocusModeEnum.None,
                ThemeTypeVariation = UiTheme.TabButton,
            };
            tab.Pressed += () => SelectCategory(captured);
            _tabRow.AddChild(tab);
            _tabs[category] = tab;
        }

        foreach (BuildingDef def in defs)
        {
            AddEntry(def);
        }

        SelectCategory(_tabs.Count > 0 ? _tabs.Keys.First() : string.Empty);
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

        // Without a center only the center can be placed: open on its tab.
        if (Construction.FindCenter(_host.Simulation) == EntityId.None && _tabs.ContainsKey(Construction.CenterCategory))
        {
            SelectCategory(Construction.CenterCategory);
        }

        Visible = true;
        PendingRotation = 0;
        Refresh();
    }

    /// <summary>Shows the buildings of <paramref name="category"/>; the details show the first of them unless one of the tab is shown.</summary>
    public void SelectCategory(string category)
    {
        _category = category;
        foreach ((string id, Button tab) in _tabs)
        {
            tab.SetPressedNoSignal(id == category);
        }

        foreach (Entry entry in _entries.Values)
        {
            entry.Card.Visible = entry.Def.Category == category;
        }

        if (_previewId is null || !_entries.TryGetValue(_previewId, out Entry? shown) || shown.Def.Category != category)
        {
            PreviewFirst();
        }
    }

    /// <summary>Shows the first building of the shown tab in the details column.</summary>
    public void PreviewFirst()
    {
        Entry? first = _entries.Values.FirstOrDefault(e => e.Def.Category == _category);
        Preview(first?.Def.Id);
    }

    /// <summary>Shows <paramref name="buildingId"/> in the details column (null clears it) and marks its card.</summary>
    public void Preview(string? buildingId)
    {
        if (buildingId is not null && !_entries.ContainsKey(buildingId))
        {
            return;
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

    /// <summary>True when the category has a tab (it holds at least one building type).</summary>
    public bool HasTab(string category) => _tabs.ContainsKey(category);

    /// <summary>The card of a building type, or null when the type is unknown.</summary>
    public Button? ButtonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.Card : null;

    /// <summary>Why a building type is grey (the full reason, shown in the details; the card shows it short); empty when it is available.</summary>
    public string ReasonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.FullReason : string.Empty;

    /// <summary>The line on the card of a mine ("on a vein"); empty for other types.</summary>
    public string HintOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.Hint?.Text ?? string.Empty : string.Empty;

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
            string? reason = ReasonFor(sim, entry.Def, out string? brief);
            bool available = reason is null;
            entry.Card.Disabled = !available;
            entry.Card.MouseDefaultCursorShape = available ? CursorShape.PointingHand : CursorShape.Arrow;
            entry.FullReason = reason ?? string.Empty;
            string reasonText = brief ?? entry.FullReason;
            if (entry.Reason.Text != reasonText)
            {
                entry.Reason.Text = reasonText;
            }

            entry.Reason.Visible = !available;
            entry.Icon.Modulate = available ? Colors.White : new Color(0.6f, 0.6f, 0.65f, 0.85f);
            entry.Name.Modulate = available ? Colors.White : new Color(1, 1, 1, 0.65f);
            CostText.Fill(entry.Cost, this, sim, entry.Def.Levels[0].Cost);
        }

        if (_previewId is not null && _entries.TryGetValue(_previewId, out Entry? shown))
        {
            _details.Show(sim, shown);
        }
    }

    public override void _Process(double delta)
    {
        if (Visible && ++_frame % FramesPerRefresh == 0)
        {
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

    // Null when the type can be started; otherwise the translated reason (the details show it) and, when it is long, a brief
    // form for the card (a missing requirement only by its name).
    private string? ReasonFor(Simulation sim, BuildingDef def, out string? brief)
    {
        brief = null;
        bool hasCenter = Construction.FindCenter(sim) != EntityId.None;
        if (Construction.IsCenter(def))
        {
            // A center that replaces the finished one (the town hall the campfire) stays available.
            if (hasCenter && Construction.ReplacedCenter(sim, def) == EntityId.None)
            {
                return Tr("ui.build.reason.center_exists");
            }
        }
        else if (!hasCenter)
        {
            return Tr("ui.build.reason.no_center");
        }

        BuildingLevelDef first = def.Levels[0];
        if (Construction.FirstUnmetRequirement(sim, first) is { } requirement)
        {
            brief = BuildingText.Format(this, "ui.build.card.needs", BuildingText.RequirementName(this, sim.Content, requirement));
            return BuildingText.RequirementText(this, sim, requirement);
        }

        // Wave 3 (MOT-003): the era's limit, with the count and the era that raises it.
        int limit = Construction.EraLimitOf(sim, def);
        int owned = Construction.CountOwned(sim, def.Id);
        if (limit >= 0 && owned >= limit)
        {
            brief = BuildingText.Format(this, "ui.build.card.limit", owned, limit);
            return Construction.EraRaisingLimit(sim.Content, def, owned) is { } next
                ? BuildingText.Format(this, "ui.build.reason.era_limit", owned, limit, Tr(BuildingText.EraKey(Construction.CurrentEra(sim).Id)), Tr(BuildingText.EraKey(next.Id)),
                    def.LimitIn(next.Order))
                : BuildingText.Format(this, "ui.build.reason.era_limit_max", owned, limit);
        }

        if (Construction.CanPay(sim, first.Cost))
        {
            return null;
        }

        _text.Clear();
        foreach (ItemAmountDef entry in first.Cost)
        {
            int missing = entry.Count - (sim.Content.TryGetId(entry.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0);
            if (missing <= 0)
            {
                continue;
            }

            if (_text.Length > 0)
            {
                _text.Append(", ");
            }

            _text.Append(BuildingText.ItemName(this, sim.Content, entry.Item)).Append(' ').Append(missing.ToString(CultureInfo.InvariantCulture));
        }

        return BuildingText.Format(this, "ui.build.reason.materials", _text.ToString());
    }

    private void Choose(string id)
    {
        if (_entries.TryGetValue(id, out Entry? entry) && entry.Card.Disabled)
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

    private void AddEntry(BuildingDef def)
    {
        string id = def.Id;
        var card = new Button
        {
            ThemeTypeVariation = UiTheme.CardButton,
            ToggleMode = true,
            CustomMinimumSize = new Vector2(ButtonWidth, CardHeight),
            FocusMode = FocusModeEnum.None,
            Name = id,
            ClipContents = true,
        };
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
            // A grey card cannot be pressed, but a click still shows it in the details.
            if (card.Disabled && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Preview(id);
            }
        };

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
        {
            margin.AddThemeConstantOverride(side, UiTheme.SpaceS);
        }

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        // Top: the picture with the size under it, the name (up to two lines) beside; then the cost, the vein hint of a
        // mine, and the reason the card is grey.
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        var picture = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        picture.AddThemeConstantOverride("separation", 0);
        TextureRect icon = BuildingArt.Icon(new Vector2(64, 44));
        BuildingArt.SetIcon(icon, id);
        picture.AddChild(icon);
        picture.AddChild(UiTheme.Label(BuildingText.SizeText(def.Footprint.Width, def.Footprint.Height), UiTheme.Muted, HorizontalAlignment.Center));
        top.AddChild(picture);
        Label name = UiTheme.Label(BuildingText.NameKey(id));
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.CustomMinimumSize = new Vector2(ButtonWidth - 64 - 24, 0);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.MaxLinesVisible = 2;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        top.AddChild(name);
        column.AddChild(top);
        RichTextLabel cost = CostText.Create(ButtonWidth - 16);
        column.AddChild(cost);
        Label? hint = null;
        if (Mines.IsMine(def))
        {
            hint = UiTheme.Label("ui.build.hint.vein_short", UiTheme.Small);
            hint.AddThemeColorOverride("font_color", UiTheme.AccentLight);
            column.AddChild(hint);
        }

        Label reason = UiTheme.Label(string.Empty, UiTheme.BadText);
        reason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        reason.CustomMinimumSize = new Vector2(ButtonWidth - 16, 0);
        reason.MaxLinesVisible = hint is null ? 2 : 1;
        reason.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        column.AddChild(reason);
        margin.AddChild(column);
        card.AddChild(margin);
        card.Visible = false;
        _buildingRow.AddChild(card);
        _entries[id] = new Entry(def, card, icon, name, cost, reason, hint);
    }

    /// <summary>One card; <see cref="FullReason"/> is why it is grey (empty when available).</summary>
    private sealed record Entry(BuildingDef Def, Button Card, TextureRect Icon, Label Name, RichTextLabel Cost, Label Reason, Label? Hint)
    {
        public string FullReason { get; set; } = string.Empty;
    }

    /// <summary>The details column: big picture, name, description, numbers, requirements, what it gives, and the buttons.</summary>
    private sealed class Details
    {
        private readonly BuildMenu _menu;
        private readonly TextureRect _picture;
        private readonly Label _name;
        private readonly Label _meta;
        private readonly Label _status;
        private readonly RichTextLabel _cost;
        private readonly Label _time;
        private readonly RichTextLabel _requirements;
        private readonly Label _gives;
        private readonly Button _place;
        private readonly Button _rotate;
        private string _key = string.Empty;

        internal Details(BuildMenu menu)
        {
            _menu = menu;
            Root = new VBoxContainer { CustomMinimumSize = new Vector2(DetailsWidth, 0), MouseFilter = MouseFilterEnum.Ignore };
            Root.AddThemeConstantOverride("separation", 6);
            var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            top.AddThemeConstantOverride("separation", UiTheme.SpaceM);
            var frame = new PanelContainer { ThemeTypeVariation = UiTheme.InsetPanel, MouseFilter = MouseFilterEnum.Ignore };
            _picture = BuildingArt.Icon(new Vector2(132, 100));
            frame.AddChild(_picture);
            top.AddChild(frame);
            var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            titles.AddThemeConstantOverride("separation", 2);
            _name = UiTheme.Label(string.Empty, UiTheme.Title);
            _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _name.CustomMinimumSize = new Vector2(DetailsWidth - 132 - 40, 0);
            _meta = UiTheme.Label(string.Empty, UiTheme.Muted);
            _status = UiTheme.Label(string.Empty, UiTheme.GoodText);
            _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _status.CustomMinimumSize = new Vector2(DetailsWidth - 132 - 40, 0);
            titles.AddChild(_name);
            titles.AddChild(_meta);
            titles.AddChild(_status);
            top.AddChild(titles);
            Root.AddChild(top);

            Description = UiTheme.Label(string.Empty);
            Description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Description.CustomMinimumSize = new Vector2(DetailsWidth, 0);
            Description.AddThemeFontSizeOverride("font_size", UiTheme.FontSmall + 1);
            Root.AddChild(Description);

            var grid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
            grid.AddThemeConstantOverride("h_separation", UiTheme.SpaceM);
            grid.AddThemeConstantOverride("v_separation", 4);
            grid.AddChild(GridKey("ui.build.details.cost"));
            _cost = CostText.Create(DetailsWidth - 130);
            grid.AddChild(_cost);
            grid.AddChild(GridKey("ui.build.details.time"));
            _time = UiTheme.Label(string.Empty, UiTheme.Small);
            grid.AddChild(_time);
            grid.AddChild(GridKey("ui.build.details.requires"));
            _requirements = CostText.Create(DetailsWidth - 130);
            grid.AddChild(_requirements);
            grid.AddChild(GridKey("ui.build.details.gives"));
            _gives = UiTheme.Label(string.Empty, UiTheme.Small);
            _gives.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _gives.CustomMinimumSize = new Vector2(DetailsWidth - 130, 0);
            grid.AddChild(_gives);
            Root.AddChild(grid);

            var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            buttons.AddThemeConstantOverride("separation", 6);
            _place = UiKit.Button("ui.build.place", () =>
            {
                if (_menu._previewId is { } id)
                {
                    _menu.Choose(id);
                }
            });
            _place.ThemeTypeVariation = UiTheme.AccentButton;
            _place.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _rotate = UiKit.Button("ui.build.rotate", _menu.Rotate);
            Button cancel = UiKit.Button("ui.build.cancel", _menu.Cancel);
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
                _picture.Texture = null;
                _picture.FlipH = false;
                _name.Text = string.Empty;
                _meta.Text = string.Empty;
                _status.Text = string.Empty;
                Description.Text = _menu.Tr("ui.build.details.empty");
                _cost.Clear();
                _time.Text = string.Empty;
                _requirements.Clear();
                _gives.Text = string.Empty;
                _place.Disabled = true;
                _rotate.Disabled = true;
                return;
            }

            BuildingDef def = entry.Def;
            BuildingLevelDef first = def.Levels[0];
            string reason = entry.FullReason;
            (int w, int h) = _menu.PendingRotation % 2 == 1 ? (def.Footprint.Height, def.Footprint.Width) : (def.Footprint.Width, def.Footprint.Height);
            _place.Disabled = entry.Card.Disabled;
            _rotate.Disabled = !def.Rotatable;

            // The picture turns with the footprint: a quarter turn mirrors it, as on the map (ADR 0010, «Поворот зданий: картинка»).
            _picture.FlipH = def.Rotatable && _menu.PendingRotation % 2 == 1;
            CostText.Fill(_cost, _menu, sim, first.Cost);
            ShowRequirements(sim, first);
            string key = string.Join('|', def.Id, reason, w, h, TranslationServer.GetLocale(), Construction.CountOwned(sim, def.Id), Construction.EraLimitOf(sim, def));
            if (key == _key)
            {
                return;
            }

            _key = key;
            BuildingArt.SetIcon(_picture, def.Id);
            _name.Text = _menu.Tr(BuildingText.NameKey(def.Id));
            int limit = Construction.EraLimitOf(sim, def);
            int owned = Construction.CountOwned(sim, def.Id);
            _meta.Text = _menu.Tr(BuildingText.CategoryKey(def.Category)) + "  ·  " + BuildingText.SizeText(w, h)
                + (def.Levels.Count > 1 ? "  ·  " + BuildingText.Format(_menu, "ui.build.details.levels", def.Levels.Count) : string.Empty)
                + (limit > 0 || (limit == 0 && owned > 0) ? "  ·  " + BuildingText.Format(_menu, "ui.build.details.limit", owned, limit) : string.Empty);
            _status.ThemeTypeVariation = reason.Length > 0 ? UiTheme.BadText : UiTheme.GoodText;
            _status.Text = reason.Length > 0 ? reason : _menu.Tr("ui.build.details.can_build");
            string descKey = BuildingText.DescKey(def.Id);
            string desc = _menu.Tr(descKey);
            Description.Text = desc == descKey ? string.Empty : desc;
            _time.Text = BuildingText.Format(_menu, "ui.build.details.seconds", BuildingText.Seconds(sim.Content, first.BuildTicks));
            _gives.Text = BuildingText.Gives(_menu, sim.Content, def);
        }

        // One line per requirement of the first level ("Era: Village"), green when met, red when missing.
        private void ShowRequirements(Simulation sim, BuildingLevelDef level)
        {
            _requirements.Clear();
            if (level.Requirements.Count == 0)
            {
                _requirements.PushColor(UiTheme.Mute);
                _requirements.AddText(_menu.Tr("ui.build.details.none"));
                _requirements.Pop();
                return;
            }

            for (int i = 0; i < level.Requirements.Count; i++)
            {
                RequirementDef requirement = level.Requirements[i];
                bool met = Construction.FirstUnmetRequirement(sim, level with { Requirements = [requirement] }) is null;
                if (i > 0)
                {
                    _requirements.Newline();
                }

                _requirements.PushColor(met ? UiTheme.Good : UiTheme.Bad);
                _requirements.AddText(BuildingText.RequirementName(_menu, sim.Content, requirement));
                _requirements.Pop();
            }
        }
    }
}
