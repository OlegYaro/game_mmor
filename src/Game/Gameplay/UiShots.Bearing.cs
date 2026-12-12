using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.15 screenshots (<c>UI_SHOTS_SCENE=bearing</c>, best with <c>UI_SHOTS_SIZE=512</c>): a raid comes and walks home; the chief stands
/// within the smoke's range of its camp (put there by the scene, the town's own towers are too far on most maps — the scene prints the distances);
/// the camp's smoke rises over the fog with the sign «Дым над туманом», near and wide; the hour's bearing on the board of the clues opened by the
/// sign; the crows over the fresh trail and over the place of the fight; the thicker smoke of a camp gathering a raid (forced by the scene). Not a
/// test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunBearingAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.SmokeSign is not { } sign)
            {
                GD.PushError("UI_SHOTS bearing: no view, director or smoke sign");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS bearing: no room for the campfire");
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
            long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

            // 1. A raid comes and walks home: its investigation is open, its trail fresh.
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } raid)
            {
                GD.PushError("UI_SHOTS bearing: no raid");
                return;
            }

            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id), sim.Calendar.TicksPerDay * 8);
            await LeaveBattleAsync();
            _root.Outcome?.Close();
            director.Letter.Close();
            if (world.Investigations.All.LastOrDefault(i => i.IsOpen) is not { } investigation
                || !StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp))
            {
                GD.PushError($"UI_SHOTS bearing: no open investigation ({string.Join(",", world.Investigations.All.Select(i => $"{i.Id}:{i.IsOpen}"))})");
                return;
            }

            // 2. The chief stands within the range of the camp's smoke, on the town's side; the next game hour takes his bearing.
            int range = sim.Content.Campaign.Scouting!.Search!.Smoke!.RangeTiles;
            long dx = camp.X - home.CenterX;
            long dy = camp.Y - home.CenterY;
            long length = Math.Max(1, RaidParty.ISqrt((dx * dx) + (dy * dy)));
            int back = range * 4 / 5;
            int hx = (int)Math.Clamp(camp.X - (dx * back / length), 2, world.Size - 3);
            int hy = (int)Math.Clamp(camp.Y - (dy * back / length), 2, world.Size - 3);
            sim.Positions.Set(world.HeroEntity, Position.FromTile(hx, hy));
            GD.Print($"UI_SHOTS bearing: camp {camp.Id} {length} tiles from the town's center (range {range}); towers {SearchRules.WatchPointsOf(sim).Count(w => !w.Chief)}; "
                + $"the chief put at {hx},{hy}, {back} tiles from the camp");
            sim.Step((int)(hour - (sim.Tick % hour) + 1));
            Investigation seen = world.Investigations.All.Single(i => i.Id == investigation.Id);
            GD.Print($"UI_SHOTS bearing: clues {string.Join(", ", seen.Clues.Select(c => $"{InvestigationNames.Kinds[(int)c.Kind]}/{InvestigationNames.Sources[(int)c.From]} x{System.Numerics.BitOperations.PopCount(c.Excluded)}"))}; "
                + $"level {seen.Level}, places left {seen.AliveCount} of {seen.Candidates.Count}; sources {SearchRules.SmokeSources(sim).Count}");

            // 3. The smoke over the fog with its sign, near and wide.
            view.Ambient.LookAtSmoke();
            view.Camera.SetZoom(1f);
            view.Camera.CenterOnTile(camp.X, camp.Y - 2);
            await Seconds(5);
            sign.Refresh();
            await Frames(2);
            GD.Print($"UI_SHOTS bearing: {view.Ambient.SmokeColumns.Count} columns, census {view.Ambient.SmokeCensus()}, sign '{(sign.Visible ? sign.Text : string.Empty)}' over {sign.Column}");
            await Shot("w3b15_01_smoke_over_fog");
            view.Camera.SetZoom(0.5f);
            view.Camera.CenterOnTile((camp.X + hx) / 2, (camp.Y + hy) / 2);
            await Seconds(2);
            sign.Refresh();
            await Frames(2);
            await Shot("w3b15_02_smoke_wide_with_chief");

            // 4. The sign shows the smoke on the board of the clues: the bearing of the chief.
            view.Camera.SetZoom(1f);
            view.Camera.CenterOnTile(camp.X, camp.Y - 2);
            await Frames(4);
            sign.Refresh();
            bool pressed = sign.Press();
            await Frames(10);
            GD.Print($"UI_SHOTS bearing: sign pressed {pressed}, board open {_root.Minimap?.Window?.Visible}");
            await Shot("w3b15_03_board_with_bearing");
            _root.Minimap?.Window?.Close();
            await Frames(4);

            // 5. The crows over the fresh trail and over the place the raid broke in.
            IReadOnlyList<(int X, int Y)> spots = SmokeCrowRules.CrowSpotsOf(sim);
            GD.Print($"UI_SHOTS bearing: crows' places {string.Join(" ", spots.Select(s => $"{s.X},{s.Y}"))}; last raid fallen {world.Factions.LastRaid?.Fallen}");
            if (spots.Count > 0)
            {
                view.Ambient.LookAtSmoke();
                view.Camera.SetZoom(1f);
                view.Camera.CenterOnTile(spots[0].X, spots[0].Y);
                await Seconds(3);
                GD.Print($"UI_SHOTS bearing: census near the trail {view.Ambient.SmokeCensus()}");
                await Shot("w3b15_04_crows_over_trail");
                view.Camera.SetZoom(2f);
                await Seconds(1);
                await Shot("w3b15_05_crows_over_trail_close");
                view.Camera.SetZoom(1f);
            }

            // 6. A camp gathering a raid smokes thicker and darker (forced by the scene: no raid gathers now).
            view.Ambient.ForcedColumns = [new SmokeColumn(camp.Id, camp.X, camp.Y, Gathering: true, investigation.Id)];
            view.Ambient.LookAtSmoke();
            view.Camera.CenterOnTile(camp.X, camp.Y - 2);
            await Seconds(5);
            sign.Refresh();
            await Frames(2);
            GD.Print($"UI_SHOTS bearing: gathering census {view.Ambient.SmokeCensus()}");
            await Shot("w3b15_06_smoke_gathering_forced");
            view.Ambient.ForcedColumns = null;
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS bearing: " + e);
        }
    }
}
