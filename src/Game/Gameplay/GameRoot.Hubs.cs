using Game.Menu;
using Game.Sim;
using Game.Ui;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 3: the windows of the left dock and their pages (<see cref="HubRouter"/>), the top bar's «Вести» and menu, and
/// the prices of the build shelf and the build ghost lit in the top bar (<see cref="CostHighlight"/>).
/// </summary>
public partial class GameRoot
{
    /// <summary>The page id of «Назначения» in «Город» (the panel at the bottom).</summary>
    public const string AssignPage = "assign";

    /// <summary>The windows' router of the HUD (smoke tests open pages through it).</summary>
    public HubRouter Hubs => Hud.Router;

    // Every page under its window, the main one first (step 2 wave 2.6b, UX-35: three windows instead of five hubs). «Город» (K): «Склад»
    // with the trade, «Назначения» (the panel stays at the bottom so the place stays in sight), «Люди» — each surface carries the window's
    // page bar in its head. «Мир» (M): the map with the army and the embassies in its columns. «Летопись» (C): «Вождь» and «Хроника». The
    // key is the window's and opens its main page (step 2 wave 2.7, UX-03); a page opening by any path closes the other big ones.
    private void RouteHubs(SimulationHost host, ResidentsWindow residents, Ui.Assignments.AssignmentsPanel assignments, StorageWindow storage, HeroWindow hero)
    {
        HubRouter router = Hud.Router;
        var menu = GetNode<BuildMenu>("Ui/Root/BuildMenu");
        // «Стройка» opens the build shelf (step 2 wave 2.7, P-256: the build ring is gone).
        router.Add(new HubPage("build", Hub.Build, "ui.hub.build", "B", () => menu.IsOpen, () =>
        {
            if (!menu.IsOpen)
            {
                menu.ToggleVisible();
            }
        }, () =>
        {
            if (menu.IsOpen)
            {
                menu.ToggleVisible();
            }
        }, Big: false));
        menu.VisibilityChanged += () =>
        {
            if (menu.Visible)
            {
                router.Opened("build");
            }
        };

        // «Город»: «Склад» (with the trade) first, then «Назначения» and «Люди»; the three surfaces show the window's page bar.
        Window(StoragePage, Hub.City, "ui.hub.page.storage", "K", storage);
        Window(AssignPage, Hub.City, "ui.hub.page.assign", string.Empty, assignments);
        Window(ResidentsPage, Hub.City, "ui.hub.page.residents", string.Empty, residents);
        foreach (ToggleWindow page in new ToggleWindow[] { storage, assignments, residents })
        {
            page.AdoptPageBar(new WindowPageBar(router, Hub.City));
        }

        // «Мир»: one page, the map; the army and the embassies live in its columns (no tabs of their own any more).
        if (_minimapView is { } map)
        {
            router.Add(new HubPage(MapPage, Hub.World, "ui.hub.world", "M", () => map.IsExpanded, map.OpenWorld, () =>
            {
                if (map.IsExpanded)
                {
                    map.ToggleExpanded();
                }
            }));
            map.ExpandedChanged += open =>
            {
                if (open)
                {
                    router.Opened(MapPage);
                }
            };
        }

        // The panes of «Мир» open and close the map that holds them (smoke tests and «Торговать» of an embassy say «open the pane»).
        foreach (HubPane pane in new HubPane?[] { _army, _factions }.OfType<HubPane>())
        {
            pane.OpenHub = () => router.Open(MapPage);
            pane.CloseHub = () => router.Page(MapPage)?.Close();
        }

        // «Летопись»: one surface, its tabs are its pages «Вождь» (C) and «Хроника» (H).
        router.Add(new HubPage(HeroPage, Hub.Chronicle, "ui.hero.tab.chief", "C", () => hero.IsOpen && hero.CurrentTab == HeroWindow.ChiefTab, () =>
        {
            hero.Open();
            hero.ShowTab(HeroWindow.ChiefTab);
        }, hero.Close));
        router.Add(new HubPage(ChroniclePage, Hub.Chronicle, "ui.hero.tab.chronicle", string.Empty, () => hero.IsOpen && hero.CurrentTab == HeroWindow.ChronicleTab,
            () => hero.OpenChronicle(hero.Chronicle.Tab), hero.Close));
        hero.Opened += () => router.Opened(hero.CurrentTab == HeroWindow.ChronicleTab ? ChroniclePage : HeroPage);
        hero.TabShown += tab => router.Opened(tab == HeroWindow.ChronicleTab ? ChroniclePage : HeroPage);

        // Step 2 wave 2.7 (UX-03): one key per window, the one its dock button shows — K «Город», C «Летопись» (M «Мир» is the minimap's).
        // The pages have no keys of their own (J, P and H went): the window's page bar switches them.
        if (_hubKeys is { } keys)
        {
            keys.Router = router;
            keys.Host = host;
            keys.Bind(Key.K, Hub.City);
            keys.Bind(Key.C, Hub.Chronicle);
        }

        // Step 2 wave 2.6c (CUT-33): one «Вести» for the news and the letters — it opens the chronicle on the letters while one is unread.
        Hud.NewsRequested += () => hero.OpenChronicle(UnreadLetters > 0 ? ChroniclePane.LettersTab : ChroniclePane.NewsTab);
        Hud.MenuRequested += () => GetNode<PauseMenu>("Ui/Root/PauseMenu").Open();
        Hud.Dock.Refresh();
        WirePrices(menu);

        void Window(string id, Hub hub, string titleKey, string key, ToggleWindow window)
        {
            router.Add(new HubPage(id, hub, titleKey, key, () => window.IsOpen, window.Open, window.Close));
            window.Opened += () => router.Opened(id);
        }
    }

    /// <summary>The page id of «Люди» in «Город».</summary>
    public const string ResidentsPage = "residents";

    /// <summary>The page id of «Склад» (with the trade) in «Город».</summary>
    public const string StoragePage = "storage";

    /// <summary>The page id of «Мир» (the world map with the army and the embassies).</summary>
    public const string MapPage = "map";

    /// <summary>The page id of «Вождь» in «Летопись».</summary>
    public const string HeroPage = "hero";

    /// <summary>The page id of «Хроника» in «Летопись».</summary>
    public const string ChroniclePage = "chronicle";

    // «Чего не хватает»: the price of the building under the pointer on the shelf, then of the building in the hands (the ghost).
    private void WirePrices(BuildMenu menu)
    {
        menu.BuildingHovered += id =>
        {
            if (id is not null && PriceOf(id) is { } cost)
            {
                CostHighlight.Show(menu, cost);
            }
            else
            {
                CostHighlight.Clear(menu);
            }
        };
        menu.VisibilityChanged += () =>
        {
            if (!menu.Visible)
            {
                CostHighlight.Clear(menu);
            }
        };
        BuildMode.ActiveChanged += () =>
        {
            if (BuildMode.IsActive && BuildMode.BuildingId is { } id && PriceOf(id) is { } cost)
            {
                CostHighlight.Show(BuildMode, cost);
            }
            else
            {
                CostHighlight.Clear(BuildMode);
            }
        };
    }

    // The price of level 1 of building <id>, or null when the content has no such building.
    private List<CostLine>? PriceOf(string id) =>
        _host?.Simulation is { } sim && sim.Content.TryGet(id, out Core.Content.BuildingDef def) && def.Levels.Count > 0
            ? [.. def.Levels[0].Cost.Select(c => new CostLine(c.Item, c.Count))]
            : null;
}
