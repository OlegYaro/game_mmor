using Core.Content;
using Core.Fog;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// River rendering part of the smoke test (ADR 0010): rivers are ribbons of <see cref="RiverLayer"/> over the land of their
/// bank biome. Runs on its own revealed world (the smallest map of the smoke seed with a diagonal river): a chunk with a river has a river layer with segments, a tile flowing
/// diagonally links diagonally, the ground under a river tile is the land cell of its biome, an unexplored river tile draws
/// nothing, and a creature on a river tile sits <see cref="EntityMotion.WadeDepthPixels"/> lower than on land of the same height.
/// </summary>
public static class RiverRenderSmoke
{
    // Map sizes tried (with the smoke seed and a few after it) until a river flows diagonally somewhere inside the map.
    private static readonly int[] _mapSizes = [256, 512];
    private const int SeedsPerSize = 4;

    /// <summary>Runs the checks with nodes parented under <paramref name="host"/> (freed before returning).</summary>
    public static string? Check(Node host, ContentCatalog content, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(host);
        CoreSimulation? sim = null;
        int rx = 0;
        int ry = 0;
        foreach (int size in _mapSizes)
        {
            for (ulong s = seed; s < seed + SeedsPerSize && sim is null; s++)
            {
                CoreSimulation candidate = CoreSimulation.CreateNewGame(content, new NewGameOptions(s, size, Difficulty.Normal));
                if (TryFindDiagonal(candidate.World!.Map.Terrain, out rx, out ry))
                {
                    sim = candidate;
                }
            }

            if (sim is not null)
            {
                break;
            }
        }

        if (sim is null)
        {
            return $"rivers: no world of seeds {seed}..{seed + SeedsPerSize - 1} has a river tile flowing diagonally inside the map";
        }

        // Reveal the map so the river tile and its neighbours are explored, then build the chunks around it.
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        WorldView view = GD.Load<PackedScene>(WorldView.ScenePath).Instantiate<WorldView>();
        host.AddChild(view);
        try
        {
            view.Bind(sim);
            view.Camera.CenterOnTile(rx, ry);
            view.BuildNow();
            return CheckChunk(view, sim.World!, rx, ry) ?? CheckLift(view, sim.World!);
        }
        finally
        {
            view.Unbind();
            host.RemoveChild(view);
            view.Free();
        }
    }

