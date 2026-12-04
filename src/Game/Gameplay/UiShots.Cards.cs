using Core.Buildings;
using Core.Entities;
using Core.Sim;
using Game.Ui;
using Game.Ui.Assignments;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 4 screenshots (<c>UI_SHOTS_SCENE=cards</c>; mockups 01_town, 02_cards, 04_assign, 05_info): a village with its workshops —
/// the building card of the forge forging and asleep, the sawmill keeping its boards, the stonecutter standing without an order, the mill
/// without a worker, a field, a house, the storage, the town hall, a building site and the barracks; the «⋯» menu and the question of a
/// demolition; the price lit in the top bar; «Назначения» on «Все», «Стоят», «Мастерские», the barracks' card with «Нанять N» and its
/// question, the caravan's masters and a face in hand; the residents' plates on the map. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunCardsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            while (Construction.SettlementPopulation(sim) < 6)
            {
                _host.Send(new SpawnResidentCommand(string.Empty));
                sim.Step();
            }

            _host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[1]));
            sim.Step();
            Give("wood", 60);
            Give("stone", 40);
            Place(built, "town_hall");
            StepUntilActive(built.GetValueOrDefault("town_hall"));
            foreach (string id in new[] { "forge", "stonecutter", "smelter", "mill", "barracks" })
            {
                Give("wood", 60);
                Give("stone", 60);
                Place(built, id);
            }

            foreach (string id in new[] { "forge", "stonecutter", "smelter", "mill", "barracks" })
            {
                StepUntilActive(built.GetValueOrDefault(id));
            }

            if (!built.TryGetValue("sawmill", out EntityId sawmill) || !built.TryGetValue("forge", out EntityId forge)
                || !built.TryGetValue("stonecutter", out EntityId stonecutter) || !built.TryGetValue("storage", out EntityId storage))
            {
                GD.PushError("UI_SHOTS cards: no place for the workshops");
                return;
            }

            // Inputs in the storage, craftsmen at the sawmill and the forge, the forge on its hold of swords, the stonecutter stopped
            // by «держать 0» of the blocks.
            Give("wood", 80);
            Give("ingot", 30);
            Give("sword", 2);
            Give("bow", 2);
            _host.Send(new DepositHeroItemsCommand(storage));
            _host.Send(new SpawnResidentCommand("craftsman"));
            _host.Send(new SpawnResidentCommand("craftsman"));
            sim.Step(2);
            _host.Send(new AssignWorkerCommand(sawmill, 1));
            _host.Send(new AssignWorkerCommand(forge, 1));
            _host.Send(new SetStockLimitCommand("stone_block", 0));
            if (built.TryGetValue("field", out EntityId field))
            {
                _host.Send(new AssignWorkerCommand(field, 1));
            }

            sim.Step(600);
            var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");

            await Card(forge, "c01_card_forge_sword");
            await Card(sawmill, "c02_card_sawmill_keep");
            await Card(stonecutter, "c03_card_stonecutter_stands");
            await Card(built.GetValueOrDefault("mill"), "c04_card_mill_no_worker");
            await Card(built.GetValueOrDefault("field"), "c05_card_field");
            await Card(built.GetValueOrDefault("house"), "c06_card_house");
            await Card(storage, "c07_card_storage");
            await Card(built.GetValueOrDefault("town_hall"), "c08_card_town_hall");
            await Card(built.GetValueOrDefault("barracks"), "c09_card_barracks");

            // The forge asleep: «держать 0» swords.
            _host.Send(new SetStockLimitCommand("sword", 0));
            sim.Step(30);
            await Card(forge, "c10_card_forge_sleep");

            // «⋯» and the demolition's question; the upgrade's price lit in the top bar.
            _root.Selection.Select(sawmill);
            await Frames(4);
            inspector.MoreButton.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(4);
            await Shot("c11_card_more_menu");
            inspector.DemolishButton.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(4);
            await Shot("c12_card_demolish_question");
            inspector.Question.Close();
            CostHighlight.Show(inspector.UpgradeButton, inspector.PriceChips.Select(c => new CostLine(c.Item, 40)));
            _root.Hud.Resources.RefreshNow();
            await Frames(4);
            await Shot("c13_card_upgrade_price");
            CostHighlight.Clear(inspector.UpgradeButton);
            _root.Selection.Clear();

            // A building site.
            Give("wood", 60);
            Give("stone", 30);
            Place(built, "house");
            sim.Step(BuildTicks / 3);
            await Card(built.GetValueOrDefault("house"), "c14_card_construct");

            // «Назначения»: all, standing, workshops; the barracks' hire on its card; the caravan, a face in hand.
            if (_root.Assignments is { } panel)
            {
                panel.Focus(stonecutter);
                await Seconds(0.5);
                await Shot("a01_assign_all");
                panel.ShowFilter(AssignmentsPanel.FilterIdle);
                await Frames(4);
                await Shot("a02_assign_idle");
                panel.ShowFilter(AssignmentsPanel.FilterWorkshops);
                await Frames(4);
                await Shot("a03_assign_workshops");
                panel.ShowFilter(AssignmentsPanel.FilterAll);
                if (built.TryGetValue("barracks", out EntityId barracks))
                {
                    // Step 2 wave 2.4a: soldiers are hired on the barracks' card, not in «Назначения».
                    panel.Close();
                    _root.Selection.Select(barracks);
                    await Seconds(0.6);
                    await Shot("a04_card_barracks_hire");
                    _root.Selection.Clear();
                }

                _host.Send(new DevCaravanCommand());
                sim.Step(2);
                panel.Focus(EntityId.None);
                panel.CaravanButton.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(6);
                await Shot("a06_assign_caravan");
                panel.CaravanButton.EmitSignal(BaseButton.SignalName.Pressed);
                if (panel.Cards.Count > 0)
                {
                    panel.Pick(panel.Cards[0].Resident);
                    await Frames(4);
                    await Shot("a07_assign_face_in_hand");
                }

                panel.Close();
            }

            // The residents' plates near the town (zoom 2): a soldier of the barracks, a selected resident.
            EntityId[] people = [.. world.Residents.Entities.ToArray().Where(r => Core.Jobs.WorkCrews.WorkplaceOf(world, r) == EntityId.None)];
            if (built.TryGetValue("barracks", out EntityId camp) && people.Length > 1)
            {
                _host.Send(new RecruitSoldierCommand(camp, people[0], "guard"));
                sim.Step(20);
                _root.ResidentSelection.Select(people[1]);
            }

            if (_root.View is { } view && world.Map.Start is { } start)
            {
                view.Camera.SetZoom(2f);
                _root.CenterOn(start.X, start.Y);
                _root.Plates?.Scan();
                await Frames(10);
                await Shot("p01_plates");

                // The group panel of the selected fighters (CONTROLS §4.3).
                if (_root.CommandMode is { } mode && people.Length > 0)
                {
                    mode.SetSelection([people[0]], add: false);
                    _root.SelectionBar?.Refresh();
                    await Frames(6);
                    await Shot("p02_group_panel");
                    mode.SetSelection([], add: false);
                }
            }

            GD.Print($"UI_SHOTS done: {_count} files in {_dir} (card {inspector.Size}, plates {_root.Plates?.Plates.Count ?? 0})");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }

        async Task Card(EntityId building, string name)
        {
            if (building == EntityId.None)
            {
                return;
            }

            _root.Selection.Select(building);
            await Seconds(0.6);
            await Shot(name);
            _root.Selection.Clear();
        }
    }

    // Runs the game until `building` stands finished (its builders are the laborers), at most a game day.
    private void StepUntilActive(EntityId building)
    {
        CoreSimulation sim = _host.Simulation;
        long until = sim.Tick + sim.Calendar.TicksPerDay;
        while (building != EntityId.None && sim.Tick < until && sim.World!.Buildings.TryGet(building, out Building b) && b.State != BuildingState.Active)
        {
            sim.Step();
        }
    }
}
