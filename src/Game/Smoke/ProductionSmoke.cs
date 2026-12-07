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
/// Production part of the smoke test (iteration 2, В5, 04_ui_design.md §C4 items 3 and 4; UI v2 wave 4; step 2 wave 2.3в, CUT-01: one
/// production knob): a new workshop works at once by the «держать N» of its product; in a village with a working sawmill and a
/// stonecutter switched off by «держать 0» of the blocks, «Назначения» (J) leaves the stonecutter out of «Стоят» (it waits on purpose)
/// and shows both workshops under «Мастерские»; the building card shows the hold of its product and changes it in two clicks — the
/// building, then «−» — the same number the storage window shows; the cycle time is in game hours, not seconds. Returns null when
/// everything passed, otherwise the reason.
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

        // A new workshop works by the hold of its product at once (ONB-010: no order to give first).
        Core.Content.RecipeDef recipe = sim.Content.Get<Core.Content.RecipeDef>(world.Workshops.Get(sawmill).Recipe);
        if (Core.Jobs.JobBoard.CyclesWanted(sim, recipe) <= 0)
        {
            return "production: a new sawmill wants no cycle under the hold of its boards";
        }

        // Wood for the sawmill in the storage, a craftsman at it; the stonecutter is switched off by «держать 0» of the blocks.
        EntityId storage = world.Buildings.Entities.ToArray().FirstOrDefault(b => Storages.IsAvailableStorage(sim, b));
        BuildingUiSmoke.Give(host, "wood", 60);
        host.Send(new DepositHeroItemsCommand(storage));
        host.Send(new SetStockLimitCommand("stone_block", 0));
        host.Send(new SpawnResidentCommand("craftsman"));
        sim.Step(2);
        host.Send(new AssignWorkerCommand(sawmill, 1));
        sim.Step(30);

        return CheckAssignments(host, root, sawmill, stonecutter) ?? CheckCard(host, root, sawmill);
    }

    // «Найти стоящую мастерскую» (the old window «Производство» is the filter «Мастерские» of «Назначения», UI v2 wave 4): J means nothing
    // since step 2 wave 2.7 (one key per window); K opens «Город» and its tab «Назначения» the panel; «Стоят» leaves out both workshops (the
    // sawmill works, the stonecutter is switched off on purpose), «Мастерские» shows both, the stonecutter with «держать 0»; K closes the
    // window with the panel.
    private static string? CheckAssignments(SimulationHost host, GameRoot root, EntityId sawmill, EntityId stonecutter)
    {
        if (root.Assignments is not { } panel || root.HubKeys is not { } keys)
        {
            return "production: no «Назначения» or no window keys";
        }

        panel._UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.J, PhysicalKeycode = Key.J });
        if (panel.IsOpen)
        {
            return "production: J still opens «Назначения» (the pages have no keys of their own since step 2 wave 2.7)";
        }

        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        if (!keys.Press(Key.K) || !storage.IsOpen || storage.PageBar is not { } pages || !pages.Press(GameRoot.AssignPage) || !panel.IsOpen)
        {
            return $"production: K and the tab «Назначения» did not open the panel (window {storage.IsOpen}, panel {panel.IsOpen})";
        }

        panel.ShowFilter(AssignmentsPanel.FilterIdle);
        if (panel.Columns.Any(c => c.Building == stonecutter || c.Building == sawmill))
        {
            return "production: «Стоят» must leave out a working sawmill and a stonecutter switched off by «держать 0»";
        }

        panel.ShowFilter(AssignmentsPanel.FilterWorkshops);
        WorkColumn? off = panel.Columns.FirstOrDefault(c => c.Building == stonecutter);
        if (panel.Columns.Count != 2 || off is null || !off.StateText.Contains(panel.Tr("ui.assign.state.off"), StringComparison.Ordinal))
        {
            return $"production: «Мастерские» must show both workshops, the stonecutter switched off ({panel.Columns.Count}, '{off?.StateText}')";
        }

        // Step 3a, wave 3а.6 (UX-09): the lock of a workshop's column pins its crew in Core, a second press gives it back to the steward.
        WorkColumn? mill = panel.Columns.FirstOrDefault(c => c.Building == sawmill);
        if (mill is null || !mill.Pin.Visible || mill.Pin.ButtonPressed)
        {
            return "production: the sawmill's column must show a free lock";
        }

        CoreSimulation sim = host.Simulation;
        panel.PressPin(sawmill);
        sim.Step(2);
        panel.Refresh();
        bool pinned = sim.World!.IsPinned(sawmill) && mill.Pin.ButtonPressed;
        panel.PressPin(sawmill);
        sim.Step(2);
        panel.Refresh();
        if (!pinned || sim.World.IsPinned(sawmill) || mill.Pin.ButtonPressed)
        {
            return $"production: the lock must pin the sawmill's crew and give it back (pinned {pinned}, now {sim.World.IsPinned(sawmill)})";
        }

        GD.Print("Smoke steward pin: the sawmill's lock pins its crew in Core and gives it back OK");
        keys.Press(Key.K);
        return panel.IsOpen ? "production: K did not close «Город» with «Назначения»" : null;
    }

    // The card's hold: the time in game hours, the «держать N» of the product (the storage window's number), «−» in two clicks — the
    // building, then the button — lowers the settlement's hold by one step, «держать 0» switches the sawmill off.
    private static string? CheckCard(SimulationHost host, GameRoot root, EntityId sawmill)
    {
        CoreSimulation sim = host.Simulation;
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        root.Selection.Select(sawmill);
        inspector.Refresh();
        string time = inspector.OrderTimeText;
        if (!inspector.RecipeVisible || time.Length == 0 || time.EndsWith(" с", StringComparison.Ordinal) || time.EndsWith(" s", StringComparison.Ordinal))
        {
            return $"production: the card shows no hold or the cycle time '{time}' is not in game hours";
        }

        int limit = sim.Content.Labor.LimitIndexOf("lumber");
        int hold = StockLimits.HoldOf(sim, limit);
        if (inspector.HoldCell is not { } cell || inspector.HoldLimit != "lumber" || cell.HoldText != hold.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            return $"production: the sawmill's card must show «держать {hold}» of the boards ({inspector.HoldLimit}, '{inspector.HoldCell?.HoldText}')";
        }

        // «Держать меньше» = 2 clicks: the building, then «−».
        int clicks = 0;
        root.Selection.Clear();
        root.Selection.Select(sawmill);
        clicks++;
        inspector.Refresh();
        inspector.HoldCell!.Stepper.Press(up: false);
        clicks++;
        sim.Step(2);
        int lowered = hold - sim.Content.Labor.StockLimits[limit].Step;
        if (clicks != 2 || StockLimits.HoldOf(sim, limit) != lowered)
        {
            return $"production: two clicks must hold {lowered} boards (hold {StockLimits.HoldOf(sim, limit)})";
        }

        // «Выключить без сноса»: «держать 0»; the card says the workshop stands on purpose.
        host.Send(new SetStockLimitCommand("lumber", 0));
        sim.Step(2);
        inspector.Refresh();
        if (!inspector.OrderText.Contains(inspector.Tr("ui.card.hold.off.detail"), StringComparison.Ordinal))
        {
            return $"production: «держать 0» must switch the sawmill off ('{inspector.OrderText}')";
        }

        host.Send(new SetStockLimitCommand("lumber", hold));
        sim.Step(2);
        root.Selection.Clear();
        GD.Print("Smoke production: a new workshop works by its hold; K and the tab «Назначения» (J means nothing): «Стоят» and «Мастерские»; the card's «держать N» in 2 clicks, «держать 0» switches off, time in hours OK");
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
