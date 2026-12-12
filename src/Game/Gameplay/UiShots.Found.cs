using Core.Buildings;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.17 screenshots (<c>UI_SHOTS_SCENE=found</c>, best with <c>UI_SHOTS_SIZE=512</c>): a raid comes and goes and the director plays the
/// scene of its clues (the gate with the footprints, the dropped shield, the crows) and its letter with the button for a scout; the scout goes on the
/// trail and finds the camp, and the director plays that scene (the sheet with his way inked in, the camp at dawn) and its letter with the sketch of the
/// camp, «Показать на карте» and «Собрать войско». The director runs as in the game; the pictures wait for the scene's own time. Not a test: the pictures
/// are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunFoundAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS found: no view or director");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS found: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            if (sim.Content.Campaign.Scouting is { } scouting && Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int lx, out int ly))
            {
                Smoke.BuildingRenderSmoke.PutFinished(sim, scouting.Building, lx, ly, 0, []);
            }

            foreach (string profession in new[] { "builder", "builder" })
            {
                _host.Send(new SpawnResidentCommand(profession));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);

            // 1. A raid comes and goes: the clues scene.
            director.Planner?.ResetCooldown();
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } raid)
            {
                GD.PushError("UI_SHOTS found: no raid");
                return;
            }

            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id), sim.Calendar.TicksPerDay * 8);
            await LeaveBattleAsync();
            _root.Outcome?.Close();

            // The director comes in now (the moments of the raid itself are not replayed): the raid that went is shown as Core reports it.
            director.Enabled = true;
            director.Planner?.ResetCooldown();
            director.Show(new Moment(MomentKind.RaidRetreated, sim.Tick, home.CenterX, home.CenterY) { Faction = "orc", Amount = 2, Fallen = ["Ann"], Direction = CompassDirection.North });
            await WaitFor(() => director.CurrentScene == MomentKind.RaidRetreated, 4);
            GD.Print($"UI_SHOTS found: tick {sim.Tick}, scene {director.CurrentScene}, clues {view.Ambient.Clues is not null}, steps {view.Ambient.ClueSteps}, shield {view.Ambient.ClueShieldArms is not null}");
            await Seconds(1.1);
            GD.Print($"UI_SHOTS found: gate: title '{director.Screen.TitleText}'");
            await Shot("w3b17_01_clues_gate");
            await Seconds(2.0);
            await Shot("w3b17_02_clues_shield");
            await Seconds(2.2);
            await Shot("w3b17_03_clues_crows");
            await WaitScene(director);
            await Seconds(2.5);
            GD.Print($"UI_SHOTS found: clues letter '{director.Letter.TitleText}', track offered {director.Letter.TrackOffered} '{director.Letter.TrackButton.Text}'");
            await Shot("w3b17_04_clues_letter");
            director.Letter.Close();
            await Frames(4);

            // 2. A scout goes on the trail and finds the camp: the director takes the word as the game does.
            director.Enabled = false; // the scout's days pass in one step; the director takes the news after them
            _host.Send(new TrackRaidCommand());
            sim.Step(2);
            Step(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackFound), sim.Calendar.TicksPerDay * 8);
            bool found = world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackFound);
            ScoutTrip? trip = world.Scouting.Trips.FirstOrDefault(t => t.OnTrack);
            GD.Print($"UI_SHOTS found: tick {sim.Tick}, camp found {found}, trip {(trip is null ? "-" : ScoutModeNames.Names[(int)trip.Mode])}, path {trip?.PathTiles.Count ?? 0} tiles");
            if (!found)
            {
                GD.PushError("UI_SHOTS found: the scout did not find the camp");
                return;
            }

            // The director reads what the scout's days brought, as it would have day by day: the scene of the camp found goes before the letters.
            director.Planner?.ResetCooldown();
            director.Enabled = true;
            await WaitFor(() => director.CurrentScene == MomentKind.CampaignReport, 4);
            GD.Print($"UI_SHOTS found: scene {director.CurrentScene}, map {director.Screen.Map.Visible}, way {director.Screen.Map.Map?.Way.Count}, loops {director.Screen.Map.Map?.Loops.Count}, lost at {director.Screen.Map.Map?.LostAt}");
            await Seconds(2.2);
            await Shot("w3b17_05_found_map_inking");
            await Seconds(3.0);
            await Shot("w3b17_06_found_map_done");
            await WaitFor(() => !director.Screen.Map.Visible, 4);
            await Seconds(3.2);
            GD.Print($"UI_SHOTS found: camp shot, title '{director.Screen.TitleText}'");
            await Shot("w3b17_07_found_camp");
            await WaitScene(director);
            await Seconds(3.5);
            GD.Print($"UI_SHOTS found: letter '{director.Letter.TitleText}': {director.Letter.BodyText}; sketch {director.Letter.ShownSketch?.Marks.Count}, muster {director.Letter.MusterOffered}, "
                + $"album {director.Album.Shots.Count} pictures, failed {director.Album.Failed}");
            await Shot("w3b17_08_found_letter");
            await Frames(30);
            GD.Print($"UI_SHOTS found: album after the letter: {director.Album.Shots.Count} pictures, saved {director.Album.Saved}, failed {director.Album.Failed}");
            director.Book.Open();
            director.Book.ShowTab(Ui.ChroniclePane.AlbumTab);
            await Frames(8);
            await Shot("w3b17_09_album_with_sketch");
            director.Book.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS found: " + e);
        }
    }

    // Waits for a condition, frame by frame, at most the seconds given.
    private async Task WaitFor(Func<bool> condition, double seconds)
    {
        ulong start = Time.GetTicksUsec();
        while (!condition() && (Time.GetTicksUsec() - start) / 1e6 < seconds)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
