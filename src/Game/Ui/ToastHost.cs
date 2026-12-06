using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The news feed (iteration 2, В8, 04_ui_design.md §B9; UI v2 wave 3, FINAL-SPEC §5.3 «Вести»: bottom left beside the dock, 400 wide,
/// 12 from the bottom edge, growing upwards): a column of <see cref="Notice"/>s with
/// three levels — news (gone in seconds), important (stays longer) and critical (stays until read) — whose frame and icon say the
/// level and whose time, count and rules come from <c>data/ui/news.json</c>. The same message again is merged into the one shown
/// («×N»). The feed never lies on a window: while an open window (or the big map) reaches into its place the column folds into one
/// counter, and the news that came meanwhile is counted there. Messages are translation keys (or ready text) and follow a language
/// switch; the state of the feed itself is <see cref="NewsFeed"/>.
/// </summary>
public partial class ToastHost : Control
{
    private const int FramesPerCoverCheck = 6;
    private const int FramesPerWindowScan = 30;

    // The interface root of the game scene, from this node (Main/Overlay/Root/Toasts) to Main/GameRoot/Ui/Root.
    private const string UiRootPath = "../../../GameRoot/Ui/Root";

    private readonly Dictionary<NewsItem, Notice> _views = [];
    private readonly List<Control> _covers = [];
    private NewsFeed _feed = null!;
    private VBoxContainer _stack = null!;
    private Notice _counter = null!;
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

    /// <summary>The messages in the feed, in the order shown (smoke tests).</summary>
    public IReadOnlyList<Notice> Notices
    {
        get
        {
            Build();
            return _stack.GetChildren().OfType<Notice>().Where(n => !n.IsQueuedForDeletion()).ToArray();
        }
    }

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

    /// <summary>The place the feed keeps for itself, in the coordinates of its interface root (windows and the shelf fold it).</summary>
    public Rect2 FeedRegion
    {
        get
        {
            Vector2 canvas = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
            float height = Built.File.Timing.MaxShown * Tok.IconXl;
            return _battle
                ? new Rect2(canvas.X - Tok.SpaceL - Hud.SatelliteWidth, canvas.Y - _battleBottom - height, Hud.SatelliteWidth, height)
                : new Rect2(Hud.SatelliteLeft, canvas.Y - Tok.SpaceM - height, Hud.SatelliteWidth, height);
        }
    }

    // Q15 (R4 П6): in the battle mode the battle's own bar holds the bottom left and the panels of the selected squad and engine the top
    // right, so the feed stands bottom right just above the minimap, growing upwards. The distance from the bottom edge it keeps.
    private float BattleBottom()
    {
        Vector2 canvas = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
        return GetNodeOrNull<Control>(UiRootPath + "/MinimapSlot") is { Visible: true } slot && slot.Position.Y > 0
            ? MathF.Round(canvas.Y - slot.Position.Y + Tok.SpaceM)
            : Tok.SpaceM;
    }

    // True while the feed stands where the battle mode wants it, and its distance from the bottom edge there.
    private bool _battle;
    private float _battleBottom = Tok.SpaceM;
    private Hud? _hud;

    /// <summary>New messages since the player last opened the chronicle («Вести» on the top bar counts them).</summary>
    public int Unread { get; private set; }

    /// <summary>
    /// Messages of level «important» or «critical» shown since the start, repeats included (concept rework step 1, wave 3: «Ждать до
    /// следующей вести» stops when it grows).
    /// </summary>
    public int ImportantShown { get; private set; }

    /// <summary>The player has seen the news (the chronicle opened): «Вести» counts from zero again.</summary>
    public void MarkRead() => Unread = 0;

    private Node? _ui;

    /// <summary>
    /// Names the interface root whose windows can cover the feed; the game scene needs no call (it is found from the node's place),
    /// a smoke test that makes its own host does. <paramref name="hud"/> is kept for the callers of the top-right feed and unused.
    /// </summary>
    public void Bind(Node uiRoot, Hud hud)
    {
        ArgumentNullException.ThrowIfNull(hud);
        _ui = uiRoot;
        _hud = hud;
        _covers.Clear();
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
        PlaceAtCorner(_stack, battle: false);
        AddChild(_stack);
        _counter = new Notice("Folded", NoticeLevel.Important, string.Empty, IconTextures.State("alert")) { Visible = false, CustomMinimumSize = new Vector2(Hud.SatelliteWidth, 0) };
        PlaceAtCorner(_counter, battle: false);
        AddChild(_counter);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _feed is not null)
        {
            foreach ((NewsItem item, Notice view) in _views)
            {
                view.Fact = Tr(item.Key);
            }

            ShowCounter();
        }
    }

    /// <summary>Shows the message <paramref name="key"/> (a translation key or ready text); its level comes from <c>data/ui/news.json</c>.</summary>
    public void Show(string key)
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
        }
        else
        {
            view = new Notice("Notice" + (++_serial).ToString(System.Globalization.CultureInfo.InvariantCulture), (NoticeLevel)(int)item.Level, Tr(key), IconTextures.State(_feed.File.IconOf(key, item.Level)));
            if (KitIds.Find<Label>(view, "Text") is { } text)
            {
                text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            }

            _views[item] = view;
            _stack.AddChild(view);
            Unread++;
        }

        Prune();
        Reorder();
        ShowCounter();
    }

    public override void _Process(double delta)
    {
        if (_feed.Advance(delta))
        {
            Prune();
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

    /// <summary>Folds or opens the feed by what the windows cover now (every few frames by itself; smoke tests call it directly).</summary>
    public void RefreshFold()
    {
        Build();
        // UI v2 wave 8: a window just added under the root (the world hub) is seen at once, not up to half a second later.
        _ui ??= GetNodeOrNull(UiRootPath);
        int children = _ui?.GetChildCount() ?? 0;
        if (_frame % FramesPerWindowScan == 0 || _covers.Count == 0 || children != _scannedChildren)
        {
            _scannedChildren = children;
            ScanWindows();
        }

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
            _stack.Visible = !covered;
        }

        _hud ??= GetNodeOrNull<Hud>(UiRootPath + "/Hud");
        bool battle = _hud?.InBattle == true;
        float bottom = battle ? BattleBottom() : _battleBottom;
        if (battle != _battle || !Mathf.IsEqualApprox(bottom, _battleBottom))
        {
            _battle = battle;
            _battleBottom = bottom;
            PlaceAtCorner(_stack, battle, bottom);
            PlaceAtCorner(_counter, battle, bottom);
        }

        ShowCounter();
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
        Unread = 0;
        ShowCounter();
    }

    // The windows that can reach the feed: every window of the interface root, the build shelf and the big map.
    private void ScanWindows()
    {
        _covers.Clear();
        _ui ??= GetNodeOrNull(UiRootPath);
        if (_ui is not { } ui)
        {
            return;
        }

        foreach (Node child in ui.GetChildren())
        {
            if (child is ToggleWindow or BuildMenu)
            {
                _covers.Add((Control)child);
            }
        }

        if (ui.FindChild("MapWindow", recursive: true, owned: false) is Control map)
        {
            _covers.Add(map);
        }
    }

    // The counter says how many came while the feed was folded; it hides as the feed opens.
    private void ShowCounter()
    {
        // UI v2 wave 3: a big window over the feed hides it quietly; the counter shows only once something came meanwhile.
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
            }
        }
    }

    // The loudest first, then the oldest first.
    private void Reorder()
    {
        int index = 0;
        foreach (NewsItem item in _feed.Items.OrderByDescending(i => (int)i.Level).ThenBy(i => i.Order))
        {
            if (_views.TryGetValue(item, out Notice? view))
            {
                _stack.MoveChild(view, index++);
            }
        }
    }

    // Bottom left beside the dock, growing upwards (FINAL-SPEC §5.3: x 72, 12 from the bottom, 400 wide); in the battle mode bottom
    // right above the minimap (Q15), growing upwards.
    private static void PlaceAtCorner(Control control, bool battle, float battleBottom = 0)
    {
        if (battle)
        {
            control.SetAnchorsPreset(LayoutPreset.BottomRight);
            control.GrowHorizontal = GrowDirection.Begin;
            control.GrowVertical = GrowDirection.Begin;
            control.OffsetRight = -Tok.SpaceL;
            control.OffsetLeft = -Tok.SpaceL - Hud.SatelliteWidth;
            control.OffsetTop = -battleBottom;
            control.OffsetBottom = -battleBottom;
            return;
        }

        control.SetAnchorsPreset(LayoutPreset.BottomLeft);
        control.GrowHorizontal = GrowDirection.End;
        control.GrowVertical = GrowDirection.Begin;
        control.OffsetLeft = Hud.SatelliteLeft;
        control.OffsetRight = Hud.SatelliteLeft + Hud.SatelliteWidth;
        control.OffsetBottom = -Tok.SpaceM;
        control.OffsetTop = -Tok.SpaceM;
    }
}
