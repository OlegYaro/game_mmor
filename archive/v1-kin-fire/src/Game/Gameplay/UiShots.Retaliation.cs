using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 1 screenshots (<c>UI_SHOTS_SCENE=retaliation</c>, И4; concept rework step 1, the owner's decision Р5): a town with four
/// guards and a laborer beats a forced orc raid; the letter of the beaten raid with «Пойти по следу» (no «Ответный поход»: the camp is not
/// found); the target card of the unfound source with «Выступить» shut («Лагерь не найден: пошлите по следу»); the letter of the laborer who
/// sets out on the track; the scout on the world map reading the trail (step 3b); the letter of the camp found; the source camp on the map; the letter of the beaten raid now with «Ответный поход»;
/// the card after every soldier fell, which says why. Not a test: the pictures are looked at by a person.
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

            _host.Send(new SpawnResidentCommand(sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id));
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

            Step(sim, () => !world.Combat.Alarm.On && world.Heroes.Get(world.HeroEntity).Activity is not (Core.Heroes.HeroActivity.Sheltering
                or Core.Heroes.HeroActivity.Sheltered), 3000);
            Position hero = sim.Positions.Get(world.HeroEntity);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            string era = Core.Buildings.Construction.CurrentEra(sim).Id;
            long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            var moment = new Cinema.Moment(Cinema.MomentKind.RaidDefeated, sim.Tick) { Faction = FactionIds.NameOf(sim.Content, last.Faction) };
            director.Letter.Present(Cinema.MomentText.For(moment, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            await Shot("w1_01_letter_raid_beaten_track");
            director.Letter.Close();

            // Concept rework step 1 (Р5): the camp is not found, so «Выступить» is shut with the way to find it.
            _root.OpenTarget(last.Source);
            await Frames(6);
            await Shot("w1_02_card_camp_not_found");
            _root.Minimap?.Window?.Close();

            // «Пойти по следу»: the laborer sets out (no lodge), and his letter says when he is back.
            var watcher = new Cinema.MomentWatcher();
            watcher.Collect(sim, []);
            director.Letter.Present(Cinema.MomentText.For(moment, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            director.Letter.PressTrack();
            sim.Step(2);
            var moments = new List<Cinema.Moment>();
            watcher.Collect(sim, moments);
            if (moments.FirstOrDefault(Cinema.MomentText.IsTrack) is { } setOut)
            {
                director.Letter.Present(Cinema.MomentText.For(setOut, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                await Shot("w1_03_letter_track_set_out");
                director.Letter.Close();
            }

            // Step 3b (A2-06): the scout on the world map a few marks into the trail — his token, the dashed way, the trail's marks.
            Step(sim, () => world.Scouting.Trips.FirstOrDefault(t => t.OnTrack) is not { Searching: true } trip || trip.MarkIndex >= 3, 20_000);
            if (world.Scouting.Trips.FirstOrDefault(t => t.OnTrack) is { } onTrack && _root.Minimap is { } minimap)
            {
                minimap.OpenWorld();
                await Frames(10);
                await Shot("w3b1_01_scout_on_the_trail");
                GD.Print($"UI_SHOTS retaliation: scout at mark {onTrack.MarkIndex}, mode {ScoutModeNames.Names[(int)onTrack.Mode]}, tile {onTrack.Tile}, path {onTrack.PathTiles.Count}");
                minimap.Window?.Close();
            }

            SettlementRecord source = world.Factions.Settlements.First(s => s.Id == last.Source);
            long deadline = last.EndTick + (sim.Content.Campaign.Scouting?.TrackGuaranteeTicks ?? 0) + 2;
            Step(sim, () => Scouting.IsFound(world, source) || sim.Tick >= deadline, 40_000);
            moments.Clear();
            watcher.Collect(sim, moments);
            if (moments.LastOrDefault(Cinema.MomentText.IsTrack) is { } found)
            {
                director.Letter.Present(Cinema.MomentText.For(found, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                await Shot("w1_04_letter_track_found");
                director.Letter.Close();
            }

            view.Camera.SetZoom(0.5f);
            view.Camera.CenterOnTile(source.X, source.Y);
            await Frames(10);
            await Shot("w1_05_source_found");

            // Found: the letter of the beaten raid offers «Ответный поход» now.
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            director.Letter.Present(Cinema.MomentText.For(moment, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            await Shot("w1_06_letter_raid_beaten_answer");
            director.Letter.PressRetaliate();
            await Frames(6);
            await Shot("w1_07_panel_aimed_at_source");
            _root.Minimap?.Window?.Close();

            foreach (EntityId resident in world.Residents.Entities)
            {
                if (Core.Jobs.WorkPriorities.IsSoldier(sim.Content.Get<Core.Content.ProfessionDef>(world.Residents.Get(resident).Profession)))
                {
                    _host.Send(new DevKillCommand(resident));
                }
            }

            sim.Step(2);
            World.TargetCard? card = _root.OpenTarget(last.Source);
            await Frames(6);
            await Shot("w1_08_panel_no_army");
            GD.Print($"UI_SHOTS retaliation: source {last.Source}, found {Scouting.IsFound(world, source)}, card {card?.Settlement}, refusal {CampaignRules.WhyNot(sim, last.Source, "plunder", default)}");
            _root.Minimap?.Window?.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS retaliation: " + e);
        }
    }
}
