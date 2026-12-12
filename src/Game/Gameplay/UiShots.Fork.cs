using Core.Buildings;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.14 screenshots (<c>UI_SHOTS_SCENE=fork</c>, best with <c>UI_SHOTS_SIZE=512</c>): a raid walks home and its way back forks (by its own
/// roll, else forced by <see cref="TrackFork.ForceSplit"/>, with the side way's end put 30 tiles across the way when no abandoned site is near — the scene
/// prints which); a scout of the lodge follows it and writes at the
/// fork (the letter with both ways and «Решай сам»); his token waits on the map; the player sends him the side way; it ends at an abandoned site (the
/// letter «Ветка увела в сторону») and he walks back to the fork. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunForkAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS fork: no view, director or minimap");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS fork: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            if (sim.Content.Campaign.Scouting is { } scouting && Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int lx, out int ly))
            {
                Smoke.BuildingRenderSmoke.PutFinished(sim, scouting.Building, lx, ly, 0, []); // a lodge: its scout reads the trail
            }

            foreach (string profession in new[] { "builder", "builder" })
            {
                _host.Send(new SpawnResidentCommand(profession));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            string era = Construction.CurrentEra(sim).Id;
            long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

            // 1. A raid comes and walks home: its way back is the trail.
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } raid)
            {
                GD.PushError("UI_SHOTS fork: no raid");
                return;
            }

            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id), sim.Calendar.TicksPerDay * 8);
            await LeaveBattleAsync();
            _root.Outcome?.Close();
            if (world.Factions.Trails.All.LastOrDefault(t => t.Party == raid.Id) is not { } trail)
            {
                GD.PushError($"UI_SHOTS fork: raid {raid.Id} left no trail");
                return;
            }

            int size = world.Size;
            int middle = trail.Marks[TrackFork.ForkMark(sim.Content.Raids.Trail!, trail.LastMark)].Tile;
            SettlementRecord source = world.Factions.Settlements.First(s => s.Id == trail.Source);
            int Far(int x, int y) => Math.Max(Math.Abs(x - (middle % size)), Math.Abs(y - (middle / size)));
            GD.Print($"UI_SHOTS fork: source {source.Id} stand {source.IsStand} at {Far(source.X, source.Y)} from the fork; abandoned sites at "
                + string.Join(",", SearchRules.AbandonedSites(world).Select(i => Far(world.Map.SettlementSites[i].X, world.Map.SettlementSites[i].Y))));
            bool own = trail.Fork is not null;
            bool forced = !own && TrackFork.ForceSplit(sim, trail.Id, 6);
            int across = -1;
            if (!own && !forced)
            {
                // No abandoned site is as near as the camp: the scene puts the side way's end 30 tiles across the way (its letter says «брошенная стоянка»).
                int next = trail.Marks[Math.Min(trail.LastMark, TrackFork.ForkMark(sim.Content.Raids.Trail!, trail.LastMark) + 1)].Tile;
                (int wx, int wy) = ((next % size) - (middle % size), (next / size) - (middle / size));
                int length = Math.Max(1, Math.Max(Math.Abs(wx), Math.Abs(wy)));
                int ax = Math.Clamp((middle % size) - (wy * 30 / length), 2, size - 3);
                int ay = Math.Clamp((middle / size) + (wx * 30 / length), 2, size - 3);
                across = (ay * size) + ax;
                forced = TrackFork.ForceSplit(sim, trail.Id, 6, across);
            }

            GD.Print($"UI_SHOTS fork: trail {trail.Id} of {trail.Marks.Count} marks, fork by its roll {own}, forced {forced}, side end set by the scene {across}");
            if (!own && !forced)
            {
                GD.PushError("UI_SHOTS fork: the trail does not fork (no place for a side way)");
                return;
            }

            // 2. A scout follows the trail and writes at the fork: the letter with both ways and «Решай сам».
            var watcher = new MomentWatcher { RumourTicks = 0 };
            watcher.Collect(sim, []);
            _host.Send(new TrackRaidCommand());
            sim.Step(2);
            Step(sim, () => TrackFork.Waiting(world) is not null || !world.Scouting.Trips.Any(t => t.OnTrack && t.Searching), sim.Calendar.TicksPerDay * 6);
            if (TrackFork.Waiting(world) is not { } waiting)
            {
                GD.PushError($"UI_SHOTS fork: no scout at the fork (trips {string.Join(",", world.Scouting.Trips.Select(t => ScoutModeNames.Names[(int)t.Mode] + "@" + t.MarkIndex))}; "
                    + $"told {string.Join(",", world.FactionEvents.Where(e => e.Kind == FactionEventKind.RaidTrack).Select(e => e.Reason))})");
                return;
            }

            var moments = new List<Moment>();
            watcher.Collect(sim, moments);
            if (moments.FirstOrDefault(MomentText.IsFork) is not { } asked)
            {
                GD.PushError("UI_SHOTS fork: no letter of the fork");
                return;
            }

            director.Letter.Present(MomentText.For(asked, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS fork: letter '{director.Letter.TitleText}': {director.Letter.BodyText}; buttons {string.Join(" | ", director.Letter.ForkTexts)}");
            await Shot("w3b14_01_letter_fork");
            director.Letter.Close();

            // 3. His token waits at the fork on the map.
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } window)
            {
                ZoomOn(window, world, waiting.Tile % world.Size, waiting.Tile / world.Size, 3);
                await Frames(10);
                GD.Print($"UI_SHOTS fork: scout {waiting.Scout} waits at tile {waiting.Tile}, line '{Ui.TrackText.ModeLine(k => Tr(k), sim, waiting)}'");
                await Shot("w3b14_02_map_waiting_at_fork");
                window.ResetView();
            }

            minimap.Window?.Close();

            // 4. The side way, as the letter's button sends him: it ends at an abandoned site (or the clan's camp); he writes and walks back to the fork.
            int aside = MomentText.ForkWays(asked).Select((w, i) => (w.Way, i)).FirstOrDefault(w => w.Way == TrackFork.Aside).i;
            director.Letter.Present(MomentText.For(asked, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            director.Letter.PressFork(aside);
            sim.Step(2);
            moments.Clear();
            watcher.Collect(sim, moments);
            ScoutTrip? onBranch = world.Scouting.Trips.FirstOrDefault(t => t.Scout == waiting.Scout);
            GD.Print($"UI_SHOTS fork: after the answer branch {onBranch?.Branch}, mode {(onBranch is null ? "-" : ScoutModeNames.Names[(int)onBranch.Mode])}, "
                + $"line '{(onBranch is null ? string.Empty : Ui.TrackText.ModeLine(k => Tr(k), sim, onBranch))}'");
            Step(sim, () => world.Scouting.Trips.FirstOrDefault(t => t.Scout == waiting.Scout) is not { Branch: true }, sim.Calendar.TicksPerDay * 4);
            moments.Clear();
            watcher.Collect(sim, moments);
            Moment? astray = moments.FirstOrDefault(m => m.Reason is MomentText.TrackPrefix + TrackFork.ForkAstraySite or MomentText.TrackPrefix + TrackFork.ForkAstrayCamp);
            GD.Print($"UI_SHOTS fork: tick {sim.Tick}, side way's end told {astray?.Reason ?? "no"}, moments {string.Join(",", moments.Select(m => m.Reason))}");
            if (astray is not null)
            {
                director.Letter.Present(MomentText.For(astray, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                GD.Print($"UI_SHOTS fork: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
                await Shot("w3b14_03_letter_side_way_astray");
                director.Letter.Close();
            }

            // 5. The map: the side way read up to its end, the scout walking back to the fork.
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } again && world.Scouting.Trips.FirstOrDefault(t => t.Scout == waiting.Scout) is { } back)
            {
                ZoomOn(again, world, back.Tile % world.Size, back.Tile / world.Size, 3);
                await Frames(10);
                GD.Print($"UI_SHOTS fork: scout back towards the fork, mode {ScoutModeNames.Names[(int)back.Mode]}, mark {back.MarkIndex}");
                await Shot("w3b14_04_map_side_way_read");
                again.ResetView();
            }

            minimap.Window?.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS fork: " + e);
        }
    }
}
