using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 1 screenshots (<c>UI_SHOTS_SCENE=retaliation</c>, И4): a town with four guards beats a forced orc raid; the letter of
/// the beaten raid with «Ответный поход»; the target card of the raid's source on the world map (wave 3b; the HUD panel before); the source
/// camp explored by the scouts on the map; the card after every soldier fell, which says why. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunRetaliationAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS retaliation: no view or director");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS retaliation: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            sim.Step(2);
            _host.Send(new DevForceRaidCommand("orc", 120));
            sim.Step();
            if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
            {
                GD.PushError("UI_SHOTS retaliation: the forced raid did not set out");
                return;
            }

            Step(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id || p.State == PartyState.Engaged), 40_000);
            foreach (EntityId member in RaidTactics.MembersOf(world, raid.Id))
            {
                _host.Send(new DevKillCommand(member));
            }

            Step(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id), 400);
            if (world.Factions.LastRaid is not { } last)
            {
                GD.PushError("UI_SHOTS retaliation: the beaten raid left no last raid");
                return;
            }

            Position hero = sim.Positions.Get(world.HeroEntity);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            var moment = new Cinema.Moment(Cinema.MomentKind.RaidDefeated, sim.Tick) { Faction = FactionIds.NameOf(sim.Content, last.Faction) };
            director.Letter.Present(Cinema.MomentText.For(moment, Core.Buildings.Construction.CurrentEra(sim).Id, sim.Calendar.TicksPerDay / Calendar.HoursPerDay,
                sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            await Shot("w1_01_letter_raid_beaten");

            // Wave 3b: «Ответный поход» opens the world map on the target card of the raid's source.
            director.Letter.PressRetaliate();
            await Frames(6);
            await Shot("w1_02_panel_aimed_at_source");
            _root.Minimap?.Window?.Close();

            SettlementRecord source = world.Factions.Settlements.First(s => s.Id == last.Source);
            view.Camera.SetZoom(0.5f);
            view.Camera.CenterOnTile(source.X, source.Y);
            await Frames(10);
            await Shot("w1_03_source_explored");

            foreach (EntityId resident in world.Residents.Entities)
            {
                if (Core.Jobs.WorkPriorities.IsSoldier(sim.Content.Get<Core.Content.ProfessionDef>(world.Residents.Get(resident).Profession)))
                {
                    _host.Send(new DevKillCommand(resident));
                }
            }

            Step(sim, () => !world.Combat.Alarm.On && world.Heroes.Get(world.HeroEntity).Activity is not (Core.Heroes.HeroActivity.Sheltering
                or Core.Heroes.HeroActivity.Sheltered), 3000);
            sim.Step(2);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            World.TargetCard? card = _root.OpenTarget(last.Source);
            await Frames(6);
            await Shot("w1_04_panel_no_army");
            GD.Print($"UI_SHOTS retaliation: source {last.Source}, card {card?.Settlement}, refusal {CampaignRules.WhyNot(sim, last.Source, "plunder", default)}");
            _root.Minimap?.Window?.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS retaliation: " + e);
        }
    }
}
