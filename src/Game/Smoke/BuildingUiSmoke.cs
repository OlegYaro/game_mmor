using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Assignments;
using Game.Ui.Kit;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Building panels part of the smoke test (FR-BUILD-01, FR-BUILD-09, FR-UI-01): builds the panels inside the game scene,
/// checks the grey buttons and their reasons before and after materials are given through the command path, opens the
/// inspector for a built house, presses "Upgrade" and checks the order reached Core, and that a refused order becomes a toast.
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class BuildingUiSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_building_ui";
    private const int BuildTicks = 130;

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
                return "building ui: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "building ui: new game did not start " + startError;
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
        ResourceBar bar = root.Hud.Resources;
        var menu = root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        var messages = root.GetNode<BuildingMessages>("Ui/Root/BuildingMessages");
        CoreSimulation sim = host.Simulation;
        messages.Poll();

        if (menu.IsOpen || inspector.Visible || bar.SlotControls.Any(slot => slot.MouseFilter != Control.MouseFilterEnum.Stop) || menu.MouseFilter != Control.MouseFilterEnum.Stop
            || inspector.MouseFilter != Control.MouseFilterEnum.Stop)
        {
            return "building ui: panels must start closed and stop the mouse";
        }

        menu.ToggleVisible();
        if (!menu.IsOpen || menu.Category != menu.CenterTab || menu.TabOf("campfire") != menu.CenterTab)
        {
            return $"building ui: the menu did not open on the center tab ({menu.Category})";
        }

        string? layout = CheckTabsAndVeins(host, root, menu);
        if (layout is not null)
        {
            return layout;
        }

        menu.SelectCategory(menu.CenterTab);
        BuildingCard? campfire = menu.ButtonOf("campfire");
        BuildingCard? house = menu.ButtonOf("house");
        if (campfire is null || house is null || menu.ButtonOf("storage") is null)
        {
            return "building ui: a building card is missing";
        }

        // Before any materials the campfire is open but short (red chips, still chosen), the rest wait for the center (locked).
        if (campfire.Disabled || campfire.State != CardState.Short || menu.ReasonOf("campfire").Length == 0
            || !house.Disabled || house.State != CardState.Locked || menu.ReasonOf("house").Length == 0 || menu.CardReasonOf("house").Length == 0)
        {
            return "building ui: before any materials the campfire must be short and the house locked with a reason";
        }

        string chosen = string.Empty;
        menu.BuildingChosen += id => chosen = id;
        Give(host, "wood", 5);
        menu.Refresh();
        if (campfire.Disabled || menu.ReasonOf("campfire").Length != 0 || !house.Disabled)
        {
            return "building ui: the campfire button must be active after wood was given (house still needs a center)";
        }

        campfire.EmitSignal(BaseButton.SignalName.Pressed);
        if (chosen != "campfire" || menu.IsOpen)
        {
            return $"building ui: choosing the campfire raised '{chosen}' and left the menu open={menu.IsOpen}";
        }

        EntityId fire = Place(host, "campfire");
        if (fire == EntityId.None)
        {
            return "building ui: no place for the campfire";
        }

        sim.Step(BuildTicks);
        string? locked = CheckLockedCards(host, menu);
        if (locked is not null)
        {
            return locked;
        }

        Give(host, "wood", 20);
        EntityId home = Place(host, "house");
        if (home == EntityId.None)
        {
            return "building ui: no place for the house";
        }

        inspector.Show(home);
        if (!inspector.Visible || !inspector.CancelButton.Visible || inspector.UpgradeButton.Visible)
        {
            return "building ui: a house under construction must offer only Cancel";
        }

        sim.Step(BuildTicks);
        inspector.Refresh();
        if (!inspector.UpgradeButton.Visible || !inspector.UpgradeButton.Disabled || !inspector.MoveButton.Visible || inspector.MoveButton.Disabled
            || inspector.CancelButton.Visible || inspector.DemolishButton.Disabled)
        {
            return "building ui: a finished house without materials must have a grey Upgrade and active Move and Demolish";
        }

        // UX-32: «Улучшить» sits in the pinned foot, never inside the scrolling body (1280×720 must show it without scrolling).
        if (!inspector.UpgradePinned)
        {
            return "building ui: Upgrade must sit in the pinned foot of the card, outside the scrolling body";
        }

        // The second level's cost from the data (wave 3, К14: 40 wood and 15 stone).
        foreach (ItemAmountDef part in sim.Content.Get<BuildingDef>(sim.World!.Buildings.Get(home).Def).Levels[1].Cost)
        {
            Give(host, part.Item, part.Count);
        }

        bar.RefreshNow();
        inspector.Refresh();
        if (inspector.UpgradeButton.Disabled || bar.ShownText.Length == 0)
        {
            return "building ui: Upgrade must be active after the materials were given";
        }

        inspector.UpgradeButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        if (sim.World!.Buildings.Get(home).State != BuildingState.Upgrading)
        {
            return "building ui: pressing Upgrade did not reach Core";
        }

        // The center can never be demolished: the button is grey and the order, if sent anyway, comes back as a toast.
        inspector.Show(fire);
        if (!inspector.DemolishButton.Disabled || inspector.DemolishInfoText.Length == 0)
        {
            return "building ui: Demolish of the center must be grey with a reason";
        }

        string toast = string.Empty;
        host.Toast += key => toast = key;
        host.Send(new DemolishBuildingCommand(fire));
        sim.Step();
        messages.Poll();
        if (toast != BuildingText.ResultKey(BuildResult.CenterNotRemovable))
        {
            return $"building ui: expected the center refusal toast but got '{toast}'";
        }

        inspector.Hide();
        string? modes = CheckMapAndCommandMode(root, menu);
        if (modes is not null)
        {
            return modes;
        }

        // Without fighters yet: the barracks' card hires one.
        string? recruit = CheckBarracksHire(host, inspector);
        inspector.Hide();
        if (recruit is not null)
        {
            return recruit;
        }

        string? picker = CheckWorkerPicker(host, inspector, root.Assignments!);
        inspector.Hide();
        if (picker is not null)
        {
            return picker;
        }

        string? wallLine = CheckWallLine(host, inspector, messages);
        inspector.Hide();
        if (wallLine is not null)
        {
            return wallLine;
        }

        menu.ToggleVisible();
        menu.ToggleVisible();
        menu.ToggleVisible();
        GD.Print("Smoke building ui: menu, inspector, upgrade and refusal toast OK");
        return inspector.Visible ? "building ui: Hide left the inspector open" : null;
    }

    // The hire on the barracks' card (step 2 wave 2.4a, CUT-17, CUT-33: the one place to hire): no "+" and no "-", the roles (a
    // swordsman for a sword, an archer for a bow), «Нанять N» capped by the swords in the storage; it asks once (irreversible) and
    // the yes recruits Core's proposed resident as a swordsman; without a bow the archer's hire is shut with the reason.
    private static string? CheckBarracksHire(SimulationHost host, InspectorPanel inspector)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 8, 4, out int x, out int y))
        {
            return "recruit picker: no free area for a barracks and a storage";
        }

        EntityId barracks = BuildingRenderSmoke.PutFinished(sim, "barracks", x + 1, y + 1, 0, made);
        EntityId storage = BuildingRenderSmoke.PutFinished(sim, "storage", x + 5, y + 1, 0, made);
        if (!sim.Content.TryGetId("sword", out DefId sword))
        {
            return "recruit picker: no sword in the data";
        }

        // Put straight into the world, the storage has no stock yet (Core gives it one when a construction finishes).
        BuildingRenderSmoke.PutIntoStorage(sim, storage, sword, 1);
        host.Send(new SpawnResidentCommand("farmer"));
        host.Send(new SpawnResidentCommand("lumberjack"));
        sim.Step(2);

        inspector.Show(barracks);
        if (!inspector.WorkVisible || !inspector.HireVisible || inspector.RemoveWorkerButton.Visible || inspector.AddWorkerButton.Visible)
        {
            return $"barracks hire: the card shows work {inspector.WorkVisible}, the hire {inspector.HireVisible}, '-' {inspector.RemoveWorkerButton.Visible}, '+' {inspector.AddWorkerButton.Visible}";
        }

        // Step 4, wave 4.5 (A3-22): the levy's spearman is the third role; with the pool empty the swordsman is chosen and residents are hired.
        int roles = sim.Content.Combat.Levy is null ? 2 : 3;
        if (inspector.HireRoleButtons.Count != roles || inspector.HireRole != "guard" || inspector.HireFromLevy != (Core.Army.LevyRules.Pool(sim) > 0))
        {
            return $"barracks hire: {inspector.HireRoleButtons.Count} roles, role '{inspector.HireRole}', from the levy {inspector.HireFromLevy}, want the swordsman of {roles}";
        }

        string noBow = inspector.Tr(BuildingText.ResultKey(BuildResult.NoBow));
        if (inspector.HireRoleButtons[1].TooltipText != noBow)
        {
            return $"barracks hire: the archer's button says '{inspector.HireRoleButtons[1].TooltipText}', want the missing bow";
        }

        // One sword, two residents or more: «Нанять 1»; «+» stays shut at the cap.
        if (inspector.HireProposal.Count == 0 || inspector.HireCount != 1 || inspector.HireButton.Disabled || !inspector.HireMoreButton.Disabled)
        {
            return $"barracks hire: «Нанять {inspector.HireCount}» of {inspector.HireProposal.Count} proposed (shut: '{inspector.HireButton.Reason}'), want 1 for one sword";
        }

        // The swordsman: the press sends the recruit; the card says all the time how a soldier is disbanded (step 4, wave 4.5, Р1).
        if (!inspector.HireForeverLine.IsVisibleInTree() || inspector.HireForeverLine.Text != "ui.card.hire.forever")
        {
            return "barracks hire: the card does not say how soldiers are disbanded";
        }

        EntityId chosen = inspector.HireProposal[0];
        int before = Core.Jobs.WorkCrews.Of(world, barracks).Count;
        inspector.HireButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        IReadOnlyList<EntityId> crew = Core.Jobs.WorkCrews.Of(world, barracks);
        if (crew.Count != before + 1 || !crew.Contains(chosen) || sim.Content.Get(world.Residents.Get(chosen).Profession).Id != "guard")
        {
            return $"barracks hire: the crew went {before} → {crew.Count}; the proposed resident is not the barracks' swordsman";
        }

        // An archer without a bow: «Нанять» is shut and says why.
        inspector.ChooseHireRole("archer");
        if (!inspector.HireButton.Disabled || inspector.HireButton.Reason != noBow || inspector.HireRole != "archer")
        {
            return $"barracks hire: an archer without a bow may be hired ('{inspector.HireButton.Reason}')";
        }

        GD.Print("Smoke building ui: hire on the barracks' card (roles, «Нанять 1» for one sword, question, swordsman, no bow) OK");
        return null;
    }

    // Wave 1b (CTRL-002, CTRL-026): "+" on a workshop with no free laborer never takes anybody silently: it opens "whom?" (the
    // residents who may work there), picking another trade's resident asks again, and the yes makes it the workshop's craftsman.
    private static string? CheckWorkerPicker(SimulationHost host, InspectorPanel inspector, AssignmentsPanel panel)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int x, out int y))
        {
            return "worker picker: no free area for a sawmill";
        }

        EntityId sawmill = BuildingRenderSmoke.PutFinished(sim, "sawmill", x + 1, y + 1, 0, made);
        host.Send(new SpawnResidentCommand("lumberjack"));
        sim.Step();

        // Step 2 wave 2.3в (no "want N" any more): every free laborer is pinned to a field put down for it, so nobody is free.
        while (Core.Residents.Wants.FreeLaborers(sim, world) > 0)
        {
            if (!BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int fx, out int fy))
            {
                return "worker picker: no free area for a field";
            }

            EntityId field = BuildingRenderSmoke.PutFinished(sim, "field", fx + 1, fy + 1, 0, made);
            host.Send(new AssignWorkerCommand(field, 1));
            host.Send(new AssignWorkerCommand(field, 1));
            sim.Step();
        }

        sim.Step(30);
        if (Core.Jobs.JobBoard.FreeWorkerFor(sim, sawmill) != EntityId.None || Core.Jobs.JobBoard.Candidates(sim, sawmill).Count == 0)
        {
            return "worker picker: a free laborer is left or nobody may work at the sawmill";
        }

        inspector.Show(sawmill);
        inspector.AddWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
        panel.Refresh();
        if (!panel.IsOpen || panel.Chosen != sawmill || panel.BestResident == EntityId.None || Core.Jobs.WorkCrews.Of(world, sawmill).Count != 0)
        {
            return $"worker: '+' without a free laborer opened «Назначения» {panel.IsOpen} on {panel.Chosen}, best {panel.BestResident}, crew {Core.Jobs.WorkCrews.Of(world, sawmill).Count}";
        }

        EntityId chosen = panel.BestResident;
        panel.PlaceBest();
        if (panel.Question is not { Visible: true })
        {
            return "worker: placing a lumberjack did not ask first";
        }

        // The question goes with its window (a load or a new game closes the window too): reopened, the window asks nothing old and
        // its «yes» can no longer send the old ids (night check 01.12.2026).
        panel.Close();
        bool outlived = panel.Question.Visible;
        panel.Open();
        panel.Refresh();
        if (outlived || panel.Question.Visible)
        {
            return "worker: the question outlived its closed window";
        }

        panel.PlaceBest();
        if (panel.Question is not { Visible: true, Yes: { } yes })
        {
            return "worker: placing a lumberjack did not ask again";
        }

        yes.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        if (Core.Jobs.WorkCrews.Of(world, sawmill) is not [var worker] || worker != chosen || sim.Content.Get(world.Residents.Get(worker).Profession).Id != "craftsman")
        {
            return "worker: the placed resident is not the sawmill's craftsman";
        }

        panel.Close();
        sim.Step();
        GD.Print("Smoke building ui: «Назначения» from «+» (no free laborer, the best, the question, craftsman) OK");
        return null;
    }

    // "Upgrade the line" of a wall: a lone wall has no line button; a line of three shows it with the number of segments and
    // the whole line's cost, grey while stone walls need the town era (the smoke settlement is younger), and an order sent
    // anyway is refused by Core with the requirement toast and changes nothing. The upgrade itself is covered by Core's tests.
    private static string? CheckWallLine(SimulationHost host, InspectorPanel inspector, BuildingMessages messages)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 7, 1, out int x, out int y))
        {
            return "wall line: no free area for the walls";
        }

        for (int wx = x; wx < x + 3; wx++)
        {
            BuildingRenderSmoke.PutFinished(sim, "wall", wx, y, 0, made);
        }

        EntityId lone = BuildingRenderSmoke.PutFinished(sim, "wall", x + 5, y, 0, made);
        inspector.Show(lone);
        if (inspector.UpgradeLineButton.Visible)
        {
            return "wall line: a lone wall must not offer the line upgrade";
        }

        messages.Poll();
        inspector.Show(made[0]);
        if (!inspector.UpgradeLineButton.Visible || !inspector.UpgradeLineButton.Disabled || !inspector.UpgradeLineButton.Text.Contains('3', StringComparison.Ordinal)
            || inspector.UpgradeLineInfoText.Length == 0)
        {
            return $"wall line: the button shows '{inspector.UpgradeLineButton.Text}' (visible {inspector.UpgradeLineButton.Visible}, grey {inspector.UpgradeLineButton.Disabled}), info '{inspector.UpgradeLineInfoText}'";
        }

        string toast = string.Empty;
        host.Toast += key => toast = key;
        inspector.UpgradeLineButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        messages.Poll();
        if (toast != BuildingText.ResultKey(BuildResult.RequirementNotMet) || made.Any(w => world.Buildings.Get(w).Level != 1))
        {
            return $"wall line: the order without the town era gave the toast '{toast}' or changed a wall";
        }

        GD.Print("Smoke building ui: wall line button (segments, cost line, refusal toast) OK");
        return null;
    }

    // Seven tabs; every building the player can place has a card on exactly one tab, reachable with one tab switch (a building
    // is B, the tab, the card, the place: four clicks without a search); the card fits the panel, the panel clears the minimap and
    // the inspector column, the details column describes the card pointed at, and the vein highlight is on exactly for a mine
    // (chosen in the build mode or pointed at in the menu).
    private static string? CheckTabsAndVeins(SimulationHost host, GameRoot root, BuildMenu menu)
    {
        string? layout = CheckLayout(root, menu);
        if (layout is not null)
        {
            return layout;
        }

        if (menu.Categories.Count != 7 || menu.Tabs.Tabs.Count != 7)
        {
            return $"building ui: the menu must have seven tabs, it has {menu.Categories.Count}";
        }

        // The width the cards get inside the panel on the smallest supported viewport, not the (unsorted) layout now.
        float inner = menu.GetViewportRect().Size.X - BuildMenu.EdgeLeft - BuildMenu.EdgeRight - (2 * BuildMenu.ContentMargin) - 40;
        foreach (BuildingDef def in host.Content.Buildings.Where(d => d.PlayerBuildable))
        {
            if (menu.TabOf(def.Id) is not { } tab || !menu.HasTab(tab))
            {
                return $"building ui: '{def.Id}' has no tab";
            }

            // UI v2 wave 6: the locked tiles are folded behind their group at the row's end; the group names the nearest opening.
            menu.SelectCategory(tab);
            menu.SetLaterOpen(false);
            if (menu.IsLocked(def.Id) && (!menu.LaterGroup.Visible || menu.GroupText.Length == 0 || menu.ButtonOf(def.Id)!.IsVisibleInTree()))
            {
                return $"building ui: the locked '{def.Id}' must fold behind a named group ('{menu.GroupText}')";
            }

            menu.SetLaterOpen(true);
            BuildingCard? button = menu.ButtonOf(def.Id);
            if (button is null || (button.GetParent() != menu.OpenRow && button.GetParent() != menu.LaterRow) || !button.Visible || button.CustomMinimumSize.X > inner)
            {
                return $"building ui: the card of '{def.Id}' is missing, hidden or wider than the panel";
            }

            if ((button.State == CardState.Locked) != (button.GetParent() == menu.LaterRow) || (button.State == CardState.Locked && (!button.Disabled || menu.CardReasonOf(def.Id).Length == 0)))
            {
                return $"building ui: the card of '{def.Id}' ({button.State}) is in the wrong row or locked without a reason";
            }

            foreach (string other in host.Content.Buildings.Where(d => d.PlayerBuildable && menu.TabOf(d.Id) != tab).Select(d => d.Id))
            {
                if (menu.ButtonOf(other) is { Visible: true })
                {
                    return $"building ui: '{other}' is shown on the tab '{tab}'";
                }
            }

            // Pointing at a tile shows its hover card over it: the description and what it needs, a missing price or requirement red.
            menu.Preview(def.Id);
            if (menu.PreviewId != def.Id || !menu.Card.Visible || menu.Card.BuildingId != def.Id || menu.DetailsText.Length == 0
                || menu.DetailsText == BuildingText.DescKey(def.Id) || menu.Card.Scene.SceneId != "construct"
                || (menu.ReasonOf(def.Id).Length > 0 && !menu.Card.NeedLines.Any(l => l.StartsWith('✗'))))
            {
                return $"building ui: the hover card does not describe '{def.Id}' ('{menu.DetailsText}', needs {string.Join(" / ", menu.Card.NeedLines)})";
            }
        }

        // M4 (ADR 0014): walls, gates, towers, barracks and the orc camp are data the player cannot build yet.
        foreach (BuildingDef def in host.Content.Buildings.Where(d => !d.PlayerBuildable))
        {
            if (menu.ButtonOf(def.Id) is not null)
            {
                return $"building ui: '{def.Id}' cannot be built by the player, so the menu must not offer it";
            }
        }

        FootprintOverlay? overlay = root.Overlay;
        if (overlay is null || overlay.VeinHighlight)
        {
            return "building ui: the vein highlight must exist and start off";
        }

        foreach (BuildingDef def in host.Content.Buildings.Where(d => d.PlayerBuildable))
        {
            bool mine = Mines.IsMine(def);
            if (menu.HintOf(def.Id).Length > 0 != mine)
            {
                return $"building ui: the vein hint must be shown for mines only ('{def.Id}')";
            }

            Button button = menu.ButtonOf(def.Id)!;
            button.EmitSignal(Control.SignalName.MouseEntered);
            bool hovered = overlay.VeinHighlight;
            button.EmitSignal(Control.SignalName.MouseExited);
            if (hovered != mine || overlay.VeinHighlight)
            {
                return $"building ui: pointing at '{def.Id}' must {(mine ? "show" : "not show")} the vein highlight and leaving must hide it";
            }

            if (!root.BuildMode.Begin(def.Id) || overlay.VeinHighlight != mine)
            {
                return $"building ui: build mode of '{def.Id}' must {(mine ? "show" : "not show")} the vein highlight";
            }

            // Step 3a, wave 3а.5 (A1-25): a field lights the good land, nothing else does.
            bool field = Core.Economy.GoodLand.IsField(def);
            if (overlay.GoodLandHighlight != field)
            {
                return $"building ui: build mode of '{def.Id}' must {(field ? "show" : "not show")} the good land";
            }

            root.BuildMode.Cancel();
            if (overlay.VeinHighlight || overlay.GoodLandHighlight)
            {
                return "building ui: leaving the build mode must hide the vein and the good land highlights";
            }
        }

        GD.Print("Smoke good land: a field lights the good land, every other building and leaving the mode do not");
        return null;
    }

    // With the campfire standing, a building of a later era is locked with «Нужна ратуша ур. N» (N from the town hall's levels),
    // under «Откроется позже» on its own tab; what town hall II opens is one tab click away (the criterion: one click).
    private static string? CheckLockedCards(SimulationHost host, BuildMenu menu)
    {
        CoreSimulation sim = host.Simulation;
        menu.Refresh();
        bool secondLevel = false;
        foreach (BuildingDef def in host.Content.Buildings.Where(d => d.PlayerBuildable && !Construction.IsCenter(d)))
        {
            if (Construction.FirstUnmetRequirement(sim, def.Levels[0]) is not { Kind: Construction.EraRequirement } era)
            {
                continue;
            }

            int level = BuildMenuRules.HallLevelFor(host.Content, era.Value);
            BuildingCard? card = menu.ButtonOf(def.Id);
            if (card is null || card.State != CardState.Locked || !card.Disabled || !menu.CardReasonOf(def.Id).Contains(level.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                return $"building ui: '{def.Id}' of a later era must be locked with the town hall level {level} (card says '{menu.CardReasonOf(def.Id)}')";
            }

            if (level == 2)
            {
                secondLevel = true;
                menu.SelectCategory(menu.TabOf(def.Id)!);
                if (!menu.LaterGroup.Visible || menu.GroupText.Length == 0)
                {
                    return $"building ui: the locked '{def.Id}' must be named by its group after one tab click ('{menu.GroupText}')";
                }

                menu.LaterGroup.EmitSignal(BaseButton.SignalName.Pressed);
                if (!card.Visible || card.GetParent() != menu.LaterRow || !menu.LaterRow.Visible)
                {
                    return $"building ui: the locked '{def.Id}' must show behind its group after a click on it";
                }

                menu.SetLaterOpen(false);
            }
        }

        return secondLevel ? null : "building ui: no building waits for town hall level 2";
    }

    // Big map zoom keeps the point under the pointer and the click conversion exact, pan and zoom stay inside the map, and
    // switching a layer off removes its markers (the setting is restored afterwards).
    private static string? CheckMapZoomAndLayers(MinimapView minimap)
    {
        var view = new MapViewState(minimap) { ViewSize = new Vector2(1000, 700) };
        var pointer = new Vector2(300, 200);
        Vector2 anchor = view.Layout.ToWorld(pointer);
        view.ZoomAt(pointer, 4);
        if (view.Zoom <= MapViewState.MinZoom || view.Layout.ToLocal(anchor).DistanceTo(pointer) > 2f)
        {
            return $"building ui: map zoom lost the point under the pointer (zoom {view.Zoom}, drift {view.Layout.ToLocal(anchor).DistanceTo(pointer)})";
        }

        var click = new Vector2(640, 410);
        if (view.Layout.ToLocal(view.Layout.ToWorld(click)).DistanceTo(click) > 0.01f)
        {
            return "building ui: the click on the zoomed map does not convert back to the same point";
        }

        for (int i = 0; i < 30; i++)
        {
            view.PanBy(new Vector2(-4000, 4000));
        }

        Rect2 bounds = minimap.WorldBounds();
        Vector2 center = view.Center ?? bounds.GetCenter();
        if (!bounds.Grow(0.5f).HasPoint(center))
        {
            return $"building ui: the map view left the map bounds ({center})";
        }

        view.ZoomAt(pointer, -100);
        if (view.Zoom != MapViewState.MinZoom || view.Center is not null)
        {
            return "building ui: zooming all the way out must show the whole map";
        }

        view.ZoomAt(pointer, 100);
        view.Reset();
        if (view.Zoom != MapViewState.MinZoom || view.Center is not null)
        {
            return "building ui: the reset must show the whole map";
        }

        foreach (MapLayer layer in new[] { MapLayer.Start, MapLayer.Chests })
        {
            bool before = UserSettings.IsMapLayerShown(layer);
            UserSettings.SetMapLayerShown(layer, true);
            int shown = minimap.VisibleMarkerCount(layer);
            UserSettings.SetMapLayerShown(layer, false);
            int hidden = minimap.VisibleMarkerCount(layer);
            UserSettings.SetMapLayerShown(layer, before);
            if (hidden != 0 || (layer == MapLayer.Start && shown != 1))
            {
                return $"building ui: map layer {layer}: shown {shown}, hidden {hidden}";
            }
        }

        return null;
    }

    // The big map opens and closes; without a command mode (30.10.2026) nothing of it is left: no command panel, tip or Tab
    // button, and without fighters or an alarm the selection bar stays hidden while the build menu stays open.
    private static string? CheckMapAndCommandMode(GameRoot root, BuildMenu menu)
    {
        if (root.Minimap is not { } minimap || root.CommandMode is not { } mode || root.SelectionBar is not { } bar || root.CommandOverlay is null)
        {
            return "building ui: the minimap, the army control, its selection bar or overlay is missing";
        }

        minimap.ToggleExpanded();
        if (!minimap.IsExpanded || minimap.Window is null)
        {
            return "building ui: the minimap did not open the big map";
        }

        minimap.ToggleExpanded();
        if (minimap.IsExpanded)
        {
            return "building ui: the big map did not close";
        }

        string? view = CheckMapZoomAndLayers(minimap);
        if (view is not null)
        {
            return view;
        }

        if (!menu.IsOpen)
        {
            menu.ToggleVisible();
        }

        mode._Process(0);
        bar.Refresh();
        if (!menu.IsOpen || bar.Shown || mode.Selected.Count != 0)
        {
            return $"building ui: without fighters: menu open={menu.IsOpen}, selection bar shown={bar.Shown}";
        }

        Node ui = root.GetNode("Ui");
        if (ui.GetNodeOrNull("CommandPanel") is not null || ui.GetNodeOrNull("CommandTip") is not null)
        {
            return "building ui: the command panel or its tip is still there";
        }

        if (menu.IsOpen)
        {
            menu.ToggleVisible();
        }

        return null;
    }

    // Offsets, not rectangles: containers sort their children a frame later. The build menu stops left of the minimap and
    // inspector column, the inspector sits above the minimap slot, and the selection bar keeps clear of that column too.
    private static string? CheckLayout(GameRoot root, BuildMenu menu)
    {
        var minimap = root.GetNode<Control>("Ui/Root/MinimapSlot");
        var inspector = root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        if (-menu.OffsetRight < -minimap.OffsetLeft)
        {
            return "building ui: the menu panel must stop left of the minimap";
        }

        // UI v2 wave 4: the building card stands at the right under the top bar (FINAL-SPEC §5.3: right 16, y 48), 440 wide.
        if (inspector.OffsetTop < Hud.SatelliteTop || inspector.OffsetRight > -Game.Ui.Kit.Tok.SpaceL + 0.5f
            || inspector.OffsetRight - inspector.OffsetLeft < Game.Ui.Kit.Tok.BuildingCardWidth)
        {
            return $"building ui: the card must stand at the right under the top bar, {Game.Ui.Kit.Tok.BuildingCardWidth} wide ({inspector.OffsetLeft}..{inspector.OffsetRight}, top {inspector.OffsetTop})";
        }

        if (Math.Abs(((minimap.OffsetRight - minimap.OffsetLeft) / (minimap.OffsetBottom - minimap.OffsetTop)) - 2f) > 0.2f)
        {
            return "building ui: the minimap slot must be about 2:1 like the map";
        }

        if (root.SelectionBar is { } bar)
        {
            // The bar grows both ways from its centre; at its widest it must stay left of the minimap column.
            float width = menu.GetViewportRect().Size.X;
            float centre = (width / 2) + ((bar.OffsetLeft + bar.OffsetRight) / 2);
            float right = centre + (SelectionBar.MaxWidth / 2f);
            float left = centre - (SelectionBar.MaxWidth / 2f);
            if (right > width + minimap.OffsetLeft || left < BuildMenu.EdgeLeft)
            {
                return $"building ui: the selection bar ({left}..{right}) must stay left of the minimap column";
            }
        }

        return null;
    }

    // Sends GiveItemCommand and runs one tick.
    internal static void Give(SimulationHost host, string item, int count)
    {
        host.Send(new GiveItemCommand(item, count));
        host.Simulation.Step();
    }

    // Places the building at the valid spot nearest to the start point and returns it, or none when there is no spot.
    internal static EntityId Place(SimulationHost host, string id)
    {
        CoreSimulation sim = host.Simulation;
        var start = sim.World!.Map.Start;
        for (int ring = 2; ring < MapSize; ring++)
        {
            for (int y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (int x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != ring || !Construction.CheckPlacement(sim, id, x, y, 0).IsOk)
                    {
                        continue;
                    }

                    long before = sim.World.LastBuildingEventSequence;
                    host.Send(new PlaceBuildingCommand(id, x, y));
                    sim.Step();
                    BuildingEvent placed = sim.World.BuildingEvents[^1];
                    return sim.World.LastBuildingEventSequence == before + 1 && placed.Result == BuildResult.Ok ? placed.Building : EntityId.None;
                }
            }
        }

        return EntityId.None;
    }
}
