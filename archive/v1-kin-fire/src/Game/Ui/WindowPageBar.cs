using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The page tabs of a window made of several surfaces (step 2 wave 2.6b, UX-35: «Город» — «Склад», «Назначения», «Люди»): every
/// surface of the window carries one in its head after the window's title, so the player sees one window whose tabs swap its page. A
/// tab opens its page through the <see cref="HubRouter"/> (which closes the page open before); the bar marks the page open now and
/// follows the router. The main page's tab names the window's key in its tooltip (the other pages have no key, step 2 wave 2.7).
/// </summary>
public partial class WindowPageBar : KitTabBar
{
    private readonly HubRouter _router;
    private readonly List<HubPage> _pages;

    /// <summary>A bar of the pages of <paramref name="hub"/> as registered in <paramref name="router"/>, in their order.</summary>
    public WindowPageBar(HubRouter router, Hub hub)
        : base("Pages" + hub)
    {
        ArgumentNullException.ThrowIfNull(router);
        _router = router;
        _pages = [.. router.PagesOf(hub).Where(p => p.Big)];
        foreach (HubPage page in _pages)
        {
            KitTab tab = Add("Page_" + page.Id, page.TitleKey);
            if (page.Key.Length > 0)
            {
                tab.TooltipText = page.Key;
            }
        }

        TabChosen += index => _router.Open(_pages[index].Id);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public WindowPageBar()
        : this(new HubRouter(), Hub.City)
    {
    }

    /// <summary>The page ids in tab order.</summary>
    public IReadOnlyList<string> PageIds => [.. _pages.Select(p => p.Id)];

    /// <summary>The id of the page marked now, or null.</summary>
    public string? MarkedPage => Selected >= 0 && Selected < _pages.Count ? _pages[Selected].Id : null;

    /// <summary>Presses the tab of page <paramref name="id"/> as the player would (smoke tests); false when the bar has no such page.</summary>
    public bool Press(string id)
    {
        int index = _pages.FindIndex(p => p.Id == id);
        if (index < 0)
        {
            return false;
        }

        Tabs[index].EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    public override void _EnterTree()
    {
        _router.Changed += Sync;
        VisibilityChanged += Sync;
        Sync();
    }

    public override void _ExitTree()
    {
        _router.Changed -= Sync;
        VisibilityChanged -= Sync;
    }

    // Marks the page open now (a page opened by its key, the dock or another window).
    private void Sync()
    {
        int open = _pages.FindIndex(p => p.IsOpen());
        if (open >= 0)
        {
            Select(open);
        }
    }
}
