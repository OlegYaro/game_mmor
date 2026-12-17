using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The one column of news on the right (step 2 wave 2.6c, UX-17; iteration 2, В8, 04_ui_design.md §B9): 400 wide, bottom right just above
/// the minimap, growing upwards, in the city and in the battle mode alike. From the top: the critical messages pinned (no quieter one
/// pushes them out), the open letter (<see cref="LetterCard"/>), the herald's line (<see cref="HeraldBar"/>) — both adopted by the
/// director (<see cref="Adopt"/>) — the important messages, then the plain news: the newest <see cref="NewsTiming.NewsShown"/> of it
/// stand, the older fold into one line «Ещё сведений: N ▾», which opens them on a click. Each message is a <see cref="Notice"/> whose
/// frame and icon say the level; its time, the counts and the rules come from <c>data/ui/news.json</c>, the same message again is merged
/// into the one shown («×N»). The column never lies on a panel: while an open window, the build shelf, the big map, the building card or
/// the resident's card reaches into its place the messages and the herald hide and one counter stands for them, counting what came
/// meanwhile (an open letter stays: it is read, not glanced at). Messages are translation keys (or ready text) and follow a language
/// switch; the state of the feed itself is <see cref="NewsFeed"/>.
/// </summary>
public partial class ToastHost : Control
{
    /// <summary>The game's column under the main scene (Main/Overlay/Root/Toasts).</summary>
    public const string MainPath = "Overlay/Root/Toasts";

    private const int FramesPerCoverCheck = 6;
    private const int FramesPerWindowScan = 30;

    // The interface root of the game scene, from this node (Main/Overlay/Root/Toasts) to Main/GameRoot/Ui/Root.
    private const string UiRootPath = "../../../GameRoot/Ui/Root";

    private readonly Dictionary<NewsItem, Notice> _views = [];
    private readonly HashSet<NewsItem> _readyText = [];
    private readonly List<Control> _covers = [];
    private NewsFeed _feed = null!;
    private VBoxContainer _stack = null!;
    private VBoxContainer _pinned = null!;
    private VBoxContainer _head = null!;
    private Notice _more = null!;
    private Notice _counter = null!;
    private Node? _ui;
    private bool _expanded;
    private bool _laying;
    private float _bottom = Tok.SpaceM;
    private int _frame;
    private int _scannedChildren = -1;
    private int _serial;

    /// <summary>The newest message as shown, or empty.</summary>
    public string LastText => Built.Items.Count > 0 && _views.TryGetValue(_feed.Items[^1], out Notice? view) ? view.Fact : string.Empty;

    // The feed, made if it is not yet.
    private NewsFeed Built
    {
        get
        {
            Build();
            return _feed;
        }
    }

    /// <summary>Every message of the column in its order, folded ones included (smoke tests).</summary>
    public IReadOnlyList<Notice> Notices
    {
        get
        {
            Build();
            return _stack.GetChildren().OfType<Notice>().Where(n => n != _more && n != _counter && !n.IsQueuedForDeletion()).ToArray();
        }
    }

    /// <summary>The messages the column shows now, in its order (smoke tests).</summary>
    public IReadOnlyList<Notice> ShownNotices => Notices.Where(n => n.Visible).ToArray();

    /// <summary>True while the feed is folded into its counter.</summary>
    public bool Folded => Built.Folded;

    /// <summary>The counter that stands in for a folded feed.</summary>
    public Notice Counter
    {
        get
        {
            Build();
            return _counter;
        }
    }

    /// <summary>The line «Ещё сведений: N ▾» (or «Свернуть ▴» while the older news is open); hidden while all the plain news stands.</summary>
    public Notice MoreLine
    {
        get
        {
            Build();
            return _more;
        }
    }

    /// <summary>Plain news folded into <see cref="MoreLine"/> now.</summary>
    public int FoldedNews => Built.Arrange(_expanded).Folded.Count;

    /// <summary>True while the older plain news is open under <see cref="MoreLine"/>.</summary>
    public bool Expanded => _expanded;

