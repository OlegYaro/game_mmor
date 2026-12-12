using Core.Battle;
using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Sim;
using Game.Battle;
using Game.Cinema;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4 wave 4.8 screenshots (<c>UI_SHOTS_SCENE=heraldry</c>, VIS-15, VIS-20): the new-game form with the family's arms and the arms
/// cycled to another; the loading screen's shield; the town hall, a tower and a gate flying the flag of the family; a letter with the
/// family's seal; the big map with the banner over the own town; the garrison in the family's colour with the regiments in their
/// palette colours under banners with the bars of strength and morale, against orcs with the lighter skin. Not a test.
/// </summary>
public partial class UiShots
{
    private async Task RunHeraldryAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.BattleHud is not { } hud || _root.BattleResult is not { } card
                || _root.CommandMode is not { } mode || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS heraldry: no view, battle HUD, result card, command mode or director");
                return;
            }

            // The new game form: the seed's arms, then others.
            var form = new NewGamePanel { Name = "NewGameShot" };
            _root.UiRoot.AddChild(form);
            form.SetParty(_host.Content.Chief);
            await Frames(5);
            await Shot("w4_8_01_new_game_arms");
            form.NextArms();
            form.NextArms();
            await Frames(5);
            await Shot("w4_8_02_new_game_other_arms");
            form.QueueFree();

            // The loading screen with the arms of the family.
            var loading = new Game.Menu.LoadingScreen();
            _root.UiRoot.AddChild(loading);
            await Frames(3);
            loading.Begin("ui.loading.new", "1024 × 1024 · 12345", ["ui.loading.step.world", "ui.loading.step.party"], 0);
            loading.ShowFamily(FamilyArmsStore.Current);
            await Frames(5);
            await Shot("w4_8_03_loading");
            loading.QueueFree();

            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 12, 4, out int x, out int y) || !Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS heraldry: no room for the buildings");
                return;
            }

            // The hall, a tower and a gate: the flag flies over each.
            List<EntityId> made = [];
            EntityId hall = Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", x, y, 0, made);
            EntityId tower = Smoke.BuildingRenderSmoke.PutFinished(sim, "tower", x + 5, y, 0, made);
            EntityId gate = Smoke.BuildingRenderSmoke.PutFinished(sim, "gate", x + 9, y, 0, made);
            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, made);
            view.Camera.SetZoom(3f);
            view.Camera.CenterOnTile(x + 5, y + 1);
            sim.Step(2);
            await Seconds(1.2);
            await Shot("w4_8_04_flags_hall_tower_gate");
            BuildingLayer buildings = _root.GetNode<BuildingLayer>("BuildingLayer");
            GD.Print($"UI_SHOTS heraldry: flags hall {buildings.FlagOf(hall) is not null}, tower {buildings.FlagOf(tower) is not null}, gate {buildings.FlagOf(gate) is not null}");

            // The same hall by an arms of another seed's choice: another figure and colours.
            FamilyArmsStore.Pending = FamilyCrest.Variant(sim.Seed, 3);
            FamilyArms other = FamilyArmsStore.Open(_host.SaveDirectory, sim.Seed + 1, world.Size, isNew: true);
            await Seconds(0.8);
            await Shot("w4_8_05_flags_other_arms");
            FamilyArmsStore.Open(_host.SaveDirectory, sim.Seed, world.Size, isNew: false);
            _ = other;

            // A letter with the seal of the family.
            director.Enabled = true;
            director.Show(new Moment(MomentKind.MilestoneReached, sim.Tick, x, y));
            await Seconds(3.5);
            await Shot("w4_8_06_letter_family_seal");
            director.Letter.Close();
            director.Enabled = false;
            await Frames(4);

            // The big map with the banner over the own town.
            _root.Minimap?.OpenWorld();
            await Frames(5);
            Game.Sim.UserSettings.SetMapLayerShown(Game.Sim.MapLayer.Start, true);
            _root.Minimap?.Window?.Redraw();
            await Seconds(1);
            await Shot("w4_8_07_map_family_banner");
            _root.Minimap?.Window?.Close();

            // The garrison, the regiments, the orcs.
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(cx, cy);
            for (int i = 0; i < 8; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 10; i++)
            {
                _host.Send(new SpawnResidentCommand("farmer"));
            }

            sim.Step(60);
            mode._Process(0);
            List<EntityId> guards = [.. mode.Squad.Where(m => m.Role == SquadRole.Melee).Select(m => m.Entity)];
            for (int n = 0; n < 2 && guards.Count >= 4 * (n + 1); n++)
            {
                mode.SetSelection(guards.Skip(4 * n).Take(4), add: false);
                mode.SaveGroup(n + 1);
                sim.Step();
            }

            mode.SetSelection([], add: false);
            await Frames(10);
            await Shot("w4_8_08_garrison_and_regiments_city");

            BattleTheatre first = await RegimentsBattle(sim, world, view, hud, cx, cy, "w4_8_09_deploy_colours");
            hud.StartButton.EmitSignal(Godot.BaseButton.SignalName.Pressed);
            _host.Scheduler.IsPaused = true;
            Step(sim, () => first.Phase == BattlePhase.Fight, 40_000);
            CombatLayer combat = _root.CombatLayer ?? throw new InvalidOperationException("no combat layer");
            for (int i = 0; i < 120 && combat.BannerCount == 0 && !BattleModeRules.Ended(world, first); i++)
            {
                Step(sim, () => false, 20);
                hud._Process(0);
                await Frames(2);
            }

            Step(sim, () => false, 10);
            await Frames(8);
            await Shot("w4_8_10_fight_banners_bars");
            GD.Print($"UI_SHOTS heraldry: banners {combat.BannerCount}, ended {BattleModeRules.Ended(world, first)}");
            Step(sim, () => false, 10);
            view.Camera.SetZoom(4f);
            await Frames(8);
            await Shot("w4_8_11_fight_banners_close");
            await FightOut(sim, world, card, first);
            GD.Print($"UI_SHOTS heraldry: arms {FamilyArmsStore.Current}; {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS heraldry: " + e);
        }
    }
}
