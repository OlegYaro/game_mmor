using Core.Buildings;
using Core.Factions;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.4 screenshots (<c>UI_SHOTS_SCENE=search</c>, best with <c>UI_SHOTS_SIZE=2048 UI_SHOTS_SEED=1001</c>: the circle matters where
/// there are many sites): the window «Мир» at the warning of a raid with the places of its camp under the fog, plain «?» for the ones left and
/// struck ones for the ones crossed out; the place card of a crossed-out place with why and of one left; the circle after the raid's trail was
/// read; the map with everything seen, where the empty sites are grey abandoned camps and only the camps of the table are marked as camps. Not
/// a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunSearchAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS search: no view, director or minimap");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS search: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            GD.Print($"UI_SHOTS search: map {world.Size}, {world.Map.SettlementSites.Count} sites, {SearchRules.AbandonedSites(world).Count} abandoned");

            // The raid is announced: its investigation opens with the watchman's side.
            PartyRecord? raid = await ForceRaidAsync(sim, world, 200);
            if (raid is null)
            {
                return;
            }

            Step(sim, () => sim.Tick >= raid.WarnTick + 1, 60_000);
            director.Letter.Close();
            PrintSearch(sim, "at the warning");
            minimap.OpenWorld();
            await Frames(10);
            await Shot("w3b4_01_search_circle_at_the_warning");

            // Step 3b wave 3б.5: the board of the clues stands in the dossier column with no place picked.
            if (minimap.Window is { } boardWindow)
            {
                boardWindow.ShowSearch();
                await Frames(10);
                GD.Print($"UI_SHOTS search: board '{boardWindow.Search.TitleText}' | '{boardWindow.Search.LevelText}' | '{boardWindow.Search.NextText}' | {boardWindow.Search.Clues.Count} clues");
                await Shot("w3b5_01_board_at_the_warning");
                if (boardWindow.Search.View is { Places.Count: > 0 } board)
                {
                    boardWindow.FocusOn(board.Places);
                    await Frames(10);
                    await Shot("w3b5_02_board_show_places");
                    boardWindow.ResetView();
                }
            }
            if (minimap.Window is { } circle && MinimapMarks.SearchMarks(sim).Where(m => !m.Alive).Select(m => m.Tile).FirstOrDefault(-1) is var struck and >= 0)
            {
                (int px, int py) = IsoProjection.TileCenter(struck % world.Size, struck / world.Size);
                circle.ZoomAt(circle.CurrentLayout().ToLocal(new Vector2(px, py)), 3);
                await Frames(10);
                await Shot("w3b4_01b_search_circle_close");
                circle.ResetView();
            }

            // The card of a crossed-out place says why; the card of one left says it is still a candidate.
            await ShowSearchCardAsync(minimap, sim, alive: false, "w3b4_02_place_card_crossed_out");
            await ShowSearchCardAsync(minimap, sim, alive: true, "w3b4_03_place_card_left");
            minimap.Window?.Close();

            // The raid comes, is beaten back, and the watchmen read where its trail leads.
            Step(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id || p.State == PartyState.Engaged), 60_000);
            Step(sim, () => DeepInTown(sim, world, raid.Id, home), 20_000);
            if (!RaidRules.BeginRetreat(sim, raid.Id))
            {
                GD.PushError("UI_SHOTS search: the raid would not retreat");
                return;
            }

            Step(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id || p.State == PartyState.Returning), 20_000);
            await LeaveBattleAsync();
            director.Letter.Close();
            PrintSearch(sim, "after the trail");
            minimap.OpenWorld();
            await Frames(10);
            await Shot("w3b4_04_search_circle_after_the_trail");
            if (minimap.Window is { } trailWindow)
            {
                trailWindow.ShowSearch();
                await Frames(10);
                GD.Print($"UI_SHOTS search: board '{trailWindow.Search.TitleText}' | '{trailWindow.Search.LevelText}' | '{trailWindow.Search.NextText}' | {trailWindow.Search.Clues.Count} clues");
                await Shot("w3b5_03_board_after_the_trail");
            }

            minimap.Window?.Close();

            // Everything seen: the investigation closes, the empty sites are abandoned camps and only the table's camps are camps.
            _host.Send(new RevealAllCommand());
            sim.Step(2);
            director.Letter.Close();
            GD.Print($"UI_SHOTS search: revealed, {MinimapMarks.CampsSeen(sim).Count} camps and {MinimapMarks.AbandonedSeen(sim).Count} abandoned camps seen");
            PrintSearch(sim, "revealed");
            minimap.OpenWorld();
            await Frames(10);
            await Shot("w3b4_05_abandoned_camps_and_camps");
            if (minimap.Window is { } seenWindow)
            {
                seenWindow.ShowSearch();
                await Frames(10);
                GD.Print($"UI_SHOTS search: board '{seenWindow.Search.TitleText}' | '{seenWindow.Search.LevelText}' | '{seenWindow.Search.NextText}'");
                await Shot("w3b5_04_board_everything_seen");
            }

            // Close up on the abandoned camp nearest the raid's camp: a grey mark, the camp a camp's.
            List<int> abandoned = [.. MinimapMarks.AbandonedSeen(sim)];
            if (minimap.Window is { } window && abandoned.Count > 0 && StrategicSettlements.TryGet(world, raid.Source, out SettlementRecord camp))
            {
                int size = world.Size;
                int near = abandoned.OrderBy(t => (((long)(t % size) - camp.X) * ((t % size) - camp.X)) + (((long)(t / size) - camp.Y) * ((t / size) - camp.Y))).First();
                (int px, int py) = IsoProjection.TileCenter(((near % size) + camp.X) / 2, ((near / size) + camp.Y) / 2);
                window.ZoomAt(window.CurrentLayout().ToLocal(new Vector2(px, py)), 6);
                await Frames(10);
                GD.Print($"UI_SHOTS search: close up between camp {camp.Id} at {camp.X},{camp.Y} and the abandoned site at {near % size},{near / size}");
                await Shot("w3b4_06_abandoned_camp_close");
            }

            minimap.Window?.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS search: " + e);
        }
    }

    // The place card of the first search mark that is (or is not) still left, shot as `name`.
    private async Task ShowSearchCardAsync(MinimapView minimap, CoreSimulation sim, bool alive, string name)
    {
        List<MinimapSearchMark> marks = [.. MinimapMarks.SearchMarks(sim).Where(m => m.Alive == alive)];
        if (minimap.Window is not { } window || marks.Count == 0
            || minimap.PlaceNear(marks[0].Tile % sim.World!.Size, marks[0].Tile / sim.World.Size, 1) is not { } place)
        {
            GD.PushError($"UI_SHOTS search: no search mark {(alive ? "left" : "crossed out")} with a place card");
            return;
        }

        window.Place.Show(place);
        window.PickTarget(place.X, place.Y);
        await Frames(10);
        GD.Print($"UI_SHOTS search: card '{window.Place.StatusText.Replace('\n', '|')}'");
        await Shot(name);
        window.Place.Show(null);
    }

    private static void PrintSearch(CoreSimulation sim, string when)
    {
        IReadOnlyList<MinimapSearchMark> marks = MinimapMarks.SearchMarks(sim);
        GD.Print($"UI_SHOTS search: {when}: {string.Join("; ", sim.World!.Investigations.All.Select(i => $"#{i.Id} level {i.Level} open {i.IsOpen} {i.AliveCount} of {i.Candidates.Count} left, clues {string.Join(',', i.Clues.Select(c => c.Kind))}"))}; "
            + $"{marks.Count} «?», {marks.Count(m => m.Alive)} left");
    }
}
