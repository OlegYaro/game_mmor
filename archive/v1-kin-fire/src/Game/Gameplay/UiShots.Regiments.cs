using Core.Battle;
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
/// Step 4 wave 4.6 screenshots (<c>UI_SHOTS_SCENE=regiments</c>, A3-25, A3-28): a town with sixteen guards in four regiments and six
/// archers in a fifth, an orc raid forced twice — the battle HUD of the deployment with the wing banners and the regiments' cards
/// «Полк N · мечи a/b»; the left wing selected by its banner and ordered to hold as one; the wing opened (its regiments alone); the city
/// after the first battle with the regiments' stars on the hotkey banners; the second battle's cards with the stars. Not a test.
/// </summary>
public partial class UiShots
{
    private async Task RunRegimentsAsync()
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
                GD.PushError("UI_SHOTS regiments: no view, battle HUD, result card or command mode");
                return;
            }

            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS regiments: no room for the campfire");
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

            // The first battle: the deployment's HUD with the wings, the left wing chosen and held, the wing opened.
            BattleTheatre first = await RegimentsBattle(sim, world, view, hud, cx, cy, "w4_6_01_deploy_wings");
            if (hud.Squads.WingTitleOf(WingKind.Left) is { Length: > 0 })
            {
                hud.Squads.PressWing(WingKind.Left);
                mode.OrderSquads(SquadOrderKind.Hold, queue: false);
                sim.Step(2);
                hud._Process(0);
                await Frames(8);
                await Shot("w4_6_02_left_wing_selected");
                hud.Squads.Open(WingKind.Left);
                hud._Process(0);
                await Frames(8);
                await Shot("w4_6_03_left_wing_open");
                hud.Squads.Open(WingKind.None);
            }

            hud.StartButton.EmitSignal(BaseButton.SignalName.Pressed);
            _host.Scheduler.IsPaused = true;
            Step(sim, () => first.Phase == BattlePhase.Fight, 40_000);
            Step(sim, () => false, 150);
            hud._Process(0);
            await Frames(8);
            await Shot("w4_6_04_fight_wings");
            await FightOut(sim, world, card, first);

            // The stars need kills as well as battles: more raids, fought out, until a regiment earns one (at most six).
            for (int i = 0; i < 6 && !world.Combat.Squads.Any(s => s.Faction == FactionIds.Player && s.Stars > 0); i++)
            {
                Step(sim, () => false, 600);
                BattleTheatre more = await RegimentsBattle(sim, world, view, hud, cx, cy, null);
                hud.StartButton.EmitSignal(BaseButton.SignalName.Pressed);
                _host.Scheduler.IsPaused = true;
                Step(sim, () => more.Phase == BattlePhase.Fight, 40_000);
                await FightOut(sim, world, card, more);
            }

            mode.SetSelection([], add: false);
            mode._Process(0);
            _root.SquadStrip?.Refresh();
            await Seconds(1);
            await Shot("w4_6_05_city_stars");

            // The second battle: the cards carry the stars the first one gave.
            Step(sim, () => false, 600);
            BattleTheatre second = await RegimentsBattle(sim, world, view, hud, cx, cy, "w4_6_06_second_battle_stars");
            string stars = string.Join(", ", world.Combat.Squads.Where(s => s.Faction == FactionIds.Player)
                .Select(s => $"#{s.Id} n{s.Number} {CombatNames.Wings[(int)s.Wing]} {s.Stars}* b{s.Battles} k{s.Kills}"));
            GD.Print($"UI_SHOTS regiments: theatres {first.Id} {first.Outcome}, {second.Id}; squads {stars}; {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS regiments: " + e);
        }
    }

    // The fight runs out by itself (the regiments' kills count); a raid left after it is taken away; back to the city.
    private async Task FightOut(CoreSimulation sim, GameWorld world, BattleResultCard card, BattleTheatre theatre)
    {
        Step(sim, () => BattleModeRules.Ended(world, theatre), 6_000);
        KillRaiders(world);
        Step(sim, () => BattleModeRules.Ended(world, theatre), 2_000);
        card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        await Frames(2);
    }

    // Forces an orc raid, waits for its warning and opens the deployment by the raid block; the shot of its HUD (none without a name).
    private async Task<BattleTheatre> RegimentsBattle(CoreSimulation sim, GameWorld world, Game.World.WorldView view, BattleHud hud, int cx, int cy, string? name)
    {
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
        if (name is not null)
        {
            hud._Process(0);
            await Frames(8);
            await Shot(name);
        }

        return theatre;
    }

    private void KillRaiders(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties.Where(p => p.Kind == PartyKind.Raid).ToList())
        {
            foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
            {
                _host.Send(new DevKillCommand(member));
            }
        }
    }
}
