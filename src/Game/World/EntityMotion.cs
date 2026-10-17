using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>
/// Placement helpers shared by the creature layers (<see cref="EntityLayer"/>, <see cref="ResidentLayer"/>): where a Core
/// <see cref="Core.Entities.Position"/> is on the ground plane and how high its tile lifts it (the frames come from
/// <see cref="CellAnimation"/>). Pure functions over Core state; nothing is cached here.
/// </summary>
public static class EntityMotion
{
    /// <summary>Distance in pixels beyond which a creature jumped (teleport, first sample) and is shown there at once.</summary>
    public const float SnapDistancePixels = 3f * IsoProjection.TileWidth;

    /// <summary>Fallback length of a Core tick in seconds when the host gives none.</summary>
    public const double FallbackTickSeconds = 0.1;

    /// <summary>World point of the feet on the ground plane (without the height lift) for a Core position.</summary>
    public static Vector2 GroundPoint(Core.Entities.Position position)
    {
        (long px, long py) = IsoProjection.PixelOfPosition(position);
        return new Vector2((float)px / Core.Entities.Position.UnitsPerTile, (float)py / Core.Entities.Position.UnitsPerTile);
    }

    /// <summary>Visual height of tile (<paramref name="x"/>, <paramref name="y"/>) in height steps (0 outside the map).</summary>
    public static int HeightAt(GameWorld world, WorldArt art, int x, int y)
    {
        TerrainMap terrain = world.Map.Terrain;
        return terrain.Contains(x, y) ? art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y)) : 0;
    }

    /// <summary>Pixels a creature on a river tile sinks below the land surface, so it reads as wading in the water.</summary>
    public const float WadeDepthPixels = 3f;

    /// <summary>
    /// How many pixels a creature on the tile is lifted above the ground plane: the tile's height steps, minus
    /// <see cref="WadeDepthPixels"/> on a river tile.
    /// </summary>
    public static float Lift(GameWorld world, WorldArt art, int x, int y)
    {
        float lift = IsoProjection.HeightStep * HeightAt(world, art, x, y);
        TerrainMap terrain = world.Map.Terrain;
        return terrain.Contains(x, y) && terrain.IsRiver(x, y) ? lift - WadeDepthPixels : lift;
    }
}
