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
        WindowButtons buttons = root.Hud.Buttons;
        CoreSimulation sim = host.Simulation;

        if (residents.IsOpen || storage.IsOpen || residents.MouseFilter != Control.MouseFilterEnum.Stop || storage.MouseFilter != Control.MouseFilterEnum.Stop
            || buttons.MouseFilter != Control.MouseFilterEnum.Stop)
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

    // The trade window (M5 slice C2): the HUD button and T open it, without a caravan it says so; a developer's caravan stands at
    // the storage (toast, wagon on the map, mark on the minimap, lit button), a buy button takes the gold and brings the goods, and
    // a deal Core refuses comes back as a toast.
    private static string? CheckTrade(SimulationHost host, GameRoot root, WindowButtons buttons)
    {
        var trade = root.GetNode<TradeWindow>("Ui/Root/TradeWindow");
        if (trade.IsOpen || trade.MouseFilter != Control.MouseFilterEnum.Stop)
        {
            return "windows ui: the trade window must start closed and stop the mouse";
        }

        buttons.TradeButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!trade.IsOpen || !trade.ShowsNoCaravan || trade.ShownBuyRows != 0)
        {
            return "windows ui: the Trade button did not open the window, or it shows goods without a caravan";
        }

        // Without a caravan the window says when the next one comes (or what stops it) instead of staying empty.
        string nextHead = trade.Tr("ui.trade.next").Split('{')[0];
        string blockedHead = trade.Tr("ui.trade.blocked").Split('{')[0];
        if (trade.NoneText.Length == 0 || !(trade.NoneText.Contains(nextHead, StringComparison.Ordinal) || trade.NoneText.Contains(blockedHead, StringComparison.Ordinal)))
        {
            return $"windows ui: the empty trade window does not say when the next caravan comes ('{trade.NoneText}')";
        }

        if (trade.Quantity != TradeWindow.Quantities[0])
        {
            return "windows ui: the trade quantity must start at x1";
        }

        trade.Close();
        var key = new InputEventKey { Pressed = true, PhysicalKeycode = Key.T };
        trade._UnhandledInput(key);
        if (!trade.IsOpen)
        {
            return "windows ui: T did not open the trade window";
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
                || buttons.TradeButton.ThemeTypeVariation != UiTheme.CaravanButton || !buttons.Pulsing)
            {
                return "windows ui: the caravan has no wagon on the map, no mark on the minimap or the Trade button is not lit";
            }

            if (!sim.Content.TryGetId("wood", out DefId wood))
            {
                return "windows ui: no wood item";
            }

            int gold = Core.Trade.TradeRules.GoldOf(sim);
            int before = Construction.CountAvailable(sim, wood);
            trade.ChooseQuantity(10);
            trade.Refresh();
            // Wave 3 (К11): the price is the market's today, one lot of ten wood; the row shows the same total.
            Core.Trade.TradeRules.CheckBuy(sim, "wood", 10, out int price);
            if (price <= 0 || !(trade.BuyButton("wood")!.Text.Contains($"= {price} ", StringComparison.Ordinal)))
            {
                return $"windows ui: the wood row does not show the market's price {price} ('{trade.BuyButton("wood")!.Text}')";
            }

            trade.BuyButton("wood")!.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(1);
            if (Construction.CountAvailable(sim, wood) != before + 10 || Core.Trade.TradeRules.GoldOf(sim) != gold - price)
            {
                return $"windows ui: buying 10 wood did not take {price} gold and bring the wood (gold {gold} -> {Core.Trade.TradeRules.GoldOf(sim)})";
            }

            // 50 bread from a village's caravan that carries 30: Core refuses, the toast says why, nothing is paid.
            trade.ChooseQuantity(50);
            int left = Core.Trade.TradeRules.GoldOf(sim);
            trade.BuyButton("bread")!.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(1);
            trade._Process(0);
            string refused = BuildingText.Format(trade, "event.trade.refused.no_stock", 50 * sim.Content.Trade.GoodOf("bread")!.Buy);
            if (Core.Trade.TradeRules.GoldOf(sim) != left || !toasts.Contains(refused) || trade.RefusalText.Length == 0)
            {
                return $"windows ui: a refused deal did not come back as the toast '{refused}'";
            }

            // The "Specialists" tab (M5 slice C4): a row per specialist of the data; at a caravan poaching says "only in a town"
            // in grey, and a press comes back as that refusal's toast.
            trade.ShowTab(true);
            trade.Refresh();
            string notInTown = BuildingText.Format(trade, "event.trade.refused.not_in_town", 0);
            if (!trade.ShowsSpecialistsTab || trade.ShownPoachRows != sim.Content.Trade.Specialists.Count || trade.PoachReason(0) != notInTown)
            {
                return $"windows ui: the Specialists tab shows {trade.ShownPoachRows} poaching rows, reason '{trade.PoachReason(0)}'";
            }

            trade.PoachButton(0)!.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(1);
            trade._Process(0);
            if (Core.Trade.TradeRules.GoldOf(sim) != left || !toasts.Contains(notInTown))
            {
                return $"windows ui: a refused poaching did not come back as the toast '{notInTown}'";
            }

            trade.ShowTab(false);
        }
        finally
        {
            host.Toast -= toasts.Add;
        }

        trade._UnhandledInput(key);
        GD.Print($"Smoke trade window: {trade.ShownBuyRows} goods for sale, {trade.ShownSellRows} bought, {trade.ShownPoachRows} poaching rows, deal and refusals OK");
        return trade.IsOpen ? "windows ui: T did not close the trade window" : null;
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

        // Iteration 2 (В5): a new sawmill keeps the stock of its data («Держать N»), shown on its recipe card.
        inspector.Show(sawmill);
        Game.Ui.Kit.RecipeCard card = inspector.WorkRecipe;
        if (!inspector.WorkVisible || inspector.WorkersText.Length == 0 || !inspector.RecipeVisible || card.Modes.Selected != WorkshopUi.ModeKeep
            || card.Amount.Value != world.Workshops.Get(sawmill).Keep || inspector.IdleText.Length == 0
            || !inspector.RemoveWorkerButton.Disabled || inspector.AddWorkerButton.Disabled)
        {
            return $"windows ui: the sawmill work block is wrong (workers '{inspector.WorkersText}', mode {card.Modes.Selected}, idle '{inspector.IdleText}')";
        }

        inspector.AddWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        inspector.Refresh();
        if (WorkCrews.Of(world, sawmill).Count != 1 || inspector.WorkersText.Split('\n').Length != 2)
        {
            return $"windows ui: '+' did not assign a worker (workers '{inspector.WorkersText}')";
        }

        // 25.10.2026: one worker per workshop, and the work block shows the level's speed.
        if (!inspector.AddWorkerButton.Disabled || inspector.SpeedText.Length == 0 || !inspector.SpeedText.Contains("100", StringComparison.Ordinal))
        {
            return $"windows ui: a sawmill with its one worker must shut '+' and show its speed ('{inspector.SpeedText}')";
        }

        card.Modes.Press(WorkshopUi.ModeUnlimited);
        sim.Step(2);
        inspector.Refresh();
        if (!world.Workshops.Get(sawmill).IsUnlimited || card.Modes.Selected != WorkshopUi.ModeUnlimited || card.CounterText != inspector.Tr("ui.production.unlimited_note"))
        {
            return $"windows ui: «Бесконечно» did not make the order unlimited ('{card.CounterText}')";
        }

        card.Amount.Type("5");
        card.Modes.Press(WorkshopUi.ModeMake);
        sim.Step(2);
        inspector.Refresh();
        if (world.Workshops.Get(sawmill).Ordered != 5 || card.Modes.Selected != WorkshopUi.ModeMake)
        {
            return "windows ui: «Сделать N» did not order 5 cycles";
        }

        card.Modes.Press(WorkshopUi.ModeStop);
        sim.Step(2);
        inspector.Refresh();
        if (world.Workshops.Get(sawmill).HasOrder || card.Modes.Selected != WorkshopUi.ModeStop)
        {
            return $"windows ui: «Стоп» did not remove the order (mode {card.Modes.Selected})";
        }

        inspector.RemoveWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        inspector.Refresh();
        if (WorkCrews.Of(world, sawmill).Count != 0 || inspector.IdleText != inspector.Tr("ui.inspector.work.idle.no_order"))
        {
            return $"windows ui: '-' did not free the worker or the idle reason is wrong ('{inspector.IdleText}')";
        }

        inspector.Hide();
        GD.Print("Smoke work block: workers, orders and idle reason OK");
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

    private static string? CheckResidents(SimulationHost host, GameRoot root, ResidentsWindow residents, WindowButtons buttons, EntityId store)
    {
        CoreSimulation sim = host.Simulation;
        buttons.ResidentsButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!residents.IsOpen || residents.ShownRows != Residents)
        {
            return $"windows ui: the residents window shows {residents.ShownRows} rows (open {residents.IsOpen})";
        }

        // The first resident that may chop (25.10.2026: a craftsman crafts only, its other buttons are shut).
        GameWorld world = sim.World!;
        EntityId first = world.Residents.Entities.ToArray()
            .First(r => WorkPriorities.Allows(sim.Content.Get<ProfessionDef>(world.Residents.Get(r).Profession), JobKind.Chop));
        ResidentsWindow.Row? row = residents.RowOf(first);
        if (row is null || row.NameText.Length == 0 || row.StateText.Length == 0 || row.HomeText.Length == 0 || row.Profession.Text.Length == 0
            || row.Priorities.Length != JobKinds.WorkTypes.Count || residents.SummaryText.Length == 0)
        {
            return "windows ui: a resident row or the summary is empty";
        }

        int chop = JobKinds.WorkTypes.ToList().IndexOf(JobKind.Chop);
        int craft = JobKinds.WorkTypes.ToList().IndexOf(JobKind.Craft);

        // A craftsman (the work block's went back to the laborers with "−", wave 1b, so one is spawned): only its craft button is open.
        EntityId craftsman = world.Residents.Entities.ToArray()
            .FirstOrDefault(r => WorkPriorities.IsCraftsman(sim.Content.Get<ProfessionDef>(world.Residents.Get(r).Profession)), EntityId.None);
        if (craftsman == EntityId.None)
        {
            host.Send(new SpawnResidentCommand("craftsman"));
            sim.Step();
            residents.Refresh();
            craftsman = world.Residents.Entities.ToArray()
                .FirstOrDefault(r => WorkPriorities.IsCraftsman(sim.Content.Get<ProfessionDef>(world.Residents.Get(r).Profession)), EntityId.None);
        }
        if (craftsman == EntityId.None || residents.RowOf(craftsman) is not { } craftRow || !craftRow.Priorities[chop].Disabled || craftRow.Priorities[craft].Disabled
            || row.Priorities[chop].Disabled)
        {
            return "windows ui: a craftsman's gathering buttons must be shut and its craft button open, and other residents' open";
        }

        int before = world.Residents.Get(first).Priorities.Get(JobKind.Chop);
        row.Priorities[chop].EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        int expected = (before + 1) % (WorkPriorities.Max + 1);
        int after = world.Residents.Get(first).Priorities.Get(JobKind.Chop);
        residents.Refresh();
        if (after != expected || row.Priorities[chop].Text != (expected == 0 ? "-" : expected.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        {
            return $"windows ui: the priority went {before} -> {after} (expected {expected}), button '{row.Priorities[chop].Text}'";
        }

        // The profession drop-down: an ordinary profession other than the current one.
        // 25.10.2026: the list holds no soldier's profession (soldiers are recruited), so its items are the working ones.
        List<ProfessionDef> ordinary = sim.Content.Professions.Where(p => p.Kind == "ordinary" && !WorkPriorities.IsSoldier(p)).ToList();
        DefId current = world.Residents.Get(first).Profession;
        int pick = ordinary.FindIndex(p => sim.Content.TryGetId(p.Id, out DefId id) && id != current);
        row.Profession.EmitSignal(MenuButton.SignalName.AboutToPopup);
        row.Profession.GetPopup().EmitSignal(PopupMenu.SignalName.IdPressed, (long)pick);
        sim.Step(2);
        residents.Refresh();
        DefId chosen = world.Residents.Get(first).Profession;
        if (!sim.Content.TryGetId(ordinary[pick].Id, out DefId expectedProfession) || chosen != expectedProfession)
        {
            return "windows ui: the profession drop-down did not change the profession";
        }

        string? refusal = CheckRefusal(host, root, residents, first, store);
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

        var key = new InputEventKey { Pressed = true, PhysicalKeycode = Key.J };
        residents._UnhandledInput(key);
        if (!residents.IsOpen)
        {
            return "windows ui: J did not open the residents window";
        }

        residents._UnhandledInput(key);
        GD.Print($"Smoke residents window: {Residents} rows, priority {before} -> {after}, profession changed OK");
        return residents.IsOpen ? "windows ui: J did not close the residents window" : null;
    }

    // The factions window: the O key and the HUD button open it, it lists both races with their stance, the chosen one shows reasons and settlements.
    private static string? CheckFactions(SimulationHost host, GameRoot root, WindowButtons buttons)
    {
        var factions = root.GetNode<FactionsWindow>("Ui/Root/FactionsWindow");
        if (factions.IsOpen || factions.MouseFilter != Control.MouseFilterEnum.Stop)
        {
            return "windows ui: the factions window must start closed and stop the mouse";
        }

        buttons.FactionsButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!factions.IsOpen || factions.ShownRows != FactionIds.Count(host.Content) - 1)
        {
            return $"windows ui: the Factions button did not open the window with {FactionIds.Count(host.Content) - 1} rows (rows {factions.ShownRows})";
        }

        factions.Close();
        var key = new InputEventKey { Pressed = true, PhysicalKeycode = Key.O };
        factions._UnhandledInput(key);
        if (!factions.IsOpen)
        {
            return "windows ui: O did not open the factions window";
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

        factions._UnhandledInput(key);
        GD.Print($"Smoke factions window: {factions.ShownRows} rows, details OK");
        return factions.IsOpen ? "windows ui: O did not close the factions window" : null;
    }

    // A resident holding a load that no storage takes shows why, and the warning becomes a toast.
    private static string? CheckRefusal(SimulationHost host, GameRoot root, ResidentsWindow residents, EntityId first, EntityId store)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var messages = root.GetNode<ResidentMessages>("Ui/Root/ResidentMessages");
        messages.Poll(ResidentMessages.GapSeconds);
        var toasts = new List<string>();
        host.Toast += toasts.Add;
        host.Send(new SetStorageFilterCommand(store, 0));

        sim.Step(2);
        if (!sim.Content.TryGetId("wood", out DefId wood))
        {
            return "windows ui: no wood item";
        }

        world.Jobs.Set(first, ResidentJob.Idle(long.MaxValue) with { CarryItem = wood, CarryCount = 3 });
        residents.Refresh();
        string woodName = residents.Tr(sim.Content.Get<ItemDef>(wood).EffectiveNameKey);
        string text = residents.RowOf(first)?.StateText ?? string.Empty;
        string expected = string.Format(System.Globalization.CultureInfo.InvariantCulture, residents.Tr("ui.residents.state.load_filtered"), woodName);
        if (JobBoard.LoadRefusal(sim, first) != StorageRefusal.Filtered || text != expected)
        {
            return $"windows ui: a resident with an unplaceable load shows '{text}' (expected '{expected}')";
        }

        // The idle resident looks for a place again and Core warns (at most once a game day per item).
        world.Jobs.Set(first, ResidentJob.Idle(0) with { CarryItem = wood, CarryCount = 3 });
        sim.Step(40);
        for (int i = 0; i < ResidentMessages.QueueLimit; i++)
        {
            messages.Poll(ResidentMessages.GapSeconds); // other toasts (a trade change, wave 1b) may stand before it in the queue
        }

        host.Toast -= toasts.Add;
        string toast = string.Format(System.Globalization.CultureInfo.InvariantCulture, messages.Tr(ResidentMessages.ItemRefusedKey), woodName);
        if (!toasts.Contains(toast))
        {
            return $"windows ui: the item-refused toast '{toast}' was not shown";
        }

        host.Send(new SetStorageFilterCommand(store, ItemCategories.AllMask));

        world.Jobs.Set(first, ResidentJob.Idle(0));
        sim.Step(2);
        residents.Refresh();
        GD.Print("Smoke residents window: undeliverable load status and toast OK");
        return null;
    }

    private static string? CheckStorage(SimulationHost host, GameRoot root, ResidentsWindow residents, StorageWindow storage, WindowButtons buttons, EntityId store)
    {
        CoreSimulation sim = host.Simulation;
        residents.Open();
        buttons.StorageButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!storage.IsOpen || residents.IsOpen)
        {
            return "windows ui: opening the storage window must close the residents window";
        }

        if (storage.ButtonOf(store) is null || storage.ShownStorages < 1 || storage.Selected == EntityId.None || storage.FoodText.Length == 0)
        {
            return $"windows ui: the storage list is wrong ({storage.ShownStorages} rows, selected {storage.Selected})";
        }

        storage.Select(store);
        int foodBit = ItemCategories.BitOf(ItemCategories.Food);
        Button food = storage.CategoryButtons[ItemCategories.All.ToList().IndexOf(ItemCategories.Food)];
        if (!food.ButtonPressed || Storages.FilterOf(sim.World!, store) != ItemCategories.AllMask)
        {
            return "windows ui: a new storage must accept every category";
        }

        string foodName = storage.Tr("ui.storage.category." + ItemCategories.Food).ToLowerInvariant();
        if (storage.AcceptsText != StorageWindow.FormatAccepts(storage, ItemCategories.AllMask) || !storage.AcceptsText.Contains(foodName, StringComparison.Ordinal))
        {
            return $"windows ui: the accepts line '{storage.AcceptsText}' does not list every category";
        }

        food.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        storage.Refresh();
        if ((Storages.FilterOf(sim.World!, store) & foodBit) != 0 || food.ButtonPressed)
        {
            return "windows ui: the food switch did not remove food from the filter";
        }

        if (storage.AcceptsText != StorageWindow.FormatAccepts(storage, ItemCategories.AllMask & ~foodBit) || storage.AcceptsText.Contains(foodName, StringComparison.Ordinal))
        {
            return $"windows ui: the accepts line '{storage.AcceptsText}' still lists food after it was switched off";
        }

        string nothing = StorageWindow.FormatAccepts(storage, 0);
        if (nothing == storage.AcceptsText || nothing.Contains(foodName, StringComparison.Ordinal))
        {
            return $"windows ui: an empty filter must read as accepting nothing, got '{nothing}'";
        }

        food.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        storage.Refresh();
        if (Storages.FilterOf(sim.World!, store) != ItemCategories.AllMask || storage.AcceptsText != StorageWindow.FormatAccepts(storage, ItemCategories.AllMask))
        {
            return "windows ui: the second press did not restore the filter and the accepts line";
        }

        if (CheckStockLimits(sim, storage) is { } gatherError)
        {
            return gatherError;
        }

        int before = BackpackCount(sim, "wood");
        storage.DepositButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        int after = BackpackCount(sim, "wood");
        storage.Close();
        GD.Print($"Smoke storage window: {storage.ShownStorages} storages, filter toggled, backpack wood {before} -> {after} OK");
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

    private static int BackpackCount(CoreSimulation sim, string item)
    {
        GameWorld world = sim.World!;
        return sim.Content.TryGetId(item, out DefId id) && world.Inventories.TryGet(world.HeroEntity, out Inventory backpack) ? backpack.Count(id) : 0;
    }
}
