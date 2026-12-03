using Core.Buildings;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Assignments;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Production part of the smoke test (iteration 2, В5, 04_ui_design.md §C4 items 3 and 4; UI v2 wave 4): in a village with a working
/// sawmill and a standing stonecutter «Назначения» (J) shows the stonecutter with its reason under «Стоят» and both workshops under
/// «Мастерские» (the old window «Производство»); the building card orders with its ribbon («держать 7»), the lit mode pressed again
/// stops the order, a batch takes two clicks — the building, then «сделать»; the cycle time is in game hours, not seconds; a new
/// workshop shows the keep of its data. Returns null when everything passed, otherwise the reason.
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

        // A new workshop keeps the stock of its data or the settlement's hold of its product (ONB-010: it works without an order).
        int keep = WorkshopKeepState.StartingKeep(sim, Construction.DefOf(sim.Content, world.Buildings.Get(sawmill)));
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

        return CheckAssignments(host, root, sawmill, stonecutter) ?? CheckCard(host, root, sawmill);
    }

    // «Найти стоящую мастерскую» (the old window «Производство» is the filter «Мастерские» of «Назначения», UI v2 wave 4): J opens the
    // panel, «Стоят» shows the stonecutter with its reason, «Мастерские» both workshops; J closes it again.
    private static string? CheckAssignments(SimulationHost host, GameRoot root, EntityId sawmill, EntityId stonecutter)
    {
        if (root.Assignments is not { } panel)
        {
            return "production: no «Назначения»";
        }

        panel._UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.J, PhysicalKeycode = Key.J });
        if (!panel.IsOpen)
        {
            return "production: J did not open «Назначения»";
        }

        panel.ShowFilter(AssignmentsPanel.FilterIdle);
        WorkColumn? standing = panel.Columns.FirstOrDefault(c => c.Building == stonecutter);
        if (standing is null || standing.StateText != panel.Tr("ui.assign.reason.no_order") || panel.Columns.Any(c => c.Building == sawmill))
        {
            return $"production: «Стоят» must show the stonecutter with its reason, and only standing places ('{standing?.StateText}')";
        }

        panel.ShowFilter(AssignmentsPanel.FilterWorkshops);
        if (panel.Columns.Count != 2)
        {
            return $"production: «Мастерские» must show both workshops ({panel.Columns.Count})";
        }

        panel._UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.J, PhysicalKeycode = Key.J });
        return panel.IsOpen ? "production: J did not close «Назначения»" : null;
    }

    // The card's order: the time in game hours, «держать 7» from the ribbon, the lit mode again stops it, «сделать» in two clicks.
    private static string? CheckCard(SimulationHost host, GameRoot root, EntityId sawmill)
    {
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        root.Selection.Select(sawmill);
        inspector.Refresh();
        string time = inspector.OrderTimeText;
        if (!inspector.RecipeVisible || time.Length == 0 || time.EndsWith(" с", StringComparison.Ordinal) || time.EndsWith(" s", StringComparison.Ordinal))
        {
            return $"production: the card shows no order or the cycle time '{time}' is not in game hours";
        }

        // The ribbon's 7 keeps the mode the sawmill is in (it keeps its stock from the start).
        inspector.AmountRibbon.Press(7);
        host.Simulation.Step(2);
        Workshop shop = host.Simulation.World!.Workshops.Get(sawmill);
        if (shop.Keep != 7 || shop.Ordered != 0)
        {
            return $"production: the ribbon's 7 gave keep {shop.Keep}, order {shop.Ordered}";
        }

        inspector.PressMode(WorkshopUi.ModeKeep);
        host.Simulation.Step(2);
        if (host.Simulation.World.Workshops.Get(sawmill).HasOrder)
        {
            return "production: the lit «держать» pressed again left an order";
        }

        inspector.Refresh();
        if (inspector.OrderMode != WorkshopUi.ModeStop)
        {
            return $"production: the card shows mode {inspector.OrderMode} after the stop";
        }

        // «Заказать партию» = 2: the building, then «сделать» with the ribbon's number.
        int clicks = 0;
        root.Selection.Clear();
        root.Selection.Select(sawmill);
        clicks++;
        inspector.Refresh();
        inspector.PressMode(WorkshopUi.ModeMake);
        clicks++;
        host.Simulation.Step(2);
        shop = host.Simulation.World.Workshops.Get(sawmill);
        if (clicks != 2 || shop.Ordered != 7 || shop.Keep != 0)
        {
            return $"production: two clicks must order 7 (ordered {shop.Ordered}, keep {shop.Keep})";
        }

        inspector.Refresh();
        if (inspector.OrderMode != WorkshopUi.ModeMake || inspector.OrderAmount != 7 || inspector.Ribbon.Text.Length == 0)
        {
            return $"production: the card shows mode {inspector.OrderMode}, amount {inspector.OrderAmount}, state '{inspector.Ribbon.Text}'";
        }

        root.Selection.Clear();
        GD.Print("Smoke production: J opens «Назначения» with «Стоят» and «Мастерские», the card keeps 7 and stops, a batch in 2 clicks, time in hours OK");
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
