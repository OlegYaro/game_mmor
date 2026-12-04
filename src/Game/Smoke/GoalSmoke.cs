using Core.Economy;
using Core.Sim;
using Game.Gameplay;
using Game.Goals;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The goals panel and the storage alerts of wave 1a in the game scene: a new game shows the three lines at the top of the alert
/// column (the first step with its why, the village, the goal of the game), the wanderer and orc lines; gathering wood ticks the
/// first step off (green, then the next step); the panel folds with one click; its board file is written next to the saves; the
/// raid panel stays hidden while the settlement has no soldier (ONB-007); a storage that fills up to its capacity in units turns the slot red
/// and toasts once. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class GoalSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_goals";

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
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
                return "goals: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "goals: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root, dir);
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

    private static string? Run(SimulationHost host, GameRoot root, string dir)
    {
        CoreSimulation sim = host.Simulation;
        Hud hud = root.Hud;
        if (hud.Goals is not { } panel || panel.Board is null)
        {
            return "goals: the HUD has no goals panel (data/ui/goals.json not read?)";
        }

        if (panel.GetIndex() != 0 || panel.GetParent() != hud.TaskColumn)
        {
            return "goals: the panel does not head the alert column";
        }

        panel.Refresh(1.0);
        if (!panel.Visible || panel.TitleOf(GoalHorizon.Short).Length == 0 || panel.TitleOf(GoalHorizon.Medium).Length == 0
            || panel.TitleOf(GoalHorizon.Long).Length == 0)
        {
            return $"goals: a new game shows '{panel.TitleOf(GoalHorizon.Short)}' / '{panel.TitleOf(GoalHorizon.Medium)}' / '{panel.TitleOf(GoalHorizon.Long)}'";
        }

        if (panel.TitleOf(GoalHorizon.Short) != panel.Tr("goal.gather_wood.title") + "  0/5" || !panel.HintOf(GoalHorizon.Short).Contains(panel.Tr("goal.gather_wood.why"), StringComparison.Ordinal))
        {
            return $"goals: the first step reads '{panel.TitleOf(GoalHorizon.Short)}' / '{panel.HintOf(GoalHorizon.Short)}'";
        }

        if (panel.ArrivalText != panel.Tr("ui.arrival.no_center") || panel.ThreatText.Length == 0)
        {
            return $"goals: the rule lines read '{panel.ArrivalText}' / '{panel.ThreatText}'";
        }

        // ONB-007: nothing of the campaign is pushed at the player before the army (wave 3b: the panel «Свой набег» left the HUD for good).
        if (hud.AlertColumn.GetNodeOrNull("PlayerRaidPanel") is not null)
        {
            return "goals: the old raid panel stands in the alert column";
        }

        // The first step done: ticked off in green, then the next step.
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        panel.Refresh(1.0);
        if (panel.TickedOff != 1 || !panel.TitleOf(GoalHorizon.Short).StartsWith('✓'))
        {
            return $"goals: gathering wood ticked off {panel.TickedOff} goals, the line reads '{panel.TitleOf(GoalHorizon.Short)}'";
        }

        panel.Refresh(GoalPanel.DoneSeconds + 0.1);
        panel.Refresh(1.0);
        if (panel.TitleOf(GoalHorizon.Short) != panel.Tr("goal.light_fire.title"))
        {
            return $"goals: after the wood the line reads '{panel.TitleOf(GoalHorizon.Short)}'";
        }

        // Iteration 2 (В14): two compact lines by default; the details open the goal of the game and the chain of the middle line.
        if (panel.Detailed || panel.ChainTexts.Count != 0)
        {
            return "goals: the panel does not start compact";
        }

        // Concept rework 1b (PAC-37): the founding's countdown stands under the task in the first days.
        if (!panel.FoundingText.Contains('×'))
        {
            return $"goals: no founding countdown at the start ('{panel.FoundingText}')";
        }

        panel.DetailsButton.EmitSignal(BaseButton.SignalName.Pressed);
        panel.Refresh(1.0);
        if (!panel.Detailed || panel.ChainTexts.Count < 2 || !panel.ChainTexts.Any(t => t.StartsWith("> ", StringComparison.Ordinal)))
        {
            return $"goals: the details show a chain of {panel.ChainTexts.Count} steps";
        }

        // Concept rework 1b (A1-34, A1-32): the growth sheet names the next era; the plans of war are marked in the chain.
        if (!panel.GrowthText.Contains(panel.Tr("era.village.name"), StringComparison.Ordinal) || !panel.ChainTexts.Any(t => t.StartsWith("◇ ", StringComparison.Ordinal)))
        {
            return $"goals: the details read '{panel.GrowthText}' and mark no plan in the chain";
        }

        panel.ToggleDetails();
        panel.Refresh(1.0);
        if (panel.Detailed || panel.ChainTexts.Count != 0)
        {
            return "goals: the details did not close";
        }

        // Folding hides the lines, unfolding shows them again.
        Button fold = FindFold(panel);
        fold.EmitSignal(BaseButton.SignalName.Pressed);
        if (!panel.Folded)
        {
            return "goals: the fold button did not fold the panel";
        }

        fold.EmitSignal(BaseButton.SignalName.Pressed);

        // The board file next to the saves.
        panel.Refresh(10.0);
        string file = System.IO.Path.Combine(dir, GoalBoard.FileName(sim.Seed, sim.World!.Size));
        if (!System.IO.File.Exists(file) || !System.IO.File.ReadAllText(file).Contains("gather_wood", StringComparison.Ordinal))
        {
            return "goals: the board file was not written next to the saves: " + file;
        }

        string? storage = CheckStorage(host, root);
        if (storage is not null)
        {
            return storage;
        }

        GD.Print($"Smoke goals: '{panel.TitleOf(GoalHorizon.Short)}' / '{panel.TitleOf(GoalHorizon.Medium)}' / '{panel.TitleOf(GoalHorizon.Long)}', {panel.ArrivalText}; {panel.ThreatText} OK");
        return null;
    }

    // A campfire and a storage by console, then the storage filled to its capacity in units: the slot turns red and one toast comes.
    private static string? CheckStorage(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        BuildingUiSmoke.Give(host, "wood", 50);
        if (BuildingUiSmoke.Place(host, "campfire") == Core.Entities.EntityId.None)
        {
            return "goals: no place for the campfire";
        }

        sim.Step(130);
        Core.Entities.EntityId store = BuildingUiSmoke.Place(host, "storage");
        if (store == Core.Entities.EntityId.None)
        {
            return "goals: no place for the storage";
        }

        sim.Step(400);
        ResourceBar bar = root.Hud.Resources;
        bar.RefreshNow();
        if (StorageFill.Capture(sim) is not { Capacity: > 0 } fill || bar.ValueText(ResourceBar.StorageSlot) != $"{fill.Used}/{fill.Capacity}")
        {
            return $"goals: the storage slot reads '{bar.ValueText(ResourceBar.StorageSlot)}' after a storage was built";
        }

        // The hero walks up to the storage and hands in one kind after another until it holds all it stores.
        int toasts = bar.StorageToasts;
        Core.Buildings.Building building = sim.World!.Buildings.Get(store);
        host.Send(new MoveHeroCommand(building.X - 1, building.Y - 1, false));
        for (int i = 0; i < 600 && (i < 2 || sim.World.Movers.Get(sim.World.HeroEntity).IsMoving); i++)
        {
            sim.Step();
        }

        foreach (string item in new[] { "wood", "stone", "berries", "lumber", "stone_block", "ore", "ingot", "sword", "bow", "flour", "bread", "wheat", "vegetable", "gold" })
        {
            if (StorageFill.Capture(sim).Permille >= 1000)
            {
                break;
            }

            BuildingUiSmoke.Give(host, item, 400);
            sim.Enqueue(new DepositHeroItemsCommand(store));
            sim.Step();
        }

        // Step 2 wave 2.3г: the storage holds its capacity in units; what the backpack could not bring tops it up to the last unit.
        if (sim.Content.TryGetId("stone", out Core.Content.DefId stone))
        {
            BuildingRenderSmoke.PutIntoStorage(sim, store, stone, int.MaxValue);
        }

        sim.Step(2);
        bar.RefreshNow();
        StorageFill full = StorageFill.Capture(sim);
        if (full.Used < full.Capacity)
        {
            return $"goals: the storage did not fill up for the check ({full.Used} of {full.Capacity})";
        }

        if (bar.LevelOf(ResourceBar.StorageSlot) != StockLevel.None || bar.StorageToasts != toasts + 1)
        {
            return $"goals: a full storage shows level {bar.LevelOf(ResourceBar.StorageSlot)} with {bar.StorageToasts - toasts} toasts";
        }

        bar.RefreshNow();
        return bar.StorageToasts == toasts + 1 ? null : "goals: the full storage toasted twice";
    }

    private static Button FindFold(GoalPanel panel)
    {
        foreach (Node node in panel.FindChildren("*", nameof(Button), recursive: true, owned: false))
        {
            if (node is Button button && button.TooltipText.StartsWith("ui.goals.", StringComparison.Ordinal) && button.TooltipText.EndsWith("fold", StringComparison.Ordinal))
            {
                return button;
            }
        }

        throw new InvalidOperationException("goals: no fold button");
    }
}
