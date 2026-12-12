using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Travel;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.9 screenshots (<c>UI_SHOTS_SCENE=march</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_9/</c>): the army on the world map (A3-17, UX-28). The map zoomed to by the camera's farthest step, the
/// hero's travel as a banner on its route with the panel's progress and «Отменить», the town with the hero away and the minimap's banner, the
/// campaign on its trip out under its banner with the number of fighters, a column of a raid on a tile the player sees, and the camera's way
/// back. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunMarchAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS march: no view or minimap");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS march: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            if (Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                && Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) is var storage && storage != EntityId.None
                && sim.Content.TryGetId("berries", out Core.Content.DefId berries))
            {
                Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, berries, 400);
            }

            for (int i = 0; i < 8; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 3; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            _host.Send(new SpawnResidentCommand());
            sim.Step(4);

            // 1. The camera's farthest step: zoomed out to the widest step, one step more — the window «Мир» comes up out of the world.
            Position hero = sim.Positions.Get(world.HeroEntity);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            view.Camera.SetZoom(WorldCamera.Steps[0]);
            await Frames(8);
            await Shot("w4_9_01_widest_step");
            view.Camera.StepZoom(-1);
            await Frames(6);
            GD.Print($"UI_SHOTS march: map open {minimap.IsExpanded}, fading {minimap.Window?.IsFading}");
            await Shot("w4_9_02_map_fading_in");
            await Seconds(0.8);
            await Shot("w4_9_03_map_open");

            // 2. The hero's travel: a target picked, then «В путь»: the map stays, the banner stands on its route.
            if (minimap.Window is not { } window)
            {
                GD.PushError("UI_SHOTS march: the map did not open by the zoom");
                return;
            }

            if (FindTarget(sim) is not { } target)
            {
                GD.PushError("UI_SHOTS march: no target for the hero");
                return;
            }

            window.PickTarget(target.X, target.Y);
            await Frames(8);
            await Shot("w4_9_04_target_picked");
            window.Travel.GoButton.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(2);
            _root.Hud?._Process(0);
            await Frames(2);
            TravelRecord? travel = world.Factions.Travel;
            GD.Print($"UI_SHOTS march: travel {travel is not null}, speed {_host.Scheduler.Speed}, paused {_host.Scheduler.IsPaused}, armies {minimap.Armies.Count}");
            _host.Scheduler.IsPaused = true; // the pictures are taken at chosen moments: the time stands, the ticks below are ours
            window.Travel.Refresh();
            await Frames(3);
            await Shot("w4_9_05_travel_start");
            if (travel is not null)
            {
                sim.Step((int)((travel.ArriveTick - travel.StartTick) * 55 / 100));
            }

            await Frames(8);
            window.Travel.Refresh();
            GD.Print($"UI_SHOTS march: panel on the way {window.Travel.OnTheWay}, status '{window.Travel.StatusText}'");
            await Shot("w4_9_06_travel_half_way");

            // The town with the hero away: the world is drawn, the minimap carries the banner.
            window.Close();
            await Frames(8);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(8);
            await Shot("w4_9_07_town_hero_away");
            if (travel is not null)
            {
                sim.Step((int)Math.Max(0, travel.ArriveTick - sim.Tick) + 2);
            }

            // 3. The campaign on its trip out: the blue banner with the number of fighters, the route to the camp.
            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed)
                .OrderBy(s => Math.Abs(s.X - hero.TileX) + Math.Abs(s.Y - hero.TileY))];
            if (camps.Count > 0)
            {
                _host.Send(new CampaignSetCommand(camps[0].Id, "plunder", new UnitSelection([]), 0));
                sim.Step(3);
                Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.March, 3000);
                sim.Step(60);
                minimap.OpenWorld();
                await Frames(10);
                GD.Print($"UI_SHOTS march: campaign armies {minimap.Armies.Count(a => a.Kind == MapArmyKind.Campaign)}, speed {_host.Scheduler.Speed}");
                await Shot("w4_9_08_campaign_march");
                minimap.Window?.Close();
            }

            // 4. A column of a raid on its way: drawn only where the player sees (the fog's sight).
            _host.Send(new DevForceRaidCommand("orc", 60));
            Step(sim, () => world.Factions.Parties.Any(p => p.State == PartyState.Marching && p.Target == Core.Buildings.Building.PlayerSettlement), 3000);
            sim.Step(40);
            minimap.OpenWorld();
            await Frames(10);
            int columns = minimap.Armies.Count(a => a.Kind == MapArmyKind.Enemy);
            int all = MapArmies.Of(sim).Count(a => a.Kind == MapArmyKind.Enemy);
            GD.Print($"UI_SHOTS march: enemy columns on the map {all}, of them seen {columns}");
            await Shot("w4_9_09_enemy_column");
            minimap.Window?.Close();
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS march: " + e);
        }
    }

    // An explored tile 18 to 26 tiles from the hero that a travel alone can go to now.
    private static (int X, int Y)? FindTarget(CoreSimulation sim)
    {
        Position heroAt = sim.Positions.Get(sim.World!.HeroEntity);
        for (int r = 18; r <= 26; r++)
        {
            for (int y = heroAt.TileY - r; y <= heroAt.TileY + r; y++)
            {
                for (int x = heroAt.TileX - r; x <= heroAt.TileX + r; x++)
                {
                    if (Math.Max(Math.Abs(x - heroAt.TileX), Math.Abs(y - heroAt.TileY)) == r && TravelRules.Plan(sim, x, y, []).CanStart)
                    {
                        return (x, y);
                    }
                }
            }
        }

        return null;
    }
}
