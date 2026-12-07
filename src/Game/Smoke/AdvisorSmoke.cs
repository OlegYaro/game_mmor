using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Advice;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The advisor «Что мешает?» (step 2 wave 2.5) and the storage alerts in the game scene: a new game shows the advisor at the top of the
/// task column — the first problem «Нарубите дерева» with its «Исправить», «Дальше: станьте деревней», the arc's first milestone — and
/// the wanderer and orc lines. «Исправить» does what it says: the hero is chosen to gather; once the wood is there (ticked off in green)
/// the campfire's «Исправить» opens the build mode with the campfire; with a field that has no worker and a free resident it sends
/// «+» to the simulation and the field gets its worker. The details open the other problems and the chain of the way; the panel folds
/// with one click; its file is written next to the saves; the raid panel stays out of the alert column (ONB-007); storages filled up to
/// their capacity in units turn the slot red and toast once. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class AdvisorSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_advisor";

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
                return "advisor: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "advisor: new game did not start " + error;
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
        if (hud.Advisor is not { } panel || panel.Advisor is null)
        {
            return "advisor: the HUD has no advisor (data/ui/advisor.json not read?)";
        }

        if (panel.GetIndex() != 0 || panel.GetParent() != hud.TaskColumn)
        {
            return "advisor: the panel does not head the task column";
        }

        if (panel.Size.X > Hud.SatelliteWidth + 1)
        {
            return $"advisor: the panel is {panel.Size.X} wide (at most {Hud.SatelliteWidth})";
        }

        int heroAsked = 0;
        panel.HeroRequested += () => heroAsked++;
        panel.Refresh(1.0);
        if (!panel.Visible || panel.ProblemText != panel.Tr("goal.gather_wood.title") || !panel.FixButton.Visible || panel.FixButton.Disabled
            || !panel.ProblemHint.Contains(panel.Tr("goal.gather_wood.why"), StringComparison.Ordinal))
        {
            return $"advisor: a new game shows '{panel.ProblemText}' (fix shown {panel.FixButton.Visible}, off {panel.FixButton.Disabled}) / '{panel.ProblemHint}'";
        }

        if (!panel.NextText.Contains(panel.Tr("goal.become_village.title"), StringComparison.Ordinal)
            || !panel.ArcText.Contains(panel.Tr("goal.found_town.title"), StringComparison.Ordinal) || panel.ArcText.Contains("ui.", StringComparison.Ordinal))
        {
            return $"advisor: the way and the arc read '{panel.NextText}' / '{panel.ArcText}'";
        }

        if (panel.ArrivalText != panel.Tr("ui.arrival.no_center") || panel.ThreatText.Length == 0)
        {
            return $"advisor: the rule lines read '{panel.ArrivalText}' / '{panel.ThreatText}'";
        }

        // ONB-007: nothing of the campaign is pushed at the player before the army (wave 3b: the panel «Свой набег» left the HUD for good).
        if (hud.AlertColumn.GetNodeOrNull("PlayerRaidPanel") is not null)
        {
            return "advisor: the old raid panel stands in the alert column";
        }

        // «Исправить» of «Нарубите дерева»: the hero is chosen and told where to right-click.
        panel.FixButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (panel.LastFix is not { Intent: FixIntent.Gather, Id: "wood" } || heroAsked != 1)
        {
            return $"advisor: the wood's fix did {panel.LastFix?.Intent} '{panel.LastFix?.Id}' and asked for the hero {heroAsked} times";
        }

        // The first problem done: ticked off in green, then the next one.
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        panel.Refresh(1.0);
        if (panel.TickedOff != 1 || !panel.ProblemText.StartsWith('✓') || panel.FixButton.Visible)
        {
            return $"advisor: gathering wood ticked off {panel.TickedOff} things, the line reads '{panel.ProblemText}'";
        }

        panel.Refresh(AdvisorPanel.DoneSeconds + 0.1);
        panel.Refresh(1.0);
        if (panel.ProblemText != panel.Tr("goal.light_fire.title") || !panel.FixButton.Visible)
        {
            return $"advisor: after the wood the line reads '{panel.ProblemText}'";
        }

        // «Исправить» of the campfire: the build mode opens with the campfire.
        panel.PressFix();
        if (panel.LastFix is not { Intent: FixIntent.Place, Id: "campfire" } || !root.BuildMode.IsActive || root.BuildMode.BuildingId != "campfire")
        {
            return $"advisor: the campfire's fix did {panel.LastFix?.Intent} '{panel.LastFix?.Id}', the build mode holds '{root.BuildMode.BuildingId}'";
        }

        root.BuildMode.Cancel();

        // Two compact lines by default; the details open the other problems and the chain of the way.
        if (panel.Detailed || panel.ChainTexts.Count != 0)
        {
            return "advisor: the panel does not start compact";
        }

        // Concept rework 1b (PAC-37): the founding's countdown stands under the problem in the first days.
        if (!panel.FoundingText.Contains('×'))
        {
            return $"advisor: no founding countdown at the start ('{panel.FoundingText}')";
        }

        panel.DetailsButton.EmitSignal(BaseButton.SignalName.Pressed);
        panel.Refresh(1.0);
        if (!panel.Detailed || panel.ChainTexts.Count < 2 || !panel.ChainTexts.Any(t => t.StartsWith("> ", StringComparison.Ordinal))
            || !panel.ChainTexts.Any(t => t.StartsWith("◇ ", StringComparison.Ordinal)))
        {
            return $"advisor: the details show a chain of {panel.ChainTexts.Count} steps without its step now or a plan";
        }

        if (panel.OthersTexts.Count is < 1 or > Advisor.MaxOthers || !panel.GrowthText.Contains(panel.Tr("era.village.name"), StringComparison.Ordinal))
        {
            return $"advisor: the details show {panel.OthersTexts.Count} other problems and read '{panel.GrowthText}'";
        }

        panel.ToggleDetails();
        panel.Refresh(1.0);
        if (panel.Detailed || panel.ChainTexts.Count != 0)
        {
            return "advisor: the details did not close";
        }

        // Folding hides the lines, unfolding shows them again.
        Button fold = FindFold(panel);
        fold.EmitSignal(BaseButton.SignalName.Pressed);
        if (!panel.Folded)
        {
            return "advisor: the fold button did not fold the panel";
        }

        fold.EmitSignal(BaseButton.SignalName.Pressed);

        // The advisor's file next to the saves.
        panel.Refresh(10.0);
        string file = System.IO.Path.Combine(dir, Advisor.FileName(sim.Seed, sim.World!.Size));
        if (!System.IO.File.Exists(file) || !System.IO.File.ReadAllText(file).Contains("gather_wood", StringComparison.Ordinal))
        {
            return "advisor: the advisor's file was not written next to the saves: " + file;
        }

        if (CheckCommand(host, panel) is { } command)
        {
            return command;
        }

        if (CheckProsperity(host, root, panel) is { } prosperity)
        {
            return prosperity;
        }

        string? storage = CheckStorage(host, root);
        if (storage is not null)
        {
            return storage;
        }

        GD.Print($"Smoke advisor: '{panel.ProblemText}' / '{panel.NextText}' / '{panel.ArcText}', {panel.ArrivalText}; {panel.ThreatText} OK");
        return null;
    }

    // A campfire, a storage with bread and a free resident, then a field with nobody on it: the problem is the field's worker, and its
    // «Исправить» sends «+» to the simulation — the field gets its worker and the problem is gone.
    private static string? CheckCommand(SimulationHost host, AdvisorPanel panel)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        BuildingUiSmoke.Give(host, "wood", 50);
        if (BuildingUiSmoke.Place(host, "campfire") == EntityId.None)
        {
            return "advisor: no place for the campfire";
        }

        sim.Step(130);
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int sx, out int sy))
        {
            return "advisor: no room for a storage";
        }

        EntityId store = BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, made);
        if (sim.Content.TryGetId("bread", out Core.Content.DefId bread))
        {
            BuildingRenderSmoke.PutIntoStorage(sim, store, bread, 200);
        }

        host.Send(new SpawnResidentCommand("builder"));
        sim.Step(2);
        if (!BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int fx, out int fy))
        {
            return "advisor: no room for a field";
        }

        EntityId field = BuildingRenderSmoke.PutFinished(sim, "field", fx, fy, 0, made);
        panel.Refresh(1.0);
        if (panel.Advisor!.Problem?.Def.Id != "need_farmer")
        {
            return $"advisor: a field without a worker shows '{panel.Advisor.Problem?.Def.Id}'";
        }

        panel.PressFix();
        if (panel.LastFix is not { Intent: FixIntent.Command, Command: AssignWorkerCommand { Delta: 1 } assign } || assign.Building != field)
        {
            return $"advisor: the field's fix did {panel.LastFix?.Intent} {panel.LastFix?.Command}";
        }

        sim.Step(3);
        panel.Refresh(1.0);
        if (Core.Jobs.WorkCrews.Of(world, field).Count < 1 || panel.Advisor.Problem?.Def.Id == "need_farmer")
        {
            return $"advisor: after «Исправить» the field has {Core.Jobs.WorkCrews.Of(world, field).Count} workers and the problem is '{panel.Advisor.Problem?.Def.Id}'";
        }

        return null;
    }

    // Step 3a, wave 3а.3 (A1-09, A1-10): the top bar's «Достаток» slot reads Core's prosperity and explains it part by part; the advisor's
    // prosperity line says it too; once the settlement is a village with the town hall, the townsfolk ask for something at the next look
    // and the advisor shows the request, in words.
    private static string? CheckProsperity(SimulationHost host, GameRoot root, AdvisorPanel panel)
    {
        CoreSimulation sim = host.Simulation;
        ResourceBar bar = root.Hud.Resources;
        bar.RefreshNow();
        panel.Refresh(1.0);
        int prosperity = Prosperity.Of(sim);
        string tip = bar.TooltipOf(ResourceBar.ProsperitySlot);
        if (bar.ValueText(ResourceBar.ProsperitySlot) != prosperity.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !tip.StartsWith(panel.Tr("ui.res.group.prosperity"), StringComparison.Ordinal) || tip.Contains("ui.prosperity.", StringComparison.Ordinal)
            || tip.Split('\n').Length < sim.Content.Prosperity.Parts.Count + 2)
        {
            return $"advisor: the prosperity slot reads '{bar.ValueText(ResourceBar.ProsperitySlot)}' (Core {prosperity}) / '{tip}'";
        }

        if (!panel.ProsperityText.Contains(prosperity.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || !panel.ProsperityHint.Contains(panel.Tr("ui.prosperity.part.food")[..5], StringComparison.Ordinal))
        {
            return $"advisor: the prosperity line reads '{panel.ProsperityText}' / '{panel.ProsperityHint}'";
        }

        // A village: four residents and the town hall I (it replaces the campfire); the next look of the requests opens one.
        for (int i = sim.World!.Residents.Count; i < 4; i++)
        {
            host.Send(new SpawnResidentCommand());
        }

        sim.Step(2);
        BuildingUiSmoke.Give(host, "wood", 60);
        BuildingUiSmoke.Give(host, "stone", 30);
        if (BuildingUiSmoke.Place(host, "town_hall") == EntityId.None)
        {
            return "advisor: no place for the town hall";
        }

        sim.Step(sim.Calendar.TicksPerDay / 2);
        if (Core.Buildings.Construction.CurrentEra(sim).Id != "village")
        {
            return $"advisor: the town hall did not make a village ({Core.Buildings.Construction.CurrentEra(sim).Id})";
        }

        sim.Step(sim.Calendar.TicksPerDay / 4);
        panel.Refresh(1.0);
        if (sim.World.OpenRequests.Count == 0 || panel.RequestsText.Length == 0 || panel.RequestsText.Contains("request.", StringComparison.Ordinal)
            || !panel.RequestsText.Contains(panel.Tr("request." + sim.Content.CityRequests.Requests[sim.World.OpenRequests[0].Request].Id + ".title"), StringComparison.Ordinal))
        {
            return $"advisor: {sim.World.OpenRequests.Count} requests open, the advisor reads '{panel.RequestsText}'";
        }

        GD.Print($"Smoke prosperity: slot {bar.ValueText(ResourceBar.ProsperitySlot)}, '{panel.ProsperityText}', '{panel.RequestsText}' OK");
        return null;
    }

    // The storages filled to their capacity in units: the slot turns red and one toast comes.
    private static string? CheckStorage(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        ResourceBar bar = root.Hud.Resources;
        bar.RefreshNow();
        if (StorageFill.Capture(sim) is not { Capacity: > 0 } fill || bar.ValueText(ResourceBar.StorageSlot) != $"{fill.Used}/{fill.Capacity}")
        {
            return $"advisor: the storage slot reads '{bar.ValueText(ResourceBar.StorageSlot)}' with a storage standing";
        }

        // Step 2 wave 2.3г: a storage holds its capacity in units; every storage is topped up to the last unit.
        int toasts = bar.StorageToasts;
        if (sim.Content.TryGetId("stone", out Core.Content.DefId stone))
        {
            foreach (EntityId store in sim.World!.Buildings.Entities.ToArray().Where(b => Storages.IsAvailableStorage(sim, b)))
            {
                BuildingRenderSmoke.PutIntoStorage(sim, store, stone, int.MaxValue);
            }
        }

        sim.Step(2);
        bar.RefreshNow();
        StorageFill full = StorageFill.Capture(sim);
        if (full.Used < full.Capacity)
        {
            return $"advisor: the storages did not fill up for the check ({full.Used} of {full.Capacity})";
        }

        if (bar.LevelOf(ResourceBar.StorageSlot) != StockLevel.None || bar.StorageToasts != toasts + 1)
        {
            return $"advisor: full storages show level {bar.LevelOf(ResourceBar.StorageSlot)} with {bar.StorageToasts - toasts} toasts";
        }

        bar.RefreshNow();
        return bar.StorageToasts == toasts + 1 ? null : "advisor: the full storages toasted twice";
    }

    private static Button FindFold(AdvisorPanel panel)
    {
        foreach (Node node in panel.FindChildren("*", nameof(Button), recursive: true, owned: false))
        {
            if (node is Button button && button.TooltipText.StartsWith("ui.advisor.", StringComparison.Ordinal) && button.TooltipText.EndsWith("fold", StringComparison.Ordinal))
            {
                return button;
            }
        }

        throw new InvalidOperationException("advisor: no fold button");
    }
}
