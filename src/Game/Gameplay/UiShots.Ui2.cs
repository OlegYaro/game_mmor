using Core.Entities;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 «after» pictures (<c>UI_SHOTS_SCENE=ui2</c>, В15, 04_ui_design.md §C3): the subjects of <c>media/ui_before</c> in the same order and
/// with the same file names (number, subject, <c>_1280</c> or <c>_2560</c> by the window), taken in a dense village: 30 residents, the storage, the
/// fields and a caravan with gold. Subjects that need a state of their own (a raid, a march, the letters, the new game form) are taken by the
/// scenes of their waves (<c>war</c>, <c>campaign</c>, <c>menus</c>, <c>goals</c>, <c>trade</c>) and copied to <c>ui_after</c> under the same names.
/// Not a test: a person looks at the pictures.
/// </summary>
public partial class UiShots
{
    private const int Ui2Residents = 30;

    private string _ui2Size = "1280";

    private async Task RunUi2Async()
    {
        try
        {
            await Frames(10);
            _ui2Size = GetViewport().GetVisibleRect().Size.X >= 2000 ? "2560" : "1280";
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            CoreSimulation sim = _host.Simulation;
            string[] trades = ["farmer", "lumberjack", "stonemason", "miner", "craftsman", "farmer", "lumberjack"];
            for (int i = 0; sim.World!.Residents.Count < Ui2Residents; i++)
            {
                _host.Send(new SpawnResidentCommand(i % 3 == 0 ? string.Empty : trades[i % trades.Length]));
                sim.Step();
            }

            sim.Step(60);
            await Ui2Shot("01_hud_topbar");

            var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
            menu.ToggleVisible();
            int number = 2;
            foreach (string category in menu.Categories)
            {
                menu.SelectCategory(category);
                menu.PreviewFirst();
                await Ui2Shot($"{number++:00}_build_menu_{category}");
            }

            menu.ToggleVisible();
            number = 11;
            foreach (string id in new[] { "house", "storage", "field" })
            {
                if (built.TryGetValue(id, out EntityId entity))
                {
                    _root.Selection.Select(entity);
                    await Ui2Shot($"{number}_inspector_{id}");
                }

                number++;
            }

            _root.Selection.Clear();
            var residents = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
            residents.Open();
            await Ui2Shot("14_residents_window");
            residents.ShowFilter(ResidentsWindow.FilterIdle);
            await Ui2Shot("27_residents_specialists");
            residents.ShowFilter(ResidentsWindow.FilterAll);
            residents.Close();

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
                await Ui2Shot("15_worker_picker");
                if (_root.Assignments is { IsOpen: true } panel && panel.BestResident != EntityId.None)
                {
                    panel.PlaceBest();
                    await Ui2Shot("16_worker_question");
                    panel.Question.Close();
                    panel.Close();
                }

                _root.Selection.Clear();
                _host.Send(new SetWantCommand("lumberjack", 0));
                _host.Send(new SetWantCommand("farmer", Core.Content.LaborBalanceDef.AutoWant));
                sim.Step();
            }

            var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            storage.Open();
            if (built.TryGetValue("storage", out EntityId store))
            {
                storage.Select(store);
            }

            await Ui2Shot("17_storage_window");
            storage.Close();

            TradePane trade = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow").Trade;
            trade.Open();
            trade._Process(0);
            Give("gold", 300);
            _host.Send(new DevCaravanCommand());
            sim.Step(2);
            trade._Process(0);
            trade.Refresh();
            await Ui2Shot("28_trade_window");
            trade.ChooseQuantity(30);
            trade.BuyButton("wood")?.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(1);
            await Frames(10);
            await Ui2Shot("29_trade_after_buy");
            trade.Close();

            FactionsPane factions = _root.Factions!;
            factions.Open();
            await Ui2Shot("33_factions_window");
            factions.Close();

            var hero = _root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
            hero.Open();
            await Ui2Shot("34_hero_window");
            hero.Close();

            if (_root.Minimap is { Window: null } map)
            {
                map.ToggleExpanded();
                await Frames(2);
                await Ui2Shot("23_world_map");
                map.ToggleExpanded();
            }

            var pause = _root.GetNode<Game.Menu.PauseMenu>("Ui/Root/PauseMenu");
            pause.Open();
            await Ui2Shot("25_pause_menu");
            pause.Close();
            GD.Print($"UI_SHOTS done: {_count} files in {_dir} ({sim.World!.Residents.Count} residents)");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    private Task Ui2Shot(string name) => Shot(name + "_" + _ui2Size);
}
