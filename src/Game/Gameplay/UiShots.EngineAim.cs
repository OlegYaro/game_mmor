using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Siege;
using Core.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.16 screenshots (<c>UI_SHOTS_SCENE=engine_aim</c>, VIS-23, out dir <c>docs/concept-rework/_screens/w4_16/</c>): the aim of the
/// player's catapult at an orc in the open (green), at an orc on a tower (yellow), at an orc too close (red, «слишком близко») and of a ballista at
/// one too far (red, «не достаёт»); the red zone of an orc ballista on the ground; the strength bar of a worn wall at zoom 2 and none at zoom 3;
/// the cracks of the walls up close. The cursor is not used: the overlay is told which engine and wall to show (<c>ForcedEngine</c>, <c>ForcedWall</c>).
/// Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunEngineAimAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.SiegeLayer?.Aim is not { } aim)
            {
                GD.PushError("UI_SHOTS engine_aim: no view or aim overlay");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 28, 14, out int x, out int y))
            {
                GD.PushError("UI_SHOTS engine_aim: no open ground");
                return;
            }

            SettlementRecord orcCamp = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc");
            if (orcCamp.Id == 0 || !sim.Content.TryGetId("orc_warrior", out DefId orcUnit) || !sim.Content.TryGetId("siege_ballista", out DefId ballistaUnit)
                || !sim.Content.TryGetId("siege_catapult", out DefId catapultUnit) || !sim.Content.TryGetId("unit_guard", out DefId guardUnit))
            {
                GD.PushError("UI_SHOTS engine_aim: no orc camp or no units");
                return;
            }

            EntityId At(DefId unit, byte faction, int dx, int dy) => CombatRules.Spawn(sim, unit, faction, ((y + dy) * world.Size) + x + dx);

            EntityId catapult = At(catapultUnit, FactionIds.Player, 3, 4);
            EntityId ballista = At(ballistaUnit, FactionIds.Player, 3, 10);
            for (int i = 0; i < 3; i++)
            {
                At(guardUnit, FactionIds.Player, 2 + i, 5);
            }

            EntityId open = At(orcUnit, orcCamp.Faction, 13, 4);
            EntityId close = At(orcUnit, orcCamp.Faction, 5, 4);
            EntityId far = At(orcUnit, orcCamp.Faction, 25, 10);
            EntityId onTower = At(orcUnit, orcCamp.Faction, 13, 8);
            EntityId enemyBallista = At(ballistaUnit, orcCamp.Faction, 21, 2);
            _host.Send(new GiveItemCommand("stone", 20));
            EntityId tower = Smoke.BuildingRenderSmoke.PutFinished(sim, "tower", x + 13, y + 8, 0, []);
            List<EntityId> made = [];
            EntityId[] walls = [Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 8, y + 12, 0, made), Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 9, y + 12, 0, made),
                Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 10, y + 12, 0, made), Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 11, y + 12, 0, made)];
            // Lone pieces apart from the row (a row's neighbours cover each other's cracks).
            EntityId[] lone = [Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 3, y + 13, 0, made), Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 6, y + 13, 0, made)];
            sim.Step(3);
            for (int i = 0; i < lone.Length; i++)
            {
                if (Fortifications.EnsureDurability(sim, lone[i]) || world.Durabilities.Has(lone[i]))
                {
                    world.Durabilities.Get(lone[i]) = new Durability(Fortifications.MaxHp(sim, lone[i]) * (i == 0 ? 600 : 250) / 1000, 0);
                }
            }

            int[] shares = [1000, 600, 250, 0];
            for (int i = 0; i < walls.Length; i++)
            {
                if (Fortifications.EnsureDurability(sim, walls[i]) || world.Durabilities.Has(walls[i]))
                {
                    world.Durabilities.Get(walls[i]) = new Durability(Fortifications.MaxHp(sim, walls[i]) * shares[i] / 1000, 0);
                }
            }

            if (tower != EntityId.None && sim.Positions.TryGet(onTower, out _))
            {
                Building t = world.Buildings.Get(tower);
                sim.Positions.Get(onTower) = Simulation.TileCenter(t.X, t.Y);
            }

            view.Camera.SetZoom(2f);

            await AimShot(sim, view, aim, catapult, open, "w4_16_01_catapult_green", x + 8, y + 5);
            await AimShot(sim, view, aim, catapult, onTower, "w4_16_02_catapult_yellow", x + 8, y + 6);
            await AimShot(sim, view, aim, catapult, close, "w4_16_03_catapult_too_close", x + 4, y + 5);
            await AimShot(sim, view, aim, ballista, far, "w4_16_04_ballista_out_of_reach", x + 14, y + 10);

            // The red ground of the orc ballista, with the player's catapult's own rings drawn too.
            aim.ForcedEngine = EntityId.None;
            view.Camera.SetZoom(1f);
            view.Camera.CenterOnTile(x + 16, y + 6);
            await Frames(30);
            await Shot("w4_16_05_enemy_ballista_zone");
            GD.Print($"UI_SHOTS engine_aim: zones {aim.ZoneCount} (enemy ballista {enemyBallista})");
            view.Camera.SetZoom(2f);

            // The strength bar of a worn wall: at zoom 2 it shows, at 3 it does not.
            aim.ForcedWall = walls[1];
            view.Camera.CenterOnTile(x + 9, y + 12);
            await Frames(8);
            await Shot("w4_16_06_wall_bar_zoom2");
            view.Camera.SetZoom(3f);
            await Frames(30);
            await Shot("w4_16_07_wall_bar_hidden_zoom3");
            aim.ForcedWall = EntityId.None;

            // The cracks up close: slightly worn, badly worn, breached.
            view.Camera.SetZoom(6f);
            view.Camera.CenterOnTile(x + 5, y + 13);
            sim.Step(12);
            await Frames(10);
            GD.Print($"UI_SHOTS engine_aim: worn {_root.SiegeLayer?.WornCount} breached {_root.SiegeLayer?.BreachedCount} wear {string.Join(",", walls.Select(w => _root.SiegeLayer?.WearOf(w)))}");
            await Shot("w4_16_08_wall_cracks");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS engine_aim: " + e);
        }
    }

    // Aims `engine` at `target` by an attack order, shows its aim and takes the picture with the camera on (x, y).
    private async Task AimShot(CoreSimulation sim, WorldView view, EngineAimOverlay aim, EntityId engine, EntityId target, string name, int cx, int cy)
    {
        GameWorld world = sim.World!;
        if (sim.Positions.TryGet(target, out Position goal))
        {
            CombatRules.SetOrder(sim, engine, new CombatOrder(CombatOrderKind.Attack, (goal.TileY * world.Size) + goal.TileX, target, CombatStance.Aggressive, sim.Tick));
            world.Combatants.Get(engine) = world.Combatants.Get(engine) with { Target = target };
        }

        aim.ForcedEngine = engine;
        view.Camera.CenterOnTile(cx, cy);
        await Frames(8);
        await Shot(name);
        GD.Print($"UI_SHOTS engine_aim: {name} quality {aim.Quality} hit {aim.HitPermille}");
    }
}
