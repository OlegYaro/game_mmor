using Core.Fog;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>Screen-to-tile picking shared by hero input, build mode and the inspector (ADR 0010).</summary>
public static class WorldPicker
{
    /// <summary>
    /// The tile whose block is drawn in front at a viewport position, using the same visual heights as the renderer
    /// (<see cref="WorldArt.VisualHeight"/>). False when nothing is drawn there or no game is bound.
    /// </summary>
    public static bool TryPickTile(WorldView view, Vector2 screen, out int x, out int y)
    {
        x = 0;
        y = 0;
        GameWorld? world = view.Simulation?.World;
        WorldArt? art = view.Chunks.Art;
        if (world is null || art is null)
        {
            return false;
        }

        Vector2 point = view.Camera.ScreenToWorld(screen);
        Core.WorldGen.TerrainMap terrain = world.Map.Terrain;
        bool found = IsoProjection.PickTile(
            (int)Mathf.Floor(point.X),
            (int)Mathf.Floor(point.Y),
            world.Size,
            (tx, ty) => art.VisualHeight(terrain.GetBiome(tx, ty), terrain.GetFeatures(tx, ty), terrain.GetHeight(tx, ty)),
            out (int X, int Y) tile);
        if (found)
        {
            x = tile.X;
            y = tile.Y;
        }

        return found;
    }

    /// <summary>Most pixels a fortification lifts a tile top above its ground (a tower deck is about four height steps).</summary>
    public const int MaxFortLiftPixels = 8 * IsoProjection.HeightStep;

    /// <summary>
    /// Like <see cref="TryPickTile"/>, but a wall top, a tower deck or stairs are picked where they are drawn: the top of a tile
    /// raised by the fortifications (<see cref="EntityMotion.SiegeRaise"/>) lies higher on screen than its ground diamond, over
    /// the tile behind it, so a click on a tower's deck lands on the tower and not on the ground further back (command mode,
    /// 24.10.2026). The block of a tile with lift L covers the ground diamonds swept from L pixels up to the ground; among the
    /// tiles covering the pixel the one swept furthest (nearest the camera) wins, as <see cref="IsoProjection.PickTile"/> does
    /// in steps of one height step. Without fortifications on the map it is <see cref="TryPickTile"/>.
    /// </summary>
    public static bool TryPickStandTile(WorldView view, Vector2 screen, out int x, out int y)
    {
        GameWorld? world = view.Simulation?.World;
        WorldArt? art = view.Chunks.Art;
        if (world is null || art is null || world.Walls.Layer.RaisedTiles == 0)
        {
            return TryPickTile(view, screen, out x, out y);
        }

        return TryPickStandTileAt(world, art, view.Camera.ScreenToWorld(screen), out x, out y);
    }

    /// <summary>
    /// <see cref="TryPickStandTile"/> for a point already in world pixels (a world-space layer's own cursor, step 4, wave 4.16): the tile whose
    /// raised top is drawn under it; false when nothing is.
    /// </summary>
    public static bool TryPickStandTileAt(GameWorld world, WorldArt art, Vector2 point, out int x, out int y)
    {
        x = 0;
        y = 0;
        int px = (int)Mathf.Floor(point.X);
        int py = (int)Mathf.Floor(point.Y);
        int maxLift = (IsoProjection.HeightStep * TerrainMap.MaxHeight) + MaxFortLiftPixels;
        for (int d = maxLift; d >= 0; d--)
        {
            (int tx, int ty) = IsoProjection.TileAtPixel(px, py + d);
            if ((uint)tx < (uint)world.Size && (uint)ty < (uint)world.Size && StandLift(world, art, tx, ty) >= d)
            {
                x = tx;
                y = ty;
                return true;
            }
        }

        return false;
    }

    /// <summary>Pixels the top of a tile is drawn above its ground diamond: its height steps plus the fortification raise.</summary>
    public static float StandLift(GameWorld world, WorldArt art, int x, int y) =>
        (IsoProjection.HeightStep * EntityMotion.HeightAt(world, art, x, y)) + EntityMotion.SiegeRaise(world, x, y);

    /// <summary>
    /// The visible tree, rock, berry bush or closed chest or ruins (K1) whose sprite covers a viewport position, the one
    /// nearest to the camera (see <see cref="TryPickResource"/>). <paramref name="point"/> tells a chest or ruins from a
    /// resource node. Opened points never match (a click there walks to the tile); wave 4: a place of power not yet held does.
    /// </summary>
    public static bool TryPickTarget(WorldView view, Vector2 screen, out int x, out int y, out bool point)
    {
        point = false;
        GameWorld? world = view.Simulation?.World;
        Core.Content.LootBalanceDef? loot = view.Simulation?.Content.Loot;
        if (!TryPick(view, screen, (w, tx, ty) => IsResource(w, tx, ty) || (loot is not null && IsClosedPoint(w, loot, tx, ty)), out x, out y)
            || world is null || loot is null)
        {
            return false;
        }

        point = IsClosedPoint(world, loot, x, y);
        return true;
    }

    /// <summary>
    /// The visible tree, rock or berry bush whose sprite covers a viewport position (a tree rises above its tile, so a click on
    /// the crown lands on a ground tile further back; see <see cref="IsoProjection.PickObject"/>). Unexplored tiles never match.
    /// </summary>
    public static bool TryPickResource(WorldView view, Vector2 screen, out int x, out int y) => TryPick(view, screen, IsResource, out x, out y);

    // A gatherable node on an explored tile.
    private static bool IsResource(GameWorld world, int x, int y) =>
        world.Fog.GetState(x, y) != FogState.Unknown && world.Tiles.GetEffectiveResource(x, y) is ResourceKind.Tree or ResourceKind.Stone or ResourceKind.BerryBush;

    // A chest or ruins with a loot table on an explored tile that the hero has not opened yet; wave 4: or a place of power the
    // player does not hold (the hero walks up and fights its guard).
    private static bool IsClosedPoint(GameWorld world, Core.Content.LootBalanceDef loot, int x, int y) =>
        world.Fog.GetState(x, y) != FogState.Unknown && world.Pois.TryFind(x, y, out int index) && !world.Pois.IsOpened(index)
        && (loot.TableOf(WorldNames.ToName(world.Pois.Get(index).Kind)) is not null || (loot.Lairs is not null && world.Pois.Get(index).Kind == PoiKind.Lair));

    // The tile nearest to the camera whose object sprite covers the viewport position and that `hasObject` accepts.
    private static bool TryPick(WorldView view, Vector2 screen, Func<GameWorld, int, int, bool> hasObject, out int x, out int y)
    {
        x = 0;
        y = 0;
        GameWorld? world = view.Simulation?.World;
        WorldArt? art = view.Chunks.Art;
        if (world is null || art is null)
        {
            return false;
        }

        Vector2 point = view.Camera.ScreenToWorld(screen);
        TerrainMap terrain = world.Map.Terrain;
        bool found = IsoProjection.PickObject(
            (int)Mathf.Floor(point.X),
            (int)Mathf.Floor(point.Y),
            world.Size,
            (tx, ty) => art.VisualHeight(terrain.GetBiome(tx, ty), terrain.GetFeatures(tx, ty), terrain.GetHeight(tx, ty)),
            (tx, ty) => hasObject(world, tx, ty),
            out (int X, int Y) tile);
        if (found)
        {
            x = tile.X;
            y = tile.Y;
        }

        return found;
    }
}
