using Core.Buildings;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Production part of the smoke test (iteration 2, В5, 04_ui_design.md §B2 and the click metric §C4, items 3 and 4): in a
/// village with a working sawmill and a standing stonecutter the window «Производство» opens with one press of P on the filter
/// «стоят» with the stonecutter and its reason (1 click instead of one per workshop); a batch is ordered with two clicks — the
/// building, then «Сделать N» with the last number (instead of 3 and typing); «Держать N» sends the keep, «Стоп» clears it; the
/// cycle time is in game hours, not seconds; a new workshop shows the keep of its data. Returns null when everything passed,
/// otherwise the reason.
/// </summary>
public static class ProductionSmoke
{
    private const int MapSize = 64;
    private const ulong VeinSeed = 214; // the seed of WindowsUiSmoke: a spot for the village near the start
    private const string Folder = "user://smoke_production";
    private const int StepLimit = 6000;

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
                return "production: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(VeinSeed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "production: new game did not start " + startError;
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
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (Village(host) is { } villageError)
        {
            return villageError;
        }

        BuildingUiSmoke.Give(host, "wood", 100);
        BuildingUiSmoke.Give(host, "stone", 60);
        EntityId sawmill = BuildingUiSmoke.Place(host, "sawmill");
        EntityId stonecutter = BuildingUiSmoke.Place(host, "stonecutter");
        if (sawmill == EntityId.None || stonecutter == EntityId.None)
        {
            return "production: no place for the sawmill or the stonecutter";
        }

        if (!StepUntil(sim, () => world.Buildings.Get(sawmill).State == BuildingState.Active && world.Buildings.Get(stonecutter).State == BuildingState.Active))
        {
            return "production: the workshops were not built";
        }

        // A new workshop keeps the stock of its data (ONB-010: it works without an order).
        int keep = Construction.DefOf(sim.Content, world.Buildings.Get(sawmill)).Levels[0].Work?.KeepDefault ?? 0;
        if (keep <= 0 || world.Workshops.Get(sawmill).Keep != keep)
        {
            return $"production: a new sawmill keeps {world.Workshops.Get(sawmill).Keep}, the data says {keep}";
        }

        // Wood for the sawmill in the storage, a craftsman at it; the stonecutter is stopped, so it stands («нет заказа»).
        EntityId storage = world.Buildings.Entities.ToArray().FirstOrDefault(b => Storages.IsAvailableStorage(sim, b));
        BuildingUiSmoke.Give(host, "wood", 60);
        host.Send(new DepositHeroItemsCommand(storage));
        host.Send(new SetWorkshopOrderCommand(stonecutter, 0));
        host.Send(new SpawnResidentCommand("craftsman"));
        sim.Step(2);
        host.Send(new AssignWorkerCommand(sawmill, 1));
        sim.Step(30);

