using Core.Battle;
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
/// Iteration 2 screenshots of the battle mode for a defence (<c>UI_SHOTS_SCENE=battle</c>, Б22 part 1) into
/// <c>docs/iteration2/media/battle_mode/</c>: a town with four guards and ten villagers and a forced orc raid in its phases — the threat
/// in the city's mode with the raid block and «К обороне»; the deployment's intro; the battle HUD in the deployment paused; the fight;
/// the card «Итог боя»; the city back after «В город». Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunBattleAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.BattleHud is not { } hud || _root.BattleResult is not { } card)
            {
                GD.PushError("UI_SHOTS battle: no view or battle HUD or result card");
                return;
            }

            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS battle: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 10; i++)
            {
                _host.Send(new SpawnResidentCommand("farmer"));
            }

            sim.Step(60);
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step();
            if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
            {
                GD.PushError("UI_SHOTS battle: the forced raid did not set out");
                return;
            }

            Step(sim, () => sim.Tick >= raid.WarnTick + 20, 40_000);
            // Step 4, wave 4.3 (CUT-20): a raid of a few is small — the block's «К бою» expands it into the mode.
            RaidBattleButton prepare = _root.RaidPanel?.BattleButton ?? throw new InvalidOperationException("no raid block");
            _root.RaidPanel.Refresh(0.1);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(cx, cy);
            await Frames(8);
            await Shot("b22_01_threat_city");

            // «К обороне»: the deployment opens the mode, the intro plays its 0.6 s.
            prepare.Press();
            sim.Step();
            await Frames(2);
            await Shot("b22_02_deploy_intro");
            await Seconds(1);
            await Shot("b22_03_deploy_hud");

            // «В бой», then the raid on the map.
            hud.StartButton.EmitSignal(BaseButton.SignalName.Pressed);
            _host.Scheduler.IsPaused = true;
            BattleTheatre theatre = _root.BattleTheatre ?? throw new InvalidOperationException("the deployment did not open the battle mode");
            Step(sim, () => theatre.Phase == BattlePhase.Fight, 40_000);
            Step(sim, () => false, 150);
            await Frames(8);
            await Shot("b22_04_fight");

            foreach (EntityId member in RaidTactics.MembersOf(world, raid.Id))
            {
                _host.Send(new DevKillCommand(member));
            }

            Step(sim, () => BattleModeRules.Ended(world, theatre), 2_000);
            await Frames(8);
            await Shot("b22_05_result");

            card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
            await Seconds(1);
            await Shot("b22_06_back_in_city");
            GD.Print($"UI_SHOTS battle: theatre {theatre.Id} {theatre.Outcome}, mode {_root.InputState.Mode}; {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS battle: " + e);
        }
    }
}