    /// <summary>
    /// The place the column keeps for itself, in the coordinates of its interface root (windows and the shelf fold it): bottom right above
    /// the minimap, as tall as it stands unfolded (at least one row), so folding it does not change what covers it.
    /// </summary>
    public Rect2 FeedRegion
    {
        get
        {
            Build();
            Vector2 canvas = Canvas;
            float height = Math.Max(Tok.IconXl, UnfoldedHeight());
            return new Rect2(canvas.X - Tok.SpaceL - Hud.SatelliteWidth, canvas.Y - _bottom - height, Hud.SatelliteWidth, height);
        }
    }

    private Vector2 Canvas => UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;

    /// <summary>New messages since the player last opened the chronicle («Вести» on the top bar counts them).</summary>
    public int Unread { get; private set; }

    /// <summary>
    /// Messages of level «important» or «critical» shown since the start, repeats included (concept rework step 1, wave 3: «Ждать до
    /// следующей вести» stops when it grows).
    /// </summary>
    public int ImportantShown { get; private set; }

    /// <summary>The player has seen the news (the chronicle opened): «Вести» counts from zero again.</summary>
    public void MarkRead() => Unread = 0;

    /// <summary>
    /// Names the interface root whose windows can cover the column and whose minimap it stands on; the game scene needs no call (it is
    /// found from the node's place), a column of a smoke test or of the director's own does.
    /// </summary>
    public void Bind(Node uiRoot)
    {
        _ui = uiRoot;
        _covers.Clear();
        _scannedChildren = -1;
    }

    /// <summary>
    /// Takes <paramref name="part"/> into the column (the director's letter and herald): a <paramref name="pinned"/> part stands under the
    /// critical messages and stays while the column is folded, another stands under it and folds with the messages.
    /// </summary>
    public void Adopt(Control part, bool pinned)
    {
        ArgumentNullException.ThrowIfNull(part);
        Build();
        part.GetParent()?.RemoveChild(part);
        (pinned ? _pinned : _head).AddChild(part);
        // The part's own flag is what lays the column out. The signal also comes when the whole column is shown or hidden (a scene gives the HUD
        // back): that is a notification of the column's own children, and Godot refuses to reorder them from inside it ("Parent node is busy").
        bool shown = part.Visible;
        part.VisibilityChanged += () =>
        {
            if (part.Visible != shown)
            {
                shown = part.Visible;
                Layout();
            }
        };
        Layout();
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Build();
    }

    // Made on the first use: a smoke test may reach the feed before the scene has readied it.
    private void Build()
    {
        if (_feed is not null)
        {
            return;
        }

        _feed = new NewsFeed(NewsConfig.Shared);
        _stack = new VBoxContainer { Name = "Feed", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Hud.SatelliteWidth, 0) };
        Place(_stack, _bottom);
        AddChild(_stack);
        _pinned = new VBoxContainer { Name = "Pinned", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _stack.AddChild(_pinned);
        _head = new VBoxContainer { Name = "Head", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _stack.AddChild(_head);
        _more = new Notice("More", NoticeLevel.News, string.Empty) { Visible = false, MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        _more.GuiInput += OnMoreInput;
        _stack.AddChild(_more);
        _counter = new Notice("Folded", NoticeLevel.Important, string.Empty, IconTextures.State("alert")) { Visible = false };
        _stack.AddChild(_counter);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _feed is not null)
        {
            foreach ((NewsItem item, Notice view) in _views)
            {
                if (!_readyText.Contains(item))
                {
                    view.Fact = Tr(item.Key);
                }
            }

            Layout();
        }
    }

    /// <summary>Shows the message <paramref name="key"/> (a translation key or ready text); its level comes from <c>data/ui/news.json</c>.</summary>
    public void Show(string key) => Show(key, null);

    /// <summary>
    /// Shows <paramref name="text"/> (ready text, kept through a language switch) as a message of <paramref name="key"/>: the key gives its
    /// level and icon from <c>data/ui/news.json</c> and merges its repeats; <paramref name="tooltip"/> explains it under the pointer.
    /// Without <paramref name="text"/> the key is shown translated.
    /// </summary>
    public void Show(string key, string? text, string? tooltip = null)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        Build();
        NewsItem item = _feed.Add(key);
        if (item.Level >= NewsLevel.Important)
        {
            ImportantShown++;
        }

        if (_views.TryGetValue(item, out Notice? view))
        {
            // The same message again: its time starts over and the counter goes up.
            view.Repeat();
            view.Modulate = Colors.White;
            if (text is not null)
            {
                view.Fact = text;
            }
        }
        else
        {
            view = new Notice("Notice" + (++_serial).ToString(System.Globalization.CultureInfo.InvariantCulture), (NoticeLevel)(int)item.Level, text ?? Tr(key), IconTextures.State(_feed.File.IconOf(key, item.Level)));
            if (KitIds.Find<Label>(view, "Text") is { } label)
            {
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            }

            if (text is not null)
            {
                _readyText.Add(item);
            }

            _views[item] = view;
            _stack.AddChild(view);
            Unread++;
        }

        if (tooltip is not null)
        {
            view.TooltipText = tooltip;
        }

        Prune();
        Layout();
    }

