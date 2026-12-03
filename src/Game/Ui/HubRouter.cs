namespace Game.Ui;

/// <summary>The five hubs of the left dock (UI v2, DECISIONS, CONTROLS §3), top to bottom.</summary>
public enum Hub
{
    /// <summary>«Город»: building (B).</summary>
    Town = 0,

    /// <summary>«Люди»: residents and their work (J).</summary>
    People = 1,

    /// <summary>«Склад и торговля»: the stock and the caravan (K).</summary>
    Stock = 2,

    /// <summary>«Мир и войско»: the world map, the army, the factions (M).</summary>
    World = 3,

    /// <summary>«Вождь»: the chief, the decrees, the chronicle (C).</summary>
    Chief = 4,
}

/// <summary>
/// One page of a hub: a window (or the build shelf, or the world map) with how to tell it is open, open it and close it.
/// </summary>
/// <param name="Id">Stable id (<c>storage</c>, <c>trade</c>, <c>map</c>…).</param>
/// <param name="Hub">The hub it belongs to.</param>
/// <param name="TitleKey">Translation key of its short name.</param>
/// <param name="Key">The key that opens it («K», «T»).</param>
/// <param name="IsOpen">True while it is shown.</param>
/// <param name="Open">Shows it.</param>
/// <param name="Close">Hides it.</param>
/// <param name="Big">True for a big window: only one is open at a time; false for the build shelf, which windows leave alone.</param>
/// <param name="Tab">
/// True for a tab of a hub window that holds several pages (UI v2 wave 5: «Летопись» in «Вождь», «Посольства» and «Войско» in «Мир и
/// войско»): its key opens the window on that tab; the dock does not list it beside the hub, the window's head does.
/// </param>
public sealed record HubPage(string Id, Hub Hub, string TitleKey, string Key, Func<bool> IsOpen, Action Open, Action Close, bool Big = true, bool Tab = false);

/// <summary>
/// The one place that knows which window belongs to which hub (UI v2 wave 3, CONTROLS §2 «не больше одного большого окна»): the
/// pages register here with their hub; a page that opens — by the dock, by its own key (J, K, T, V, P, O, H, C, M) or by any other
/// path — closes every other big page; the active hub is the hub of the big page open (else of the build shelf), the dock lights
/// it. A press on a hub's button opens its preferred page (<see cref="Prefer"/>: the caravan's trade while one stands at the
/// storage), a press on the active hub closes it. Esc stays with the windows. The later waves merge the pages of a hub into one
/// window: they register it once under the hub and nothing else changes. Godot-free: it only calls the pages' delegates.
/// </summary>
public sealed class HubRouter
{
    private readonly List<HubPage> _pages = [];
    private bool _closing;

    /// <summary>The hubs in dock order.</summary>
    public static IReadOnlyList<Hub> Hubs { get; } = [Hub.Town, Hub.People, Hub.Stock, Hub.World, Hub.Chief];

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
