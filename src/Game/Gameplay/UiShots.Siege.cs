using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Siege;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 5b-1 screenshots (<c>UI_SHOTS_SCENE=siege</c>): the assault both ways. First the player storms an orc war camp (towers and a
/// cauldron over its gate): six swordsmen and three archers selected, the hint over the camp's wall offers a ladder; the swordsmen carry
/// it there, the ram is told to the gate (its hint), the ladder stands and they climb, the cauldron pours on the ram and the camp sorties.
/// Then the player's town: the barracks builds a ram (the inspector's siege block), a cauldron is fitted over the gate (its block), and a
/// test raid with a ram comes against the gate: the oil and the stones from the wall. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunSiegeAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.CommandMode is not { } mode || _root.Director is not { } director || view.Chunks.Art is not { } art)
            {
                GD.PushError("UI_SHOTS siege: no view, army control, director or art");
                return;
            }

            director.Enabled = true;

            // A campfire first: the hero brings camps onto the map only abroad, outside the player's land.
            if (Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
                sim.Step();
            }

            await CampStorm(sim, view, mode, art);
            await TownDefence(sim, view);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS siege: " + e);
        }
    }

    // The player's storm of an orc war camp (see the class remarks).
    private async Task CampStorm(CoreSimulation sim, WorldView view, CommandMode mode, WorldArt art)
    {
        GameWorld world = sim.World!;
        List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed)
            .OrderBy(s => Math.Abs(s.X - world.Map.Start.X) + Math.Abs(s.Y - world.Map.Start.Y))];
        SettlementRecord camp = camps.Count > 0 ? camps[0] : default;
        if (camps.Count == 0)
        {
            GD.PushError("UI_SHOTS siege: no orc camp on the map");
            return;
        }

        (int fx, int fy) = InFrontOf(world, camp, 16);
        EntityId hero = world.HeroEntity;
        sim.Positions.Get(hero) = Simulation.TileCenter(fx, fy);
        world.Movers.Get(hero) = Core.Heroes.Mover.Idle;
        for (int i = 0; i < 800 && Core.Factions.StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord now) && now.State != SettlementState.Active; i++)
        {
            sim.Step();
        }

        _host.Send(new GiveItemCommand("wood", 80));
        // The soldiers are residents (so they look like the player's), put down in front of the camp; the ram is no resident.
        for (int i = 0; i < 6; i++)
        {
            _host.Send(new SpawnResidentCommand("guard"));
        }

        for (int i = 0; i < 3; i++)
        {
            _host.Send(new SpawnResidentCommand("archer"));
        }

        sim.Step(2);
        var guards = new List<EntityId>();
        var archers = new List<EntityId>();
        List<(int X, int Y)> spots = FreeAround(world, fx, fy, 10);
        int k = 0;
        foreach (EntityId resident in world.Residents.Entities.ToArray())
        {
            string unitId = world.Combatants.TryGet(resident, out Combatant c) ? sim.Content.Get(c.Unit).Id : string.Empty;
            if (unitId is not ("unit_guard" or "unit_archer") || k >= spots.Count - 1)
            {
                continue;
            }

            sim.Positions.Get(resident) = Simulation.TileCenter(spots[k].X, spots[k].Y);
            world.Movers.Get(resident) = Core.Heroes.Mover.Idle;
            (unitId == "unit_guard" ? guards : archers).Add(resident);
            k++;
        }

        EntityId ram = sim.Content.TryGetId("orc_ram", out Core.Content.DefId ramId)
            ? CombatRules.Spawn(sim, ramId, FactionIds.Player, (spots[^1].Y * world.Size) + spots[^1].X)
            : EntityId.None;
        sim.Positions.Get(hero) = Simulation.TileCenter(fx + ((fx - camp.X) / 2), fy + ((fy - camp.Y) / 2)); // the chief watches from behind
        sim.Step(2);
        // The stretch of wall nearest to the soldiers (its foot on their side): the camera sees it in front, nothing hides it.
        int wall = -1;
        int best = int.MaxValue;
        foreach (EntityId building in SettlementMaterializer.BuildingsOf(world, camp.Id))
        {
            Building piece = world.Buildings.Get(building);
            int tile = (piece.Y * world.Size) + piece.X;
            int foot = Construction.DefOf(sim.Content, piece).Id == "wall" ? LadderRules.FootTileOf(sim, tile) : -1;
            int d = foot < 0 ? int.MaxValue : Math.Max(Math.Abs((foot % world.Size) - fx), Math.Abs((foot / world.Size) - fy));
            if (d < best)
            {
                (wall, best) = (tile, d);
            }
        }

        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp.Id).FirstOrDefault(b => Construction.DefOf(sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        if (wall < 0 || gate == EntityId.None)
        {
            Core.Factions.StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord state);
            GD.PushError($"UI_SHOTS siege: the camp has no wall to storm or no gate (camp {camp.Id} {state.State} at {camp.X},{camp.Y}, hero {fx},{fy})");
            return;
        }

        int wx = wall % world.Size;
        int wy = wall / world.Size;
        view.Camera.SetZoomIndex(2);
        view.Camera.CenterOnTile((wx + fx) / 2, (wy + fy) / 2);
        mode._Process(0);
        mode.SetSelection([.. guards, .. archers], add: false);
        Vector2 wallAt = Near(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, wx, wy) - new Vector2(0, WorldPicker.StandLift(world, art, wx, wy))),
            p => mode.TryEnemyWallAt(p, out int picked) && picked == wall);
        Hover(wallAt);
        await Frames(6);
        await Shot("w5b1_01_ladder_hint");

        mode.OrderAt(wallAt);
        mode.ClearSelection();
        Hover(new Vector2(40, 40));
        sim.Step(30);
        view.Camera.SetZoomIndex(3);
        if (CombatRules.IsAlive(sim, guards[0]))
        {
            view.Camera.CenterOnTile(sim.Positions.Get(guards[0]).TileX, sim.Positions.Get(guards[0]).TileY);
        }

        mode._Process(0);
        await Frames(4);
        await Shot("w5b1_02_ladder_carried");

        Building g = world.Buildings.Get(gate);
        view.Camera.SetZoomIndex(2);
        view.Camera.CenterOnTile((wx + fx) / 2, (wy + fy) / 2);
        await Frames(2);
        Vector2 gateAt = Near(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, g.X, g.Y)), p => mode.TryEnemyGateAt(p, out EntityId picked) && picked == gate);
        mode.SetSelection([ram], add: false);
        Hover(gateAt);
        await Frames(6);
        await Shot("w5b1_03_breach_hint");
        mode.OrderAt(gateAt);
        mode.ClearSelection();

        for (int i = 0; i < 900 && !world.Ladders.Values.ToArray().Any(l => l.State == LadderState.Up); i++)
        {
            sim.Step();
        }

        sim.Step(25);
        view.Camera.SetZoomIndex(3);
        view.Camera.CenterOnTile(wx, wy + 1);
        await Frames(6);
        await Shot("w5b1_04_ladder_climb");

        view.Camera.CenterOnTile(g.X, g.Y + 1);
        for (int i = 0; i < 900 && !world.CombatEvents.Any(e => e.Kind is CombatEventKind.OilPoured or CombatEventKind.Sortie); i++)
        {
            sim.Step();
        }

        await Frames(3);
        await Shot("w5b1_05_ram_oil_sortie");
        for (int i = 0; i < 1500 && CombatRules.IsAlive(sim, ram) && world.Durabilities.TryGet(gate, out Durability d) && d.Hp > 0; i++)
        {
            sim.Step();
        }

        await Frames(6);
        await Shot("w5b1_06_gate_or_ram_down");
        GD.Print($"UI_SHOTS siege: camp {camp.Id} at {camp.X},{camp.Y}, wall {wx},{wy}, gate {g.X},{g.Y}, ladders {world.Ladders.Count}, events "
            + string.Join(" ", world.CombatEvents.Select(e => e.Kind.ToString()).Distinct()));
    }

    // The player's town: the barracks' ram, the gate's cauldron, a raid with a ram at the gate (see the class remarks).
    private async Task TownDefence(CoreSimulation sim, WorldView view)
    {
        GameWorld world = sim.World!;
        if (!TryPutGroup(sim, _town, [], out Rect2I area, out Dictionary<Piece, EntityId> ids) || _root.Selection is not { } selection)
        {
            GD.PushError("UI_SHOTS siege: no place for the town or no selection");
            return;
        }

        EntityId gate = ids.First(p => p.Key.Id == "gate").Value;
        Fortifications.EnsureDurability(sim, gate); // the shots put the town straight in: the gate gets the health a finished one has
        EntityId barracks = ids.First(p => p.Key.Id == "barracks").Value;
        EntityId hero = world.HeroEntity;
        Vector2I centre = area.Position + (area.Size / 2);
        sim.Positions.Get(hero) = Simulation.TileCenter(centre.X, centre.Y);
        world.Movers.Get(hero) = Core.Heroes.Mover.Idle;
        _host.Send(new GiveItemCommand("wood", 120));
        _host.Send(new GiveItemCommand("lumber", 40));
        for (int i = 0; i < 6; i++)
        {
            _host.Send(new SpawnResidentCommand("guard"));
        }

        for (int i = 0; i < 3; i++)
        {
            _host.Send(new SpawnResidentCommand("archer"));
        }

        sim.Step(30);
        Building b = world.Buildings.Get(barracks);
        view.Camera.SetZoomIndex(3);
        view.Camera.CenterOnTile(b.X + 1, b.Y + 1);
        selection.Select(barracks);
        await Frames(6);
        await Shot("w5b1_07_barracks_ram");

        _host.Send(new BuildEngineCommand(barracks, "orc_ram"));
        _host.Send(new FitCauldronCommand(gate));
        sim.Step(2);
        await Frames(4);
        await Shot("w5b1_08_barracks_building");

        Building g = world.Buildings.Get(gate);
        selection.Select(gate);
        view.Camera.CenterOnTile(g.X, g.Y);
        await Frames(6);
        await Shot("w5b1_09_gate_cauldron_fitting");
        sim.Step(sim.Content.Siege.Oil!.FitTicks + 5);
        await Frames(4);
        await Shot("w5b1_10_gate_cauldron_ready");
        selection.Select(EntityId.None);

        // A test raid from the north (the side the gate faces) with a ram, straight at the gate; the guards on the wall by the gate tip the cauldron.
        director.Enabled = false; // no scene takes the camera away from the gate
        _host.Console.Execute("raidtest 8 n ram direct");

        // The town of the shots has no stairs: three guards are put up onto the wall by the gate, where they tip the cauldron.
        Piece gatePiece = ids.First(p => p.Key.Id == "gate").Key;
        EntityId nextWall = ids.FirstOrDefault(p => p.Key.Id == "wall" && p.Key.Y == gatePiece.Y && p.Key.X == gatePiece.X - 1).Value;
        List<EntityId> wallGuards = [.. world.Residents.Entities.ToArray().Where(e => world.Combatants.TryGet(e, out Combatant c)
            && sim.Content.Get(c.Unit).Id == "unit_guard").Take(3)];
        if (nextWall != EntityId.None && wallGuards.Count > 0)
        {
            _host.Send(new CommandStationCommand(new UnitSelection(wallGuards), nextWall));
        }
        for (int i = 0; i < 2500 && !world.CombatEvents.Any(e => e.Kind is CombatEventKind.OilPoured); i++)
        {
            sim.Step();
            if (i % 250 == 0)
            {
                string rams = string.Join(" ", world.Combatants.Entities.ToArray().Where(e => SiegeWorks.IsEngine(sim, e) && world.Combatants.Get(e).Faction != FactionIds.Player)
                    .Select(e => $"{sim.Positions.Get(e).TileX},{sim.Positions.Get(e).TileY} order {(world.CombatOrders.TryGet(e, out CombatOrder o) ? o.Kind.ToString() + " " + (o.Tile % world.Size) + "," + (o.Tile / world.Size) : "-")}"));
                GD.Print($"UI_SHOTS siege t{sim.Tick}: gate {g.X},{g.Y} hp {(world.Durabilities.TryGet(gate, out Durability dd) ? dd.Hp : -1)}, rams {rams}, parties {world.Factions.Parties.Count}");
            }
            if (director.Letter.Visible)
            {
                director.Letter.Close();
            }
        }

        view.Camera.SetZoomIndex(3);
        view.Camera.CenterOnTile(g.X, g.Y - 1);
        await Frames(2);
        await Shot("w5b1_11_town_oil");
        for (int i = 0; i < 1500 && !world.CombatEvents.Any(e => e.Kind is CombatEventKind.StoneThrown or CombatEventKind.EngineDestroyed); i++)
        {
            sim.Step();
        }

        await Frames(3);
        await Shot("w5b1_12_town_stones_or_ram");
        GD.Print("UI_SHOTS siege town events " + string.Join(" ", world.CombatEvents.Select(e => e.Kind.ToString()).Distinct()));
    }

    private Game.Cinema.MomentDirector director => _root.Director!;

    // The screen point nearest to `start` (a spiral of 4-pixel steps, up to 60 pixels out) where `fits` holds; `start` without one.
    private static Vector2 Near(Vector2 start, Func<Vector2, bool> fits)
    {
        for (int r = 0; r <= 15; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    Vector2 p = start + new Vector2(dx * 4, dy * 4);
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && fits(p))
                    {
                        return p;
                    }
                }
            }
        }

        return start;
    }

    // A passable ground tile about `distance` tiles from the camp's center towards the map's start (in front of its gate).
    private static (int X, int Y) InFrontOf(GameWorld world, SettlementRecord camp, int distance)
    {
        long dx = world.Map.Start.X - camp.X;
        long dy = world.Map.Start.Y - camp.Y;
        long length = Math.Max(1, Core.Raids.RaidParty.ISqrt((dx * dx) + (dy * dy)));
        int x = (int)(camp.X + (dx * distance / length));
        int y = (int)(camp.Y + (dy * distance / length));
        return FreeAround(world, x, y, 1).FirstOrDefault((x, y));
    }

    // Up to `count` passable ground tiles around (x, y), ring by ring.
    private static List<(int X, int Y)> FreeAround(GameWorld world, int x, int y, int count)
    {
        var tiles = new List<(int X, int Y)>();
        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        for (int r = 0; r < 10 && tiles.Count < count; r++)
        {
            for (int ty = y - r; ty <= y + r && tiles.Count < count; ty++)
            {
                for (int tx = x - r; tx <= x + r && tiles.Count < count; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty)
                        && world.SiegeHooks.RaiseAt(grid.Index(tx, ty)) == 0 && world.Tiles.GetOccupant(tx, ty) == EntityId.None)
                    {
                        tiles.Add((tx, ty));
                    }
                }
            }
        }

        return tiles;
    }
}
