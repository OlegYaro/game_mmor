using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Residents and storage windows part of the smoke test (FR-UI-04, FR-NPC-05, FR-NPC-06, FR-ECO-01): builds the windows
/// inside the game scene, spawns residents through the command path, checks the rows, that a priority button and the
/// profession drop-down send commands that Core applies, that a storage filter switch changes the filter, the keys and Esc.
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class WindowsUiSmoke
{
    private const int MapSize = 64;

    // A 64² map with an ore vein 11 tiles from the start (MineJobTests.VeinSeed): since generator v5 no vein is guaranteed
    // near the start, so the mine check needs a seed that has one.
    private const ulong VeinSeed = 214;
    private const string Folder = "user://smoke_windows_ui";
    private const int BuildTicks = 130;
    private const int StorageTicks = 400;
    private const int Residents = 3;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "windows ui: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(VeinSeed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "windows ui: new game did not start " + startError;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        var residents = root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        HubDock buttons = root.Hud.Dock;
        CoreSimulation sim = host.Simulation;

        if (residents.IsOpen || storage.IsOpen || residents.MouseFilter != Control.MouseFilterEnum.Stop || storage.MouseFilter != Control.MouseFilterEnum.Stop
            || buttons.All.Any(b => b.MouseFilter != Control.MouseFilterEnum.Stop))
        {
            return "windows ui: windows must start closed and stop the mouse";
        }

        // A settlement: center, a house and a storage.
        BuildingUiSmoke.Give(host, "wood", 5);
        if (BuildingUiSmoke.Place(host, "campfire") == EntityId.None)
        {
            return "windows ui: no place for the campfire";
        }

        sim.Step(BuildTicks);
        BuildingUiSmoke.Give(host, "wood", 200);
        BuildingUiSmoke.Give(host, "stone", 100);
        EntityId house = BuildingUiSmoke.Place(host, "house");
        EntityId store = BuildingUiSmoke.Place(host, "storage");
        if (house == EntityId.None || store == EntityId.None)
        {
            return "windows ui: no place for the house or the storage";
        }

        sim.Step(StorageTicks);
        for (int i = 0; i < Residents; i++)
        {
            host.Send(new SpawnResidentCommand());
        }

        sim.Step(2);
        if (sim.World!.Residents.Count != Residents)
        {
            return $"windows ui: expected {Residents} residents but there are {sim.World.Residents.Count}";
        }

        return TopBarSmoke.Check(host, root) ?? CheckWork(host, root, house) ?? CheckResidents(host, root, residents, buttons, store) ?? CheckStorage(host, root, residents, storage, buttons, store)
            ?? CheckFactions(host, root, buttons) ?? CheckTrade(host, root, buttons)
            ?? CheckForeign(host, root, house) ?? CheckMine(host, root);
    }

    // The trade (M5 slice C2; step 2 wave 2.6b: the right half of the page «Склад» of «Город»): the window's button and T open it,
    // without a caravan it says so; a developer's caravan stands at the storage (toast, wagon on the map, mark on the minimap, lit button), a buy
    // button takes the gold and brings the goods, and a deal Core refuses comes back as a toast.
    private static string? CheckTrade(SimulationHost host, GameRoot root, HubDock buttons)
    {
        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        TradePane trade = storage.Trade;
        if (trade.IsOpen)
        {
            return "windows ui: the trade must start closed";
        }

        buttons.Press(Hub.City);
        if (!storage.IsOpen || buttons.Active != Hub.City || !trade.IsOpen || !trade.ShowsNoCaravan || trade.ShownBuyRows != 0)
        {
            return $"windows ui: «Город» opened no exchange beside the stock (open {storage.IsOpen}, window {buttons.Active}) or it shows goods without a caravan";
        }

        // Without a caravan the window says when the next one comes (or what stops it) instead of staying empty.
        string nextHead = trade.Tr("ui.trade.next").Split('{')[0];
        string blockedHead = trade.Tr("ui.trade.blocked").Split('{')[0];
        if (trade.NoneText.Length == 0 || !(trade.NoneText.Contains(nextHead, StringComparison.Ordinal) || trade.NoneText.Contains(blockedHead, StringComparison.Ordinal)))
        {
            return $"windows ui: the empty trade window does not say when the next caravan comes ('{trade.NoneText}')";
        }

        if (trade.Quantity != TradePane.Quantities[0])
        {
            return "windows ui: the trade quantity must start at x1";
        }

        // Step 2 wave 2.6c (CUT-33): T is no key of the trade any more — «Склад» of «Город» (K) holds it.
        trade.Close();
        if (root.HubKeys!.Press(Key.T) || trade.IsOpen)
        {
            return "windows ui: T still opens the trade (K and «Склад» hold it)";
        }

        root.Hubs.Open(GameRoot.StoragePage);
        if (!trade.IsOpen)
        {
            return "windows ui: «Склад» did not open the trade";
        }

        CoreSimulation sim = host.Simulation;
        var toasts = new List<string>();
        host.Toast += toasts.Add;
        try
        {
            trade._Process(0); // the window starts reading the trade events here
            BuildingUiSmoke.Give(host, "gold", 100);
            host.Send(new DevCaravanCommand());
            sim.Step(2);
            trade._Process(0);
            trade.Refresh();
            root.CaravanLayer?.Sync();
            root._Process(0);
            string arrived = trade.Describe(sim, sim.World!.TradeEvents.Last(e => e.Kind == Core.Trade.TradeEventKind.CaravanArrived)) ?? string.Empty;
            if (trade.ShowsNoCaravan || trade.ShownBuyRows == 0 || trade.ShownSellRows == 0 || trade.HeaderText.Length == 0 || !toasts.Contains(arrived))
            {
                return $"windows ui: the caravan is not shown (rows {trade.ShownBuyRows}/{trade.ShownSellRows}, toasts {toasts.Count})";
            }

            if (root.CaravanLayer is not { Shown: true } layer || Game.World.MinimapView.CaravanTile(sim.World) != layer.Tile
                || !buttons.CaravanHere || buttons.CaravanBadgeText.Length == 0)
            {
                return "windows ui: the caravan has no wagon on the map, no mark on the minimap or «Город» has no badge";
            }

            if (!sim.Content.TryGetId("wood", out DefId wood))
            {
                return "windows ui: no wood item";
            }

            int gold = Core.Trade.TradeRules.GoldOf(sim);
            int before = Construction.CountAvailable(sim, wood);
            trade.ChooseQuantity(10);
            trade.Refresh();
            // Step 2 wave 2.4б (CUT-12): the constant price of ten wood; the button shows the same total.
            Core.Trade.TradeRules.Check(sim, "wood", 10, out int price);
            if (price <= 0 || !(trade.BuyButton("wood")!.Text.Contains($"= {price} ", StringComparison.Ordinal)))
            {
                return $"windows ui: the wood button does not show the caravan's price {price} ('{trade.BuyButton("wood")!.Text}')";
            }

            trade.BuyButton("wood")!.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(1);
            if (Construction.CountAvailable(sim, wood) != before + 10 || Core.Trade.TradeRules.GoldOf(sim) != gold - price)
            {
                return $"windows ui: buying 10 wood did not take {price} gold and bring the wood (gold {gold} -> {Core.Trade.TradeRules.GoldOf(sim)})";
            }

            // A sword before the town era: Core refuses (not yet), the toast says why, nothing is paid.
            trade.ChooseQuantity(1);
            int left = Core.Trade.TradeRules.GoldOf(sim);
            Core.Trade.TradeRefusal expected = Core.Trade.TradeRules.Check(sim, "sword", 1, out int total);
            if (expected != Core.Trade.TradeRefusal.NotYet)
            {
                return $"windows ui: a sword must not be sold before the town era (got '{Core.Trade.TradeRefusals.NameOf(expected)}')";
            }

            trade.BuyButton("sword")!.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(1);
            trade._Process(0);
            string refused = BuildingText.Format(trade, "event.trade.refused.not_yet", total);
            if (Core.Trade.TradeRules.GoldOf(sim) != left || !toasts.Contains(refused) || trade.RefusalText.Length == 0)
            {
                return $"windows ui: a refused deal did not come back as the toast '{refused}'";
            }

        }
        finally
        {
            host.Toast -= toasts.Add;
        }

        root.Hubs.Page(GameRoot.StoragePage)!.Close();
        GD.Print($"Smoke trade window: {trade.ShownBuyRows} goods for sale, {trade.ShownSellRows} bought, deal and refusals OK");
        return trade.IsOpen ? "windows ui: closing «Склад» did not close the trade" : null;
    }

    // The "Work" block of the inspector: a sawmill gets a worker and orders through its buttons, a mine shows its vein, a house has no block.
    // A building of another settlement is information only: no order buttons, no work block, and a move does not start.
    private static string? CheckForeign(SimulationHost host, GameRoot root, EntityId house)
    {
        GameWorld world = host.Simulation.World!;
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        inspector.Show(house);
        if (!inspector.MoveButton.Visible || !inspector.DemolishButton.Visible)
        {
            return "windows ui: the own house must offer move and demolish";
        }

        world.Buildings.Get(house) = world.Buildings.Get(house) with { Settlement = Building.PlayerSettlement + 1 };
        inspector.Refresh();
        bool buttons = inspector.UpgradeButton.Visible || inspector.UpgradeLineButton.Visible || inspector.MoveButton.Visible || inspector.DemolishButton.Visible
            || inspector.CancelButton.Visible || inspector.WorkVisible;
        bool moved = root.BuildMode.BeginMove(house);
        world.Buildings.Get(house) = world.Buildings.Get(house) with { Settlement = Building.PlayerSettlement };
        inspector.Refresh();
        if (buttons || moved || root.BuildMode.IsActive)
        {
            return $"windows ui: a foreign building must show no controls (buttons {buttons}, move {moved})";
        }

        return null;
    }

    private static string? CheckWork(SimulationHost host, GameRoot root, EntityId house)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        BuildingUiSmoke.Give(host, "wood", 100);
        BuildingUiSmoke.Give(host, "stone", 50);
        EntityId sawmill = BuildingUiSmoke.Place(host, "sawmill");
        if (sawmill == EntityId.None)
        {
            return "windows ui: no place for the sawmill";
        }


        sim.Step(StorageTicks);
        inspector.Show(house);
        if (inspector.WorkVisible)
        {
            return "windows ui: a house must not show the work block";
        }

        // Step 2 wave 2.3в: a new sawmill works by the settlement's «держать N» of boards, shown in its card.
        inspector.Show(sawmill);
        int boards = sim.Content.Labor.LimitIndexOf("lumber");
        int hold = StockLimits.HoldOf(sim, boards);
        if (!inspector.WorkVisible || inspector.WorkersText.Length == 0 || !inspector.RecipeVisible || inspector.HoldLimit != "lumber"
            || inspector.HoldCell?.HoldText != hold.ToString(CultureInfo.InvariantCulture) || inspector.IdleText.Length == 0
            || !inspector.RemoveWorkerButton.Disabled || inspector.AddWorkerButton.Disabled)
        {
            return $"windows ui: the sawmill's card is wrong (workers '{inspector.WorkersText}', hold {inspector.HoldLimit} '{inspector.HoldCell?.HoldText}', idle '{inspector.IdleText}')";
        }

        inspector.AddWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        inspector.Refresh();
        if (WorkCrews.Of(world, sawmill).Count != 1 || inspector.WorkersText.Split('\n').Length != 2)
        {
            return $"windows ui: '+' did not assign a worker (workers '{inspector.WorkersText}')";
        }

        // 25.10.2026: one worker per workshop, and the order shows the level's speed.
        if (!inspector.AddWorkerButton.Disabled || inspector.SpeedText.Length == 0 || !inspector.SpeedText.Contains("100", StringComparison.Ordinal))
        {
            return $"windows ui: a sawmill with its one worker must shut '+' and show its speed ('{inspector.SpeedText}')";
        }

        // The card's «+» of the hold raises the settlement's hold of boards by one step (the storage window shows the same number).
        inspector.HoldCell!.Stepper.Press(up: true);
        sim.Step(2);
        inspector.Refresh();
        int raised = hold + sim.Content.Labor.StockLimits[boards].Step;
        if (StockLimits.HoldOf(sim, boards) != raised || inspector.HoldCell.HoldText != raised.ToString(CultureInfo.InvariantCulture))
        {
            return $"windows ui: the card's «+» of the hold gave {StockLimits.HoldOf(sim, boards)} (expected {raised})";
        }

        // «Держать 0» switches the sawmill off; «−» frees its worker, and the card says the boards are at their hold.
        host.Send(new SetStockLimitCommand("lumber", 0));
        sim.Step(2);
        inspector.RemoveWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        inspector.Refresh();
        if (WorkCrews.Of(world, sawmill).Count != 0 || inspector.IdleText != inspector.Tr("ui.inspector.work.idle.limit_reached"))
        {
            return $"windows ui: '-' did not free the worker or the idle reason is wrong ('{inspector.IdleText}')";
        }

        host.Send(new SetStockLimitCommand("lumber", hold));
        sim.Step(2);
        inspector.Hide();
        GD.Print("Smoke work block: workers, the hold of the product and idle reason OK");
        return null;
    }

    // The mine's work block shows its vein. Wave 3 (MOT-003): the mine opens with the village — in the camp the build menu says so
    // and the placement is refused; a fourth resident and a town hall make the village, then the mine stands. Runs last: it
    // changes the residents and the center.
    private static string? CheckMine(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        var menu = root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
        menu.Refresh();
        BuildingUiSmoke.Give(host, "wood", 100);
        BuildingUiSmoke.Give(host, "stone", 60);
        if (Construction.CurrentEra(sim).Order < 2 && (menu.ReasonOf("mine").Length == 0 || BuildingUiSmoke.Place(host, "mine") != EntityId.None))
        {
            return $"windows ui: the mine must wait for the village (reason '{menu.ReasonOf("mine")}')";
        }

        while (Construction.SettlementPopulation(sim) < 4)
        {
            host.Send(new SpawnResidentCommand(string.Empty));
            sim.Step();
        }

        // Wave 5a: the town hall also needs the chief's fame (level 2).
        host.Send(new Core.Sim.DevFameCommand(sim.Content.Chief.LevelFame[1]));
        sim.Step();
        EntityId hall = BuildingUiSmoke.Place(host, "town_hall");
        for (int i = 0; i < 6000 && hall != EntityId.None && world.Buildings.Get(hall).State != BuildingState.Active; i++)
        {
            sim.Step();
        }

        EntityId mine = BuildingUiSmoke.Place(host, "mine");
        if (hall == EntityId.None || mine == EntityId.None)
        {
            return $"windows ui: no place for the town hall or the mine (era {Construction.CurrentEra(sim).Id})";
        }

        sim.Step(StorageTicks);
        inspector.Show(mine);
        (ResourceKind vein, _) = Mines.VeinUnder(sim.Content, world, world.Buildings.Get(mine));
        if (!inspector.WorkVisible || vein == ResourceKind.None
            || !inspector.ResourceText.Contains(BuildingText.ItemName(inspector, sim.Content, WorldNames.VeinName(vein)), StringComparison.Ordinal))
        {
            return $"windows ui: the mine does not show its vein ('{inspector.ResourceText}')";
        }

        inspector.Hide();
        GD.Print("Smoke mine: locked in the camp, the village opens it, the vein shows OK");
        return null;
    }

    private static string? CheckResidents(SimulationHost host, GameRoot root, ResidentsWindow residents, HubDock buttons, EntityId store)
    {
        CoreSimulation sim = host.Simulation;

        // Step 2 wave 2.6b: «Город» opens on «Склад»; its page bar leads to «Назначения» (the panel at the bottom) and to «Люди».
        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        buttons.Press(Hub.City);
        if (!storage.IsOpen || storage.PageBar?.Press(GameRoot.AssignPage) != true || root.Assignments is not { IsOpen: true } assign || storage.IsOpen
            || buttons.Active != Hub.City || assign.PageBar?.MarkedPage != GameRoot.AssignPage)
        {
            return $"windows ui: the tab «Назначения» of «Город» did not open the panel in place of «Склад» (open {root.Assignments?.IsOpen}, storage {storage.IsOpen})";
        }

        if (assign.PageBar.Press(GameRoot.ResidentsPage) != true || !residents.IsOpen || residents.ShownRows != Residents || assign.IsOpen)
        {
            return $"windows ui: «Люди» of «Город» shows {residents.ShownRows} rows (open {residents.IsOpen}, «Назначения» {assign.IsOpen})";
        }

        // The first resident that may chop (25.10.2026: a craftsman crafts only, its other buttons are shut).
        GameWorld world = sim.World!;
        EntityId first = world.Residents.Entities.ToArray()
            .First(r => WorkPriorities.Allows(sim.Content.Get<ProfessionDef>(world.Residents.Get(r).Profession), JobKind.Chop));
        ResidentsWindow.Row? row = residents.RowOf(first);
        if (row is null || row.NameText.Length == 0 || row.StateText.Length == 0 || row.HomeText.Length == 0 || row.ProfessionText.Length == 0
            || !row.HasFace || residents.SummaryText.Length == 0)
        {
            return "windows ui: a resident row (face, name, trade, state, home) or the summary is empty";
        }

        string? refusal = CheckRefusal(host, residents, first, store);
        if (refusal is not null)
        {
            return refusal;
        }

        residents.Close();
        residents.Focus(first);
        if (!residents.IsOpen || residents.RowOf(first) is null)
        {
            return "windows ui: Focus did not open the window on the resident";
        }

        residents.Close();
        residents.Open();
        var escape = new InputEventKey { Pressed = true, Keycode = Key.Escape };
        residents._Input(escape);
        if (residents.IsOpen)
        {
            return "windows ui: Esc did not close the residents window";
        }

        // Step 2 wave 2.7 (UX-03): one key per window — P (and J, H) mean nothing; K opens «Город» on its main page, also from «Люди», and
        // closes the window wherever it stands; C opens and closes «Летопись».
        residents._UnhandledInput(new InputEventKey { Pressed = true, PhysicalKeycode = Key.P });
        if (residents.IsOpen || root.HubKeys!.Press(Key.P) || root.HubKeys.Press(Key.J) || root.HubKeys.Press(Key.H))
        {
            return "windows ui: P, J or H still open a page (the pages have no keys of their own since step 2 wave 2.7)";
        }

        residents.Open();
        if (!root.HubKeys.Press(Key.K) || residents.IsOpen || storage.IsOpen || root.Hubs.Active is not null)
        {
            return $"windows ui: K on «Люди» did not close «Город» (people {residents.IsOpen}, storage {storage.IsOpen})";
        }

        root.HubKeys.Press(Key.K);
        if (!storage.IsOpen || buttons.Active != Hub.City)
        {
            return "windows ui: K did not open «Город» on «Склад»";
        }

        var hero = root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
        root.HubKeys.Press(Key.C);
        bool chronicle = hero.IsOpen && !storage.IsOpen && root.Hubs.Active == Hub.Chronicle;
        root.HubKeys.Press(Key.C);
        if (!chronicle || hero.IsOpen)
        {
            return $"windows ui: C did not open «Летопись» in place of «Город» and close it again (opened {chronicle}, open {hero.IsOpen})";
        }

        GD.Print($"Smoke residents window: {Residents} rows with faces, names, trades, states and homes; K and C open and close their windows OK");
        return null;
    }

    // The embassies (step 2 wave 2.6b: no tab of their own, they stand under the dossier of «Мир» beside the army): the window's button
    // opens the map with them and the army in sight (wave 2.6c: O and V no more), they list both races with their stance, the chosen one
    // shows reasons and settlements.
    private static string? CheckFactions(SimulationHost host, GameRoot root, HubDock buttons)
    {
        FactionsPane factions = root.Factions!;
        ArmyPane army = root.Army!;
        if (factions.IsOpen || army.IsOpen)
        {
            return "windows ui: the embassies and the army must start closed";
        }

        buttons.Press(Hub.World);
        buttons.Refresh();
        factions.Refresh();
        if (!factions.IsOpen || !army.IsOpen || buttons.Active != Hub.World || factions.ShownRows != FactionIds.Count(host.Content) - 1)
        {
            return $"windows ui: «Мир» did not show the army and the embassies with {FactionIds.Count(host.Content) - 1} rows (rows {factions.ShownRows}, army {army.IsOpen}, window {buttons.Active})";
        }

        // Step 2 wave 2.6c (CUT-33): V and O said what M says and are gone; «Мир» on the dock closes the map and its page opens it again.
        if (root.HubKeys!.Press(Key.V) || root.HubKeys.Press(Key.O) || !army.IsOpen || !factions.IsOpen)
        {
            return "windows ui: V or O still acts on «Мир» (M and the dock hold it)";
        }

        buttons.Press(Hub.World);
        buttons.Refresh();
        if (factions.IsOpen || army.IsOpen)
        {
            return "windows ui: «Мир» on the dock did not close it";
        }

        root.Hubs.Open(GameRoot.MapPage);
        if (!army.IsOpen || !factions.IsOpen)
        {
            return "windows ui: «Мир» did not open with the army and the embassies";
        }

        CoreSimulation sim = host.Simulation;
        if (!FactionIds.TryOfRace(host.Content, "orc", out byte orc) || !host.Content.TryGetId("debug", out DefId debug) || !RelationRules.Add(sim, FactionIds.Player, orc, debug, 0, 12))
        {
            return "windows ui: no orc faction or the relation shift was refused";
        }

        factions.Select(orc);
        string row = factions.RowText(orc - 1);
        if (!row.Contains("-68", StringComparison.Ordinal) || !factions.DetailsText.Contains("+12", StringComparison.Ordinal) || factions.Selected != orc)
        {
            return $"windows ui: the factions window does not show the shifted relation (row '{row}')";
        }

        root.Hubs.Page(GameRoot.MapPage)!.Close();
        GD.Print($"Smoke factions window: {factions.ShownRows} rows, details OK");
        return factions.IsOpen ? "windows ui: closing «Мир» did not close the embassies" : null;
    }

    // Step 2 wave 2.3г: a resident holding a load while the storages hold all they store (their capacity in units) shows why;
    // the room it gets back makes it a plain resident again.
    private static string? CheckRefusal(SimulationHost host, ResidentsWindow residents, EntityId first, EntityId store)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (!sim.Content.TryGetId("wood", out DefId wood) || !sim.Content.TryGetId("stone", out DefId stone))
        {
            return "windows ui: no wood or stone item";
        }

        sim.Step(2);
        int room = Storages.CapacityOf(sim.Content, world.Buildings.Get(store)) - Storages.TotalStored(world, store);
        ref Core.Heroes.Inventory stock = ref world.Inventories.Get(store);
        stock = stock.AddPile(stone, Math.Max(0, room));
        if (StorageFill.Capture(sim).Storages.Any(s => s.Used < s.Capacity))
        {
            return "windows ui: the smoke expects one storage, filled to its capacity";
        }

        world.Jobs.Set(first, ResidentJob.Idle(long.MaxValue) with { CarryItem = wood, CarryCount = 3 });
        residents.Refresh();
        string woodName = residents.Tr(sim.Content.Get<ItemDef>(wood).EffectiveNameKey);
        string text = residents.RowOf(first)?.StateText ?? string.Empty;
        string expected = string.Format(System.Globalization.CultureInfo.InvariantCulture, residents.Tr("ui.residents.state.load_full"), woodName);
        if (JobBoard.IdleReasonOf(sim, first).Cause != IdleCause.StoragesFull || text != expected)
        {
            return $"windows ui: a resident with a load the full storages have no room for shows '{text}' (expected '{expected}')";
        }

        stock = ref world.Inventories.Get(store);
        stock = stock.Remove(stone, Math.Max(0, room), out _);
        world.Jobs.Set(first, ResidentJob.Idle(0));
        sim.Step(2);
        residents.Refresh();
        if (JobBoard.IdleReasonOf(sim, first).Cause is IdleCause.StoragesFull)
        {
            return "windows ui: the resident still says the storages are full after they got room again";
        }

        GD.Print("Smoke residents window: the load without room says why OK");
        return null;
    }

    private static string? CheckStorage(SimulationHost host, GameRoot root, ResidentsWindow residents, StorageWindow storage, HubDock buttons, EntityId store)
    {
        CoreSimulation sim = host.Simulation;
        residents.Open();
        residents.PageBar!.Press(GameRoot.StoragePage);
        buttons.Refresh();
        if (!storage.IsOpen || residents.IsOpen || buttons.Active != Hub.City)
        {
            return "windows ui: the page «Склад» on «Люди» must turn «Город» to «Склад»";
        }

        if (storage.ButtonOf(store) is null || storage.ShownStorages < 1 || storage.Selected == EntityId.None || storage.FoodText.Length == 0)
        {
            return $"windows ui: the storage list is wrong ({storage.ShownStorages} rows, selected {storage.Selected})";
        }

        // Step 2 wave 2.3г: the chosen storage shows its fill in units, as Core counts it, and the foot the storages' total.
        storage.Select(store);
        storage.ShowTab(StorageWindow.StoragesTab);
        storage.Refresh();
        GameWorld world = sim.World!;
        int stored = Storages.TotalStored(world, store);
        int capacity = Storages.CapacityOf(sim.Content, world.Buildings.Get(store));
        string fillText = string.Format(System.Globalization.CultureInfo.InvariantCulture, storage.Tr("ui.inspector.storage_fill"), stored, capacity);
        if (capacity <= 0 || storage.DetailText != fillText || storage.DetailStateText.Length == 0)
        {
            return $"windows ui: the chosen storage shows '{storage.DetailText}' / '{storage.DetailStateText}', Core says {stored} of {capacity}";
        }

        StorageFill fill = StorageFill.Capture(sim);
        string total = string.Format(System.Globalization.CultureInfo.InvariantCulture, storage.Tr("ui.storage.cells"), fill.Used, fill.Capacity, fill.Storages.Count);
        storage.ShowTab(StorageWindow.StockTab);
        if (storage.CellsText != total)
        {
            return $"windows ui: the storage foot shows '{storage.CellsText}', Core says '{total}'";
        }

        if (CheckStockLimits(sim, storage) is { } gatherError)
        {
            return gatherError;
        }

        if (CheckSteward(host, residents, storage) is { } stewardError)
        {
            return stewardError;
        }

        int before = BackpackCount(sim, "wood");
        storage.DepositButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        int after = BackpackCount(sim, "wood");
        storage.Close();
        GD.Print($"Smoke storage window: {storage.ShownStorages} storages, fill in units, backpack wood {before} -> {after} OK");
        return after < before ? null : "windows ui: the deposit button did not empty the backpack";
    }

    // The stock limits of the storage window (wave 1b): one row per limit of the data with its hold; "−" on wood lowers its hold
    // by the step in Core, "+" raises it back.
    private static string? CheckStockLimits(CoreSimulation sim, StorageWindow storage)
    {
        StockLimitList list = storage.LimitList;
        if (!list.Limits.SequenceEqual(sim.Content.Labor.StockLimits.Select(l => l.Id)))
        {
            return $"windows ui: the stock limits show [{string.Join(", ", list.Limits)}], not the data's";
        }

        int wood = list.Limits.ToList().IndexOf("wood");
        int before = StockLimits.HoldOf(sim, wood);
        list.Press(wood, up: false);
        sim.Step(2);
        storage.Refresh();
        int lowered = StockLimits.HoldOf(sim, wood);
        if (lowered != before - sim.Content.Labor.StockLimits[wood].Step || list.HoldText(wood) != lowered.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            return $"windows ui: '−' on wood did not lower its hold by a step ({before} -> {lowered}, shown '{list.HoldText(wood)}')";
        }

        list.Press(wood, up: true);
        sim.Step(2);
        storage.Refresh();
        if (StockLimits.HoldOf(sim, wood) != before)
        {
            return "windows ui: '+' on wood did not raise its hold back";
        }

        GD.Print($"Smoke stock limits: {list.Limits.Count} limits, wood {before} -> {lowered} -> {before} OK");
        return null;
    }

    // Step 3a, wave 3а.6 (UX-09 «Староста»): the hold just set by hand is pinned (its lock shows it); the switch of «Люди» has four courses on
    // «ровно», «Строить» turns Core's course and the line says what it holds; the lock of wood gives it back (the steward sets it at once) and
    // pins it again; «Ровно» and the hold set back leave the game as it was.
    private static string? CheckSteward(SimulationHost host, ResidentsWindow residents, StorageWindow storage)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        StockLimitList list = storage.LimitList;
        int wood = list.Limits.ToList().IndexOf("wood");
        int hold = StockLimits.HoldOf(sim, wood);
        storage.Refresh();
        if (!world.IsPinned(wood) || !list.CellOf(wood).Pinned)
        {
            return "windows ui: a hold set by hand must be pinned and its lock show it";
        }

        residents.Refresh();
        if (residents.CourseSwitch is not { Count: 4, Selected: 0 } courses || residents.CourseTipText != residents.Tr("steward.course.steady.tip"))
        {
            return $"windows ui: «Люди» must show the steward's four courses on «ровно» ('{residents.CourseTipText}')";
        }

        courses.Press(1);
        sim.Step(2);
        residents.Refresh();
        int stone = sim.Content.Labor.LimitIndexOf("stone");
        if (world.StewardCourse != 1 || courses.Selected != 1 || StockLimits.HoldOf(sim, stone) != StewardRules.HoldFor(sim, stone)
            || !residents.CourseTipText.StartsWith(residents.Tr("steward.course.build.tip"), StringComparison.Ordinal) || StockLimits.HoldOf(sim, wood) != hold)
        {
            return $"windows ui: «Строить» must turn the steward's course and set the stone, not the pinned wood (course {world.StewardCourse}, '{residents.CourseTipText}')";
        }

        int builtStone = StockLimits.HoldOf(sim, stone);

        list.PressPin(wood);
        sim.Step(2);
        storage.Refresh();
        bool backToSteward = !world.IsPinned(wood) && !list.CellOf(wood).Pinned && StockLimits.HoldOf(sim, wood) == StewardRules.HoldFor(sim, wood);
        list.PressPin(wood);
        sim.Step(2);
        storage.Refresh();
        if (!backToSteward || !world.IsPinned(wood) || !list.CellOf(wood).Pinned)
        {
            return $"windows ui: the lock of wood must give it back to the steward and pin it again (back {backToSteward}, pinned {world.IsPinned(wood)})";
        }

        // As it was: «ровно», the hold of wood set back, nothing pinned.
        residents.ChooseCourse(0);
        host.Send(new SetStockLimitCommand("wood", hold));
        host.Send(new PinCommand("wood", EntityId.None, false));
        sim.Step(2);
        if (world.StewardCourse != 0 || world.IsPinned(wood) || StockLimits.HoldOf(sim, wood) != hold
            || StockLimits.HoldOf(sim, stone) != (world.IsPinned(stone) ? StockLimits.HoldOf(sim, stone) : sim.Content.Labor.StockLimits[stone].Hold))
        {
            return "windows ui: «Ровно» must give the holds back and the pin go";
        }

        GD.Print($"Smoke steward: 4 courses, «Строить» sets the stone {builtStone}, the pinned wood stays, its lock gives it back and pins it again; «Ровно» gives the stone {StockLimits.HoldOf(sim, stone)} back OK");
        return null;
    }

    private static int BackpackCount(CoreSimulation sim, string item)
    {
        GameWorld world = sim.World!;
        return sim.Content.TryGetId(item, out DefId id) && world.Inventories.TryGet(world.HeroEntity, out Inventory backpack) ? backpack.Count(id) : 0;
    }
}
