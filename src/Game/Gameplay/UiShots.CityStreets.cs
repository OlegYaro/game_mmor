using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Core.Tiles;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3a screenshots (<c>UI_SHOTS_SCENE=citystreets</c>; acceptance «город с улицами, не коробка», A1-18, A1-19, A1-20, A1-27): a real built
/// town of the second era — the town hall, a paved square with the well in its middle and the market at its side, a paved main street and a dirt
/// one crossing on the square, side streets of dirt road and of trail, 23 houses of three levels along the streets with their yards, a sawmill, a
/// stonecutter, a storage, a mill, a bakery, a forge, a tavern, a chapel, barracks, four fields, and a ring of walls with its gates where the
/// streets go out. The roads are laid by the player's command (<see cref="BuildRoadCommand"/>) once the town's era is reached; the buildings and
/// the ring's pieces are put down finished. Then the town in the village, town and fortress look (the look and the yards' prosperity forced, as in
/// <c>cityera</c>), each from afar and up close, and the town look in winter light. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    // The town's plan in its own tiles: the ring stands on x 0..31, y 0..29; the two main streets go 3 tiles beyond it.
    private const int StreetsWidth = 32;
    private const int StreetsHeight = 30;
    private const int StreetsOut = 3;

    // Roads: class, from, to; an area for the square. Laid in this order (a better class over a lesser one).
    private static readonly (RoadClass Class, int X0, int Y0, int X1, int Y1, bool Area)[] _streets =
    [
        (RoadClass.Road, -StreetsOut, 14, StreetsWidth - 1 + StreetsOut, 14, false),
        (RoadClass.Road, 15, -StreetsOut, 15, StreetsHeight - 1 + StreetsOut, false),
        (RoadClass.Road, 6, 22, 24, 22, false),
        (RoadClass.Road, 24, 5, 24, 22, false),
        (RoadClass.Trail, 6, 5, 24, 5, false),
        (RoadClass.Trail, 6, 5, 6, 22, false),
        (RoadClass.Paved, 8, 14, 22, 14, false),
        (RoadClass.Paved, 13, 12, 17, 16, true),
    ];

    // Buildings in the town's tiles (top-left of the footprint), put down finished.
    private static readonly Piece[] _streetHouses =
    [
        new("house", 1, 12), new("house", 4, 12, 0, 2), new("house", 8, 12, 0, 3), new("house", 11, 12, 0, 2),
        new("house", 18, 12, 0, 3), new("house", 21, 12), new("house", 26, 12, 0, 2), new("house", 29, 12),
        new("house", 1, 15, 0, 2), new("house", 4, 15), new("house", 8, 15, 0, 2), new("house", 11, 15, 0, 3),
        new("house", 21, 15, 0, 2), new("house", 26, 15), new("house", 29, 15, 0, 3),
        new("house", 13, 3), new("house", 16, 3, 0, 2), new("house", 13, 6, 0, 3), new("house", 16, 6),
        new("house", 13, 20, 0, 2), new("house", 16, 20), new("house", 13, 23), new("house", 16, 23, 0, 3),
    ];

    private static readonly Piece[] _streetWork =
    [
        new("market", 13, 10), new("tavern", 18, 15), new("chapel", 18, 18), new("barracks", 8, 18),
        new("sawmill", 7, 3), new("stonecutter", 10, 3), new("storage", 7, 8), new("mill", 19, 3), new("bakery", 21, 3), new("forge", 19, 7),
        new("field", 1, 18), new("wheat_field", 1, 24), new("field", 26, 18), new("wheat_field", 26, 24),
    ];

    private async Task RunCityStreetsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.GetNodeOrNull<BuildingLayer>("BuildingLayer") is not { } buildings
                || _root.GetNodeOrNull<YardLayer>("YardLayer") is not { } yards || sim.World is not { } world)
            {
                GD.PushError("UI_SHOTS citystreets: no view, building layer or yard layer");
                return;
            }

            if (!FindStreetsArea(sim, out int ox, out int oy, out int faults))
            {
                GD.PushError("UI_SHOTS citystreets: no room for the town");
                return;
            }

            GD.Print($"UI_SHOTS citystreets: the town at {ox},{oy}, ground {world.Map.Terrain.GetBiome(ox + 15, oy + 14)}, {faults} pieces or tiles do not fit");

            // The town hall of the second level and the houses, then the residents: the era of the town opens the paved road. A building
            // whose footprint is not free and level is left out (the land decides, as in a real town).
            List<(Piece Piece, Rect2I Rect)> all = StreetsBuildings(sim);
            List<string> skipped = [];
            List<EntityId> workplaces = [];
            bool Fits(Rect2I r) => StreetsFaults(world, [r], [], ox, oy, 0) == 0;
            void Put(Piece piece, Rect2I rect)
            {
                if (!Fits(rect))
                {
                    skipped.Add($"{piece.Id} {piece.X},{piece.Y}");
                }
                else if (PutFinished(sim, piece.Id, ox + piece.X, oy + piece.Y, piece.Rotation, piece.Level) is { } id && id != EntityId.None
                    && piece.Id is "sawmill" or "stonecutter" or "mill" or "bakery" or "forge" or "field" or "wheat_field")
                {
                    workplaces.Add(id);
                }
            }

            foreach ((Piece piece, Rect2I rect) in all.Where(p => p.Piece.Id is "town_hall" or "house"))
            {
                Put(piece, rect);
            }

            for (int i = 0; i < 22; i++)
            {
                _host.Send(new SpawnResidentCommand(string.Empty));
            }

            sim.Step(10);
            GD.Print($"UI_SHOTS citystreets: era {Construction.CurrentEra(sim).Id}, residents {Construction.SettlementPopulation(sim)}");

            LayStreets(sim, ox, oy);
            foreach ((Piece piece, Rect2I rect) in all.Where(p => p.Piece.Id is not ("town_hall" or "house")))
            {
                Put(piece, rect);
            }

            GD.Print($"UI_SHOTS citystreets: left out {skipped.Count}: {string.Join("; ", skipped)}");
            PutRing(sim, ox, oy);

            // The residents go to work (no crowd of the idle with their red plates on the square) and walk a little.
            for (int round = 0; round < 3; round++)
            {
                foreach (EntityId workplace in workplaces)
                {
                    _host.Send(new AssignWorkerCommand(workplace, 1));
                }

                sim.Step();
            }

            sim.Step(150);

            // The idle residents' plates (red dots by the town hall) are UI over the town, not the town: hidden for these pictures.
            if (_root.FindChild(Game.Ui.ResidentPlates.NodeName, true, false) is CanvasItem plates)
            {
                plates.Visible = false;
            }
            GD.Print($"UI_SHOTS citystreets: roads {world.Tiles.BuiltRoadTiles} built (paved {world.Tiles.PavedTiles}), buildings {world.Buildings.Count}, square {BuiltRoads.Square(sim, "well")?.ToString() ?? "none"}");

            (int cx, int cy) = (ox + 15, oy + 14);
            (string Name, BuildingLook Look, int Prosperity)[] eras = [("village", BuildingLook.Village, 150), ("town", BuildingLook.Town, 450), ("fortress", BuildingLook.Fortress, 900)];
            int n = 1;
            foreach ((string name, BuildingLook look, int prosperity) in eras)
            {
                view.Camera.SetZoom(1.45f);
                view.Camera.CenterOnTile(cx, cy + 1);
                await SetCityAsync(sim, buildings, yards, look, prosperity, BuildingLooks.WaveSeconds + 1.0);
                GD.Print($"UI_SHOTS citystreets {name}: {yards.ItemCount} yard items");
                await Shot($"c{n++:D2}_{name}_overview");
                view.Camera.SetZoom(3.2f);
                view.Camera.CenterOnTile(cx - 2, cy + 1);
                await Frames(8);
                await Shot($"c{n++:D2}_{name}_close");
            }

            // A side street up close: houses with their yards along a dirt road, the trail and the fields behind.
            await SetCityAsync(sim, buildings, yards, BuildingLook.Town, 450, BuildingLooks.WaveSeconds + 1.0);
            view.Camera.SetZoom(3.2f);
            view.Camera.CenterOnTile(ox + 8, oy + 19);
            await Frames(8);
            await Shot($"c{n++:D2}_street_close");

            // Winter light: the pale, cold grade the roads must still read in.
            Atmosphere atmo = view.Atmosphere;
            atmo.ForcedState = AtmosphereState.Winter;
            atmo.Settle();
            view.Camera.SetZoom(1.45f);
            view.Camera.CenterOnTile(cx, cy + 1);
            await Frames(10);
            await Shot($"c{n++:D2}_winter_overview");
            view.Camera.SetZoom(3.2f);
            view.Camera.CenterOnTile(cx - 2, cy + 1);
            await Frames(8);
            await Shot($"c{n++:D2}_winter_close");
            atmo.ForcedState = null;

            // The far view: the town's shape from the distance.
            view.Camera.SetZoom(0.8f);
            view.Camera.CenterOnTile(cx, cy);
            await Frames(12);
            await Shot($"c{n++:D2}_far");

            // The three roads on the mountain's stone (the ground the roads were paled on), in the day's and the winter's light.
            if (FindStoneBlock(world, ox, oy, out int bx, out int by))
            {
                LayStoneStreets(sim, bx, by);
                sim.Step(YardLayer.PlanTicks);
                view.Camera.SetZoom(3.2f);
                view.Camera.CenterOnTile(bx + 6, by + 5);
                await Frames(10);
                await Shot($"c{n++:D2}_stone_close");
                atmo.ForcedState = AtmosphereState.Winter;
                atmo.Settle();
                await Frames(10);
                await Shot($"c{n++:D2}_stone_winter");
                atmo.ForcedState = null;
            }
            else
            {
                GD.Print("UI_SHOTS citystreets: no stone block near the town");
            }
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PrintErr($"UI_SHOTS: failed: {e}");
            GetTree().Quit(1);
        }
    }

    // The town's streets by the player's road command, paid as they go (stone for the dirt road, blocks and gold for the paved one); the
    // well's tile in the middle of the square is left bare.
    private void LayStreets(CoreSimulation sim, int ox, int oy)
    {
        foreach ((RoadClass kind, int x0, int y0, int x1, int y1, bool area) in _streets)
        {
            int tiles = area ? (Math.Abs(x1 - x0) + 1) * (Math.Abs(y1 - y0) + 1) : Math.Abs(x1 - x0) + Math.Abs(y1 - y0) + 1;
            if (kind == RoadClass.Road)
            {
                Give("stone", tiles);
            }
            else if (kind == RoadClass.Paved)
            {
                Give("stone_block", tiles);
                Give("gold", 2 * tiles);
            }

            RoadPlan plan = BuiltRoads.Plan(sim, ox + x0, oy + y0, ox + x1, oy + y1, area, kind, remove: false);
            _host.Send(new BuildRoadCommand(ox + x0, oy + y0, ox + x1, oy + y1, kind, area));
            sim.Step();
            GD.Print($"UI_SHOTS citystreets road {kind} {x0},{y0}–{x1},{y1}: {plan.Laid} of {tiles} laid, {plan.Reason}");
        }

        _host.Send(new BuildRoadCommand(ox + 15, oy + 14, ox + 15, oy + 14, RoadClass.Paved, Area: false, Remove: true));
        sim.Step();
    }

    // On a free block of mountain stone: a trail, a dirt road and a paved road side by side with a small paved square at the end, two houses
    // between the trail and the road and two between the road and the paved one.
    private const int StoneWidth = 12;
    private const int StoneHeight = 10;

    private void LayStoneStreets(CoreSimulation sim, int bx, int by)
    {
        (RoadClass Class, int X0, int Y0, int X1, int Y1, bool Area)[] roads =
        [
            (RoadClass.Trail, 0, 1, StoneWidth - 1, 1, false),
            (RoadClass.Road, 0, 4, StoneWidth - 1, 4, false),
            (RoadClass.Paved, 0, 7, StoneWidth - 1, 7, false),
            (RoadClass.Paved, 8, 8, 11, 9, true),
        ];
        foreach ((RoadClass kind, int x0, int y0, int x1, int y1, bool area) in roads)
        {
            Give("stone", 20);
            Give("stone_block", 20);
            Give("gold", 40);
            RoadPlan plan = BuiltRoads.Plan(sim, bx + x0, by + y0, bx + x1, by + y1, area, kind, remove: false);
            _host.Send(new BuildRoadCommand(bx + x0, by + y0, bx + x1, by + y1, kind, area));
            sim.Step();
            GD.Print($"UI_SHOTS citystreets stone {kind}: {plan.Laid} laid, {plan.Reason}");
        }

        foreach ((int x, int y, int level) in new[] { (1, 2, 1), (5, 2, 2), (1, 5, 2), (5, 5, 3) })
        {
            PutFinished(sim, "house", bx + x, by + y, 0, level);
        }
    }

    // A free block of mountain stone StoneWidth × StoneHeight (every tile stone and free, the houses' tiles level) nearest to the town,
    // outside the town's ring and streets.
    private static bool FindStoneBlock(Core.Sim.GameWorld world, int ox, int oy, out int bx, out int by)
    {
        var town = new Rect2I(ox - StreetsOut - 2, oy - StreetsOut - 2, StreetsWidth + (2 * StreetsOut) + 4, StreetsHeight + (2 * StreetsOut) + 4);
        Rect2I[] houses = [new(1, 2, 2, 2), new(5, 2, 2, 2), new(1, 5, 2, 2), new(5, 5, 2, 2)];
        (int cx, int cy) = (ox + 15, oy + 14);
        for (int ring = 0; ring < StreetsSearch + 40; ring++)
        {
            for (int y = cy - ring; y <= cy + ring; y++)
            {
                for (int x = cx - ring; x <= cx + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) != ring || new Rect2I(x, y, StoneWidth, StoneHeight).Intersects(town)
                        || !IsStoneBlock(world, x, y) || StreetsFaults(world, [.. houses], [], x, y, 0) != 0)
                    {
                        continue;
                    }

                    (bx, by) = (x, y);
                    return true;
                }
            }
        }

        (bx, by) = (0, 0);
        return false;
    }

    private static bool IsStoneBlock(Core.Sim.GameWorld world, int x0, int y0)
    {
        for (int y = y0; y < y0 + StoneHeight; y++)
        {
            for (int x = x0; x < x0 + StoneWidth; x++)
            {
                if (!IsStreetsFree(world, x, y) || world.Map.Terrain.GetBiome(x, y) != Core.WorldGen.Biome.Mountain)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The wall ring on the town's border: Core's plan (gates where the streets cross it, towers at the corners and along the sides), every
    // piece that would go up put down finished.
    private static void PutRing(CoreSimulation sim, int ox, int oy)
    {
        RingPlan ring = Rings.Plan(sim, ox, oy, ox + StreetsWidth - 1, oy + StreetsHeight - 1);
        (BuildingDef? wall, BuildingDef? tower, BuildingDef? gate) = Rings.Types(sim.Content);
        if (ring.Reason != BuildResult.Ok || wall is null || tower is null || gate is null)
        {
            GD.Print($"UI_SHOTS citystreets ring: {ring.Reason}");
            return;
        }

        foreach (RingPiece piece in ring.Pieces.Where(p => p.Ok))
        {
            string id = piece.Kind switch { RingPieceKind.Wall => wall.Id, RingPieceKind.Tower => tower.Id, _ => gate.Id };
            PutFinished(sim, id, piece.X, piece.Y, piece.Rotation, 1);
        }

        GD.Print($"UI_SHOTS citystreets ring: {ring.Walls} walls, {ring.Towers} towers, {ring.Gates} gates, {ring.Refused} left out ({string.Join(", ", ring.Pieces.Where(p => !p.Ok).Select(p => $"{p.Kind} {p.X - ox},{p.Y - oy} {p.Reason}"))})");
    }

    // The place for the town near the start where the fewest pieces do not fit: a building's footprint must be free (passable, no river,
    // no tree or rock, nothing built) and level, a street's and the ring's tiles free; the land between may rise and fall like real land.
    // Searched every second tile within StreetsSearch of the start; ties go to the nearer place.
    private const int StreetsSearch = 72;

    private static bool FindStreetsArea(CoreSimulation sim, out int ox, out int oy, out int faults)
    {
        Core.Sim.GameWorld world = sim.World!;
        (int sx, int sy) = (world.Map.Start.X, world.Map.Start.Y);
        List<Rect2I> footprints = [.. StreetsBuildings(sim).Select(p => p.Rect)];
        List<(int X, int Y)> open = StreetsOpenTiles();
        (ox, oy, faults) = (0, 0, int.MaxValue);
        long best = long.MaxValue;
        for (int y = sy - StreetsSearch; y <= sy + StreetsSearch; y += 2)
        {
            for (int x = sx - StreetsSearch; x <= sx + StreetsSearch; x += 2)
            {
                int count = StreetsFaults(world, footprints, open, x, y, faults);
                long distance = ((long)(x + 15 - sx) * (x + 15 - sx)) + ((long)(y + 14 - sy) * (y + 14 - sy));
                if (count < faults || (count == faults && distance < best))
                {
                    (ox, oy, faults, best) = (x, y, count, distance);
                }
            }
        }

        return faults < int.MaxValue;
    }

    // Every building of the town with its footprint in the town's tiles (the town hall, the houses, the rest, the well).
    private static List<(Piece Piece, Rect2I Rect)> StreetsBuildings(CoreSimulation sim)
    {
        List<(Piece, Rect2I)> all = [];
        foreach (Piece piece in new[] { new Piece("town_hall", 16, 9, 0, 2), new Piece("well", 15, 14) }.Concat(_streetHouses).Concat(_streetWork))
        {
            if (sim.Content.TryGet(piece.Id, out BuildingDef def))
            {
                (int w, int h) = Construction.FootprintOf(def, piece.Rotation);
                all.Add((piece, new Rect2I(piece.X, piece.Y, w, h)));
            }
        }

        return all;
    }

    // The tiles of the streets and of the ring (with the corner towers' tiles outside it), in the town's tiles.
    private static List<(int X, int Y)> StreetsOpenTiles()
    {
        HashSet<(int, int)> tiles = [];
        foreach ((RoadClass _, int x0, int y0, int x1, int y1, bool area) in _streets)
        {
            tiles.UnionWith(area ? BuiltRoads.Area(x0, y0, x1, y1) : BuiltRoads.Line(x0, y0, x1, y1));
        }

        for (int x = -1; x <= StreetsWidth; x++)
        {
            tiles.Add((x, -1));
            tiles.Add((x, 0));
            tiles.Add((x, StreetsHeight - 1));
            tiles.Add((x, StreetsHeight));
        }

        for (int y = -1; y <= StreetsHeight; y++)
        {
            tiles.Add((-1, y));
            tiles.Add((0, y));
            tiles.Add((StreetsWidth - 1, y));
            tiles.Add((StreetsWidth, y));
        }

        tiles.Remove((15, 14)); // the well
        return [.. tiles];
    }

    // How many buildings, street tiles and ring tiles would not fit with the town at (ox, oy); stops counting past `limit`.
    private static int StreetsFaults(Core.Sim.GameWorld world, List<Rect2I> footprints, List<(int X, int Y)> open, int ox, int oy, int limit)
    {
        int faults = 0;
        foreach (Rect2I r in footprints)
        {
            int level = -1;
            for (int y = r.Position.Y; y < r.End.Y && faults <= limit; y++)
            {
                for (int x = r.Position.X; x < r.End.X; x++)
                {
                    int height = IsStreetsFree(world, ox + x, oy + y) ? world.Map.Terrain.GetHeight(ox + x, oy + y) : -2;
                    if (height < 0 || (level >= 0 && height != level))
                    {
                        faults++;
                        y = r.End.Y;
                        break;
                    }

                    level = height;
                }
            }
        }

        foreach ((int x, int y) in open)
        {
            if (faults > limit)
            {
                return faults;
            }

            faults += IsStreetsFree(world, ox + x, oy + y) ? 0 : 1;
        }

        return faults;
    }

    private static bool IsStreetsFree(Core.Sim.GameWorld world, int x, int y) =>
        x >= 1 && y >= 1 && x < world.Size - 1 && y < world.Size - 1 && world.Pathfinder.Grid.IsPassable(x, y) && !world.Map.Terrain.IsRiver(x, y)
        && !world.Tiles.IsOccupied(x, y) && world.Tiles.GetEffectiveResource(x, y) == Core.WorldGen.ResourceKind.None;
}
