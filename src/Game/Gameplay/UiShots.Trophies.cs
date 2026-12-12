using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Sim;
using Game.Smoke;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.18 screenshots (<c>UI_SHOTS_SCENE=trophies</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_18/</c>): the named regiments and the hall of trophies (A3-28, A3-30), all through Core's commands and rules. A
/// town with a town hall and the soldiers of <see cref="PacifyScenario"/> in hotkey regiments; twenty wolves come at the first regiment (the hunt); the
/// campaign takes the nearest orc camp (its banner hangs in the hall); a test raid is beaten off for a captive. The pictures: the hotkey banners
/// with a title's mark and stars, the chronicle's tab «Полки», the town hall's card with the hall of trophies and the banners on its front, the
/// captive's «В ученики» and the hall after it. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunTrophiesAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.CommandMode is not { } mode)
            {
                GD.PushError("UI_SHOTS trophies: no view, director or command mode");
                return;
            }

            if (PacifyScenario.BuildTown(_host) is { } noTown || PacifyScenario.NearestOrcCamp(sim) is not { } camp)
            {
                GD.PushError("UI_SHOTS trophies: no town or no orc camp");
                return;
            }

            List<EntityId> made = [];
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS trophies: no room for the town hall");
                return;
            }

            EntityId hall = Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, made);
            sim.Step(4);

            // The hotkey regiments: the guards by four, the archers together.
            mode._Process(0);
            List<EntityId> guards = [.. mode.Squad.Where(m => m.Role == SquadRole.Melee).Select(m => m.Entity)];
            List<EntityId> archers = [.. mode.Squad.Where(m => m.Role == SquadRole.Ranged).Select(m => m.Entity)];
            for (int n = 0; n < 3 && guards.Count >= 4 * (n + 1); n++)
            {
                mode.SetSelection(guards.Skip(4 * n).Take(4), add: false);
                mode.SaveGroup(n + 1);
                sim.Step();
            }

            mode.SetSelection(archers, add: false);
            mode.SaveGroup(4);
            sim.Step();
            mode.SetSelection([], add: false);

            // The hunt: twenty wolves come at the first regiment (a wolf can only be met so in a young game).
            if (guards.Count > 0 && sim.Positions.TryGet(guards[0], out Position g))
            {
                // Packs of six at the first guard until some regiment has its twenty (the other guards share the kills).
                for (int pack = 0; pack < 16 && Regiments.TitledCount(sim) == 0; pack++)
                {
                    if (!sim.Positions.TryGet(guards[0], out g))
                    {
                        break;
                    }

                    for (int i = 0; i < 6; i++)
                    {
                        // A wolf is in no race's army, so without a faction it would spawn on the player's side: the orcs' beasts.
                        _host.Send(new DevSpawnUnitCommand("wolf", "orc", g.TileX + 3 + (i % 3), g.TileY - 1 + (i / 3)));
                    }

                    sim.Step();
                    Step(sim, () => !world.Combatants.Entities.ToArray().Any(e => sim.Entities.IsAlive(e) && world.Combatants.Get(e).Faction != FactionIds.Player
                        && sim.Content.Get(world.Combatants.Get(e).Unit).Id == "wolf"), 3000);
                }

                GD.Print("UI_SHOTS trophies: the hunt " + string.Join(", ", world.Combat.Squads.Where(Regiments.IsRegiment).Select(s => $"#{s.Id} h{s.Hunted} {s.Title ?? "-"}")));
            }

            // The campaign takes the nearest orc camp: its banner for the hall.
            if (PacifyScenario.Subjugate(_host, camp) is { } notTaken)
            {
                GD.PushError("UI_SHOTS trophies: " + notTaken);
            }

            PacifyScenario.StepUntil(sim, () => !CampaignRules.TryGet(world, out _), 12000);
            if (PacifyScenario.TakeCaptives(_host) is { } noCaptive)
            {
                GD.PushError("UI_SHOTS trophies: " + noCaptive);
            }

            await Settle(director);
            _root.LeaveBattle();
            sim.Step(4);
            _root.ReviewOverlay?.Dismiss(); // the wolves came as a raid: its review would cover the banners
            string squads = string.Join(", ", world.Combat.Squads.Where(Regiments.IsRegiment)
                .Select(s => $"#{s.Id} n{s.Number} {s.Title ?? "-"} {s.Stars}* b{s.Battles} k{s.Kills} h{s.Hunted}{(s.BannerLost ? " lost" : string.Empty)}"));
            GD.Print($"UI_SHOTS trophies: regiments {squads}; camps' banners {world.Chief.CampBanners.Count}, chiefs' {world.Chief.ChiefBanners}, arsenal {world.Chief.FreeEngines.Count}, "
                + $"captives {CaptiveRules.HeldCount(sim)}, titled {Regiments.TitledCount(sim)}");

            // 1. The hotkey banners: a title's mark, the stars, a lost banner.
            Position hero = sim.Positions.Get(world.HeroEntity);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            mode._Process(0);
            _root.SquadStrip?.Refresh();
            await Frames(8);
            await Shot("w4_18_01_hotkey_banners");

            // 2. The chronicle's tab «Полки».
            director.Book.Open();
            director.Book.ShowTab(ChroniclePane.RegimentsTab);
            await Frames(8);
            GD.Print($"UI_SHOTS trophies: regiments' pages {director.Book.ShownRegiments}:\n{director.Book.RegimentsText}");
            await Shot("w4_18_02_chronicle_regiments");
            director.Book.Close();

            // 3. The town hall's card with the hall of trophies; 4. the banners on its front.
            Core.Buildings.Building th = world.Buildings.Get(hall);
            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(th.X + 1, th.Y + 1);
            var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
            inspector.Show(hall);
            await Frames(10);
            GD.Print($"UI_SHOTS trophies: hall of trophies '{inspector.TrophyText}'");
            await Shot("w4_18_03_town_hall_trophies");
            inspector.Hide();
            await Frames(6);
            await Shot("w4_18_04_town_hall_banners");

            // 5. A captive orc: «В ученики»; 6. the hall after the master taught the shoring.
            FactionsPane factions = _root.Factions!;
            factions.Open();
            FactionIds.TryOfRace(sim.Content, "orc", out byte orc);
            factions.Select(orc);
            await Frames(8);
            await Shot("w4_18_05_captive_apprentice");
            CaptiveRecord? master = world.Factions.Captives.FirstOrDefault(c => CaptiveRules.WhyNotApprentice(sim, c.Id) is null);
            factions.Close();
            if (master is { } m)
            {
                _host.Send(new CaptiveOrderCommand(m.Id, CaptiveOrder.Apprentice));
                sim.Step(2);
            }

            inspector.Show(hall);
            await Frames(10);
            GD.Print($"UI_SHOTS trophies: after the master: techs {string.Join(",", world.Chief.Techs)}, mine days {WarTrophyRules.MineDays(sim, sim.Content.Campaign.Siege?.MineDays ?? 0)}, hall '{inspector.TrophyText}'");
            await Shot("w4_18_06_hall_after_master");
            inspector.Hide();
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS trophies: " + e);
        }
    }
}
