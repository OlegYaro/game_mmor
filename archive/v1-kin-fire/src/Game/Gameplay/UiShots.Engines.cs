using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Siege;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 4a screenshots (<c>UI_SHOTS_SCENE=engines</c>, ADR 0035): the siege workshop's inspector with its three engines, the engines of the
/// player on the field limbered and set up (with their gauges), a row of walls worn down to cracks and a breach, the ballista on a tower's
/// inspector, and an orc camp's engine yard. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunEnginesAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.Selection is not { } selection)
            {
                GD.PushError("UI_SHOTS engines: no view or selection");
                return;
            }

            await EngineWorkshop(sim, view, selection);
            await EngineField(sim, view);
            await EngineWalls(sim, view);
            await EngineCamp(sim, view);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS engines: " + e);
        }
    }

    // The workshop's block of the inspector, then an order for a mantlet and a ballista.
    private async Task EngineWorkshop(CoreSimulation sim, WorldView view, BuildingSelection selection)
    {
        if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int x, out int y))
        {
            GD.PushError("UI_SHOTS engines: no place for the workshop");
            return;
        }

        EntityId workshop = Smoke.BuildingRenderSmoke.PutFinished(sim, "siege_workshop", x, y, 0, []);
        _host.Send(new GiveItemCommand("lumber", 120));
        _host.Send(new GiveItemCommand("ingot", 10));
        _host.Send(new GiveItemCommand("stone", 40));
        sim.Step(2);
        view.Camera.SetZoom(4f);
        view.Camera.CenterOnTile(x + 1, y + 1);
        selection.Select(workshop);
        await Frames(6);
        await Shot("w4a3_01_workshop");
        _host.Send(new BuildEngineCommand(workshop, "siege_mantlet"));
        sim.Step(2);
        await Frames(6);
        await Shot("w4a3_02_workshop_building");
        selection.Select(EntityId.None);
    }

    // The player's engines on open ground with a crew, limbered; then set up and shooting at a far enemy.
    private async Task EngineField(CoreSimulation sim, WorldView view)
    {
        GameWorld world = sim.World!;
        if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 14, 8, out int x, out int y))
        {
            GD.PushError("UI_SHOTS engines: no open ground for the engines");
            return;
        }

        foreach ((string unit, int dx) in new[] { ("siege_catapult", 2), ("siege_ballista", 5), ("siege_mantlet", 8), ("orc_ram", 11) })
        {
            if (sim.Content.TryGetId(unit, out DefId id))
            {
                CombatRules.Spawn(sim, id, FactionIds.Player, ((y + 3) * world.Size) + x + dx);
            }
        }

        if (sim.Content.TryGetId("unit_guard", out DefId guard))
        {
            for (int i = 0; i < 4; i++)
            {
                CombatRules.Spawn(sim, guard, FactionIds.Player, ((y + 4) * world.Size) + x + 2 + i);
            }
        }

        _host.Send(new GiveItemCommand("stone", 20));
        sim.Step(3);
        view.Camera.SetZoom(4f);
        view.Camera.CenterOnTile(x + 6, y + 3);
        await Frames(6);
        await Shot("w4a3_03_engines_limbered");

        // An orc far enough for both shooters: they set up (the blue gauge), then shoot (the amber one).
        SettlementRecord orcCamp = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc");
        if (orcCamp.Id != 0 && sim.Content.TryGetId("orc_warrior", out DefId orc))
        {
            CombatRules.Spawn(sim, orc, orcCamp.Faction, ((y + 3) * world.Size) + Math.Min(world.Size - 2, x + 20));
        }

        sim.Step(60);
        await Frames(4);
        await Shot("w4a3_04_engines_setting_up");
        sim.Step(sim.Content.Get<UnitDef>(sim.Content.TryGetId("siege_catapult", out DefId cat) ? cat : default).PackTicks + 30);
        await Frames(4);
        await Shot("w4a3_05_engines_set_up");
    }

    // Three walls at two thirds, a third and no health left, and a tower with a ballista.
    private async Task EngineWalls(CoreSimulation sim, WorldView view)
    {
        GameWorld world = sim.World!;
        if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 8, 4, out int x, out int y))
        {
            GD.PushError("UI_SHOTS engines: no place for the walls");
            return;
        }

        List<EntityId> made = [];
        EntityId[] walls = [Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x, y + 1, 0, made), Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 1, y + 1, 0, made),
            Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 2, y + 1, 0, made), Smoke.BuildingRenderSmoke.PutFinished(sim, "wall", x + 3, y + 1, 0, made)];
        EntityId tower = Smoke.BuildingRenderSmoke.PutFinished(sim, "tower", x + 5, y + 1, 0, made);
        sim.Step();
        int[] shares = [1000, 600, 250, 0];
        for (int i = 0; i < walls.Length; i++)
        {
            if (Fortifications.EnsureDurability(sim, walls[i]) || world.Durabilities.Has(walls[i]))
            {
                world.Durabilities.Get(walls[i]) = new Durability(Fortifications.MaxHp(sim, walls[i]) * shares[i] / 1000, 0);
            }
        }

        sim.Step(WorldRefreshSteps);
        view.Camera.SetZoom(6f);
        view.Camera.CenterOnTile(x + 2, y + 1);
        await Frames(8);
        await Shot("w4a3_06_walls_worn");
        GD.Print($"UI_SHOTS engines: walls {string.Join(",", walls.Select(w => $"{w}:{(world.Durabilities.TryGet(w, out Durability d) ? d.Hp : -1)}/{Fortifications.MaxHp(sim, w)}"))}");
        GD.Print($"UI_SHOTS engines: bound {_root.SiegeLayer?.IsBound} wear {(_root.SiegeLayer is null ? "-" : WallDamage.Of(sim, world, walls[2]))}");
        GD.Print($"UI_SHOTS engines: worn {_root.SiegeLayer?.WornCount} breached {_root.SiegeLayer?.BreachedCount} wear {string.Join(",", walls.Select(w => _root.SiegeLayer?.WearOf(w)))}");

        if (_root.Selection is { } selection && tower != EntityId.None)
        {
            Building t = world.Buildings.Get(tower);
            _host.Send(new GiveItemCommand("lumber", 60));
            _host.Send(new GiveItemCommand("ingot", 6));
            sim.Step(2);
            view.Camera.CenterOnTile(t.X, t.Y);
            selection.Select(tower);
            await Frames(6);
            await Shot("w4a3_07_tower_ballista");
            selection.Select(EntityId.None);
        }
    }

    // An orc camp the player has seen: its engine yard and, while a party gathers, the flaring bonfire.
    private async Task EngineCamp(CoreSimulation sim, WorldView view)
    {
        GameWorld world = sim.World!;
        foreach (SettlementRecord camp in world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc").OrderBy(s => s.Id))
        {
            EntityId hero = world.HeroEntity;
            sim.Positions.Get(hero) = Simulation.TileCenter(camp.X, Math.Min(world.Size - 1, camp.Y + 12));
            world.Movers.Get(hero) = Core.Heroes.Mover.Idle;
            for (int i = 0; i < 800 && StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord now) && now.State != SettlementState.Active; i++)
            {
                sim.Step();
            }

            CampSign? sign = CampSigns.Of(sim).Where(s => s.Settlement == camp.Id).Select(s => (CampSign?)s).FirstOrDefault();
            if (sign is null)
            {
                continue;
            }

            view.Camera.SetZoom(3f);
            view.Camera.CenterOnTile(camp.X, camp.Y);
            await Frames(8);
            await Shot("w4a3_08_camp_yard");
            return;
        }

        GD.Print("UI_SHOTS engines: no orc camp shows an engine yard or a gathering fire in this world");
    }

    // Sim ticks the layers need to see a change in the walls.
    private const int WorldRefreshSteps = 8;
}
