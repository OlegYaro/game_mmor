using Core.Buildings;
using Core.Entities;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 2-D screenshots (<c>UI_SHOTS_SCENE=production</c>, В5, И5 part 2): a village with five workshops — a sawmill
/// keeping its boards, a forge making a batch of swords, a stonecutter stopped, a smelter without ore, a mill without a worker —
/// the window «Производство» (P) on «все» and on «стоят», the inspector of the forge with its recipe card, the chief's blueprints
/// and the smith's work, and the inspector of the sawmill keeping its stock. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunProductionAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            while (Construction.SettlementPopulation(sim) < 4)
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
            foreach (string id in new[] { "forge", "stonecutter", "smelter", "mill" })
            {
                Give("wood", 40);
                Give("stone", 40);
                Place(built, id);
            }

            foreach (string id in new[] { "forge", "stonecutter", "smelter", "mill" })
            {
                StepUntilActive(built.GetValueOrDefault(id));
            }
            if (!built.TryGetValue("sawmill", out EntityId sawmill) || !built.TryGetValue("forge", out EntityId forge)
                || !built.TryGetValue("stonecutter", out EntityId stonecutter) || !built.TryGetValue("storage", out EntityId storage))
            {
                GD.PushError("UI_SHOTS production: no place for the workshops");
                return;
            }

            // Inputs in the storage, a craftsman at the sawmill and one at the forge, two blueprints for the forge's block.
            Give("wood", 80);
            Give("ingot", 30);
            _host.Send(new DepositHeroItemsCommand(storage));
            _host.Send(new SpawnResidentCommand("craftsman"));
            _host.Send(new SpawnResidentCommand("craftsman"));
            sim.Step(2);
            _host.Send(new AssignWorkerCommand(sawmill, 1));
            _host.Send(new AssignWorkerCommand(forge, 1));
            _host.Send(new SetWorkshopOrderCommand(forge, 10));
            _host.Send(new SetWorkshopOrderCommand(stonecutter, 0));
            _host.Send(new DevGearCommand("gear_mail_shirt", true));
            _host.Send(new DevGearCommand("gear_chief_sword", true));
            sim.Step(900);

            var window = new ProductionWindow { Name = "ProductionWindow" };
            _root.UiRoot.AddChild(window);
            window.Bind(_host);
            await Frames(2);
            window.Open();
            window.ShowFilter(ProductionWindow.FilterAll);
            await Shot("w2d_01_production_all");
            window.ShowFilter(ProductionWindow.FilterIdle);
            await Shot("w2d_02_production_idle");
            window.Close();

            _root.Selection.Select(forge);
            await Shot("w2d_03_inspector_forge");
            _root.Selection.Select(sawmill);
            await Shot("w2d_04_inspector_sawmill");
            _root.Selection.Clear();
            GD.Print($"UI_SHOTS done: {_count} files in {_dir} ({world.Workshops.Count} workshops)");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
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
