namespace Game.Ui;

/// <summary>
/// The left dock, top to bottom (step 2 wave 2.6b, UX-35: three windows instead of five hubs): the build shelf and the three windows.
/// </summary>
public enum Hub
{
    /// <summary>«Стройка»: the build shelf (B); no window.</summary>
    Build = 0,

    /// <summary>«Город»: the stock and the trade, the workplaces, the residents (K).</summary>
    City = 1,

    /// <summary>«Мир»: the world map with the army and the embassies (M).</summary>
    World = 2,

    /// <summary>«Летопись»: the chief, his talents and decrees, the news and the letters (C).</summary>
    Chronicle = 3,
}

/// <summary>
/// One page of a window: a surface (or the build shelf, or the world map) with how to tell it is open, open it and close it.
/// </summary>
/// <param name="Id">Stable id (<c>storage</c>, <c>residents</c>, <c>map</c>…).</param>
/// <param name="Hub">The window it belongs to.</param>
/// <param name="TitleKey">Translation key of its short name (the tab of the window's page bar).</param>
/// <param name="Key">The window's key on its main page («K»), empty on the other pages (step 2 wave 2.7: one key per window).</param>
/// <param name="IsOpen">True while it is shown.</param>
/// <param name="Open">Shows it.</param>
/// <param name="Close">Hides it.</param>
/// <param name="Big">True for a big window: only one is open at a time; false for the build shelf, which windows leave alone.</param>
public sealed record HubPage(string Id, Hub Hub, string TitleKey, string Key, Func<bool> IsOpen, Action Open, Action Close, bool Big = true);

/// <summary>
/// The one place that knows which page belongs to which window (UI v2 wave 3, CONTROLS §2 «не больше одного большого окна»; step 2
/// wave 2.6b: three windows «Город», «Мир», «Летопись»): the pages register here with their window; a page that opens — by the dock, by
/// its window's key (K, M, C; step 2 wave 2.7) or by any other path — closes every other big page; the active window is the window of the
/// big page open (else of the build shelf), the dock lights it and the window's page bar (<see cref="WindowPageBar"/>) marks the page.
/// A press on a window's button opens its preferred page (<see cref="Prefer"/>), else its first one; a press on the active window closes
/// it. Esc stays with the windows. Godot-free: it only calls the pages' delegates.
/// </summary>
public sealed class HubRouter
{
    private readonly List<HubPage> _pages = [];
    private bool _closing;

    /// <summary>The shelf and the windows in dock order.</summary>
    public static IReadOnlyList<Hub> Hubs { get; } = [Hub.Build, Hub.City, Hub.World, Hub.Chronicle];

    /// <summary>Raised after a page opened through the router or told it it opened, and after <see cref="Press"/>.</summary>
    public event Action? Changed;

    /// <summary>
    /// The page a press on <paramref name="hub"/> opens when it is not simply its first one (null: the first), e.g. the trade while
    /// a caravan stands at the storage.
    /// </summary>
    public Func<Hub, string?>? Prefer { get; set; }

    /// <summary>Every page in the order registered.</summary>
    public IReadOnlyList<HubPage> Pages => _pages;

    /// <summary>The pages of <paramref name="hub"/>, the first is its main one.</summary>
    public IReadOnlyList<HubPage> PagesOf(Hub hub) => [.. _pages.Where(p => p.Hub == hub)];

    /// <summary>The page <paramref name="id"/>, or null.</summary>
    public HubPage? Page(string id) => _pages.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));

    /// <summary>The big page open now, or null.</summary>
    public HubPage? OpenPage => _pages.FirstOrDefault(p => p.Big && p.IsOpen());

    /// <summary>The hub lit in the dock: the open big page's, else the open shelf's; null when nothing is open.</summary>
    public Hub? Active => (OpenPage ?? _pages.FirstOrDefault(p => !p.Big && p.IsOpen()))?.Hub;

    /// <summary>Registers <paramref name="page"/>; the owner calls <see cref="Opened"/> when it opens by any path.</summary>
    public HubPage Add(HubPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (Page(page.Id) is not null)
        {
            throw new ArgumentException($"Hub page '{page.Id}' is registered twice.", nameof(page));
        }

        _pages.Add(page);
        return page;
    }

    /// <summary>
    /// Page <paramref name="id"/> has just opened: every other big page closes (a shelf stays). Unknown ids and the closing pass's
    /// own echoes are ignored.
    /// </summary>
    public void Opened(string id)
    {
        if (_closing || Page(id) is not { } page)
        {
            return;
        }

        if (page.Big)
        {
            _closing = true;
            try
            {
                foreach (HubPage other in _pages)
                {
                    if (other != page && other.Big && other.IsOpen())
                    {
                        other.Close();
                    }
                }
            }
            finally
            {
                _closing = false;
            }
        }

        Changed?.Invoke();
    }

    /// <summary>Opens page <paramref name="id"/> (a jump from a hub's tab or another window); false when there is none.</summary>
    public bool Open(string id)
    {
        if (Page(id) is not { } page)
        {
            return false;
        }

        if (!page.IsOpen())
        {
            page.Open();
        }

        Opened(id);
        return page.IsOpen();
    }

    /// <summary>
    /// A press on <paramref name="hub"/>'s dock button: the active hub closes (all its open pages), another one opens its preferred
    /// page.
    /// </summary>
    public void Press(Hub hub)
    {
        if (Active == hub)
        {
            foreach (HubPage page in _pages.Where(p => p.Hub == hub && p.IsOpen()).ToArray())
            {
                page.Close();
            }

            Changed?.Invoke();
            return;
        }

        string? preferred = Prefer?.Invoke(hub);
        HubPage? target = (preferred is null ? null : Page(preferred)) ?? _pages.FirstOrDefault(p => p.Hub == hub);
        if (target is not null)
        {
            Open(target.Id);
        }
    }

    /// <summary>Closes the big page open, if any; true when one was.</summary>
    public bool CloseOpen()
    {
        if (OpenPage is not { } page)
        {
            return false;
        }

        page.Close();
        Changed?.Invoke();
        return true;
    }
}
