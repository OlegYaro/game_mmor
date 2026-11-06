using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The news feed (iteration 2, В8, 04_ui_design.md §B9): a column of <see cref="Notice"/>s at the top right under the top bar, with
/// three levels — news (gone in seconds), important (stays longer) and critical (stays until read) — whose frame and icon say the
/// level and whose time, count and rules come from <c>data/ui/news.json</c>. The same message again is merged into the one shown
/// («×N»). The feed never lies on a window: while an open window (or the big map) reaches into its place the column folds into one
/// counter, and the news that came meanwhile is counted there. Messages are translation keys (or ready text) and follow a language
/// switch; the state of the feed itself is <see cref="NewsFeed"/>.
/// </summary>
public partial class ToastHost : Control
{
    /// <summary>Distance of the feed from the top of the screen (the top bar is above it).</summary>
    public const int Top = 80;

    private const int FramesPerCoverCheck = 6;
    private const int FramesPerWindowScan = 30;

    // The interface root of the game scene and its HUD, from this node (Main/Overlay/Root/Toasts) to Main/GameRoot/Ui/Root.
    private const string UiRootPath = "../../../GameRoot/Ui/Root";
    private const string HudPath = UiRootPath + "/Hud";

    private readonly Dictionary<NewsItem, Notice> _views = [];
    private readonly List<Control> _covers = [];
    private NewsFeed _feed = null!;
    private VBoxContainer _stack = null!;
    private Notice _counter = null!;
    private int _frame;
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

    /// <summary>The place the feed keeps for itself, in the coordinates of its interface root (windows and the herald keep out of it).</summary>
    public Rect2 FeedRegion
    {
        get
        {
            Vector2 canvas = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
            float width = Tok.TooltipWidth;
            return new Rect2(canvas.X - width - UiTheme.SpaceL, TopEdge, width, Built.File.Timing.MaxShown * Tok.IconXl);
        }
    }

    // The feed starts under the top bar, whatever its height (two rows on a narrow canvas), and never above Top.
    private float TopEdge
    {
        get
        {
            _hud ??= GetNodeOrNull<Hud>(HudPath);
            return Math.Max(Top, (_hud?.Bar.Bottom ?? 0) + UiTheme.SpaceS);
        }
    }

    private Hud? _hud;
    private Node? _ui;

    /// <summary>
    /// Names the interface root whose windows can cover the feed and the HUD whose bar it keeps under; the game scene needs no call
    /// (they are found from the node's place), a smoke test that makes its own host does.
    /// </summary>
    public void Bind(Node uiRoot, Hud hud)
    {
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
        _stack = new VBoxContainer { Name = "Feed", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.TooltipWidth, 0) };
        PlaceAtCorner(_stack);
        AddChild(_stack);
        _counter = new Notice("Folded", NoticeLevel.Important, string.Empty, IconTextures.State("alert")) { Visible = false, CustomMinimumSize = new Vector2(Tok.TooltipWidth, 0) };
        PlaceAtCorner(_counter);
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
        if (_views.TryGetValue(item, out Notice? view))
        {
            // The same message again: its time starts over and the counter goes up.
            view.Repeat();
            view.Modulate = Colors.White;
        }
        else
        {
            view = new Notice("Notice" + (++_serial).ToString(System.Globalization.CultureInfo.InvariantCulture), (NoticeLevel)(int)item.Level, Tr(key), LevelIcon(item.Level));
            if (KitIds.Find<Label>(view, "Text") is { } text)
            {
                text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            }

            _views[item] = view;
            _stack.AddChild(view);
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
        if (_frame % FramesPerWindowScan == 0 || _covers.Count == 0)
        {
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

        _stack.OffsetTop = TopEdge;
        _counter.OffsetTop = TopEdge;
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
        ShowCounter();
    }

    // The windows that can reach the feed: every window of the interface root and the big map.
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
            if (child is ToggleWindow window)
            {
                _covers.Add(window);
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
        _counter.Visible = _feed.Folded;
        if (_feed.Folded)
        {
            _counter.Fact = BuildingText.Format(this, "ui.news.folded", _feed.Missed);
            _counter.TooltipText = BuildingText.Format(this, "ui.news.folded_tip", _feed.Missed);
        }
    }

    private Texture2D? LevelIcon(NewsLevel level) =>
        IconTextures.State(_feed.File.Icons.GetValueOrDefault(level.ToString().ToLowerInvariant()) ?? string.Empty);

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

    // Top right under the bar, growing downwards and to the left.
    private static void PlaceAtCorner(Control control)
    {
        control.SetAnchorsPreset(LayoutPreset.TopRight);
        control.GrowHorizontal = GrowDirection.Begin;
        control.GrowVertical = GrowDirection.End;
        control.OffsetRight = -UiTheme.SpaceL;
        control.OffsetTop = Top;
    }
}
