using Core.Content;
using Core.Fog;
using Core.Geometry;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// World rendering part of the smoke test (ADR 0010, ADR 0011): the Core isometric formula against the engine's
/// <c>TileMapLayer.MapToLocal</c>/<c>LocalToMap</c>, chunk layers of a 128² new game around the start, fog mask and
/// minimap uploads. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class WorldRenderSmoke
{
    private const int MapSize = 128;

    // The game of the chest check: the loot test map of Core.Tests (a chest at 79,83, ruins at 129,20 and 151,119).
    private const ulong PoiSeed = 0x10C2;
    private const int PoiMapSize = 192;
    private const int PixelSamples = 4000;

    /// <summary>Runs the checks with nodes parented under <paramref name="host"/> (freed before returning).</summary>
    public static string? Check(Node host, ContentCatalog content, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!WorldArt.TryGetShared(out WorldArt art, out string error))
        {
            return "world art: " + error;
        }

        string? iso = CheckProjection(art);
        if (iso is not null)
        {
            return iso;
        }

        CoreSimulation sim = CoreSimulation.CreateNewGame(content, new NewGameOptions(seed, MapSize, Difficulty.Normal));
        WorldView view = GD.Load<PackedScene>(WorldView.ScenePath).Instantiate<WorldView>();
        MinimapView minimap = GD.Load<PackedScene>(MinimapView.ScenePath).Instantiate<MinimapView>();
        host.AddChild(view);
        host.AddChild(minimap);
        string? result;
        try
        {
            result = CheckView(view, minimap, sim);
        }
        finally
        {
            view.Unbind();
            minimap.Unbind();
            host.RemoveChild(view);
            host.RemoveChild(minimap);
            view.Free();
            minimap.Free();
        }

        return result ?? CheckZoom(host, seed);
    }

    // MapToLocal of a TileMapLayer with the game's TileSet equals IsoProjection.TileCenter, and LocalToMap of pixel
    // centres equals IsoProjection.TileAtPixel.
    private static string? CheckProjection(WorldArt art)
    {
        var layer = new TileMapLayer { TileSet = art.TileSet };
        try
        {
            for (int y = -40; y <= 600; y += 7)
            {
                for (int x = -40; x <= 600; x += 5)
                {
                    Vector2 local = layer.MapToLocal(new Vector2I(x, y));
                    (int px, int py) = IsoProjection.TileCenter(x, y);
                    if (local != new Vector2(px, py))
                    {
                        return $"iso: MapToLocal({x},{y}) = {local}, Core TileCenter = ({px},{py})";
                    }
                }
            }

            uint state = 0x9E3779B9u;
            for (int i = 0; i < PixelSamples; i++)
            {
                state = (state * 1664525u) + 1013904223u;
                int px = (int)(state % 40000u) - 20000;
                state = (state * 1664525u) + 1013904223u;
                int py = (int)(state % 20000u) - 2000;
                Vector2I cell = layer.LocalToMap(new Vector2(px + 0.5f, py + 0.5f));
                (int tx, int ty) = IsoProjection.TileAtPixel(px, py);
                if (cell != new Vector2I(tx, ty))
                {
                    return $"iso: LocalToMap({px}+0.5,{py}+0.5) = {cell}, Core TileAtPixel = ({tx},{ty})";
                }
            }
        }
        finally
        {
            layer.Free();
        }

        GD.Print($"Smoke world render: iso formula matches MapToLocal/LocalToMap ({PixelSamples} pixel samples)");
        return null;
    }

    // Camera API: goto requests, visible tile rect, clamping to the map diamond, zoom steps.
    private static string? CheckCamera(WorldCamera camera, StartPoint start)
    {
        if (!camera.Apply(new Core.DevConsole.CameraRequest(start.X, start.Y)) || !camera.VisibleTileRect.HasPoint(new Vector2I(start.X, start.Y)))
        {
            return $"camera: visible tiles {camera.VisibleTileRect} miss the start {start.X},{start.Y}";
        }

        camera.CenterOnWorld(new Vector2(-1e6f, -1e6f));
        (int x, int y) = IsoProjection.TileAtPixel((int)camera.Position.X, (int)camera.Position.Y);
        if (x < -1 || y < -1 || x > MapSize || y > MapSize)
        {
            return $"camera: centre {camera.Position} (tile {x},{y}) left the map";
        }

        int zoom = camera.ZoomIndex;
        camera.StepZoom(-1);
        if (camera.ZoomIndex != zoom - 1)
        {
            return $"camera: zoom step {zoom} -> {camera.ZoomIndex}";
        }

        camera.SetZoom(WorldCamera.Steps[zoom]);
        camera.CenterOnTile(start.X, start.Y);
        return null;
    }

    private static string? CheckView(WorldView view, MinimapView minimap, CoreSimulation sim)
    {
        GameWorld world = sim.World!;
        view.Bind(sim);
        minimap.Bind(sim, view.Camera);
        view.BuildNow();
        StartPoint start = world.Map.Start;
        ChunkCoord startChunk = ChunkCoord.OfTile(start.X, start.Y);
        if (!view.Chunks.Active.TryGetValue(startChunk, out WorldChunk? chunk))
        {
            return $"world render: start chunk {startChunk} not built";
        }

        int chunkTiles = ChunkCoord.Size * ChunkCoord.Size;
        int ground = chunk.Ground.GetUsedCells().Count;
        int objects = chunk.Objects.GetUsedCells().Count;
        int expectedObjects = view.Chunks.ExpectedObjectCount(startChunk);
        if (ground != chunkTiles || objects != expectedObjects || objects == 0)
        {
            return $"world render: start chunk has {ground} ground cells (want {chunkTiles}) and {objects} objects (want {expectedObjects} > 0)";
        }

        var marker = new Vector2I(start.X, start.Y);
        if (chunk.Objects.GetCellSourceId(marker) != WorldArt.ObjectSource || chunk.Objects.GetCellAtlasCoords(marker) != view.Chunks.Art!.ObjectTile(WorldObject.StartMarker))
        {
            return "world render: no start marker on the start tile";
        }

        int totalGround = view.Chunks.Active.Values.Sum(c => c.Ground.GetUsedCells().Count);
        if (totalGround != chunkTiles * view.Chunks.Active.Count)
        {
            return $"world render: {view.Chunks.Active.Count} chunks hold {totalGround} ground cells";
        }

        if (view.Fog.UploadCount != 1 || minimap.UploadCount != 1)
        {
            return $"world render: fog mask uploads {view.Fog.UploadCount}, minimap uploads {minimap.UploadCount} (want 1 each)";
        }

        if (minimap.GetTileColor(start.X, start.Y) == Colors.Black || world.Fog.GetState(0, 0) != FogState.Unknown || minimap.GetTileColor(0, 0) != Colors.Black)
        {
            return "world render: minimap colours do not follow the fog";
        }

        string? camera = CheckCamera(view.Camera, start);
        if (camera is not null)
        {
            return camera;
        }

        // Revealing the map re-uploads the fog and the minimap once and adds objects on newly explored tiles.
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        view.BuildNow();
        minimap.Refresh();
        int revealedObjects = chunk.Objects.GetUsedCells().Count;
        if (view.Fog.UploadCount != 2 || minimap.UploadCount != 2 || revealedObjects != view.Chunks.ExpectedObjectCount(startChunk) || revealedObjects < objects)
        {
            return $"world render: after reveal fog uploads {view.Fog.UploadCount}, minimap uploads {minimap.UploadCount}, objects {objects} -> {revealedObjects}";
        }

        string? decor = CheckGroundVariants(view) ?? CheckDecorAndTrees(view, chunk);
        if (decor is not null)
        {
            return decor;
        }

        GD.Print($"Smoke world render: map {MapSize}, {view.Chunks.Active.Count} chunks, start chunk {ground} ground + {objects} -> {revealedObjects} object cells, {chunk.Decor.GetUsedCells().Count} decor cells");
        return CheckVeins(view, world) ?? CheckHero(view, sim, start) ?? BuildingRenderSmoke.Check(view, sim) ?? CheckOpenedPoint(view, sim.Content);
    }

    // Every ground cell of the built chunks shows the cell of its tile's hashed variant, and the variants spread over (nearly) all
    // WorldArt.Variants ground variants.
    private static string? CheckGroundVariants(WorldView view)
    {
        WorldArt art = view.Chunks.Art!;
        TerrainMap terrain = view.Simulation!.World!.Map.Terrain;
        var variants = new HashSet<int>();
        var cells = new HashSet<Vector2I>();
        foreach (WorldChunk chunk in view.Chunks.Active.Values)
        {
            foreach (Vector2I cell in chunk.Ground.GetUsedCells())
            {
                int variant = WorldArt.VariantOf(cell.X, cell.Y);
                (int source, Vector2I coords) = art.GroundCell(terrain.GetBiome(cell.X, cell.Y), terrain.GetFeatures(cell.X, cell.Y), terrain.GetHeight(cell.X, cell.Y), variant);
                if (chunk.Ground.GetCellSourceId(cell) != source || chunk.Ground.GetCellAtlasCoords(cell) != coords)
                {
                    return $"ground: tile {cell} shows {chunk.Ground.GetCellAtlasCoords(cell)}, want variant {variant} at {coords}";
                }

                variants.Add(variant);
                cells.Add(coords);
            }
        }

        const int MinVariants = 10;
        if (WorldArt.Variants != 12 || variants.Count < MinVariants)
        {
            return $"ground: the built chunks use {variants.Count} of {WorldArt.Variants} ground variants (want 12 variants, at least {MinVariants} used)";
        }

        GD.Print($"Smoke world render: ground uses {variants.Count} of {WorldArt.Variants} variants ({cells.Count} distinct cells)");
        return null;
    }

    // The decor layer holds the expected cells, none of them on an object; trees are the animated sway tile.
    private static string? CheckDecorAndTrees(WorldView view, WorldChunk chunk)
    {
        Godot.Collections.Array<Vector2I> cells = chunk.Decor.GetUsedCells();
        int expected = view.Chunks.ExpectedDecorCount(chunk.Coord);
        if (cells.Count != expected || expected == 0)
        {
            return $"decor: the start chunk has {cells.Count} decor cells, want {expected} > 0";
        }

        foreach (Vector2I cell in cells)
        {
            if (chunk.Objects.GetCellSourceId(cell) != -1)
            {
                return $"decor: decor at {cell} shares the tile with an object";
            }
        }

        WorldArt art = view.Chunks.Art!;
        var objects = (TileSetAtlasSource)art.TileSet.GetSource(WorldArt.ObjectSource);
        if (!art.Table.TryGet(WorldArt.TreeArtId, out AtlasCell sway) || objects.GetTileAnimationFramesCount(art.ObjectTile(WorldObject.Tree)) != sway.Frames || sway.Frames < 2)
        {
            return "trees: the tree tile is not the animated sway cell";
        }

        for (int species = 0; species < TreeVariant.SpeciesCount; species++)
        {
            for (int phase = 0; phase < TreeVariant.Phases; phase++)
            {
                if (objects.GetTileAnimationFramesCount(art.TreeTile((TreeSpecies)species, phase)) != sway.Frames)
                {
                    return $"trees: the {(TreeSpecies)species} tile of phase {phase} does not have the {sway.Frames} sway frames";
                }
            }
        }

        return CheckDecorRules() ?? CheckTreeVariants() ?? CheckObjectCells(view, art, objects);
    }

    // Over a 256² block of coordinates every biome gets decor at the share of its rules (±1 %), every listed kind and
    // variant shows up (the meadow butterflies included), and the other biomes get none.
    private static string? CheckDecorRules()
    {
        const int Side = 256;
        var seen = new HashSet<WorldObject>();
        foreach (Biome biome in Enum.GetValues<Biome>())
        {
            int hits = 0;
            for (int y = 0; y < Side; y++)
            {
                for (int x = 0; x < Side; x++)
                {
                    if (DecorRules.DecorAt(biome, x, y) is { } decor)
                    {
                        hits++;
                        seen.Add(decor);
                    }
                }
            }

            double want = (double)DecorRules.ShareOf(biome) / DecorRules.ShareScale;
            double got = (double)hits / (Side * Side);
            if (want >= 1 || Math.Abs(got - want) > 0.01)
            {
                return $"decor: {biome} gets decor on {got:P1} of the tiles, its rules say {want:P1}";
            }
        }

        foreach (WorldObject decor in Enum.GetValues<WorldObject>().Where(o => o is >= WorldObject.DecorTuft0 and <= WorldObject.DecorButterfly1))
        {
            if (!seen.Contains(decor))
            {
                return $"decor: {decor} never comes up";
            }
        }

        return null;
    }

    // Firs make half of the forest trees, 15 % of the meadow trees and none elsewhere; 30 % of the rest are light; both phase
    // copies and all jitter offsets come up (±3 % over 128² tiles).
    private static string? CheckTreeVariants()
    {
        const int Side = 128;
        foreach ((Biome biome, double firs) in new[] { (Biome.Forest, 0.5), (Biome.Meadow, 0.15), (Biome.Wasteland, 0.0), (Biome.Mountain, 0.0) })
        {
            int fir = 0;
            int light = 0;
            int phase1 = 0;
            var jitters = new int[TreeVariant.JitterOffsets.Count];
            for (int y = 0; y < Side; y++)
            {
                for (int x = 0; x < Side; x++)
                {
                    TreeVariant tree = TreeVariant.Of(biome, x, y);
                    fir += tree.Species == TreeSpecies.Fir ? 1 : 0;
                    light += tree.Species == TreeSpecies.Light ? 1 : 0;
                    phase1 += tree.Phase;
                    jitters[tree.Jitter]++;
                }
            }

            const int all = Side * Side;
            double lightShare = (double)light / Math.Max(all - fir, 1);
            if (Math.Abs(((double)fir / all) - firs) > 0.03 || Math.Abs(lightShare - 0.3) > 0.03
                || Math.Abs(((double)phase1 / all) - 0.5) > 0.03 || jitters.Any(j => Math.Abs(((double)j / all) - (1.0 / jitters.Length)) > 0.03))
            {
                return $"trees: {biome} has {fir} firs, {light} light trees, {phase1} in phase 1, jitters {string.Join('/', jitters)} of {all}";
            }
        }

        return null;
    }

    // Every tree and rock cell of the built chunks uses its species (or art variant) and jitter alternative, and the alternative
    // moves the art by the height lift and the jitter offset; the map shows more than one tree species.
    private static string? CheckObjectCells(WorldView view, WorldArt art, TileSetAtlasSource objects)
    {
        GameWorld world = view.Simulation!.World!;
        TerrainMap terrain = world.Map.Terrain;
        var species = new HashSet<Vector2I>();
        int trees = 0;
        foreach (WorldChunk chunk in view.Chunks.Active.Values)
        {
            foreach (Vector2I cell in chunk.Objects.GetUsedCells())
            {
                ResourceKind kind = world.Tiles.GetEffectiveResource(cell.X, cell.Y);
                if ((kind != ResourceKind.Tree && kind != ResourceKind.Stone) || world.Tiles.GetFlora(cell.X, cell.Y) != FloraState.None)
                {
                    continue;
                }

                WorldObject obj = kind == ResourceKind.Tree ? WorldObject.Tree : WorldObject.Rock;
                int height = terrain.GetHeight(cell.X, cell.Y);
                (Vector2I coords, int alternative) = art.ObjectCell(obj, terrain.GetBiome(cell.X, cell.Y), cell.X, cell.Y, height);
                if (chunk.Objects.GetCellAtlasCoords(cell) != coords || chunk.Objects.GetCellAlternativeTile(cell) != alternative)
                {
                    return $"objects: the {obj} at {cell} shows {chunk.Objects.GetCellAtlasCoords(cell)}/{chunk.Objects.GetCellAlternativeTile(cell)}, want {coords}/{alternative}";
                }

                int jitter = alternative / (TerrainMap.MaxHeight + 1);
                Vector2I shift = objects.GetTileData(coords, alternative).TextureOrigin - objects.GetTileData(coords, 0).TextureOrigin;
                if (alternative % (TerrainMap.MaxHeight + 1) != height || shift != new Vector2I(0, IsoProjection.HeightStep * height) - TreeVariant.JitterOffsets[jitter])
                {
                    return $"objects: alternative {alternative} of the {obj} at {cell} shifts the art by {shift}";
                }

                if (obj == WorldObject.Tree)
                {
                    trees++;
                    species.Add(coords);
                }
            }
        }

        return trees > 20 && species.Count < 2 ? $"trees: {trees} trees around the start all use one tile" : null;
    }

    // Ore veins are streaks in the roads layer of their chunk (no object, no decor); ADR 0010.
    private static string? CheckVeins(WorldView view, GameWorld world)
    {
        WorldArt art = view.Chunks.Art!;
        int checkedVeins = 0;
        foreach (Vein vein in world.Map.Veins.GroupBy(v => v.Kind).Select(g => g.First()))
        {
            var tile = new Vector2I(vein.X, vein.Y);
            view.Camera.CenterOnTile(vein.X, vein.Y);
            view.BuildNow();
            if (!view.Chunks.Active.TryGetValue(ChunkCoord.OfTile(vein.X, vein.Y), out WorldChunk? chunk))
            {
                return $"veins: chunk of the {vein.Kind} vein at {vein.X},{vein.Y} is not active";
            }

            Vector2I? want = art.VeinTile(world.Tiles.GetEffectiveResource(vein.X, vein.Y), WorldArt.OverlayVariantOf(vein.X, vein.Y));
            if (want is null || world.Tiles.GetRoadClass(vein.X, vein.Y) != RoadClass.None)
            {
                continue;
            }

            if (chunk.Roads.GetCellSourceId(tile) != WorldArt.GroundSource || chunk.Roads.GetCellAtlasCoords(tile) != want
                || chunk.Objects.GetCellSourceId(tile) != -1 || chunk.Decor.GetCellSourceId(tile) != -1)
            {
                return $"veins: the {vein.Kind} vein tile {vein.X},{vein.Y} is not a streak overlay without an object or decor";
            }

            if (chunk.Roads.GetUsedCells().Count < view.Chunks.ExpectedVeinCount(chunk.Coord))
            {
                return $"veins: chunk {chunk.Coord} shows fewer streak cells than veins";
            }

            checkedVeins++;
            GD.Print($"Smoke world render: {vein.Kind} vein at {vein.X},{vein.Y} is a streak overlay");
        }

        if (world.Map.Veins.Count > 0 && checkedVeins == 0)
        {
            return "veins: no vein tile could be checked";
        }

        return null;
    }

    // Picking, the hero sprite, a move order and a gather order through the Core commands (FR-HERO-01, FR-HERO-02).
    private static string? CheckHero(WorldView view, CoreSimulation sim, StartPoint start)
    {
        GameWorld world = sim.World!;
        WorldArt art = view.Chunks.Art!;
        string? picked = CheckPicking(view, world, art, start) ?? CheckResourcePicking(view, sim, world, art, start);
        if (picked is not null)
        {
            return picked;
        }

        var layer = new EntityLayer();
        var effects = new HeroEffects(new TreeEffects(), new Game.Ui.FloatingText());
        view.ObjectsRoot.AddChild(layer);
        view.AddChild(effects.Trees);
        view.AddChild(effects.Text);
        try
        {
            layer.Bind(sim, art);
            effects.Trees.Attach(view);
            effects.Text.Bind(sim, () => layer.HeroFollowPoint);
            string? result = CheckHeroSprite(layer, sim, world, art, start) ?? CheckHeroOrders(view, layer, sim, world, effects);
            if (result is null)
            {
                GD.Print("Smoke world render: picking, hero sprite and animation, move and gather orders, tree effects, +N popup ok");
            }

            return result;
        }
        finally
        {
            layer.Unbind();
            effects.Text.Unbind();
            view.ObjectsRoot.RemoveChild(layer);
            view.RemoveChild(effects.Trees);
            view.RemoveChild(effects.Text);
            layer.Free();
            effects.Trees.Free();
            effects.Text.Free();
        }
    }

    // On flat ground the picked tile is the one under the cursor: it matches the engine LocalToMap of the ground-plane centre and the
    // tile itself at the centre of its raised top face.
    private static string? CheckPicking(WorldView view, GameWorld world, WorldArt art, StartPoint start)
    {
        WorldCamera camera = view.Camera;
        camera.CenterOnTile(start.X, start.Y);
        Vector2 half = camera.GetViewportRect().Size / 2;
        TerrainMap terrain = world.Map.Terrain;
        int samples = 0;
        int engineSamples = 0;
        for (int y = start.Y - 8; y <= start.Y + 8; y++)
        {
            for (int x = start.X - 8; x <= start.X + 8; x++)
            {
                if (!IsFlat(terrain, x, y, 2))
                {
                    continue;
                }

                int h = art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y));
                (int px, int py) = IsoProjection.TileCenter(x, y, h);
                Vector2 screen = ((new Vector2(px, py) - camera.Position) * camera.Zoom.X) + half;
                if (!WorldPicker.TryPickTile(view, screen, out int tx, out int ty) || tx != x || ty != y)
                {
                    return $"picking: tile {x},{y} (height {h}) picked as {tx},{ty}";
                }

                samples++;
                if (view.Chunks.Active.TryGetValue(ChunkCoord.OfTile(x, y), out WorldChunk? chunk))
                {
                    Vector2I cell = chunk.Ground.LocalToMap(new Vector2(px, py + (IsoProjection.HeightStep * h)));
                    if (cell != new Vector2I(tx, ty))
                    {
                        return $"picking: picked {tx},{ty} but LocalToMap gives {cell}";
                    }

                    engineSamples++;
                }
            }
        }

        if (samples == 0)
        {
            return "picking: no flat tile near the start to test";
        }

        GD.Print($"Smoke world render: picker matches {samples} flat tiles ({engineSamples} against LocalToMap)");
        return null;
    }

    // A click on the crown of a tree (about 20 px above the centre of its raised tile) must pick the tree, not the ground tile
    // behind it, through the same picker the hero input uses (FR-HERO-02); a tree in the fog must not catch a click.
    private static string? CheckResourcePicking(WorldView view, CoreSimulation sim, GameWorld world, WorldArt art, StartPoint start)
    {
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        TerrainMap terrain = world.Map.Terrain;
        int checkedTrees = 0;
        for (int y = start.Y - 20; y <= start.Y + 20 && checkedTrees < 12; y++)
        {
            for (int x = start.X - 20; x <= start.X + 20 && checkedTrees < 12; x++)
            {
                if (!terrain.Contains(x, y) || world.Tiles.GetEffectiveResource(x, y) != ResourceKind.Tree)
                {
                    continue;
                }

                int h = art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y));
                (int px, int py) = IsoProjection.TileCenter(x, y, h);
                WorldCamera camera = view.Camera;
                camera.CenterOnWorld(new Vector2(px, py));
                Vector2 half = camera.GetViewportRect().Size / 2;
                foreach (int up in new[] { 20, 10, 0 })
                {
                    Vector2 screen = ((new Vector2(px, py - up) - camera.Position) * camera.Zoom.X) + half;
                    // A neighbouring tree in front may cover the same pixel and win; any tree whose sprite covers it is a valid pick.
                    if (!WorldPicker.TryPickResource(view, screen, out int rx, out int ry))
                    {
                        return $"picking: a click {up} px above the tree {x},{y} (height {h}) picked no resource";
                    }

                    if (world.Tiles.GetEffectiveResource(rx, ry) != ResourceKind.Tree || rx + ry < x + y)
                    {
                        return $"picking: a click {up} px above the tree {x},{y} picked {rx},{ry} (not a tree in front of it)";
                    }
                }

                checkedTrees++;
            }
        }

        if (checkedTrees == 0)
        {
            return "picking: no tree near the start to test the crown click";
        }

        GD.Print($"Smoke world render: crown clicks pick {checkedTrees} trees");
        return null;
    }

    // ---- The zoom (iteration 2, И8, ADR 0031): the game scene with its HUD, the input through the viewport as the player sends it. ----

    private const string ZoomFolder = "user://smoke_zoom";
    private const int ZoomMapSize = 64;
    private const float ZoomFrame = 1f / 60f;
    private const float ZoomSecondsLimit = 0.3f;
    private const float AnchorPixels = 1f;

    // A new game in the game scene: the zoom by wheel (also a high-resolution one), pinch, trackpad scroll and keys towards the point
    // under the cursor (also while following the hero), nothing over the map takes the mouse, the wheel over a panel leaves the
    // map alone; on every step the clicks pick their tiles, the middle drag and the limits hold and a house is placed by a click.
    private static string? CheckZoom(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(ZoomFolder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        // Screens of the earlier checks (the main menu) stand beside the game here, never in a real game: hidden meanwhile.
        List<Control> hidden = owner.GetChildren().OfType<Control>().Where(c => c.Visible).ToList();
        hidden.ForEach(c => c.Visible = false);
        var host = new Game.Sim.SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        Game.Gameplay.GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "zoom: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, ZoomMapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "zoom: new game did not start " + startError;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<Game.Gameplay.GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return CheckZoomInput(root) ?? CheckZoomOverPanels(root) ?? CheckZoomSteps(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
            hidden.ForEach(c => c.Visible = true);
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? CheckZoomInput(Game.Gameplay.GameRoot root)
    {
        WorldCamera camera = root.View!.Camera;
        Viewport viewport = root.GetViewport();
        Vector2 size = camera.GetViewportRect().Size;

        // Nothing over the middle of the map takes the mouse (the audit of the mouse filters): there the wheel is the map's.
        for (int i = 1; i <= 3; i++)
        {
            for (int j = 1; j <= 3; j++)
            {
                var point = new Vector2(size.X * (0.25f + (0.125f * i)), size.Y * (0.25f + (0.125f * j)));
                Hover(viewport, point);
                if (viewport.GuiGetHoveredControl() is { } covering)
                {
                    return $"zoom: the map at {point} is covered by {covering.GetPath()} (mouse filter {covering.MouseFilter}); the wheel there would not zoom";
                }
            }
        }

        // Headless, the window counts as focused with the mouse in its corner: the edge would pan while the frames run.
        camera.EdgePanEnabled = false;
        Vector2 over = (size / 2) + new Vector2(-size.X * 0.15f, size.Y * 0.1f);
        camera.SetZoom(2f);
        camera.Recenter();
        if (!camera.IsFollowing || Settle(camera) > 0f)
        {
            return "zoom: the camera of a new game does not follow the hero at rest";
        }

        // The wheel while following: towards the cursor, the follow lets go.
        Hover(viewport, over);
        Vector2 anchor = camera.ScreenToWorld(over);
        Push(viewport, Wheel(over, MouseButton.WheelUp, 1f));
        string? wheel = Arrive(camera, anchor, over, 3f, ZoomSecondsLimit, "the wheel while following the hero");
        if (wheel is not null || camera.IsFollowing)
        {
            return wheel ?? "zoom: the wheel at the cursor did not let the follow go";
        }

        // A high-resolution wheel: nine tenths do nothing, the tenth makes the step.
        anchor = camera.ScreenToWorld(over);
        for (int i = 0; i < 9; i++)
        {
            Push(viewport, Wheel(over, MouseButton.WheelUp, 0.1f));
        }

        if (camera.TargetZoom != 3f)
        {
            return $"zoom: nine wheel tenths made a step (target {camera.TargetZoom})";
        }

        Push(viewport, Wheel(over, MouseButton.WheelUp, 0.1f));
        string? fine = Arrive(camera, anchor, over, 4f, ZoomSecondsLimit, "ten wheel tenths");
        if (fine is not null)
        {
            return fine;
        }

        // A pinch: held between the steps while the fingers move, then it settles on the nearest step, the point under them kept.
        anchor = camera.ScreenToWorld(over);
        Push(viewport, new InputEventMagnifyGesture { Position = over, Factor = 0.8f });
        Push(viewport, new InputEventMagnifyGesture { Position = over, Factor = 0.8f });
        if (!camera.IsZooming || Math.Abs(camera.CurrentZoom - 2.56f) > 0.01f)
        {
            return $"zoom: a pinch of 0.8 × 0.8 from 4 shows zoom {camera.CurrentZoom}";
        }

        string? pinch = Arrive(camera, anchor, over, 3f, WorldCamera.Settings.PinchSettleSeconds + ZoomSecondsLimit, "a pinch");
        if (pinch is not null)
        {
            return pinch;
        }

        // A two-finger scroll moves the map; with Ctrl it zooms.
        Vector2 before = camera.DrawnCenter;
        Push(viewport, new InputEventPanGesture { Position = over, Delta = new Vector2(0f, 1.5f) });
        Settle(camera);
        Vector2 moved = camera.DrawnCenter - before;
        float expected = 1.5f * WorldCamera.Settings.PanGesturePixels / camera.CurrentZoom;
        if (Math.Abs(moved.X) > 1f || Math.Abs(moved.Y - expected) > 1f || camera.TargetZoom != 3f)
        {
            return $"zoom: a two-finger scroll moved the map by {moved} (want 0, {expected}) at zoom {camera.TargetZoom}";
        }

        anchor = camera.ScreenToWorld(over);
        Push(viewport, new InputEventPanGesture { Position = over, Delta = new Vector2(0f, -12f), CtrlPressed = true });
        string? ctrl = Arrive(camera, anchor, over, 4f, WorldCamera.Settings.PinchSettleSeconds + ZoomSecondsLimit, "a Ctrl two-finger scroll");
        if (ctrl is not null)
        {
            return ctrl;
        }

        // The keys (physical: the Russian layout too) step the zoom.
        Push(viewport, new InputEventKey { PhysicalKeycode = Key.Minus, Keycode = Key.Minus, Pressed = true });
        Push(viewport, new InputEventKey { PhysicalKeycode = Key.Minus, Keycode = Key.Minus, Pressed = false });
        float keySeconds = Settle(camera);
        if (camera.CurrentZoom != 3f || keySeconds > ZoomSecondsLimit)
        {
            return $"zoom: the minus key left zoom {camera.CurrentZoom} after {keySeconds:F2} s";
        }

        GD.Print($"Smoke zoom: wheel, tenths, pinch, scroll and keys land on their steps within {ZoomSecondsLimit} s, the cursor's point within {AnchorPixels} px");
        return null;
    }

    // The wheel over a panel (the build menu stops the mouse, the goals panel passes it) belongs to the panel, never to the map.
    private static string? CheckZoomOverPanels(Game.Gameplay.GameRoot root)
    {
        WorldCamera camera = root.View!.Camera;
        Viewport viewport = root.GetViewport();
        var menu = root.GetNode<Game.Ui.BuildMenu>("Ui/Root/BuildMenu");
        menu.ToggleVisible();
        try
        {
            var panels = new List<Control> { menu };
            panels.AddRange(root.FindChildren("*", string.Empty, true, false).OfType<Game.Ui.GoalPanel>().Where(c => c.IsVisibleInTree()));
            foreach (Control panel in panels)
            {
                Vector2 point = panel.GetGlobalRect().GetCenter();
                Hover(viewport, point);
                if (viewport.GuiGetHoveredControl() is null)
                {
                    return $"zoom: nothing takes the mouse over {panel.Name} at {point}";
                }

                float zoom = camera.TargetZoom;
                Push(viewport, Wheel(point, MouseButton.WheelUp, 1f));
                Push(viewport, Wheel(point, MouseButton.WheelDown, 1f));
                Push(viewport, new InputEventMagnifyGesture { Position = point, Factor = 1.5f });
                Settle(camera);
                if (camera.TargetZoom != zoom || camera.CurrentZoom != zoom)
                {
                    return $"zoom: the wheel or a pinch over {panel.Name} zoomed the map ({zoom} -> {camera.CurrentZoom})";
                }
            }

            GD.Print($"Smoke zoom: the wheel over {string.Join(", ", panels.Select(p => p.Name.ToString()))} leaves the map alone");
            return null;
        }
        finally
        {
            menu.ToggleVisible();
        }
    }

    // Every step: the clicks pick their tiles, the middle drag moves the map by the pointer's way, the limits hold, a click places a house.
    private static string? CheckZoomSteps(Game.Sim.SimulationHost host, Game.Gameplay.GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        WorldView view = root.View!;
        WorldCamera camera = view.Camera;
        Viewport viewport = root.GetViewport();
        if (!WorldArt.TryGetShared(out WorldArt art, out string error))
        {
            return "zoom: " + error;
        }

        BuildingUiSmoke.Give(host, "wood", 5);
        if (BuildingUiSmoke.Place(host, "campfire") == Core.Entities.EntityId.None)
        {
            return "zoom: no place for the campfire";
        }

        sim.Step(130);
        StartPoint start = world.Map.Start;
        TerrainMap terrain = world.Map.Terrain;
        var houses = new List<string>();
        foreach (float step in WorldCamera.Steps)
        {
            camera.SetZoom(step);
            camera.CenterOnTile(start.X, start.Y);
            camera._Process(ZoomFrame);
            view.BuildNow();
            int picked = 0;
            for (int y = start.Y - 6; y <= start.Y + 6; y += 2)
            {
                for (int x = start.X - 6; x <= start.X + 6; x += 2)
                {
                    if (!IsFlat(terrain, x, y, 1))
                    {
                        continue;
                    }

                    Vector2 screen = camera.WorldToScreen(TileTop(art, terrain, x, y));
                    if (!WorldPicker.TryPickTile(view, screen, out int tx, out int ty) || tx != x || ty != y)
                    {
                        return $"zoom {step}: tile {x},{y} at {screen} picked as {tx},{ty}";
                    }

                    picked++;
                }
            }

            if (picked == 0)
            {
                return $"zoom {step}: no flat tile near the start to click";
            }

            // The middle drag: the map follows the pointer (where the limits leave room).
            Vector2 before = camera.DrawnCenter;
            var drag = new Vector2(30f, 20f);
            camera._UnhandledInput(new InputEventMouseMotion { Position = camera.GetViewportRect().Size / 2, Relative = drag, ButtonMask = MouseButtonMask.Middle });
            camera._Process(ZoomFrame);
            Vector2 dragged = before - camera.DrawnCenter;
            bool pinned = CameraZoomMath.CenterLimit(step, WorldCamera.Steps[0], camera.GetViewportRect().Size.X, camera.GetViewportRect().Size.Y,
                IsoProjection.HalfWidth * ZoomMapSize, IsoProjection.HalfHeight * ZoomMapSize, WorldCamera.Settings.EdgeVoidShare) < 1f;
            if (!pinned && dragged.DistanceTo(drag / step) > 1f / step)
            {
                return $"zoom {step}: a middle drag of {drag} moved the map by {dragged * step} screen px (input {camera.InputEnabled}, scene {camera.InScene}, hovered {viewport.GuiGetHoveredControl()?.GetPath()})";
            }

            // The limits: far beyond the map the centre stays on it.
            camera.CenterOnWorld(new Vector2(1e6f, -1e6f));
            (int cx, int cy) = IsoProjection.TileAtPixel((int)camera.Position.X, (int)camera.Position.Y);
            if (cx < -1 || cy < -1 || cx > ZoomMapSize || cy > ZoomMapSize)
            {
                return $"zoom {step}: the centre {camera.Position} (tile {cx},{cy}) left the map";
            }

            camera.CenterOnTile(start.X, start.Y);
            camera._Process(ZoomFrame);
            (string? failure, string house) = PlaceHouseByClick(host, root, art, step);
            if (failure is not null)
            {
                return failure;
            }

            houses.Add(house);
        }

        camera.SetZoom(WorldCamera.Settings.DefaultStep);
        GD.Print($"Smoke zoom: clicks, middle drag, limits and a house by a click at every step ({string.Join(", ", houses)})");
        return null;
    }

    // Picks the free flat spot for a house nearest to the start, clicks it in the build mode and tells where the house stands.
    private static (string? Failure, string Where) PlaceHouseByClick(Game.Sim.SimulationHost host, Game.Gameplay.GameRoot root, WorldArt art, float step)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        TerrainMap terrain = world.Map.Terrain;
        WorldCamera camera = root.View!.Camera;
        Viewport viewport = root.GetViewport();
        StartPoint start = world.Map.Start;
        BuildingUiSmoke.Give(host, "wood", 20);
        for (int ring = 2; ring < 12; ring++)
        {
            for (int y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (int x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != ring || !IsFlat(terrain, x, y, 2)
                        || !Core.Buildings.Construction.CheckPlacement(sim, "house", x, y, 0).IsOk)
                    {
                        continue;
                    }

                    if (!root.BuildMode.Begin("house"))
                    {
                        return ("zoom: the build mode does not start for a house", string.Empty);
                    }

                    Vector2 screen = camera.WorldToScreen(TileTop(art, terrain, x, y));
                    Hover(viewport, screen);
                    Push(viewport, new InputEventMouseButton { Position = screen, ButtonIndex = MouseButton.Left, Pressed = true });
                    Push(viewport, new InputEventMouseButton { Position = screen, ButtonIndex = MouseButton.Left, Pressed = false });
                    root.BuildMode.Cancel();
                    sim.Step();
                    Core.Entities.EntityId occupant = world.Tiles.GetOccupant(x, y);
                    if (!world.Buildings.TryGet(occupant, out Core.Buildings.Building building) || sim.Content.Get(building.Def).Id != "house"
                        || building.X != x || building.Y != y)
                    {
                        return ($"zoom {step}: a click at {screen} on tile {x},{y} placed no house there (occupant {occupant})", string.Empty);
                    }

                    // The site is cancelled again: the era's limit of houses must not run out over the steps.
                    host.Send(new CancelBuildingCommand(occupant));
                    sim.Step();
                    return (null, $"{step}: {x},{y}");
                }
            }
        }

        return ($"zoom {step}: no free spot for a house near the start", string.Empty);
    }

    // The top face of a tile (the height lifts it on the screen).
    private static Vector2 TileTop(WorldArt art, TerrainMap terrain, int x, int y)
    {
        int h = art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y));
        (int px, int py) = IsoProjection.TileCenter(x, y, h);
        return new Vector2(px, py);
    }

    // Lets the camera run frame by frame until the zoom rests; returns the seconds it took.
    private static float Settle(WorldCamera camera)
    {
        float seconds = 0f;
        while (camera.IsZooming && seconds < 3f)
        {
            camera._Process(ZoomFrame);
            seconds += ZoomFrame;
        }

        camera._Process(ZoomFrame);
        return seconds;
    }

    // The zoom rests exactly on the step in time, the world point that was under the screen point is there again within a pixel.
    private static string? Arrive(WorldCamera camera, Vector2 anchor, Vector2 screen, float zoom, float limit, string what)
    {
        float seconds = Settle(camera);
        if (camera.TargetZoom != zoom || camera.CurrentZoom != zoom)
        {
            return $"zoom: {what} rests on {camera.CurrentZoom} (target {camera.TargetZoom}), want {zoom}";
        }

        if (seconds > limit + 1e-3f)
        {
            return $"zoom: {what} took {seconds:F2} s (at most {limit:F2})";
        }

        float drift = camera.WorldToScreen(anchor).DistanceTo(screen);
        return drift > AnchorPixels
            ? $"zoom: {what} moved the point under the cursor by {drift:F2} px (world {anchor} now at {camera.WorldToScreen(anchor)}, cursor {screen}, centre {camera.DrawnCenter}, following {camera.IsFollowing})"
            : null;
    }

    private static InputEventMouseButton Wheel(Vector2 at, MouseButton button, float factor) =>
        new() { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = true, Factor = factor };

    private static void Hover(Viewport viewport, Vector2 at) => Push(viewport, new InputEventMouseMotion { Position = at, GlobalPosition = at });

    private static void Push(Viewport viewport, InputEvent @event) => viewport.PushInput(@event, inLocalCoords: true);

    private static bool IsFlat(TerrainMap terrain, int x, int y, int radius)
    {
        if (!terrain.Contains(x - radius, y - radius) || !terrain.Contains(x + radius, y + radius))
        {
            return false;
        }

        int height = terrain.GetHeight(x, y);
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (terrain.GetHeight(x + dx, y + dy) != height)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static string? CheckHeroSprite(EntityLayer layer, CoreSimulation sim, GameWorld world, WorldArt art, StartPoint start)
    {
        if (layer.HeroSprite is null || !layer.HasHero)
        {
            return "hero: no sprite was created";
        }

        if (!sim.Positions.TryGet(world.HeroEntity, out Core.Entities.Position position))
        {
            return "hero: the hero entity has no position";
        }

        (int cx, int cy) = IsoProjection.TileCenter(position.TileX, position.TileY);
        if (layer.HeroGroundPoint.DistanceTo(new Vector2(cx, cy)) > 0.5f || position.TileX != start.X || position.TileY != start.Y)
        {
            return $"hero: sprite at {layer.HeroGroundPoint}, tile {position.TileX},{position.TileY} centre ({cx},{cy}), start {start.X},{start.Y}";
        }

        TerrainMap terrain = world.Map.Terrain;
        int lift = IsoProjection.HeightStep * art.VisualHeight(terrain.GetBiome(start.X, start.Y), terrain.GetFeatures(start.X, start.Y), terrain.GetHeight(start.X, start.Y));
        if (!Mathf.IsEqualApprox(layer.HeroSprite.Position.Y, -lift))
        {
            return $"hero: sprite lift {layer.HeroSprite.Position.Y}, tile height lift {lift}";
        }

        return null;
    }

    // True when the hero sprite shows a frame of a cell whose id starts with prefix, facing one way the move (dx, dy) can face.
    private static string? CheckHeroCell(EntityLayer layer, string prefix, long dx, long dy, string when)
    {
        AtlasCell? cell = layer.HeroCell;
        string want = $"{prefix}_{CellAnimation.FacingSuffixes[(int)layer.HeroFacing]}";
        if (cell is null || cell.Id != want || layer.HeroSprite?.Texture is not AtlasTexture texture
            || texture.Region != CellAnimation.FrameRegion(cell, layer.HeroFrame))
        {
            return $"hero animation {when}: cell '{cell?.Id}' frame {layer.HeroFrame}, want '{want}'";
        }

        bool fits = layer.HeroFacing switch
        {
            Facing.SE => dx > 0,
            Facing.NW => dx < 0,
            Facing.SW => dy > 0,
            _ => dy < 0,
        };
        return fits || (dx == 0 && dy == 0) ? null : $"hero animation {when}: facing {layer.HeroFacing} for a move or look by ({dx}, {dy})";
    }

    private static string? CheckHeroOrders(WorldView view, EntityLayer layer, CoreSimulation sim, GameWorld world, HeroEffects effects)
    {
        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        Core.Entities.EntityId hero = world.HeroEntity;
        Core.Entities.Position before = sim.Positions.Get(hero);

        // Move: the nearest walkable tile 3 to 5 tiles away.
        (int X, int Y)? target = null;
        for (int d = 3; d <= 5 && target is null; d++)
        {
            foreach ((int dx, int dy) in new[] { (d, 0), (0, d), (-d, 0), (0, -d), (d, d), (-d, -d) })
            {
                if (grid.IsPassable(before.TileX + dx, before.TileY + dy))
                {
                    target = (before.TileX + dx, before.TileY + dy);
                    break;
                }
            }
        }

        if (target is null)
        {
            return "hero: no walkable tile near the start";
        }

        layer.Sync();
        sim.Enqueue(new MoveHeroCommand(target.Value.X, target.Value.Y));
        sim.Step(5);
        Core.Entities.Position moved = sim.Positions.Get(hero);
        if (moved == before)
        {
            world.Heroes.TryGet(hero, out Core.Heroes.Hero state);
            return $"hero: no movement after a move order to {target.Value.X},{target.Value.Y} ({state.LastOrder})";
        }

        // Walking: the walk cell of the direction of the move, its frames running on with time.
        layer._Process(0);
        string? walk = CheckHeroCell(layer, EntityLayer.WalkPrefix, moved.X - before.X, moved.Y - before.Y, "while walking");
        if (walk is not null)
        {
            return walk;
        }

        // The walk cycle runs at the walking pace: two steps per pass, so faster than the frame time at two ticks a step, and the
        // frame moves on within half a step.
        double stepSeconds = sim.Content.Hero.StepTicks * EntityMotion.FallbackTickSeconds;
        double wantScale = CellAnimation.LoopSeconds(layer.HeroCell!) / (CellAnimation.WalkCycleTiles * stepSeconds);
        if (layer.HeroAnimationScale <= 1.0 || Math.Abs(layer.HeroAnimationScale - wantScale) > 1e-6)
        {
            return $"hero animation: walk speed scale {layer.HeroAnimationScale:F3}, want {wantScale:F3} (> 1)";
        }

        int startFrame = layer.HeroFrame;
        layer._Process((stepSeconds / 2) + 0.001);
        if (layer.HeroFrame == startFrame)
        {
            return $"hero animation: the walk frame did not change within half a step ({layer.HeroFrame})";
        }

        Rect2 firstRegion = ((AtlasTexture)layer.HeroSprite!.Texture).Region;
        layer._Process((layer.HeroCell!.FrameMs / 1000.0) + 0.001);
        if (((AtlasTexture)layer.HeroSprite.Texture).Region == firstRegion)
        {
            return $"hero animation: the walk frame did not advance ({layer.HeroFrame})";
        }

        for (int i = 0; i < 600 && world.Heroes.Get(hero).Activity != Core.Heroes.HeroActivity.Idle; i++)
        {
            sim.Step();
        }

        Core.Entities.Position arrived = sim.Positions.Get(hero);
        layer.Sync();
        // A standing hero breathes (ADR 0018): its idle cell runs, the frame moves on with time.
        if (layer.HeroCell?.Id.StartsWith(EntityLayer.IdlePrefix, StringComparison.Ordinal) != true)
        {
            return $"hero animation: standing hero shows '{layer.HeroCell?.Id}' frame {layer.HeroFrame}, want a '{EntityLayer.IdlePrefix}_*' cell";
        }

        int idleFrame = layer.HeroFrame;
        layer._Process((layer.HeroCell.FrameMs / 1000.0) + 0.001);
        if (layer.HeroFrame == idleFrame)
        {
            return $"hero animation: the standing hero does not breathe (frame {layer.HeroFrame} stays)";
        }

        (int ax, int ay) = IsoProjection.TileCenter(arrived.TileX, arrived.TileY);
        if (arrived.TileX != target.Value.X || arrived.TileY != target.Value.Y || layer.HeroGroundPoint.DistanceTo(new Vector2(ax, ay)) > 0.5f)
        {
            return $"hero: arrived at {arrived.TileX},{arrived.TileY}, wanted {target.Value.X},{target.Value.Y}; sprite {layer.HeroGroundPoint}";
        }

        string? predicted = CheckPredictedWalk(layer, sim, world, before);
        if (predicted is not null)
        {
            return predicted;
        }

        // Camera follow and the key panning switch.
        WorldCamera camera = view.Camera;
        if (!camera.KeyPanEnabled)
        {
            return "camera: key panning is off by default";
        }

        camera.FollowProvider = () => layer.HeroFollowPoint;
        camera.Recenter();
        bool following = camera.IsFollowing;
        camera.FollowProvider = null;
        if (!following)
        {
            return "camera: Recenter does not follow the hero";
        }

        return CheckGather(view, sim, world, layer, effects);
    }

    // The hero walks to and fro until a tile becomes a trail; the roads layer of its chunk then holds that overlay cell (FR-WORLD-15).
    private static string? CheckRoads(WorldView view, CoreSimulation sim, GameWorld world)
    {
        Core.Entities.EntityId hero = world.HeroEntity;
        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        Core.Entities.Position from = sim.Positions.Get(hero);
        (int X, int Y)? far = null;
        for (int d = 8; d >= 3 && far is null; d--)
        {
            foreach ((int dx, int dy) in new[] { (d, 0), (0, d), (-d, 0), (0, -d) })
            {
                bool clear = true;
                for (int i = 0; i <= d && clear; i++)
                {
                    clear = grid.IsPassable(from.TileX + (Math.Sign(dx) * i), from.TileY + (Math.Sign(dy) * i));
                }

                if (clear)
                {
                    far = (from.TileX + dx, from.TileY + dy);
                    break;
                }
            }
        }

        if (far is null)
        {
            return "roads: no straight walkable line near the hero";
        }

        (int X, int Y)[] ends = [(from.TileX, from.TileY), far.Value];
        int trail = -1;
        for (int trip = 0; trip < 200 && trail < 0; trip++)
        {
            sim.Enqueue(new MoveHeroCommand(ends[(trip + 1) % 2].X, ends[(trip + 1) % 2].Y));
            for (int i = 0; i < 600; i++)
            {
                sim.Step();
                if (world.Heroes.Get(hero).Activity == Core.Heroes.HeroActivity.Idle && i > 0)
                {
                    break;
                }
            }

            for (int i = 0; i <= 8 && trail < 0; i++)
            {
                int x = from.TileX + (Math.Sign(far.Value.X - from.TileX) * i);
                int y = from.TileY + (Math.Sign(far.Value.Y - from.TileY) * i);
                if (world.Tiles.GetRoadClass(x, y) != RoadClass.None)
                {
                    trail = (y * world.Size) + x;
                }
            }
        }

        if (trail < 0)
        {
            return "roads: no trail appeared after 200 trips of the hero";
        }

        int tx = trail % world.Size;
        int ty = trail / world.Size;
        RoadClass road = world.Tiles.GetRoadClass(tx, ty);
        view.BuildNow();
        WorldChunk chunk = view.Chunks.Active[ChunkCoord.OfTile(tx, ty)];
        WorldArt art = view.Chunks.Art!;
        var cell = new Vector2I(tx, ty);
        Vector2I? want = art.OverlayTile(road, WorldArt.OverlayVariantOf(tx, ty));
        int expected = view.Chunks.ExpectedRoadCount(chunk.Coord);
        int roadCells = chunk.Roads.GetUsedCells().Count - view.Chunks.ExpectedVeinCount(chunk.Coord);
        if (want is null || chunk.Roads.GetCellSourceId(cell) != WorldArt.GroundSource || chunk.Roads.GetCellAtlasCoords(cell) != want
            || chunk.Roads.GetCellAlternativeTile(cell) != art.VisualHeight(world.Map.Terrain.GetBiome(tx, ty), world.Map.Terrain.GetFeatures(tx, ty), world.Map.Terrain.GetHeight(tx, ty)) || roadCells != expected || expected == 0)
        {
            return $"roads: {road} at {tx},{ty} is not in the roads layer ({roadCells} cells, want {expected})";
        }

        GD.Print($"Smoke world render: walked tile {tx},{ty} is a {road} and the roads layer shows it ({roadCells} cells)");
        return null;
    }

    private static string? CheckGather(WorldView view, CoreSimulation sim, GameWorld world, EntityLayer layer, HeroEffects effects)
    {
        Core.Entities.EntityId hero = world.HeroEntity;
        Core.Entities.Position at = sim.Positions.Get(hero);
        var trees = new List<(int X, int Y)>();
        for (int y = at.TileY - 30; y <= at.TileY + 30; y++)
        {
            for (int x = at.TileX - 30; x <= at.TileX + 30; x++)
            {
                if (world.Map.Terrain.Contains(x, y) && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.Tree
                    && view.Chunks.Active.ContainsKey(ChunkCoord.OfTile(x, y)))
                {
                    trees.Add((x, y));
                }
            }
        }

        trees.Sort((a, b) => Math.Max(Math.Abs(a.X - at.TileX), Math.Abs(a.Y - at.TileY)).CompareTo(Math.Max(Math.Abs(b.X - at.TileX), Math.Abs(b.Y - at.TileY))));
        foreach ((int x, int y) in trees.Take(20))
        {
            sim.Enqueue(new GatherCommand(x, y));
            sim.Step();
            if (world.Heroes.Get(hero).LastOrder != Core.Heroes.HeroOrderResult.Accepted)
            {
                continue;
            }

            WorldChunk chunk = view.Chunks.Active[ChunkCoord.OfTile(x, y)];
            var cell = new Vector2I(x, y);
            TreeSpecies species = TreeVariant.Of(world.Map.Terrain.GetBiome(x, y), x, y).Species;
            if (chunk.Objects.GetCellSourceId(cell) != WorldArt.ObjectSource)
            {
                return $"gather: the tree at {x},{y} is not drawn before gathering";
            }

            // Every tick the hero sprite, the tree effects and the popups see the new state, as once per frame in the game.
            const double frame = 0.05;
            string? chop = null;
            bool shook = false;
            // Wave 5a (К19): the chief gathers at gatherPermille of the table's pace, so the limit grows with it.
            int limit = 3000 * 1000 / Math.Max(1, sim.Content.Hero.GatherPermille);
            for (int i = 0; i < limit && world.Tiles.GetEffectiveResource(x, y) != ResourceKind.None; i++)
            {
                sim.Step();
                layer._Process(frame);
                effects.Trees.Refresh(frame);
                effects.Text.Poll(frame);
                Core.Heroes.Hero state = world.Heroes.Get(hero);
                if (state.Activity == Core.Heroes.HeroActivity.Gathering && !world.Movers.Get(hero).IsMoving && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.Tree)
                {
                    Core.Entities.Position p = sim.Positions.Get(hero);
                    chop ??= CheckHeroCell(layer, EntityLayer.ChopPrefix, x - p.TileX, y - p.TileY, "while gathering") ?? string.Empty;
                    if (effects.Trees.ShakeAt(x, y) is { Visible: true } shake)
                    {
                        if (effects.Trees.PlayerOf(shake)?.Cell != view.Chunks.Art!.TreeShakeCell(species) || shake.Offset != EffectOffset(view.Chunks.Art!, world, x, y))
                        {
                            return $"trees: the shake at {x},{y} plays '{effects.Trees.PlayerOf(shake)?.Cell?.Id}' at {shake.Offset}, want the {species} cell at {EffectOffset(view.Chunks.Art!, world, x, y)}";
                        }

                        shook = true;
                    }
                }
            }

            if (world.Tiles.GetEffectiveResource(x, y) != ResourceKind.None)
            {
                return $"gather: the tree at {x},{y} was not used up ({world.Heroes.Get(hero).LastStop})";
            }

            if (chop is null || chop.Length > 0)
            {
                return chop ?? "hero animation: the hero was never seen gathering next to the tree";
            }

            if (!shook)
            {
                return $"trees: the tree at {x},{y} did not shake while it was felled";
            }

            if (effects.Trees.FallAt(x, y) is not { Visible: true } fall || effects.Trees.FallsStarted != 1 || effects.Trees.ShakeAt(x, y) is not null)
            {
                return $"trees: no fall sprite at {x},{y} after the tree was felled ({effects.Trees.FallsStarted} falls, shake left {effects.Trees.ShakeAt(x, y) is not null})";
            }

            AtlasCell fallCell = view.Chunks.Art!.TreeFallCell(species);
            if (fall.Texture is not AtlasTexture fallTexture || effects.Trees.PlayerOf(fall)?.Cell != fallCell
                || fallTexture.Region.Size != new Vector2(fallCell.Region.Size.X, fallCell.Region.Size.Y) || fall.Offset != EffectOffset(view.Chunks.Art!, world, x, y))
            {
                return $"trees: the fall sprite at {x},{y} does not show the {species} fall cell '{fallCell.Id}' over the tile";
            }

            effects.Trees.Refresh(CellAnimation.LoopSeconds(fallCell) + TreeEffects.FadeSeconds + 0.01);
            if (effects.Trees.FallCount != 0 || fall.Visible)
            {
                return "trees: the fall sprite stayed after its animation";
            }

            for (int i = 0; i < 20 && effects.Text.ShownCount == 0; i++)
            {
                effects.Text.Poll(Game.Ui.FloatingText.MinGapSeconds);
            }

            if (effects.Text.ShownCount == 0 || !effects.Text.LastText.StartsWith('+'))
            {
                return $"popup: no '+N' popup after gathering ({effects.Text.ShownCount} shown, last '{effects.Text.LastText}')";
            }

            view.BuildNow();
            if (world.Tiles.GetFlora(x, y) != FloraState.Stump)
            {
                return $"gather: no stump at {x},{y} after the tree was cut ({world.Tiles.GetFlora(x, y)})";
            }

            WorldArt art = view.Chunks.Art!;
            if (chunk.Objects.GetCellSourceId(cell) != WorldArt.ObjectSource || chunk.Objects.GetCellAtlasCoords(cell) != art.ObjectTile(WorldObject.Stump))
            {
                return $"gather: the tree at {x},{y} is not drawn as a stump after it was cut";
            }

            GD.Print($"Smoke world render: felled {species} tree at {x},{y} shook, fell and shows a stump; popup '{effects.Text.LastText}'");
            return CheckRoads(view, sim, world);
        }

        return $"gather: no reachable tree near the hero to test ({trees.Count} candidates, last order {world.Heroes.Get(hero).LastOrder})";
    }

    // K1, on a game of its own (the 128² smoke map has no chest): a click on a closed chest or ruins picks it as a point (not
    // a tile), the hero standing next to it opens it, and the chunk then draws the opened cell, which the picker no longer
    // offers. The view stays bound to that game; the caller unbinds it.
    private static string? CheckOpenedPoint(WorldView view, ContentCatalog content)
    {
        CoreSimulation sim = CoreSimulation.CreateNewGame(content, new NewGameOptions(PoiSeed, PoiMapSize, Difficulty.Normal));
        GameWorld world = sim.World!;
        view.Bind(sim);
        PointOfInterest? found = world.Map.PointsOfInterest.Where(p => p.Kind is PoiKind.Chest or PoiKind.Ruins).Select(p => (PointOfInterest?)p).FirstOrDefault();
        if (found is not { } point)
        {
            return $"open: the {PoiMapSize}² map of seed {PoiSeed} has no chest or ruins";
        }

        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        (int X, int Y)? stand = null;
        foreach ((int dx, int dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
        {
            if (world.Map.Terrain.Contains(point.X + dx, point.Y + dy) && grid.IsPassable(point.X + dx, point.Y + dy))
            {
                stand = (point.X + dx, point.Y + dy);
                break;
            }
        }

        if (stand is not { } at)
        {
            return $"open: no free tile next to the {point.Kind} at {point.X},{point.Y}";
        }

        sim.Positions.Get(world.HeroEntity) = CoreSimulation.TileCenter(at.X, at.Y);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        return CheckOpening(view, sim, world, point);
    }

    private static string? CheckOpening(WorldView view, CoreSimulation sim, GameWorld world, PointOfInterest point)
    {
        Core.Entities.EntityId hero = world.HeroEntity;

        WorldArt art = view.Chunks.Art!;
        TerrainMap terrain = world.Map.Terrain;
        int h = art.VisualHeight(terrain.GetBiome(point.X, point.Y), terrain.GetFeatures(point.X, point.Y), terrain.GetHeight(point.X, point.Y));
        (int px, int py) = IsoProjection.TileCenter(point.X, point.Y, h);
        WorldCamera camera = view.Camera;
        camera.CenterOnWorld(new Vector2(px, py));
        Vector2 screen = ((new Vector2(px, py - 10) - camera.Position) * camera.Zoom.X) + (camera.GetViewportRect().Size / 2);
        view.BuildNow();
        if (!WorldPicker.TryPickTarget(view, screen, out int sx, out int sy, out bool isPoint) || !isPoint || (sx, sy) != (point.X, point.Y))
        {
            return $"open: a click on the {point.Kind} at {point.X},{point.Y} did not pick it as a point (picked {sx},{sy}, point {isPoint})";
        }

        if (!MinimapView.ShowsPoiMarker(world, IndexOfPoint(world, point)))
        {
            return $"open: the closed {point.Kind} at {point.X},{point.Y} has no marker on the maps";
        }

        sim.Enqueue(new OpenPointOfInterestCommand(point.X, point.Y));
        sim.Step();
        if (!world.Pois.IsOpenedAt(point.X, point.Y))
        {
            return $"open: the hero next to the {point.Kind} at {point.X},{point.Y} did not open it ({world.Heroes.Get(hero).LastOrder})";
        }

        view.BuildNow();
        WorldObject opened = WorldArt.OpenedObjectOf(WorldArt.ObjectOf(point.Kind));
        WorldChunk chunk = view.Chunks.Active[ChunkCoord.OfTile(point.X, point.Y)];
        var cell = new Vector2I(point.X, point.Y);
        if (chunk.Objects.GetCellSourceId(cell) != WorldArt.ObjectSource || chunk.Objects.GetCellAtlasCoords(cell) != art.ObjectTile(opened))
        {
            return $"open: the {point.Kind} at {point.X},{point.Y} is not drawn as {opened} after it was opened";
        }

        if (WorldPicker.TryPickTarget(view, screen, out _, out _, out bool stillPoint) && stillPoint)
        {
            return $"open: the opened {point.Kind} at {point.X},{point.Y} is still offered as a point to open";
        }

        // Iteration 2 И3: the opened point leaves the minimap and the world map in the same frame, and so it stays after a save and a load.
        int index = IndexOfPoint(world, point);
        if (MinimapView.ShowsPoiMarker(world, index))
        {
            return $"open: the opened {point.Kind} at {point.X},{point.Y} still has a marker on the maps";
        }

        Core.Save.SaveLoadResult loaded = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), sim.Content);
        if (!loaded.Succeeded || loaded.Simulation?.World is not { } again)
        {
            return $"open: the game with the opened {point.Kind} does not load again ({loaded.Error?.Message})";
        }

        view.Bind(loaded.Simulation);
        view.Camera.CenterOnWorld(new Vector2(px, py));
        view.BuildNow();
        WorldChunk loadedChunk = view.Chunks.Active[ChunkCoord.OfTile(point.X, point.Y)];
        if (MinimapView.ShowsPoiMarker(again, index) || loadedChunk.Objects.GetCellAtlasCoords(cell) != art.ObjectTile(opened)
            || (WorldPicker.TryPickTarget(view, screen, out _, out _, out bool pointAgain) && pointAgain))
        {
            return $"open: after a save and a load the opened {point.Kind} at {point.X},{point.Y} has a marker, is not drawn as {opened} or is offered again";
        }

        GD.Print($"Smoke world render: the {point.Kind} at {point.X},{point.Y} was picked, opened, is drawn as {opened} without a map marker, also after a load");
        return null;
    }

    // The index of `point` among the map's points of interest.
    private static int IndexOfPoint(GameWorld world, PointOfInterest point)
    {
        IReadOnlyList<PointOfInterest> points = world.Map.PointsOfInterest;
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i].X == point.X && points[i].Y == point.Y)
            {
                return i;
            }
        }

        return -1;
    }

    // Sprite offset a tree effect at (x, y) must have: the cell origin, the height lift and the tile's jitter, as the tile itself.
    private static Vector2 EffectOffset(WorldArt art, GameWorld world, int x, int y)
    {
        TreeVariant tree = TreeVariant.Of(world.Map.Terrain.GetBiome(x, y), x, y);
        Vector2I origin = art.TreeShakeCell(tree.Species).Origin;
        Vector2I jitter = TreeVariant.JitterOffsets[tree.Jitter];
        int lift = IsoProjection.HeightStep * world.Map.Terrain.GetHeight(x, y);
        return new Vector2(jitter.X - origin.X, jitter.Y - origin.Y - lift - 0.01f);
    }

    // A walk with a new order half way, three frames per tick: the sprite never jumps (no frame moves it more than the snap
    // distance, nor more than the hero walks in a tick) and, while the path stays, it stands on the Core position of a tick
    // at the moment that tick arrives (the motion leads by the preview instead of trailing a tick behind).
    private static string? CheckPredictedWalk(EntityLayer layer, CoreSimulation sim, GameWorld world, Core.Entities.Position home)
    {
        Core.Entities.EntityId hero = world.HeroEntity;
        Core.Entities.Position from = sim.Positions.Get(hero);
        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        (int X, int Y)? far = null;
        for (int d = 6; d >= 3 && far is null; d--)
        {
            foreach ((int dx, int dy) in new[] { (d, 0), (0, d), (-d, 0), (0, -d), (d, d), (-d, -d) })
            {
                if (grid.IsPassable(from.TileX + dx, from.TileY + dy))
                {
                    far = (from.TileX + dx, from.TileY + dy);
                    break;
                }
            }
        }

        if (far is null)
        {
            return "hero motion: no walkable tile near the hero";
        }

        const int FramesPerTick = 3;
        double tick = EntityMotion.FallbackTickSeconds;
        float maxPerFrame = 2f * IsoProjection.TileWidth * sim.Content.Hero.SprintPermille / (1000f * sim.Content.Hero.StepTicks);
        layer.Sync();
        sim.Enqueue(new MoveHeroCommand(far.Value.X, far.Value.Y, Sprint: true));
        int ticks = 0;
        int onTime = 0;
        for (; ticks < 400 && (ticks < 2 || world.Heroes.Get(hero).Activity != Core.Heroes.HeroActivity.Idle); ticks++)
        {
            bool reorder = ticks == 6;
            if (reorder)
            {
                sim.Enqueue(new MoveHeroCommand(home.TileX, home.TileY));
            }

            Vector2 before = layer.HeroGroundPoint;
            sim.Step();
            layer._Process(0);
            Vector2 core = EntityMotion.GroundPoint(sim.Positions.Get(hero));
            if (ticks > 1 && !reorder)
            {
                if (layer.HeroGroundPoint.DistanceTo(core) > 0.5f)
                {
                    return $"hero motion: at tick {ticks} the sprite is at {layer.HeroGroundPoint}, Core at {core} (the motion lags)";
                }

                onTime++;
            }

            for (int f = 0; f < FramesPerTick; f++)
            {
                Vector2 was = layer.HeroGroundPoint;
                layer._Process(tick / FramesPerTick);
                float moved = layer.HeroGroundPoint.DistanceTo(was);
                if (moved > EntityMotion.SnapDistancePixels || moved > maxPerFrame)
                {
                    return $"hero motion: the sprite jumped {moved:F1} px in a frame at tick {ticks} (limit {Math.Min(maxPerFrame, EntityMotion.SnapDistancePixels):F1})";
                }
            }

            if (layer.HeroGroundPoint.DistanceTo(before) > EntityMotion.SnapDistancePixels)
            {
                return $"hero motion: the sprite moved {layer.HeroGroundPoint.DistanceTo(before):F1} px in tick {ticks}";
            }
        }

        if (world.Heroes.Get(hero).Activity != Core.Heroes.HeroActivity.Idle || onTime < 5)
        {
            return $"hero motion: the walk did not end ({ticks} ticks, {onTime} on time)";
        }

        layer.Sync();
        GD.Print($"Smoke world render: predicted motion over {ticks} ticks, the sprite on the Core position at {onTime} tick arrivals, no jumps");
        return null;
    }

    // The extra nodes the hero checks drive next to the entity layer.
    private sealed record HeroEffects(TreeEffects Trees, Game.Ui.FloatingText Text);
}