    private static string? CheckChunk(WorldView view, GameWorld world, int rx, int ry)
    {
        TerrainMap terrain = world.Map.Terrain;
        WorldArt art = view.Chunks.Art!;
        ChunkCoord coord = ChunkCoord.OfTile(rx, ry);
        if (!view.Chunks.Active.TryGetValue(coord, out WorldChunk? chunk))
        {
            return $"rivers: chunk {coord} of river tile {rx},{ry} is not built";
        }

        RiverLayer river = chunk.River;
        if (river.GetParent() is null || river.SegmentCount == 0 || river.TileCount == 0 || river.ZIndex != chunk.Ground.ZIndex
            || river.GetIndex() != chunk.Edges.GetIndex() + 1 || chunk.Roads.GetIndex() != river.GetIndex() + 1)
        {
            return $"rivers: chunk {coord} river layer has {river.SegmentCount} segments on {river.TileCount} tiles (z {river.ZIndex}, ground z {chunk.Ground.ZIndex}; must sit between edges and roads)";
        }

        int direction = terrain.GetRiverDirection(rx, ry);
        int links = river.DrawnLinks(rx, ry);
        if (links < 0 || (links & (1 << direction)) == 0 || links != RiverLayer.LinkMask(terrain, rx, ry))
        {
            return $"rivers: tile {rx},{ry} flows to direction {direction} but draws links {links} (want {RiverLayer.LinkMask(terrain, rx, ry)} with bit {direction})";
        }

        // Every drawn tile of the chunk draws one half-segment per link.
        int halves = 0;
        int x0 = coord.X * ChunkCoord.Size;
        int y0 = coord.Y * ChunkCoord.Size;
        for (int y = y0; y < y0 + ChunkCoord.Size; y++)
        {
            for (int x = x0; x < x0 + ChunkCoord.Size; x++)
            {
                int drawn = river.DrawnLinks(x, y);
                halves += drawn > 0 ? System.Numerics.BitOperations.PopCount((uint)drawn) : 0;
            }
        }

        if (halves != river.SegmentCount)
        {
            return $"rivers: chunk {coord} has {river.SegmentCount} segments, its tiles' links add up to {halves}";
        }

        // The ground is the bank biome's land at the tile's height; the edges treat the tile as that land (no shore band).
        Biome biome = terrain.GetBiome(rx, ry);
        TileFeatures features = terrain.GetFeatures(rx, ry);
        int height = terrain.GetHeight(rx, ry);
        int variant = WorldArt.VariantOf(rx, ry);
        (int source, Vector2I land) = art.GroundCell(biome, features & ~TileFeatures.River, height, variant);
        var cell = new Vector2I(rx, ry);
        if (chunk.Ground.GetCellSourceId(cell) != source || chunk.Ground.GetCellAtlasCoords(cell) != land
            || art.VisualHeight(biome, features, height) != height
            || WorldArt.EdgeKindOf(biome, features) != WorldArt.EdgeKindOf(biome, TileFeatures.None))
        {
            return $"rivers: tile {rx},{ry} ({biome}, height {height}) is not drawn on its land cell {land} (has {chunk.Ground.GetCellAtlasCoords(cell)})";
        }

        // An unexplored river tile draws nothing: the same chunk rebuilt with that one tile unknown loses exactly its halves.
        var probe = new RiverLayer();
        view.AddChild(probe);
        try
        {
            byte[] fog = new byte[ChunkCoord.Size * ChunkCoord.Size];
            Array.Fill(fog, (byte)FogState.Explored);
            probe.Rebuild(world, art, coord, fog);
            int all = probe.SegmentCount;
            fog[((ry - y0) * ChunkCoord.Size) + (rx - x0)] = (byte)FogState.Unknown;
            probe.Rebuild(world, art, coord, fog);
            if (probe.DrawnLinks(rx, ry) != -1 || probe.SegmentCount != all - System.Numerics.BitOperations.PopCount((uint)links) || all != river.SegmentCount)
            {
                return $"rivers: unexplored tile {rx},{ry} still draws ({probe.SegmentCount} of {all} segments left, links {links})";
            }

            Array.Fill(fog, (byte)FogState.Unknown);
            probe.Rebuild(world, art, coord, fog);
            if (probe.SegmentCount != 0 || probe.TileCount != 0)
            {
                return $"rivers: an unexplored chunk draws {probe.SegmentCount} segments";
            }

            int phase = (river.Phase + 1) % RiverLayer.Phases;
            river.SetPhase(phase);
            if (river.Phase != phase || RiverLayer.PhaseAt(RiverLayer.PhaseMs * 5) != 1)
            {
                return "rivers: the flow phase does not advance";
            }
        }
        finally
        {
            view.RemoveChild(probe);
            probe.Free();
        }

        GD.Print($"Smoke rivers: chunk {coord} {river.TileCount} river tiles, {river.SegmentCount} half-segments; tile {rx},{ry} flows {direction}, links {links}");
        return null;
    }

    // A creature on a river tile is drawn WadeDepthPixels lower than on a land neighbour of the same height.
    private static string? CheckLift(WorldView view, GameWorld world)
    {
        TerrainMap terrain = world.Map.Terrain;
        WorldArt art = view.Chunks.Art!;
        IReadOnlyList<(int Dx, int Dy)> directions = TerrainMap.Directions;
        for (int y = 0; y < terrain.Size; y++)
        {
            for (int x = 0; x < terrain.Size; x++)
            {
                if (!terrain.IsRiver(x, y))
                {
                    continue;
                }

                foreach ((int dx, int dy) in directions)
                {
                    int nx = x + dx;
                    int ny = y + dy;
                    if (!terrain.Contains(nx, ny) || (terrain.GetFeatures(nx, ny) & (TileFeatures.River | TileFeatures.Water)) != 0
                        || terrain.GetHeight(nx, ny) != terrain.GetHeight(x, y))
                    {
                        continue;
                    }

                    float river = EntityMotion.Lift(world, art, x, y);
                    float land = EntityMotion.Lift(world, art, nx, ny);
                    return river == land - EntityMotion.WadeDepthPixels
                        ? null
                        : $"rivers: lift on river tile {x},{y} is {river}, on land {nx},{ny} of the same height {land} (want {EntityMotion.WadeDepthPixels} px lower)";
                }
            }
        }

        return "rivers: no river tile with a land neighbour of the same height";
    }

    // A river tile whose flow is diagonal (directions 4..7) and whose downstream neighbour is inside the map.
    private static bool TryFindDiagonal(TerrainMap terrain, out int rx, out int ry)
    {
        for (int y = 0; y < terrain.Size; y++)
        {
            for (int x = 0; x < terrain.Size; x++)
            {
                int d = terrain.GetRiverDirection(x, y);
                if (terrain.IsRiver(x, y) && d is >= 4 and < 8 && terrain.Contains(x + TerrainMap.Directions[d].Dx, y + TerrainMap.Directions[d].Dy))
                {
                    (rx, ry) = (x, y);
                    return true;
                }
            }
        }

        (rx, ry) = (0, 0);
        return false;
    }
}
