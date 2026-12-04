using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The fortification review scene (<c>-- --ui-shots-scene=forts</c>, <c>UI_SHOTS_SCENE=forts tools/ui-shots.sh</c>; ADR 0010,
/// «Стены, ворота, башня: геометрия и порядок отрисовки»): walls in every join (straight, corner, T, cross, lone post, along
/// both axes, wood and stone side by side), gates of both levels between walls in both rotations, towers in a corner and at
/// the end of a wall, stairs, a barracks and an outpost next to a wall, archers garrisoned on a tower and guards drilling at
/// the barracks. The pieces are put straight into the world as finished buildings (a dev shortcut past the era and the
/// builders: nothing is saved, the run quits after the shots); the residents are spawned and garrisoned through Core
/// commands. Shots at zoom 2 and 4 over every group.
/// </summary>
public partial class UiShots
{
    /// <summary>One piece of a group: building id, offset from the group's corner, rotation, level (the command smoke uses it too).</summary>
    internal readonly record struct Piece(string Id, int X, int Y, int Rotation = 0, int Level = 1);

    /// <summary>
    /// A tower with a wall line and stairs up to it from inside (the stairs are the only way onto the raised tops): the tower
    /// at (0, 0), walls at (2..4, 0), stairs at (3, 1); a barracks further away at (0, 5). Command mode puts fighters on it.
    /// </summary>
    internal static readonly Piece[] TowerPost =
    [
        new("tower", 0, 0), new("wall", 2, 0), new("wall", 3, 0), new("wall", 4, 0), new("wall_stairs", 3, 1), new("barracks", 0, 5),
    ];

    // The enclosure: a wooden ring with a tower in the back corner, a stone tower in the front one, a wooden gate in the front
    // side, a stone gate turned along y in the right side (stone walls there), stairs inside.
    private static readonly Piece[] _enclosure = Enclosure();

    // Joins of plain walls: straight lines along x and y (wood, stone, mixed), lone posts, corners, a T and a cross.
    private static readonly Piece[] _shapes =
    [
        .. Line("wall", 0, 0, 5, 0, 1), .. Line("wall", 5, 0, 3, 0, 1, 2),
        new("wall", 10, 0), new("wall", 12, 0, Level: 2),
        new("wall", 0, 3), new("wall", 1, 3), new("wall", 2, 3), new("wall", 0, 4), new("wall", 0, 5),
        new("wall", 6, 3), new("wall", 6, 4), new("wall", 6, 5), new("wall", 5, 5), new("wall", 4, 5),
        new("wall", 9, 3), new("wall", 10, 3), new("wall", 11, 3), new("wall", 10, 4), new("wall", 10, 5),
        new("wall", 13, 4, Level: 2), new("wall", 14, 4, Level: 2), new("wall", 15, 4, Level: 2), new("wall", 14, 3, Level: 2), new("wall", 14, 5, Level: 2),
        .. Line("wall", 0, 8, 4, 1, 1), .. Line("wall", 2, 8, 4, 1, 1, 2),
        new("wall", 4, 8), new("wall", 4, 9), new("wall", 4, 10, Level: 2), new("wall", 4, 11, Level: 2),
    ];

    // Towers at the end of walls (joins on every side of the footprint) and gates between walls in both rotations.
    private static readonly Piece[] _towersAndGates =
    [
        new("wall", 0, 0), new("wall", 1, 0), new("tower", 2, 0), .. Line("wall", 4, 1, 3, 0, 1), .. Line("wall", 3, 2, 3, 1, 1),
        new("tower", 10, 0, Level: 2), new("wall", 8, 1, Level: 2), new("wall", 9, 1, Level: 2), new("wall", 10, 2, Level: 2), new("wall", 10, 3, Level: 2),
        new("wall", 0, 7), new("wall", 1, 7), new("gate", 2, 7), new("wall", 4, 7), new("wall", 5, 7),
        new("wall", 8, 5), new("wall", 8, 6), new("gate", 8, 7, 1), new("wall", 8, 9), new("wall", 8, 10),
        new("wall", 11, 7, Level: 2), new("gate", 12, 7, Level: 2), new("wall", 14, 7, Level: 2),
        new("gate", 16, 5, 1, 2),
        new("tower", 0, 10), new("gate", 2, 11), new("wall", 4, 11),
    ];

    // The defence buildings next to a wall: a barracks with a wall line in front (two houses behind it, so the drill tiles
    // of its guards are on its sides and in front) and an outpost with walls round its corner.
    private static readonly Piece[] _defence =
    [
        new("house", 0, -2), new("house", 2, -2),
        new("barracks", 0, 0), .. Line("wall", 0, 4, 6, 0, 1),
        new("outpost", 9, 0), .. Line("wall", 8, 0, 3, 1, 1), .. Line("wall", 8, 3, 4, 0, 1),
    ];

    // Camera zoom of the close-ups (twice the player's closest step).
    private const float CloseZoom = 8f;

    // The close-up spots of every group (offsets from its corner): every join, gate, tower and stair.
    private static readonly Dictionary<string, Vector2I[]> _focus = new()
    {
        ["enclosure"] = [new(1, 1), new(1, 4), new(4, 8), new(9, 3), new(8, 7)],
        ["shapes"] = [new(3, 0), new(11, 0), new(1, 4), new(5, 4), new(10, 4), new(14, 4), new(2, 10)],
        ["towers_gates"] = [new(3, 1), new(10, 1), new(3, 7), new(8, 8), new(13, 6), new(1, 11)],
        ["defence"] = [new(2, 3), new(4, 4), new(9, 4)],
    };

    private static void PrintSoldiers(CoreSimulation sim)
    {
        GameWorld world = sim.World!;
        ReadOnlySpan<EntityId> ids = world.Residents.Entities;
        ReadOnlySpan<Core.Residents.Resident> residents = world.Residents.Values;
        for (int i = 0; i < ids.Length; i++)
        {
            string profession = sim.Content.Get<ProfessionDef>(residents[i].Profession).Id;
            sim.Positions.TryGet(ids[i], out Position p);
            string job = world.Jobs.TryGet(ids[i], out Core.Jobs.ResidentJob j) ? $"{j.Kind} {j.Phase} building {j.Building}" : "-";
            GD.Print($"UI_SHOTS resident {ids[i]} {profession} {residents[i].State} at {p.TileX},{p.TileY} job {job}");
        }
    }

    private static Piece[] Enclosure()
    {
        var pieces = new List<Piece> { new("tower", 0, 0) };
        pieces.AddRange(Line("wall", 2, 0, 8, 0, 1));
        pieces.AddRange(Line("wall", 0, 2, 7, 1, 1));
        pieces.AddRange(Line("wall", 1, 8, 2, 0, 1));
        pieces.Add(new("gate", 3, 8));
        pieces.AddRange(Line("wall", 5, 8, 3, 0, 1));
        pieces.Add(new("tower", 8, 7, Level: 2));
        pieces.Add(new("wall", 9, 1, Level: 2));
        pieces.Add(new("gate", 9, 2, 1, 2));
        pieces.AddRange(Line("wall", 9, 4, 3, 1, 1, 2));
        pieces.Add(new("wall_stairs", 1, 3));
        pieces.Add(new("wall_stairs", 5, 1));
        return [.. pieces];
    }

    // `count` pieces from (x, y) along x (axis 0) or y (axis 1), `step` tiles apart.
    private static IEnumerable<Piece> Line(string id, int x, int y, int count, int axis, int step, int level = 1)
    {
        for (int i = 0; i < count; i++)
        {
            yield return new Piece(id, x + (axis == 0 ? i * step : 0), y + (axis == 1 ? i * step : 0), Level: level);
        }
    }

    private async Task RunFortsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            var built = new Dictionary<string, EntityId>();
            Give("wood", 10);
            Place(built, "campfire");
            sim.Step(BuildTicks);

            var taken = new List<Rect2I>();
            var groups = new List<(string Name, Rect2I Area, Dictionary<Piece, EntityId> Ids)>();
            foreach ((string name, Piece[] pieces) in new[] { ("enclosure", _enclosure), ("shapes", _shapes), ("towers_gates", _towersAndGates), ("defence", _defence) })
            {
                if (TryPutGroup(sim, pieces, taken, out Rect2I area, out Dictionary<Piece, EntityId> ids))
                {
                    groups.Add((name, area, ids));
                }
                else
                {
                    GD.PushError($"UI_SHOTS: no flat place for the '{name}' group");
                }
            }

            // Residents: two archers on each tower of the enclosure, six guards drilling at the barracks (soldiers already, so they
            // need no weapon from a storage).
            for (int i = 0; i < 6; i++)
            {
                _host.Send(new SpawnResidentCommand(string.Empty));
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            sim.Step(2);
            var stationed = new HashSet<EntityId>();
            foreach ((string name, _, Dictionary<Piece, EntityId> ids) in groups)
            {
                foreach ((Piece piece, EntityId id) in ids)
                {
                    if (name == "enclosure" && piece.Id == "tower")
                    {
                        FillGarrison(_host, id, 2, stationed);
                    }
                    else if (piece.Id == "barracks")
                    {
                        FillGarrison(_host, id, 6, stationed);
                    }
                }
            }

            sim.Step(600);
            WorldView? view = FindView(_root);
            if (view is null)
            {
                GD.PushError("UI_SHOTS: no world view");
                return;
            }

            view.Camera.FollowProvider = null;
            view.Camera.FollowTarget = null;
            view.Camera.KeyPanEnabled = true;
            view.Camera.Release();
            _root.GetNode<CanvasLayer>("Ui").Visible = false;
            if (GetParent()?.GetNodeOrNull<CanvasItem>("Overlay/Root/Toasts") is { } toasts)
            {
                toasts.Visible = false;
            }

            BuildingLayer? layer = _root.GetNodeOrNull<BuildingLayer>("BuildingLayer");
            foreach ((string name, Rect2I area, Dictionary<Piece, EntityId> ids) in groups)
            {
                foreach ((Piece piece, EntityId id) in ids)
                {
                    GD.Print($"UI_SHOTS piece {name} {piece.Id} l{piece.Level} r{piece.Rotation} at +{piece.X},+{piece.Y}: {layer?.FrameIdOf(id)}");
                }

                await FortShot(view, $"forts_{name}_z2", area.Position + (area.Size / 2), 2f);
                foreach (Vector2I focus in _focus[name])
                {
                    await FortShot(view, $"forts_{name}_z8_{focus.X}_{focus.Y}", area.Position + focus, 4f, CloseZoom);
                }
            }

            PrintSoldiers(sim);

            // The drill keeps going: the same spots a few ticks later (other frames of the guards).
            sim.Step(3);
            await FortShot(view, "forts_defence_z8_later", groups.First(g => g.Name == "defence").Area.Position + new Vector2I(2, 3), 4f, CloseZoom);
            sim.Step(2);
            await FortShot(view, "forts_defence_z8_later2", groups.First(g => g.Name == "defence").Area.Position + new Vector2I(2, 3), 4f, CloseZoom);
            await FortShot(view, "forts_enclosure_z8_later", groups.First(g => g.Name == "enclosure").Area.Position + new Vector2I(1, 1), 4f, CloseZoom);

            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    private async Task FortShot(WorldView view, string name, Vector2I tile, float step, float zoom = 0)
    {
        view.Camera.SetZoom(step);
        if (zoom > 0)
        {
            // Closer than the player's steps: the camera keeps a zoom it did not set until the next step.
            view.Camera.Zoom = new Vector2(zoom, zoom);
        }

        // The tile's top face (its height lifts it on screen), not the flat projection.
        if (_host.Simulation.World is { } world && WorldArt.TryGetShared(out WorldArt art, out _))
        {
            view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, tile.X, tile.Y));
        }
        else
        {
            view.Camera.CenterOnTile(tile.X, tile.Y);
        }

        await Frames(4);
        await Shot(name);
    }

    /// <summary>
    /// Fills garrison <paramref name="building"/> as the bots do: one <see cref="RecruitSoldierCommand"/> as the garrison's first role
    /// for each of the first <paramref name="count"/> residents of <see cref="Core.Jobs.JobBoard.RecruitCandidates"/> that Core would
    /// take now and that are not in <paramref name="taken"/> yet (the commands are queued: residents sent elsewhere go there).
    /// </summary>
    internal static void FillGarrison(SimulationHost host, EntityId building, int count, HashSet<EntityId> taken)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b)
            || Construction.LevelOf(sim.Content, b).Garrison is not { Professions.Count: > 0 } garrison)
        {
            return;
        }

        string role = garrison.Professions[0];
        int sent = 0;
        foreach (Core.Jobs.RecruitCandidate candidate in Core.Jobs.JobBoard.RecruitCandidates(sim, building))
        {
            if (sent >= count)
            {
                break;
            }

            if (taken.Contains(candidate.Resident) || Core.Jobs.JobBoard.RecruitCheck(sim, building, candidate.Resident, role) != BuildResult.Ok)
            {
                continue;
            }

            host.Send(new RecruitSoldierCommand(building, candidate.Resident, role));
            taken.Add(candidate.Resident);
            sent++;
        }
    }

    internal static WorldView? FindView(Node node)
    {
        if (node is WorldView view)
        {
            return view;
        }

        foreach (Node child in node.GetChildren())
        {
            if (FindView(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // Finds a flat free area for the group (with a margin of two tiles) and puts its pieces there as finished buildings.
    internal static bool TryPutGroup(CoreSimulation sim, Piece[] pieces, List<Rect2I> taken, out Rect2I area, out Dictionary<Piece, EntityId> ids)
    {
        ids = [];
        area = default;
        GameWorld world = sim.World!;
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (Piece piece in pieces)
        {
            sim.Content.TryGet(piece.Id, out BuildingDef def);
            (int w, int h) = Construction.FootprintOf(def, piece.Rotation);
            minX = Math.Min(minX, piece.X);
            minY = Math.Min(minY, piece.Y);
            maxX = Math.Max(maxX, piece.X + w - 1);
            maxY = Math.Max(maxY, piece.Y + h - 1);
        }

        int width = maxX - minX + 1;
        int height = maxY - minY + 1;
        var start = world.Map.Start;
        for (int ring = 4; ring < world.Size; ring++)
        {
            for (int y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (int x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != ring)
                    {
                        continue;
                    }

                    var candidate = new Rect2I(x - 2, y - 2, width + 4, height + 4);
                    if (taken.Any(t => t.Intersects(candidate)) || !IsFlat(world, candidate))
                    {
                        continue;
                    }

                    taken.Add(candidate);
                    area = new Rect2I(x, y, width, height);
                    foreach (Piece piece in pieces)
                    {
                        if (PutFinished(sim, piece.Id, x + piece.X - minX, y + piece.Y - minY, piece.Rotation, piece.Level) is { } id && id != EntityId.None)
                        {
                            ids[piece] = id;
                        }
                    }

                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsFlat(GameWorld world, Rect2I r)
    {
        if (r.Position.X < 1 || r.Position.Y < 1 || r.End.X >= world.Size || r.End.Y >= world.Size)
        {
            return false;
        }

        var grid = world.Pathfinder.Grid;
        int h = world.Map.Terrain.GetHeight(r.Position.X, r.Position.Y);
        for (int y = r.Position.Y; y < r.End.Y; y++)
        {
            for (int x = r.Position.X; x < r.End.X; x++)
            {
                if (!grid.IsPassable(x, y) || world.Map.Terrain.GetHeight(x, y) != h || world.Map.Terrain.IsRiver(x, y)
                    || world.Tiles.IsOccupied(x, y) || world.Tiles.GetEffectiveResource(x, y) != ResourceKind.None)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // A finished building put straight into the world (the review scene only: no era, no cost, no builders).
    internal static EntityId? PutFinished(CoreSimulation sim, string id, int x, int y, int rotation, int level)
    {
        GameWorld world = sim.World!;
        if (!sim.Content.TryGet(id, out BuildingDef def) || !sim.Content.TryGetId(id, out DefId defId))
        {
            return null;
        }

        (int width, int height) = Construction.FootprintOf(def, rotation);
        EntityId entity = sim.Entities.Create();
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (!world.Tiles.TryOccupy(tx, ty, entity))
                {
                    GD.PushError($"UI_SHOTS: tile {tx},{ty} is taken ({id})");
                }
            }
        }

        world.Buildings.Add(entity, new Building(defId, level, BuildingState.Active, 0, x, y, rotation, Building.NoTarget, Building.NoTarget,
            Building.NoTarget, Building.PlayerSettlement));
        return entity;
    }
}
