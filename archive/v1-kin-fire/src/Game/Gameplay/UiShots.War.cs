using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Game.Cinema;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 2b screenshots (<c>UI_SHOTS_SCENE=war</c>): the town of the atmosphere shots (a wall line with a gate and a tower) with
/// six guards, two archers and twenty villagers. The guards are squad 1, the archers squad 2: a move lays them out as a line
/// under their banners; told to follow, they march behind the hero in a column; a test raid with the habit «weak wall» shows the
/// raid panel with the composition, the sentinel's hint and the marker on the wall; the militia button opens the question with
/// the price; the called militia stands at the posts in the muster's tone; the raid arrives in the horde scene that names its
/// force. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private const int WarResidents = 20;

    private async Task RunWarAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!TryPutGroup(sim, _town, [], out Rect2I area, out _) || FindView(_root) is not { } view || _root.CommandMode is not { } mode
                || _root.RaidPanel is not { } panel || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS war: no place for the town, or no view, army control, raid panel or director");
                return;
            }

            for (int i = 0; i < 6; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 2; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            for (int i = 0; i < WarResidents; i++)
            {
                _host.Send(new SpawnResidentCommand("farmer"));
            }

            sim.Step(120);
            director.Enabled = true;
            await Settle(director);
            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(centre.X, centre.Y + 12);
            mode._Process(0);

            // Squads 1 (guards) and 2 (archers), sent to a point south of the town: a line, the archers behind, two banners.
            List<EntityId> guards = [.. mode.Squad.Where(m => m.Role == SquadRole.Melee).Select(m => m.Entity)];
            List<EntityId> archers = [.. mode.Squad.Where(m => m.Role == SquadRole.Ranged).Select(m => m.Entity)];
            mode.SetSelection(guards, add: false);
            mode.SaveGroup(1);
            mode.SetSelection(archers, add: false);
            mode.SaveGroup(2);
            sim.Step();
            mode.SetSelection([.. guards, .. archers], add: false);
            int gx = centre.X;
            int gy = area.Position.Y + area.Size.Y + 6;
            _host.Send(UnitOrderCommand.Move(new UnitSelection([.. guards, .. archers]), (gy * sim.World!.Size) + gx));
            sim.Step(2);
            for (int i = 0; i < 600 && guards.Concat(archers).Any(e => sim.World!.Movers.Get(e).IsMoving); i++)
            {
                sim.Step();
            }

            sim.Step(20);
            mode.ClearSelection();
            GD.Print($"UI_SHOTS war: goal {gx},{gy}; guards {string.Join(" ", guards.Select(e => $"{sim.Positions.Get(e).TileX},{sim.Positions.Get(e).TileY}"))}; archers {string.Join(" ", archers.Select(e => $"{sim.Positions.Get(e).TileX},{sim.Positions.Get(e).TileY}"))}");

            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(gx, gy - 1);
            await Frames(8);
            await Shot("w2b_01_line_banners");

            // The march: told to follow, the squads walk behind the hero in a column.
            _host.Send(UnitOrderCommand.Follow(new UnitSelection([.. guards, .. archers])));
            sim.Step();
            EntityId hero = sim.World!.HeroEntity;
            Position heroAt = sim.Positions.Get(hero);
            _host.Send(new MoveHeroCommand(heroAt.TileX + 16, heroAt.TileY + 4));
            for (int i = 0; i < 70; i++)
            {
                sim.Step();
            }

            mode.ClearSelection();
            Position marching = sim.Positions.Get(hero);
            view.Camera.CenterOnTile(marching.TileX - 2, marching.TileY);
            await Frames(8);
            await Shot("w2b_02_march_column");
            for (int i = 0; i < 300; i++)
            {
                sim.Step();
            }

            await Frames(4);
            await Shot("w2b_02b_march_halt");
            _host.Send(UnitOrderCommand.Release(new UnitSelection([.. guards, .. archers])));
            _host.Send(new MoveHeroCommand(centre.X, centre.Y + 3));
            sim.Step(200);

            // A test raid that looks for the weak wall: the composition, the sentinel and the militia button in the raid panel.
            _host.Console.Execute("raidtest 6 n weak_wall");
            sim.Step(3);

            // The messenger's letter comes first (wave 2a shots show it): wait for it and put it away.
            for (int i = 0; i < 600 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(1);
            director.Letter.Close();
            await Seconds(1.5);
            director.Herald.Clear();
            _host.Scheduler.IsPaused = true;
            panel.Refresh(0.1);
            view.Camera.SetZoom(2f);
            if (RaidPanel.SentinelSpot(sim) is { } spot)
            {
                view.Camera.CenterOnTile(spot.WallTile % sim.World.Size, (spot.WallTile / sim.World.Size) + 4);
            }
            else
            {
                GD.PushError("UI_SHOTS war: no sentinel's spot for the weak-wall test raid");
            }

            await Frames(8);
            await Shot("w2b_03_raid_panel_sentinel");

            // The militia's price, then the militia at the posts.
            panel.PressMilitia();
            await Frames(6);
            await Shot("w2b_04_militia_question");
            if (panel.MilitiaQuestion is { } question)
            {
                question.EmitSignal(AcceptDialog.SignalName.Confirmed);
                question.Hide();
            }

            sim.Step(40);
            await Seconds(1.2);
            panel.Refresh(0.1);
            view.Camera.CenterOnTile(centre.X, centre.Y - 1);
            await Frames(8);
            await Shot("w2b_05_militia_called");

            // The horde out of the mist names its force.
            director.Planner?.ResetCooldown();
            PartyRecord? party = sim.World.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement);
            while (party is not null && sim.Tick <= party.ArriveTick + 1 && director.CurrentScene != MomentKind.RaidArrived)
            {
                sim.Step();
                await Frames(1);
            }

            await Seconds(5.5); // the subtitle names the force and the habit: longer to write out
            await Shot("w2b_06_horde_force");
            await WaitScene(director);
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS war: " + e);
        }
    }
}
