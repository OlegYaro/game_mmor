using Core.Battle;
using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Ui.Battle;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4 wave 4.7 screenshots (<c>UI_SHOTS_SCENE=battle_hud</c>, A3-24, UX-23, UX-40): a town with sixteen guards in four regiments and six
/// archers, an orc raid forced — the four-zone battle HUD of the deployment (top: phase, clock, pace, forces; left: regiments; right: the chosen
/// regiment's card and the news; bottom: the group panel and the big «В бой»), a regiment chosen, the fight, the result card v2, and the
/// «почему не работает» card on a finished workshop without a worker. Best at 1920x1080 and at 1280x720. Not a test.
/// </summary>
public partial class UiShots
{
    private async Task RunBattleHudAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.BattleHud is not { } hud || _root.BattleResult is not { } card
                || _root.CommandMode is not { } mode)
            {
                GD.PushError("UI_SHOTS battle_hud: no view, battle HUD, result card or command mode");
                return;
            }

            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS battle_hud: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 16; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 6; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            for (int i = 0; i < 10; i++)
            {
                _host.Send(new SpawnResidentCommand("farmer"));
            }

            sim.Step(60);
            mode._Process(0);
            List<EntityId> guards = [.. mode.Squad.Where(m => m.Role == SquadRole.Melee).Select(m => m.Entity)];
            List<EntityId> archers = [.. mode.Squad.Where(m => m.Role == SquadRole.Ranged).Select(m => m.Entity)];
            for (int n = 0; n < 4 && guards.Count >= 4 * (n + 1); n++)
            {
                mode.SetSelection(guards.Skip(4 * n).Take(4), add: false);
                mode.SaveGroup(n + 1);
                sim.Step();
            }

            mode.SetSelection(archers, add: false);
            mode.SaveGroup(5);
            sim.Step();
            mode.SetSelection([], add: false);

            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step();
            if (world.Factions.Parties.LastOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
            {
                throw new InvalidOperationException("the forced raid did not set out");
            }

            Step(sim, () => sim.Tick >= raid.WarnTick + 20, 40_000);
            RaidBattleButton prepare = _root.RaidPanel?.BattleButton ?? throw new InvalidOperationException("no raid block");
            _root.RaidPanel.Refresh(0.1);
            prepare.Press();
            sim.Step();
            await Seconds(1);
            BattleTheatre theatre = _root.BattleTheatre ?? throw new InvalidOperationException("the deployment did not open the battle mode");
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(cx, cy);
            hud._Process(0);
            await Frames(8);
            await Shot("w4_7_01_deploy");

            // A regiment chosen: its card on the right, the group panel below.
            mode.SetSelection(guards.Take(4), add: false);
            sim.Step(2);
            hud._Process(0);
            await Frames(8);
            await Shot("w4_7_02_regiment_chosen");

            // The sign: the regiment told to wait, the big «Знак!» button.
            mode.AwaitSign();
            sim.Step(2);
            hud._Process(0);
            await Frames(8);
            await Shot("w4_7_03_wait_for_sign");
            mode.GiveSign();

            hud.StartButton.EmitSignal(BaseButton.SignalName.Pressed);
            _host.Scheduler.IsPaused = true;
            Step(sim, () => theatre.Phase == BattlePhase.Fight, 40_000);
            Step(sim, () => false, 150);
            hud._Process(0);
            await Frames(8);
            await Shot("w4_7_04_fight");

            Step(sim, () => BattleModeRules.Ended(world, theatre), 6_000);
            KillRaiders(world);
            Step(sim, () => BattleModeRules.Ended(world, theatre), 2_000);
            sim.Step();
            await Frames(8);
            await Shot("w4_7_05_result_card");
            card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step();
            await Frames(2);

            // «Почему не работает»: a finished workshop without a worker.
            if (_root.Selection is { } selection && Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int wx, out int wy))
            {
                EntityId shop = Smoke.BuildingRenderSmoke.PutFinished(sim, "bakery", wx, wy, 0, []);
                sim.Step(2);
                view.Camera.SetZoom(4f);
                view.Camera.CenterOnTile(wx + 1, wy + 1);
                selection.Select(shop);
                await Frames(8);
                await Shot("w4_7_06_why_building");
                selection.Select(EntityId.None);
            }

            GD.Print($"UI_SHOTS battle_hud: theatre {theatre.Id} {theatre.Outcome}; {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS battle_hud: " + e);
        }
    }
}