        var window = new ProductionWindow { Name = "ProductionWindowSmoke" };
        root.UiRoot.AddChild(window);
        try
        {
            window.Bind(host);
            return CheckWindow(host, window, sawmill, stonecutter) ?? CheckInspector(host, root, sawmill);
        }
        finally
        {
            root.UiRoot.RemoveChild(window);
            window.QueueFree();
        }
    }

    // «Найти стоящую мастерскую» = 1: P opens the window on «стоят» with the stonecutter and its reason; the tabs count.
    private static string? CheckWindow(SimulationHost host, ProductionWindow window, EntityId sawmill, EntityId stonecutter)
    {
        int clicks = 0;
        window._UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.P, PhysicalKeycode = Key.P });
        clicks++;
        if (!window.IsOpen || window.Filter != ProductionWindow.FilterIdle || clicks != 1)
        {
            return $"production: P must open the window on «стоят» (open {window.IsOpen}, filter {window.Filter})";
        }

        ProductionRow? standing = window.RowOf(stonecutter);
        if (standing is null || standing.Status.Text != standing.Tr("ui.inspector.work.idle.no_order") || window.ShownRows.Any(r => r.Status.Kind != StatusKind.Bad))
        {
            return $"production: «стоят» must show the stonecutter with its reason, and only standing workshops ('{standing?.Status.Text}')";
        }

        window.ShowFilter(ProductionWindow.FilterAll);
        ProductionRow? row = window.RowOf(sawmill);
        if (row is null || window.ShownRows.Count() != 2 || window.Tabs?.Tabs[ProductionWindow.FilterIdle].Text is null)
        {
            return $"production: «все» must show both workshops ({window.ShownRows.Count()})";
        }

        // The time of a cycle in game hours and minutes, never in seconds (04 §B2 item 5).
        string time = row.Card.TimeText;
        if (time.Length == 0 || time.EndsWith(" с", StringComparison.Ordinal) || time.EndsWith(" s", StringComparison.Ordinal))
        {
            return $"production: the cycle time '{time}' is not in game hours";
        }

        // The modes of the window's card: «Держать 7», then «Стоп».
        row.Card.Amount.Type("7");
        row.Card.Modes.Press(WorkshopUi.ModeKeep);
        host.Simulation.Step(2);
        Workshop shop = host.Simulation.World!.Workshops.Get(sawmill);
        if (shop.Keep != 7 || shop.Ordered != 0)
        {
            return $"production: «Держать 7» gave keep {shop.Keep}, order {shop.Ordered}";
        }

        row.Card.Modes.Press(WorkshopUi.ModeStop);
        host.Simulation.Step(2);
        if (host.Simulation.World.Workshops.Get(sawmill).HasOrder)
        {
            return "production: «Стоп» left an order";
        }

        window.Refresh();
        if (row.Card.Modes.Selected != WorkshopUi.ModeStop)
        {
            return $"production: the card shows mode {row.Card.Modes.Selected} after «Стоп»";
        }

        window._UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.P, PhysicalKeycode = Key.P });
        return window.IsOpen ? "production: P did not close the window" : null;
    }

    // «Заказать партию» = 2: the building on the map, then «Сделать N» of its card (the number the stepper shows).
    private static string? CheckInspector(SimulationHost host, GameRoot root, EntityId sawmill)
    {
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        int clicks = 0;
        root.Selection.Select(sawmill);
        clicks++;
        inspector.Refresh();
        long amount = inspector.WorkRecipe.Amount.Value;
        inspector.WorkRecipe.Modes.Press(WorkshopUi.ModeMake);
        clicks++;
        host.Simulation.Step(2);
        Workshop shop = host.Simulation.World!.Workshops.Get(sawmill);
        if (!inspector.RecipeVisible || clicks != 2 || amount < 1 || shop.Ordered != amount || shop.Keep != 0)
        {
            return $"production: two clicks must order {amount} (ordered {shop.Ordered}, keep {shop.Keep})";
        }

        inspector.Refresh();
        if (inspector.WorkRecipe.Modes.Selected != WorkshopUi.ModeMake || inspector.WorkRecipe.CounterText.Length == 0)
        {
            return $"production: the inspector's card shows mode {inspector.WorkRecipe.Modes.Selected}, counter '{inspector.WorkRecipe.CounterText}'";
        }

        root.Selection.Clear();
        GD.Print($"Smoke production: P opens «стоят» in 1, a batch of {amount} in 2 clicks, keep and stop, time in hours OK");
        return null;
    }

    // A village (the stonecutter's era): four residents, the chief's fame, the town hall.
    private static string? Village(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        BuildingUiSmoke.Give(host, "wood", 10);
        if (BuildingUiSmoke.Place(host, "campfire") == EntityId.None)
        {
            return "production: no place for the campfire";
        }

        sim.Step(150);
        BuildingUiSmoke.Give(host, "wood", 200);
        BuildingUiSmoke.Give(host, "stone", 100);
        if (BuildingUiSmoke.Place(host, "storage") == EntityId.None || BuildingUiSmoke.Place(host, "house") == EntityId.None)
        {
            return "production: no place for the storage or the house";
        }

        sim.Step(400);
        while (Construction.SettlementPopulation(sim) < 4)
        {
            host.Send(new SpawnResidentCommand(string.Empty));
            sim.Step();
        }

        host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[1]));
        sim.Step();
        EntityId hall = BuildingUiSmoke.Place(host, "town_hall");
        return hall == EntityId.None || !StepUntil(sim, () => world.Buildings.Get(hall).State == BuildingState.Active)
            ? $"production: the town hall did not stand (era {Construction.CurrentEra(sim).Id})"
            : null;
    }

    private static bool StepUntil(CoreSimulation sim, Func<bool> done)
    {
        for (int i = 0; i < StepLimit; i++)
        {
            if (done())
            {
                return true;
            }

            sim.Step();
        }

        return done();
    }
}
