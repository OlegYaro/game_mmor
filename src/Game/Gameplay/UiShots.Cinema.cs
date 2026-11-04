using Core.Buildings;
using Core.Factions;
using Core.Sim;
using Game.Cinema;
using Game.Menu;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The cinema review scene (<c>-- --ui-shots-scene=cinema</c>, <c>UI_SHOTS_SCENE=cinema UI_SHOTS_SIZE=512 tools/ui-shots.sh</c>;
/// ADR 0019): the first dawn of the new game in the middle of its scene, then a town and its newcomers (the HUD in the parchment
/// look, the herald), an orc raid announced (the messenger's letter, then the arrow at the edge), the horn and the horde out of
/// the mist mid-scene, a new era (the scene and the letter of what opened), a victory with the fallen by name (the scene and the
/// chronicle letter), the chronicle window, the settings page and the main menu over its living world.
/// </summary>
public partial class UiShots
{
    private const int CinemaResidents = 24;
    private const double SceneLimitSeconds = 10;

    private async Task RunCinemaAsync()
    {
        try
        {
            if (_root.Director is not { } director || FindView(_root) is not { } view)
            {
                GD.PushError("UI_SHOTS: no director or world view");
                return;
            }

            // The game began a moment before the shots could switch the director on: its dawn is shown as Core would report it.
            director.Enabled = true;
            director.Planner?.ResetCooldown();
            _host.Scheduler.IsPaused = true;
            if (_host.Simulation.World?.Map.Start is { } start)
            {
                director.Show(new Moment(MomentKind.FirstDawn, 0, start.X, start.Y));
            }

            await Seconds(1.6);
            await Shot("cinema_00_dawn");
            await WaitScene(director);

            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!TryPutGroup(sim, _town, [], out Rect2I area, out _))
            {
                GD.PushError("UI_SHOTS: no flat place for the town");
                return;
            }

            for (int i = 0; i < CinemaResidents; i++)
            {
                _host.Send(new SpawnResidentCommand(i % 6 == 0 ? "guard" : string.Empty));
            }

            sim.Step(200);
            await Frames(6);
            await Settle(director);
            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoomIndex(2);
            view.Camera.CenterOnTile(centre.X, centre.Y + 10);
            director.Herald.Clear();
            director.Show(new Moment(MomentKind.CaravanSetOut, sim.Tick) { Faction = "human", AtTick = sim.Tick + (3 * sim.Calendar.TicksPerDay / Calendar.HoursPerDay) });
            await Seconds(2.6);
            await Shot("cinema_01_hud_herald");

            // Wave 1a: the rumour from the border days before the raid (critic K1).
            director.Show(new Moment(MomentKind.RaidRumour, sim.Tick, centre.X, centre.Y) { Faction = "orc", AtTick = sim.Tick + (2 * sim.Calendar.TicksPerDay) });
            await Seconds(3.5);
            await Shot("cinema_01b_rumour_letter");
            director.Letter.Close();
            await Frames(4);

            // The raid: the messenger's letter, then the arrow at the edge.
            _host.Console.Execute("raid orc 60");
            sim.Step();
            PartyRecord? party = sim.World!.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement);
            if (party is null)
            {
                GD.PushError("UI_SHOTS: the raid was not decided (no orc camp on this map?)");
                return;
            }

            while (sim.Tick < party.WarnTick)
            {
                sim.Step();
            }

            await Seconds(9); // wave 2: the letter names the force and the habit, longer to write out
            await Shot("cinema_02_letter_raid");
            director.Letter.Close();
            _host.Scheduler.IsPaused = true;
            await Frames(4);
            await Shot("cinema_03_raid_arrow");
            party = sim.World.Factions.Parties.First(p => p.Id == party.Id);
            while (sim.Tick <= party.ArriveTick && director.CurrentScene != MomentKind.RaidArrived)
            {
                sim.Step();
                await Frames(1);
            }

            await Seconds(1.9);
            await Shot("cinema_04_horde");
            await WaitScene(director);
            await Settle(director);

            // A new era and a victory (shown as if Core had reported them: neither can be waited for here).
            director.Show(new Moment(MomentKind.EraReached, sim.Tick, centre.X, centre.Y) { EraId = "town" });
            await Seconds(1.5);
            await Shot("cinema_05_era");
            await WaitScene(director);
            await Seconds(3.5);
            await Shot("cinema_06_era_letter");
            director.Letter.Close();
            director.Planner?.ResetCooldown();
            director.Show(new Moment(MomentKind.RaidDefeated, sim.Tick, centre.X, centre.Y) { Faction = "orc", Fallen = ["Alden", "Cedric"] });
            await Seconds(1.6);
            await Shot("cinema_07_victory");
            await WaitScene(director);
            await Seconds(3.5);
            await Shot("cinema_08_victory_letter");
            director.Letter.Close();

            director.Book.Open();
            await Frames(4);
            await Shot("cinema_09_chronicle");
            director.Book.Close();

            await SettingsShot();
            await MenuShot();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS cinema: " + e);
        }
    }

    // Plays out (skips) whatever scenes and letters the set-up brought, so the shots start clean.
    private async Task Settle(MomentDirector director)
    {
        for (int i = 0; i < 20 && (director.IsPlaying || director.Letter.Visible); i++)
        {
            director.Skip();
            director.Letter.Close();
            await Frames(2);
        }

        _host.Scheduler.IsPaused = true;
    }

    private async Task WaitScene(MomentDirector director)
    {
        ulong start = Time.GetTicksUsec();
        while (director.IsPlaying && (Time.GetTicksUsec() - start) / 1e6 < SceneLimitSeconds)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    // The settings page with the cinema choices, on its own layer over the game.
    private async Task SettingsShot()
    {
        var layer = new CanvasLayer { Layer = 95 };
        var settings = new SettingsPanel();
        CenterContainer page = UiKit.CenteredPanel(settings);
        page.Theme = UiTheme.Shared;
        layer.AddChild(page);
        AddChild(layer);
        await Frames(4);
        await Shot("cinema_10_settings");
        layer.QueueFree();
    }

    // The main menu over its living world: the game is hidden, the backdrop's camera takes the view.
    private async Task MenuShot()
    {
        if (_root.GetNodeOrNull<CanvasLayer>("Ui") is { } ui)
        {
            ui.Visible = false;
        }

        if (_root.GetNodeOrNull<Node2D>("World") is { } world)
        {
            world.Visible = false;
        }

        if (GetParent()?.GetNodeOrNull<CanvasItem>("Overlay/Toasts") is { } toasts)
        {
            toasts.Visible = false;
        }

        _root.Director?.Screen.HideTitle();
        var backdrop = new MenuBackdrop().Attach(_host.Content);
        AddChild(backdrop);
        var layer = new CanvasLayer { Layer = 95 };
        MainMenu menu = GD.Load<PackedScene>("res://Menu/MainMenu.tscn").Instantiate<MainMenu>();
        menu.Theme = UiTheme.Shared;
        layer.AddChild(menu);
        AddChild(layer);
        await Seconds(2.0);
        await Shot("cinema_11_menu");
    }
}
