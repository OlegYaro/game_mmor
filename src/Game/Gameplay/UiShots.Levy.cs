using Core.Army;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.5 screenshots (<c>UI_SHOTS_SCENE=levy</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_5/</c>): the levy of the countryside (A3-22, Р1). A village with a town hall, a barracks and swords: Monday's
/// recruits on the barracks' card («Набор», the spearman, «Обучить N»); the recruits in training and the empty pool; a swordsman out of the
/// residents under the warning; the servicemen out of the barracks selected with «Уволить» in the group panel; the levy's line of the army in the
/// window «Мир». Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunLevyAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.CommandMode is not { } mode)
            {
                GD.PushError("UI_SHOTS levy: no view or army control");
                return;
            }

            List<EntityId> made = [];
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS levy: no room for the town hall");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, made);
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int bx, out int by) || !sim.Content.TryGetId("sword", out DefId sword))
            {
                GD.PushError("UI_SHOTS levy: no room for the barracks, or no sword");
                return;
            }

            EntityId barracks = Smoke.BuildingRenderSmoke.PutFinished(sim, "barracks", bx + 1, by + 1, 0, made);
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int sx, out int sy))
            {
                GD.PushError("UI_SHOTS levy: no room for the storage");
                return;
            }

            EntityId storage = Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx + 1, sy + 1, 0, made);
            Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, sword, 3);
            Spawn(6, "farmer");
            sim.Step(2);

            // Monday morning: the countryside's recruits come.
            sim.Step((int)(LevyRules.NextIntakeTick(sim) - sim.Tick + 1));
            Building b = world.Buildings.Get(barracks);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(b.X + 1, b.Y + 1);
            var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
            inspector.Show(barracks);
            await Frames(8);
            GD.Print($"UI_SHOTS levy: pool {LevyRules.Pool(sim)} of {LevyRules.PoolMax(sim)}, role '{inspector.HireRole}', levy {inspector.HireFromLevy}, count {inspector.HireCount}, line '{inspector.LevyLine.Text}'");
            await Shot("w4_5_01_barracks_levy");

            // «Обучить N»: the recruits train, the pool is empty.
            inspector.HireButton.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(2);
            inspector.Show(barracks);
            await Frames(8);
            GD.Print($"UI_SHOTS levy: training {LevyRules.TrainingAt(sim, barracks)}, pool {LevyRules.Pool(sim)}, button shut '{inspector.HireButton.Reason}', line '{inspector.LevyLine.Text}'");
            await Shot("w4_5_02_training_pool_empty");

            // The swordsman with the pool empty: out of the residents, under the warning.
            inspector.ChooseHireRole("guard");
            await Frames(8);
            GD.Print($"UI_SHOTS levy: guard from the residents, levy {inspector.HireFromLevy}, count {inspector.HireCount}");
            await Shot("w4_5_03_residents_warning");
            inspector.Hide();

            // A day later the servicemen are out: selected, the group panel has «Уволить».
            sim.Step((sim.Content.Combat.Levy!.TrainDays * (int)sim.Calendar.TicksPerDay) + 200);
            mode._Process(0);
            List<EntityId> servicemen = [.. world.Levy.Servicemen.Where(world.Residents.Has)];
            mode.SetSelection(servicemen, add: false);
            mode._Process(0);
            await Frames(8);
            GD.Print($"UI_SHOTS levy: {servicemen.Count} servicemen, population {Construction.SettlementPopulation(sim)}, residents {world.Residents.Count}");
            await Shot("w4_5_04_group_disband");

            // The window «Мир»: the levy's line of the army.
            mode.ClearSelection();
            if (_root.Minimap is { } minimap)
            {
                minimap.OpenWorld();
                await Frames(10);
                GD.Print($"UI_SHOTS levy: army '{_root.Army?.LevyText}'");
                await Shot("w4_5_05_army_levy");
                minimap.Window?.Close();
            }

            // «Уволить» two: they go home into the pool.
            List<EntityId> two = [.. servicemen.Take(2)];
            mode.SetSelection(two, add: false);
            mode.Disband();
            sim.Step(2);
            mode._Process(0);
            inspector.Show(barracks);
            await Frames(8);
            GD.Print($"UI_SHOTS levy: after disbanding two: pool {LevyRules.Pool(sim)}, servicemen {LevyRules.Servicemen(sim)}, disbanded {world.Levy.Disbanded}");
            await Shot("w4_5_06_after_disband");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS levy: " + e);
        }
    }
}