    public override void _Process(double delta)
    {
        if (_feed.Advance(delta))
        {
            Prune();
            Layout();
        }

        foreach ((NewsItem item, Notice view) in _views)
        {
            float alpha = (float)_feed.Opacity(item);
            if (!Mathf.IsEqualApprox(view.Modulate.A, alpha))
            {
                view.Modulate = Colors.White with { A = alpha };
            }
        }

        if (++_frame % FramesPerCoverCheck == 0)
        {
            RefreshFold();
        }
    }

    /// <summary>Opens the older plain news under «Ещё сведений», or folds it again (a click on the line; smoke tests call it).</summary>
    public void ToggleMore()
    {
        _expanded = !_expanded && Built.CanFold;
        Layout();
    }

    /// <summary>Folds or opens the feed by what the windows cover now (every few frames by itself; smoke tests call it directly).</summary>
    public void RefreshFold()
    {
        Build();
        // UI v2 wave 8: a window just added under the root (the world hub) is seen at once, not up to half a second later.
        int children = UiNode()?.GetChildCount() ?? 0;
        if (_frame % FramesPerWindowScan == 0 || _covers.Count == 0 || children != _scannedChildren)
        {
            _scannedChildren = children;
            ScanWindows();
        }

        FollowMinimap();
        bool covered = false;
        if (UiRoot.Of(this) is { } root)
        {
            Transform2D toRoot = root.GetGlobalTransform().AffineInverse();
            Rect2 region = FeedRegion;
            foreach (Control window in _covers)
            {
                if (GodotObject.IsInstanceValid(window) && window.IsVisibleInTree() && new Rect2(toRoot * window.GlobalPosition, window.Size).Intersects(region))
                {
                    covered = true;
                    break;
                }
            }
        }

        if (_feed.SetFolded(covered))
        {
            Layout();
        }
        else
        {
            ShowCounter();
        }
    }

    /// <summary>Drops every message (a new game).</summary>
    public void Clear()
    {
        Build();
        _feed.Clear();
        foreach (Notice view in _views.Values)
        {
            view.QueueFree();
        }

        _views.Clear();
        _readyText.Clear();
        _expanded = false;
        Unread = 0;
        Layout();
    }

    // The windows that can reach the column: every window of the interface root, the build shelf, the building card, the resident's card
    // and the big map.
    private void ScanWindows()
    {
        _covers.Clear();
        if (UiNode() is not { } ui)
        {
            return;
        }

        foreach (Node child in ui.GetChildren())
        {
            if (child is ToggleWindow or BuildMenu or InspectorPanel or ResidentCard)
            {
                _covers.Add((Control)child);
            }
        }

        if (ui.FindChild("MapWindow", recursive: true, owned: false) is Control map)
        {
            _covers.Add(map);
        }
    }

    // The game's interface root, found anew once the game it belonged to is gone (back to the menu, a new game).
    private Node? UiNode()
    {
        if (_ui is not null && !IsInstanceValid(_ui))
        {
            _ui = null;
            _covers.Clear();
            _scannedChildren = -1;
        }

        return _ui ??= GetNodeOrNull(UiRootPath);
    }

    // The column stands above the minimap when it is shown (its slot's top and a gap), else a gap above the bottom edge.
    private void FollowMinimap()
    {
        float bottom = UiNode()?.GetNodeOrNull<Control>("MinimapSlot") is { Visible: true } slot && slot.Position.Y > 0
            ? MathF.Round(Canvas.Y - slot.Position.Y + Tok.SpaceM)
            : Tok.SpaceM;
        if (!Mathf.IsEqualApprox(bottom, _bottom))
        {
            _bottom = bottom;
            Place(_stack, bottom);
        }
    }

