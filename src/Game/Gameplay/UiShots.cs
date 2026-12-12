using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI review screenshots (<c>-- --autostart --ui-shots=DIR</c>, <c>tools/ui-shots.sh</c>): sets up a small settlement through
/// Core commands (the same path as the console: reveal, give, build, spawnresident), then opens every panel in turn and saves
/// the window as PNG files into DIR: the bare HUD, the build menu per tab, the inspector of a house, a field and a mine, the
/// residents and storage windows, command mode without fighters and with them (the first-time tip, a selection with the hint at
/// the cursor, a move queued on pause and carried out, groups and the hero's squad, an armed order button), the alarm and the
/// opened map. Quits when done.
/// Needs a window (headless does not render). Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots : Node
{
    private const int BuildTicks = 160;
    private const int SearchRings = 40;

    private GameRoot _root = null!;
    private SimulationHost _host = null!;
    private string _dir = string.Empty;
    private int _count;

    /// <summary>Starts the run on the next frame.</summary>
    public void Start(GameRoot root, SimulationHost host, string dir)
    {
        _root = root;
        _host = host;
        _dir = dir;
        System.IO.Directory.CreateDirectory(dir);
        Callable.From(Begin).CallDeferred();
    }

    private void Begin()
    {
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        if (GameSettings.UiShotsScene == "entry")
        {
            await RunEntryAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "forts")
        {
            await RunFortsAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "rotation")
        {
            await RunRotationAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "life")
        {
            await RunLifeAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "war")
        {
            await RunWarAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "winter")
        {
            await RunWinterAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "chief")
        {
            await RunChiefAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "siege")
        {
            await RunSiegeAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "engines")
        {
            await RunEnginesAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "ladder")
        {
            await RunLadderAsync(); // iteration 2 wave 4b-4, ADR 0037
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "ui2")
        {
            await RunUi2Async(); // iteration 2 wave 5-E, В15: the «after» pictures of ui_before
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "goals")
        {
            await RunGoalsAsync(); // iteration 2 wave 5-D (В14, В11)
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "campaign")
        {
            await RunCampaignAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "trade")
        {
            await RunTradeAsync(); // iteration 2 wave 5-B, B7 and B12
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "pacify")
        {
            await RunPacifyAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "retaliation")
        {
            await RunRetaliationAsync(); // iteration 2 wave 1, И4
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "trail")
        {
            await RunTrailAsync(); // step 3b wave 3б.3: the raid's dust, column, torches, the trail in the town and its sign, the war path
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "search")
        {
            await RunSearchAsync(); // step 3b wave 3б.4: the circle of the search in the window «Мир», the place cards, abandoned camps
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "captives")
        {
            await RunCaptivesAsync(); // step 3b wave 3б.6: the captive's row and its ways, the answer, the board's words, the scout's card and «Вернуть»
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "stand")
        {
            await RunStandAsync(); // step 3b wave 3б.10: the stand's mark, letter, ground, card and ashes
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "abducted")
        {
            await RunAbductedAsync(); // step 3b wave 3б.11: the resident seized, the letter «Они увели …», the advisor, the camp's card, the letters of his return
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "watch")
        {
            await RunWatchAsync(); // step 3b wave 3б.13: the heavy trail, the loads on the place's card, the watch on the map and its word, the loads back
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "fork")
        {
            await RunForkAsync(); // step 3b wave 3б.14: the letter at a fork with its ways, the scout waiting on the map, the side way astray and back
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "found")
        {
            await RunFoundAsync(); // step 3b wave 3б.17: the scene of the clues and its letter, the scene of the camp found (the scout's way, the camp) and its letter with the sketch
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "review")
        {
            await RunReviewAsync(); // step 3b wave 3б.16: the letter with «Разбор», the review over the town with its card, «Построить здесь» on the shelf
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "clans")
        {
            await RunClansAsync(); // step 3b wave 3б.18: the palisades by character, the totem poles, the black column of a burnt camp
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "omens")
        {
            await RunOmensAsync(); // step 3b wave 3б.18: a raid coming at dusk — the smoke on the real source's side, the fires at the fog's edge, the sign in the letter
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "bearing")
        {
            await RunBearingAsync(); // step 3b wave 3б.15: the camp's smoke over the fog and its sign, the bearing on the board, the crows over the trail
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "threats")
        {
            await RunThreatsAsync(); // step 3b wave 3б.7: the ladder of threats — the step's letter and raid block, the guards at its storage
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "top")
        {
            await RunTopAsync(); // iteration 2 wave 2, В7 and В8
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "party")
        {
            await RunPartyAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "menus")
        {
            await RunMenusAsync(); // iteration 2 wave 5-C, В12 and В13
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "build")
        {
            await RunBuildAsync(); // UI v2 wave 6: the build shelf, its hover card, the ghost's plate
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "cityera")
        {
            await RunCityEraAsync(); // step 3a wave 3а.4: the three looks of the town, the recolouring wave, the yards by prosperity
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "citystreets")
        {
            await RunCityStreetsAsync(); // step 3a acceptance: a built town with streets, square, yards and a ring of walls
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "orders")
        {
            await RunOrdersAsync(); // UI v2 wave 6: the ring of orders, the group panel, the resident's mini-card
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene is "cards" or "production")
        {
            await RunCardsAsync(); // UI v2 wave 4: the building cards, «Назначения», the residents' plates
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "hubs")
        {
            await RunHubsAsync(); // UI v2 wave 5: the four hub windows
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "steward")
        {
            await RunStewardAsync(); // step 3a wave 3а.6 (UX-09): the steward's course and the pins
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "residents")
        {
            await RunResidentsAsync(); // iteration 2 wave 5-A, В9
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "storage")
        {
            await RunStorageAsync(); // iteration 2 wave 2-E, B3
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "lairs")
        {
            await RunLairsAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "cinema")
        {
            await RunCinemaAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "atmo")
        {
            await RunAtmosphereAsync();
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "small_raid")
        {
            await RunSmallRaidAsync(); // step 4 wave 4.3: the first raid's lesson and a small raid without the battle mode
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "readiness")
        {
            await RunReadinessAsync(); // step 4 wave 4.4: the readiness for war on the camp's card and the letters of its steps
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "levy")
        {
            await RunLevyAsync(); // step 4 wave 4.5: the levy on the barracks' card, «Обучить N», «Уволить», the army's line
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "battle_hud")
        {
            await RunBattleHudAsync(); // step 4 wave 4.7: the four-zone battle HUD, the result card v2, «почему не работает»
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "heraldry")
        {
            await RunHeraldryAsync(); // step 4 wave 4.8: the family's arms and flags, the colours of the garrison and the regiments
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "siege_days")
        {
            await RunSiegeDaysAsync(); // step 4 wave 4.11: the days of the siege, the order of the day
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "campaign_stages")
        {
            await RunCampaignStagesAsync(); // step 4 wave 4.15: the campaign by stages, «разведка → зал»
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "trophies")
        {
            await RunTrophiesAsync(); // step 4 wave 4.18: the named regiments, the hall of trophies, the captive master
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "wounded")
        {
            await RunWoundedAsync(); // step 4 wave 4.17: the wounded, the stretchers, the infirmary
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "engine_aim")
        {
            await RunEngineAimAsync(); // step 4 wave 4.16: the aim of a siege engine, the zone of a hostile ballista, the wall's strength bar
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "chief_hall")
        {
            await RunChiefHallAsync(); // step 4 wave 4.14: the chief's hall, the rally, the duel
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "platform")
        {
            await RunPlatformAsync(); // step 4 wave 4.12: the siege platform, the trebuchet and the tower
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "wagon")
        {
            await RunWagonAsync(); // step 4 wave 4.10: the campaign's wagon train, its choice and its stripes
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "march")
        {
            await RunMarchAsync(); // step 4 wave 4.9: the army on the world map, the map as the camera's farthest step
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "regiments")
        {
            await RunRegimentsAsync(); // step 4 wave 4.6: the wing banners, a wing's order, the regiments' stars
            GetTree().Quit(0);
            return;
        }

        if (GameSettings.UiShotsScene == "battle")
        {
            await RunBattleAsync(); // iteration 2, Б22 part 1: the battle mode for a defence
            GetTree().Quit(0);
            return;
        }

        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            await Shot("00_start");
            await TargetClickShot();
            Dictionary<string, EntityId> built = Setup();
            await Frames(10);
            await Shot("01_hud");

            var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
            menu.ToggleVisible();
            foreach (string category in menu.Categories)
            {
                menu.SelectCategory(category);
                menu.PreviewFirst();
                await Shot("02_build_" + category);
            }

            menu.ToggleVisible();
            foreach (string id in new[] { "house", "field", "mine", "storage", "campfire" })
            {
                if (built.TryGetValue(id, out EntityId entity))
                {
                    _root.Selection.Select(entity);
                    await Shot("03_inspector_" + id);
                }
            }

            _root.Selection.Clear();
            var residents = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
            residents.Open();
            await Shot("04_residents");
            residents.Close();
            var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            storage.Open();
            if (built.TryGetValue("storage", out EntityId store))
            {
                storage.Select(store);
            }

            await Shot("05_storage");
            storage.Close();
            if (built.TryGetValue("field", out EntityId field))
            {
                await WorkerPickerShots(field);
            }

            if (_root.CommandMode is { } mode)
            {
                await CommandShots(mode);
            }

            _host.Send(new SetAlarmCommand(true));
            _host.Console.Execute("raid orc 40");
            _host.Simulation.Step(30);
            await Shot("08_alarm_raid");
            _host.Send(new SetAlarmCommand(false));
            _host.Simulation.Step();

            if (_root.Minimap is { } map)
            {
                map.ToggleExpanded();
                await Shot("09_map_expanded");
                map.ToggleExpanded();
            }

            if (_root.Minimap is { Window: null } zoomed)
            {
                zoomed.ToggleExpanded();
                await Frames(2);
                if (zoomed.Window is { } window)
                {
                    window.ZoomAt(window.MapRect.Size / 2, 4);
                }

                await Shot("09_map_zoomed");
                if (zoomed.Window is { } filtered)
                {
                    // Chests and ruins off (the check boxes of the legend), then back on.
                    filtered.LayerBox(Game.Sim.MapLayer.Chests).ButtonPressed = false;
                    filtered.LayerBox(Game.Sim.MapLayer.Ruins).ButtonPressed = false;
                    filtered.ResetView();
                    await Shot("09_map_filtered");
                    filtered.LayerBox(Game.Sim.MapLayer.Chests).ButtonPressed = true;
                    filtered.LayerBox(Game.Sim.MapLayer.Ruins).ButtonPressed = true;
                }

                zoomed.ToggleExpanded();
            }

            var pause = _root.GetNode<Game.Menu.PauseMenu>("Ui/Root/PauseMenu");
            pause.Open();
            await Shot("10_pause");
            pause.Close();
            await Shot("11_end");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }

        GetTree().Quit(0);
    }

    // Wave 1a (plan §2.J item 6): a click on a tree or a stone near the hero is answered at once, on the pause too — the ring
    // with the cross-hair, the shake of a tree; the shot is taken a few frames after the click.
    private async Task TargetClickShot()
    {
        if (_root.View is not { } view || _root.PlayerInput is not { } input || _host.Simulation.World is not { } world)
        {
            return;
        }

        Core.WorldGen.StartPoint start = world.Map.Start;
        for (int r = 2; r < 14; r++)
        {
            for (int y = start.Y - r; y <= start.Y + r; y++)
            {
                for (int x = start.X - r; x <= start.X + r; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != r || world.Tiles.GetEffectiveResource(x, y) == Core.WorldGen.ResourceKind.None)
                    {
                        continue;
                    }

                    (int px, int py) = Core.Geometry.IsoProjection.TileCenter(x, y);
                    Vector2? hit = null;
                    float stand = WorldArt.TryGetShared(out WorldArt art, out _) ? WorldPicker.StandLift(world, art, x, y) : 0;
                    foreach (int lift in new[] { 4, 10, 16, 24, 0 })
                    {
                        Vector2 at = view.Camera.WorldToScreen(view.ToGlobal(new Vector2(px, py - stand - lift)));
                        if (WorldPicker.TryPickTarget(view, at, out int tx, out int ty, out bool point) && !point && (tx, ty) == (x, y))
                        {
                            hit = at;
                            break;
                        }
                    }

                    if (hit is { } screen && input.ClickAt(screen))
                    {
                        await Frames(6);
                        await Shot("00b_target_click");
                        _host.Simulation.Step(20);
                        await Frames(4);
                        await Shot("00c_target_marked");
                        _host.Send(new StopHeroCommand());
                        _host.Simulation.Step();
                        return;
                    }
                }
            }
        }

        GD.PushWarning("UI_SHOTS: no tree or stone near the start to click");
    }

    // The army without a command mode (30.10.2026): a selection with names, the selection bar and the hint at the cursor, a move
    // given on pause ("queued") and carried out, squads and the hero's squad, two squads selected together.
    private async Task CommandShots(CommandMode mode)
    {
        for (int i = 0; i < 4; i++)
        {
            _host.Send(new SpawnResidentCommand("guard"));
        }

        for (int i = 0; i < 2; i++)
        {
            _host.Send(new SpawnResidentCommand("archer"));
        }

        _host.Simulation.Step(3);
        mode._Process(0);
        mode.Refresh();

        // Step 2 wave 2.7 (P-257): the chief selected like a squad — his ring, the group panel's line and his verb at the cursor.
        if (mode.SelectChief())
        {
            mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
            Vector2 fighters = MiddleOfSelection(mode);
            mode.SelectChief();
            Hover(fighters + new Vector2(200, -60));
            await Shot("07a_chief_selected");
            mode.ClearSelection();
        }

        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        Vector2 middle = MiddleOfSelection(mode);
        Vector2 ground = middle + new Vector2(260, 90);
        Hover(ground);
        await Shot("07b_command_selected");

        _host.Scheduler.IsPaused = true;
        mode.OrderAt(ground);
        Hover(ground + new Vector2(-40, 60));
        await Shot("07c_command_move_queued");
        _host.Scheduler.IsPaused = false;
        _host.Simulation.Step(12);
        mode._Process(0);
        await Shot("07d_command_moving");

        var guards = mode.Squad.Where(m => m.Role == Core.Combat.SquadRole.Melee).Select(m => m.Entity).ToList();
        mode.SetSelection(guards.Take(2), add: false);
        mode.SaveGroup(1);
        mode.SetSelection(guards.Skip(2), add: false);
        mode.SaveGroup(2);
        mode.SetSelection(mode.Squad.Where(m => m.Role == Core.Combat.SquadRole.Ranged).Select(m => m.Entity), add: false);
        mode.SaveGroup(3);
        mode.SetSelection(guards.Take(2), add: false);
        mode.Follow();
        _host.Simulation.Step(2);
        mode._Process(0);
        mode.SetSelection(mode.Squad.Where(m => m.HasOrder && m.Order.Kind == Core.Combat.CombatOrderKind.Follow).Select(m => m.Entity), add: false);
        await Shot("07e_command_groups_follow");

        mode.RecallGroup(2);
        mode.ToggleGroup(3);
        Hover(MiddleOfSelection(mode) + new Vector2(-220, 70));
        await Shot("07f_command_two_squads");
        await TowerShots(mode);
        mode.ClearSelection();
    }

    // Squad 3 (the archers) onto a tower joined by a wall with stairs (24.10.2026): the hint over the deck, then the archers on it.
    private async Task TowerShots(CommandMode mode)
    {
        CoreSimulation sim = _host.Simulation;
        if (mode.View is not { } view || !TryPutGroup(sim, TowerPost, [], out _, out Dictionary<Piece, EntityId> ids)
            || !ids.TryGetValue(TowerPost[0], out EntityId towerId) || !sim.World!.Buildings.TryGet(towerId, out Building tower)
            || view.Chunks.Art is not { } art)
        {
            GD.PushError("UI_SHOTS: no place for the tower post");
            return;
        }

        sim.Step();
        view.Camera.SetZoom(4f);
        view.Camera.CenterOnTile(tower.X - 2, tower.Y - 2);
        mode.RecallGroup(3);
        (int px, int py) = Core.Geometry.IsoProjection.TileCenter(tower.X + 1, tower.Y + 1);
        Vector2 deck = view.Camera.WorldToScreen(new Vector2(px, py - WorldPicker.StandLift(sim.World, art, tower.X + 1, tower.Y + 1)));
        Hover(deck);
        await Shot("07g_command_tower_hint");
        mode.OrderAt(deck);
        sim.Step(5);
        mode._Process(0);
        for (int i = 0; i < 40 && mode.Squad.Any(m => mode.Selected.Contains(m.Entity) && m.IsMoving); i++)
        {
            sim.Step(10);
            mode._Process(0);
        }

        sim.Step(2);
        mode._Process(0);
        Hover(deck + new Vector2(0, 160));
        await Shot("07h_command_on_tower");
        view.Camera.SetZoom(2f);
        if (ids.TryGetValue(TowerPost[^1], out EntityId barracks))
        {
            mode.ClearSelection();
            await RecruitShots(barracks);
        }
    }

    // Wave 1b, UI v2 wave 4: "+" on a field with no free laborer opens «Назначения» on it (the best for the place and the candidates),
    // placing a lumberjack asks next to the button, and the yes ends in the toast "lumberjack X became a farmer (you picked)".
    private async Task WorkerPickerShots(EntityId field)
    {
        CoreSimulation sim = _host.Simulation;
        PinLaborersAway(field);
        _root.Selection.Select(field);
        var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        await Frames(2);
        inspector.AddWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Seconds(0.3);
        await Shot("05b_worker_picker");
        if (_root.Assignments is { IsOpen: true } panel && panel.BestResident != EntityId.None)
        {
            panel.PlaceBest();
            await Frames(2);
            await Shot("05c_worker_question");
            panel.Question.Yes?.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step();
            await Frames(10);
            await Shot("05d_trade_toast");
            panel.Close();
        }

        _root.Selection.Clear();
    }

    // Step 2 wave 2.3в: pins the free laborers to the other workplaces ("+") until none is left or no place has room, so "+" at
    // `except` finds nobody free and opens «Назначения».
    private void PinLaborersAway(EntityId except)
    {
        CoreSimulation sim = _host.Simulation;
        GameWorld world = sim.World!;
        foreach (EntityId place in world.Buildings.Entities.ToArray())
        {
            if (place == except || !world.Buildings.TryGet(place, out Building b) || b.Settlement != Building.PlayerSettlement
                || !Core.Jobs.WorkCrews.TryGetWork(sim.Content, b, out _, out int slots))
            {
                continue;
            }

            for (int i = Core.Jobs.WorkCrews.Of(world, place).Count; i < slots && Core.Residents.Wants.FreeLaborers(sim, world) > 0; i++)
            {
                _host.Send(new AssignWorkerCommand(place, 1));
                sim.Step();
            }
        }

        sim.Step(20);
    }

    // The hire on the barracks' card (step 2 wave 2.4a): the archers' role with «Нанять N», then its question.
    private async Task RecruitShots(EntityId barracks)
    {
        CoreSimulation sim = _host.Simulation;
        Give("sword", 3);
        Give("bow", 2);
        EntityId storage = sim.World!.Buildings.Entities.ToArray().FirstOrDefault(b => Core.Economy.Storages.IsAvailableStorage(sim, b));
        if (storage != EntityId.None)
        {
            _host.Send(new DepositHeroItemsCommand(storage));
            sim.Step();
        }

        _root.Selection.Select(barracks);
        var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        await Frames(2);
        if (inspector.ChooseHireRole("archer"))
        {
            await Seconds(0.3);
            await Shot("07i_barracks_hire");
        }

        _root.Selection.Clear();
    }

    private static Vector2 MiddleOfSelection(CommandMode mode)
    {
        Vector2 sum = Vector2.Zero;
        int n = 0;
        foreach (Core.Combat.SquadMember m in mode.Squad)
        {
            if (mode.Selected.Contains(m.Entity))
            {
                sum += mode.ScreenOf(m);
                n++;
            }
        }

        return n > 0 ? sum / n : mode.View?.GetViewportRect().Size / 2 ?? Vector2.Zero;
    }

    // Moves the (virtual) mouse to a viewport point, so the hint at the cursor shows on the screenshot.
    private void Hover(Vector2 viewportPoint)
    {
        Vector2 window = GetViewport().GetScreenTransform() * viewportPoint;
        Input.ParseInputEvent(new InputEventMouseMotion { Position = window, GlobalPosition = window });
    }

    // A settlement: center, storage, houses, a field, a wheat field, a sawmill and a mine (when a vein is near), residents.
    private Dictionary<string, EntityId> Setup()
    {
        CoreSimulation sim = _host.Simulation;
        var built = new Dictionary<string, EntityId>();
        _host.Send(new RevealAllCommand());
        sim.Step();
        Give("wood", 10);
        Place(built, "campfire");
        sim.Step(BuildTicks);
        foreach (string id in new[] { "storage", "house", "field", "sawmill", "mine", "wheat_field" })
        {
            Give("wood", 60);
            Give("stone", 30);
            Place(built, id);
        }

        sim.Step(BuildTicks);
        Give("wood", 60);
        Give("stone", 40);
        if (built.TryGetValue("storage", out EntityId storage))
        {
            _host.Send(new DepositHeroItemsCommand(storage));
            sim.Step();
        }

        Give("wood", 12);
        for (int i = 0; i < 5; i++)
        {
            _host.Send(new SpawnResidentCommand(string.Empty));
        }

        sim.Step(40);
        if (sim.World?.Map.Start is { } start)
        {
            _root.CenterOn(start.X, start.Y);
        }

        return built;
    }

    private void Give(string item, int count)
    {
        _host.Send(new GiveItemCommand(item, count));
        _host.Simulation.Step();
    }

    private void Place(Dictionary<string, EntityId> built, string id)
    {
        CoreSimulation sim = _host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        var start = world.Map.Start;
        if (id == "mine")
        {
            // A mine stands on a vein: try around the veins nearest to the start.
            foreach (Core.WorldGen.Vein vein in world.Map.Veins.OrderBy(v => Math.Abs(v.X - start.X) + Math.Abs(v.Y - start.Y)).Take(6))
            {
                for (int dy = -2; dy <= 1; dy++)
                {
                    for (int dx = -2; dx <= 1; dx++)
                    {
                        if (Construction.CheckPlacement(sim, id, vein.X + dx, vein.Y + dy, 0).IsOk && TryPlace(built, id, vein.X + dx, vein.Y + dy))
                        {
                            return;
                        }
                    }
                }
            }
        }

        for (int ring = 2; ring < SearchRings; ring++)
        {
            for (int y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (int x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != ring || !Construction.CheckPlacement(sim, id, x, y, 0).IsOk)
                    {
                        continue;
                    }

                    TryPlace(built, id, x, y);
                    return;
                }
            }
        }

        GD.Print($"UI_SHOTS: no place for {id}");
    }

    private bool TryPlace(Dictionary<string, EntityId> built, string id, int x, int y)
    {
        GameWorld world = _host.Simulation.World!;
        long before = world.LastBuildingEventSequence;
        _host.Send(new PlaceBuildingCommand(id, x, y));
        _host.Simulation.Step();
        if (world.LastBuildingEventSequence == before + 1 && world.BuildingEvents[^1] is { Result: BuildResult.Ok } placed)
        {
            built[id] = placed.Building;
            return true;
        }

        return false;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }

    private async Task Shot(string name)
    {
        await Frames(6);
        Image image = GetViewport().GetTexture().GetImage();
        string path = System.IO.Path.Combine(_dir, name + ".png");
        Error result = image.SavePng(path);
        _count++;
        GD.Print($"UI_SHOTS {path} {image.GetWidth()}x{image.GetHeight()} ({result})");
    }
}
