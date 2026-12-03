using Core.Entities;
using Core.Residents;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 5-A screenshots (<c>UI_SHOTS_SCENE=residents</c>, В9, 04_ui_design.md §B5): a village of 30 residents in several
/// trades, some without a house, the window «Жители» on «Люди», «Ремёсла», «Тонкая настройка» and the filter «Без дома», then the
/// picker «Кого поставить?» at a field with no free laborer and its question about changing a trade. It prints whether the window's
/// body needs its scroll bar on the tab «Люди» and «Ремёсла» (the goal: no scrolling at 1280×720). Not a test: a person looks at the pictures.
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
                _host.Send(new SpawnResidentCommand(i % 3 == 0 ? string.Empty : trades[i % trades.Length]));
                sim.Step();
            }

            _host.Send(new SetWantCommand("lumberjack", 4));
            _host.Send(new SetWantCommand("stonemason", 1));
            sim.Step(60);

            var window = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
            window.Open();
            await Shot("w5a_01_residents_people");
            ReportScroll(window, "people");

            window.PressPreset(WorkPreset.Food);
            sim.Step();
            window.Refresh();
            await Shot("w5a_02_residents_preset_food");
            window.PressPreset(WorkPreset.Food);
            sim.Step();
            window.ShowFilter(ResidentsWindow.FilterHomeless);
            await Shot("w5a_04_residents_homeless");
            window.ShowFilter(ResidentsWindow.FilterAll);
            window.Close();

            if (built.TryGetValue("field", out EntityId field))
            {
                _host.Send(new SetWantCommand("farmer", 0));
                _host.Send(new SetWantCommand("lumberjack", sim.World!.Residents.Count));
                sim.Step(20);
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

    // Whether the body of the window overflows its box, i.e. whether the player would have to scroll the tab.
    private static void ReportScroll(ResidentsWindow window, string tab)
    {
        ScrollContainer? scroll = window.GetNodeOrNull<ScrollContainer>("Column/Scroll");
        bool needed = scroll is not null && window.Body.GetCombinedMinimumSize().Y > scroll.Size.Y;
        GD.Print($"UI_SHOTS residents {tab}: window {window.Size}, body needs {window.Body.GetCombinedMinimumSize().Y} of {scroll?.Size.Y}, scroll needed: {needed}");
    }
}
