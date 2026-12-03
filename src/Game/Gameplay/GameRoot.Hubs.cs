using Game.Menu;
using Game.Sim;
using Game.Ui;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 3: the hubs of the left dock and their pages (<see cref="HubRouter"/>), the top bar's «Вести», «Письма» and menu, and the
/// prices of the build shelf and the build ghost lit in the top bar (<see cref="CostHighlight"/>).
/// </summary>
public partial class GameRoot
{
    /// <summary>The page id of «Назначения».</summary>
    public const string AssignPage = "assign";

    /// <summary>The hubs' router of the HUD (smoke tests open pages through it).</summary>
    public HubRouter Hubs => Hud.Router;

    // Every page under its hub, the main one first (FINAL-SPEC §5.2; CONTROLS §3 «было и стало»). UI v2 wave 5 merged the windows of a
    // hub into one hub window: «Люди» (P, «Назначения» J beside it), «Склад и торговля» (K, T), «Мир и войско» (M; tabs O, V), «Вождь» (C;
    // tab H). A page opening by any path closes the other big ones; a tab's key opens its hub on that tab.
    private void RouteHubs(SimulationHost host, ResidentsWindow residents, Ui.Assignments.AssignmentsPanel assignments, StorageWindow storage, HeroWindow hero)
    {
        HubRouter router = Hud.Router;
        var menu = GetNode<BuildMenu>("Ui/Root/BuildMenu");
        // UI v2 wave 6: «Город» opens the build menu of the settings (the shelf, or the ring in the canvas's middle).
        router.Add(new HubPage("build", Hub.Town, "ui.hub.page.build", "B", () => BuildMenuOpen, () =>
        {
            if (!BuildMenuOpen)
            {
                ToggleBuildMenu();
            }
        }, () =>
        {
            if (menu.IsOpen)
            {
                menu.ToggleVisible();
            }

            _buildRing?.Close();
        }, Big: false));
        menu.VisibilityChanged += () =>
        {
            if (menu.Visible)
            {
                router.Opened("build");
            }
        };

        // «Люди»: «Назначения» (J) first, the hub window of the trades and the residents (P) — its head leads back to «Назначения».
        Window(AssignPage, Hub.People, "ui.hub.page.assign", "J", assignments);
        Window(ResidentsPage, Hub.People, "ui.hub.page.residents", "P", residents, tab: true);
        Window(StoragePage, Hub.Stock, "ui.hub.page.storage", "K", storage);
        if (_minimapView is { } map)
        {
            WorldPage(map, MapPage, "ui.hub.page.map", "M", World.MapWindow.MapTab, isTab: false);
            WorldPage(map, FactionsPage, "ui.hub.page.factions", "O", World.MapWindow.FactionsTab, isTab: true);
            WorldPage(map, ArmyPage, "ui.hub.page.army", "V", World.MapWindow.ArmyTab, isTab: true);
            map.ExpandedChanged += open =>
            {
                if (open)
                {
                    router.Opened(WorldPageOf(map.HubTab));
                }
            };
            map.HubTabChanged += tab =>
            {
                if (map.IsExpanded)
                {
                    router.Opened(WorldPageOf(tab));
                }
            };
        }

        // The panes of «Мир и войско» open and close through their pages (smoke tests and «Собрать войско» say «open the army»).
        if (_army is { } army)
        {
            army.OpenHub = () => router.Open(ArmyPage);
            army.CloseHub = () => router.Page(ArmyPage)?.Close();
        }

        if (_factions is { } factions)
        {
            factions.OpenHub = () => router.Open(FactionsPage);
            factions.CloseHub = () => router.Page(FactionsPage)?.Close();
        }

        router.Add(new HubPage(HeroPage, Hub.Chief, "ui.hub.page.hero", "C", () => hero.IsOpen && hero.CurrentTab == HeroWindow.ChiefTab, () =>
        {
            hero.Open();
            hero.ShowTab(HeroWindow.ChiefTab);
        }, hero.Close));
        router.Add(new HubPage(ChroniclePage, Hub.Chief, "ui.hub.page.chronicle", "H", () => hero.IsOpen && hero.CurrentTab == HeroWindow.ChronicleTab,
            () => hero.OpenChronicle(hero.Chronicle.Tab), hero.Close, Tab: true));
        hero.Opened += () => router.Opened(hero.CurrentTab == HeroWindow.ChronicleTab ? ChroniclePage : HeroPage);
        hero.TabShown += tab => router.Opened(tab == HeroWindow.ChronicleTab ? ChroniclePage : HeroPage);

        // The keys of the pages without a window of their own: T is the stock hub (its exchange is always in sight), H, O and V tabs.
        if (_hubKeys is { } keys)
        {
            keys.Router = router;
            keys.Host = host;
            keys.Bind(Key.T, StoragePage);
            keys.Bind(Key.H, ChroniclePage);
            keys.Bind(Key.O, FactionsPage);
            keys.Bind(Key.V, ArmyPage);
        }

        Hud.NewsRequested += () => hero.OpenChronicle(ChroniclePane.NewsTab);
        Hud.LettersRequested += () => hero.OpenChronicle(ChroniclePane.LettersTab);
        Hud.MenuRequested += () => GetNode<PauseMenu>("Ui/Root/PauseMenu").Open();
        Hud.Dock.Refresh();
        WirePrices(menu);

        void Window(string id, Hub hub, string titleKey, string key, ToggleWindow window, bool tab = false)
        {
            router.Add(new HubPage(id, hub, titleKey, key, () => window.IsOpen, window.Open, window.Close, Tab: tab));
            window.Opened += () => router.Opened(id);
        }

        void WorldPage(World.MinimapView map, string id, string titleKey, string key, int tab, bool isTab)
        {
            router.Add(new HubPage(id, Hub.World, titleKey, key, () => map.IsExpanded && map.HubTab == tab, () => map.OpenHub(tab), () =>
            {
                if (map.IsExpanded)
                {
                    map.ToggleExpanded();
                }
            }, Tab: isTab));
        }
    }

    /// <summary>The page id of the residents' hub window.</summary>
    public const string ResidentsPage = "residents";

    /// <summary>The page id of «Склад и торговля».</summary>
    public const string StoragePage = "storage";

    /// <summary>The page id of the map (the hub «Мир и войско» on «Карта»).</summary>
    public const string MapPage = "map";

    /// <summary>The page id of the embassies (the hub «Мир и войско» on «Посольства»).</summary>
    public const string FactionsPage = "factions";

    /// <summary>The page id of the army (the hub «Мир и войско» on «Войско»).</summary>
    public const string ArmyPage = "army";

    /// <summary>The page id of the chief (the hub «Вождь»).</summary>
    public const string HeroPage = "hero";

    private static string WorldPageOf(int tab) => tab switch
    {
        World.MapWindow.FactionsTab => FactionsPage,
        World.MapWindow.ArmyTab => ArmyPage,
        _ => MapPage,
    };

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
