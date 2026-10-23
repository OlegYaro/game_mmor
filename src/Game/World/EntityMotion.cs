using Core.Geometry;
using Core.Siege;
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

    /// <summary>The sort bias of a creature fully on a raised tile.</summary>
    public const float SortBiasPixels = 9f;

    /// <summary>
    /// Pixels the fortifications lift a creature standing on the tile (ADR 0014, slice C4): <see cref="IsoProjection.HeightStep"/>
    /// times the raise of the tile (<see cref="SiegeHooks.RaiseAt"/>: 2 on a wall top or tower, 1 on stairs and a ladder foot),
    /// 0 outside the map.
    /// </summary>
    public static float SiegeRaise(GameWorld world, int x, int y) =>
        world.Map.Terrain.Contains(x, y) ? IsoProjection.HeightStep * SiegeHooks.RaiseAt(world, x, y) : 0f;

    /// <summary>
    /// Pixels a creature standing on a raised tile (<paramref name="raise"/> pixels of <see cref="SiegeRaise"/>) is sorted lower
    /// on screen than its ground point, so it is drawn in front of the wall sprite whose bottom corner is half a tile below the
    /// tile centre; its sprite is moved up by the same amount, so the picture does not change. Grows to the full bias over one
    /// height step.
    /// </summary>
    public static float SortBias(float raise) => Math.Clamp(raise / IsoProjection.HeightStep, 0f, 1f) * SortBiasPixels;

    /// <summary>
    /// How many pixels a creature on the tile is lifted above the ground plane: the tile's height steps plus the fortification
    /// raise (<see cref="SiegeRaise"/>), minus <see cref="WadeDepthPixels"/> on a river tile.
    /// </summary>
    public static float Lift(GameWorld world, WorldArt art, int x, int y)
    {
        float lift = (IsoProjection.HeightStep * HeightAt(world, art, x, y)) + SiegeRaise(world, x, y);
        TerrainMap terrain = world.Map.Terrain;
        return terrain.Contains(x, y) && terrain.IsRiver(x, y) ? lift - WadeDepthPixels : lift;
    }
}