    // The rows in their places and who shows: the pinned messages, the letter, the herald, the important, the plain news standing, the
    // line of the folded ones, the counter. A folded column shows only the letter and the counter.
    private void Layout()
    {
        // A slot shown or hidden here tells its adopted part, which asks for the layout again: once is enough.
        if (_feed is null || _laying)
        {
            return;
        }

        _laying = true;
        try
        {
            Arrange();
        }
        finally
        {
            _laying = false;
        }
    }

    private void Arrange()
    {
        FollowMinimap();
        if (!_feed.CanFold)
        {
            _expanded = false;
        }

        bool folded = _feed.Folded;
        NewsColumn column = _feed.Arrange(_expanded);
        int index = 0;
        Row(column.Pinned, shown: !folded);
        Slot(_pinned, shown: true);
        Slot(_head, shown: !folded);
        Row(column.Important, shown: !folded);
        Row(column.Folded, shown: false);
        Row(column.Plain, shown: !folded);
        _stack.MoveChild(_more, index++);
        _more.Visible = !folded && _feed.CanFold;
        _more.Fact = _expanded ? Tr("ui.news.fold") : BuildingText.Format(this, "ui.news.more", column.Folded.Count);
        _more.TooltipText = _expanded ? "ui.news.fold_tip" : "ui.news.more_tip";
        _stack.MoveChild(_counter, index);
        ShowCounter();

        void Row(IReadOnlyList<NewsItem> items, bool shown)
        {
            foreach (NewsItem item in items)
            {
                if (_views.TryGetValue(item, out Notice? view))
                {
                    _stack.MoveChild(view, index++);
                    view.Visible = shown;
                }
            }
        }

        void Slot(VBoxContainer slot, bool shown)
        {
            _stack.MoveChild(slot, index++);
            slot.Visible = shown && slot.GetChildren().OfType<Control>().Any(c => c.Visible);
        }
    }

    // How tall the column stands unfolded (the folded plain news as the column folds it now): a message's row, the line of the folded
    // ones and an adopted part not laid out yet count one large icon each (a wrapped line has no height before its width is known), a
    // laid-out part its own height, with the gaps between them.
    private float UnfoldedHeight()
    {
        NewsColumn column = _feed.Arrange(_expanded);
        int messages = column.Pinned.Count + column.Important.Count + column.Plain.Count + (_feed.CanFold ? 1 : 0);
        float[] parts = [.. new[] { _pinned, _head }.SelectMany(s => s.GetChildren().OfType<Control>()).Where(c => c.Visible).Select(c => Math.Max(Tok.IconXl, c.Size.Y))];
        int rows = messages + parts.Length;
        float gap = _stack.GetThemeConstant("separation");
        return rows == 0 ? 0 : (messages * Tok.IconXl) + parts.Sum() + (gap * (rows - 1));
    }

    private void OnMoreInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            ToggleMore();
            _more.AcceptEvent();
        }
    }

    // The counter says how many came while the column was folded; it hides as the column opens.
    private void ShowCounter()
    {
        // UI v2 wave 3: a big window over the column hides it quietly; the counter shows only once something came meanwhile.
        _counter.Visible = _feed.Folded && _feed.Missed > 0;
        if (_feed.Folded)
        {
            _counter.Fact = BuildingText.Format(this, "ui.news.folded", _feed.Missed);
            _counter.TooltipText = BuildingText.Format(this, "ui.news.folded_tip", _feed.Missed);
        }
    }

    // Messages the feed let go (expired or pushed out) leave the screen.
    private void Prune()
    {
        foreach (NewsItem item in _views.Keys.ToArray())
        {
            if (!_feed.Items.Contains(item))
            {
                _views[item].QueueFree();
                _views.Remove(item);
                _readyText.Remove(item);
            }
        }
    }

    // Bottom right, <bottom> above the bottom edge (above the minimap), growing upwards.
    private static void Place(Control control, float bottom)
    {
        control.SetAnchorsPreset(LayoutPreset.BottomRight);
        control.GrowHorizontal = GrowDirection.Begin;
        control.GrowVertical = GrowDirection.Begin;
        control.OffsetRight = -Tok.SpaceL;
        control.OffsetLeft = -Tok.SpaceL - Hud.SatelliteWidth;
        control.OffsetTop = -bottom;
        control.OffsetBottom = -bottom;
    }
}
