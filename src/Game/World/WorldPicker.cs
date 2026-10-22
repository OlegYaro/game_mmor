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

    /// <summary>
    /// The visible tree, rock, berry bush or closed chest or ruins (K1) whose sprite covers a viewport position, the one
    /// nearest to the camera (see <see cref="TryPickResource"/>). <paramref name="point"/> tells a chest or ruins from a
    /// resource node. Opened points and lairs never match: a click there walks to the tile.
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

    // A chest or ruins with a loot table on an explored tile that the hero has not opened yet.
    private static bool IsClosedPoint(GameWorld world, Core.Content.LootBalanceDef loot, int x, int y) =>
        world.Fog.GetState(x, y) != FogState.Unknown && world.Pois.TryFind(x, y, out int index) && !world.Pois.IsOpened(index)
        && loot.TableOf(WorldNames.ToName(world.Pois.Get(index).Kind)) is not null;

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
