using Core.Entities;
using Core.Residents;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 5-A screenshots (<c>UI_SHOTS_SCENE=residents</c>, В9, 04_ui_design.md §B5): a village of 30 residents in several
/// trades and no laborer, some without a house, the window «Жители» and its filter «Без дома», then the picker «Кого поставить?» at a
/// field (no free laborer: it pins a resident of another trade) and its question about changing a trade. It prints whether the
/// window's body needs its scroll bar (the goal: no scrolling at 1280×720). Not a test: a person looks at the pictures.
/// </summary>
public partial class UiShots
{
    private const int ResidentsGoal = 30;

    private async Task RunResidentsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            CoreSimulation sim = _host.Simulation;
            string[] trades = ["farmer", "lumberjack", "stonemason", "miner", "craftsman", "farmer", "lumberjack"];
            for (int i = 0; sim.World!.Residents.Count < ResidentsGoal; i++)
            {
                _host.Send(new SpawnResidentCommand(trades[i % trades.Length]));
                sim.Step();
            }

            sim.Step(60);

            var window = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
            window.Open();
            await Shot("w5a_01_residents_people");
            ReportScroll(window, "people");

            window.ShowFilter(ResidentsWindow.FilterHomeless);
            await Shot("w5a_04_residents_homeless");
            window.ShowFilter(ResidentsWindow.FilterAll);
            window.Close();

            if (built.TryGetValue("field", out EntityId field))
            {
                PinLaborersAway(field);
                _root.Selection.Select(field);
                var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
                await Frames(2);
                inspector.AddWorkerButton.EmitSignal(BaseButton.SignalName.Pressed);
                await Seconds(0.3);
                await Shot("w5a_05_worker_picker");
                if (_root.Assignments is { IsOpen: true } panel && panel.BestResident != Core.Entities.EntityId.None)
                {
                    panel.PlaceBest();
                    await Frames(2);
                    await Shot("w5a_06_worker_question");
                    panel.Question.Close();
                    panel.Close();
                }

                _root.Selection.Clear();
            }

            GD.Print($"UI_SHOTS done: {_count} files in {_dir} ({sim.World!.Residents.Count} residents)");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    // Step 3a, wave 3а.6 (UX-09): the steward's pictures alone (UI_SHOTS_SCENE=steward): the village of the residents' scene, then StewardShots.
    private async Task RunStewardAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            CoreSimulation sim = _host.Simulation;
            string[] trades = ["farmer", "lumberjack", "stonemason", "craftsman", "farmer", "lumberjack"];
            for (int i = 0; sim.World!.Residents.Count < 12; i++)
            {
                _host.Send(new SpawnResidentCommand(trades[i % trades.Length]));
                sim.Step();
            }

            sim.Step(60);
            await StewardShots(built);
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    // Step 3a, wave 3а.6 (UX-09 «Староста»): the switch of the page «Люди» on «Строить» with what it holds, the page «Склад» with the wood
    // pinned by hand (its lock lit) and the steward's stone, «Назначения» with the sawmill's crew pinned.
    private async Task StewardShots(Dictionary<string, EntityId> built)
    {
        CoreSimulation sim = _host.Simulation;
        _host.Send(new SetStockLimitCommand("wood", 250));
        sim.Step();
        var window = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
        window.Open();
        window.ChooseCourse(1);
        sim.Step(2);
        window.Refresh();
        await Frames(2);
        await Shot("w3a6_01_people_course_build");
        window.Close();

        var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        storage.OpenOn(Core.Content.ItemUiGroups.Wood);
        await Frames(2);
        await Shot("w3a6_02_storage_wood_pinned");
        storage.ChooseBasket(Core.Content.ItemUiGroups.Stone);
        await Frames(2);
        await Shot("w3a6_03_storage_stone_steward");
        storage.Close();

        if (built.TryGetValue("sawmill", out EntityId sawmill) && _root.Assignments is { } panel)
        {
            panel.Focus(sawmill);
            panel.PressPin(sawmill);
            sim.Step(2);
            panel.ShowFilter(Game.Ui.Assignments.AssignmentsPanel.FilterWorkshops);
            await Seconds(0.3);
            await Shot("w3a6_04_assign_sawmill_pinned");
            panel.Close();
        }

        GD.Print($"UI_SHOTS steward: course {sim.Content.Steward.Courses[sim.World!.StewardCourse].Id}, pinned limits {sim.World.PinnedLimits.Count}, buildings {sim.World.PinnedBuildings.Count}");
    }

    // Whether the body of the window overflows its box, i.e. whether the player would have to scroll the tab.
    private static void ReportScroll(ResidentsWindow window, string tab)
    {
        ScrollContainer? scroll = window.GetNodeOrNull<ScrollContainer>("Column/Scroll");
        bool needed = scroll is not null && window.Body.GetCombinedMinimumSize().Y > scroll.Size.Y;
        GD.Print($"UI_SHOTS residents {tab}: window {window.Size}, body needs {window.Body.GetCombinedMinimumSize().Y} of {scroll?.Size.Y}, scroll needed: {needed}");
    }
}
