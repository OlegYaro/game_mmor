using Core.Buildings;
using Core.Entities;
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

    /// <summary>
    /// The ground point of a place given in tile units (between tile centres: whole numbers are tile centres), at the height of the tile it
    /// lies on; <paramref name="art"/> null reads as flat ground.
    /// </summary>
    public static Vector2 PointOfTileUnits(GameWorld world, WorldArt? art, float x, float y)
    {
        int tx = Math.Clamp((int)MathF.Round(x), 0, world.Size - 1);
        int ty = Math.Clamp((int)MathF.Round(y), 0, world.Size - 1);
        int height = art is not null ? HeightAt(world, art, tx, ty) : 0;
        (int px, int py) = IsoProjection.TileCenter(tx, ty, height);
        return new Vector2(px + (IsoProjection.HalfWidth * ((x - tx) - (y - ty))), py + (IsoProjection.HalfHeight * ((x - tx) + (y - ty))));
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
    /// The sort bias of a creature on a tower deck: in front of the tower body (sorted <see cref="BuildingLayer.SortLift"/> above
    /// its bottom corner) from any of its four tiles, behind its front parapet (<see cref="BuildingLayer.TowerFrontSortOffset"/>).
    /// </summary>
    public const float TowerSortBiasPixels = 17f;

    /// <summary>Id of the tower building whose finished frames carry the deck height (<see cref="DeckAnchor"/>).</summary>
    public const string TowerBuildingId = "tower";

    /// <summary>Anchor of a finished tower frame whose y is minus the deck height (ArtGen <c>BuildingArt.DeckAnchor</c>).</summary>
    public const string DeckAnchor = "deck";

    /// <summary>
    /// Pixels the fortifications lift a creature standing on the tile (ADR 0014, slice C4): on a tower the height of its deck
    /// from the art (ADR 0010, «Стены, ворота, башня»: the soldiers stand on top of it, not half way up its side), elsewhere
    /// <see cref="IsoProjection.HeightStep"/> times the raise of the tile (<see cref="SiegeHooks.RaiseAt"/>: 2 on a wall top,
    /// 1 on stairs and a ladder foot); 0 outside the map.
    /// </summary>
    public static float SiegeRaise(GameWorld world, int x, int y)
    {
        if (!world.Map.Terrain.Contains(x, y))
        {
            return 0f;
        }

        WallTile tile = world.Walls.Layer.At((y * world.Size) + x);
        return tile.Kind == WallTileKind.Tower && TowerDeck(world, tile.Owner) is float deck ? deck : IsoProjection.HeightStep * tile.Raise;
    }

    /// <summary>The deck height in pixels of the tower <paramref name="tower"/> (the anchor of its finished frame), or null without one.</summary>
    public static float? TowerDeck(GameWorld world, EntityId tower)
    {
        if (!world.Buildings.TryGet(tower, out Building building) || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return null;
        }

        int level = building.State == BuildingState.Upgrading ? Math.Max(1, building.Level - 1) : building.Level;
        for (int l = level; l >= 1; l--)
        {
            if (art.Table.TryGetBuildingFrame(TowerBuildingId, l, BuildingLayer.FinishedStage, out AtlasCell cell) && cell.AnchorOf(DeckAnchor) is { } anchor)
            {
                return -anchor.Y;
            }
        }

        return null;
    }

    /// <summary>
    /// Pixels a creature standing on a raised tile (<paramref name="raise"/> pixels of <see cref="SiegeRaise"/>) is sorted lower
    /// on screen than its ground point, so it is drawn in front of the wall sprite whose bottom corner is half a tile below the
    /// tile centre; its sprite is moved up by the same amount, so the picture does not change. Grows to the full bias over one
    /// height step, then from a wall top (two steps) to a tower deck (four) up to <see cref="TowerSortBiasPixels"/>.
    /// </summary>
    public static float SortBias(float raise)
    {
        float wallTop = 2 * IsoProjection.HeightStep;
        return raise <= wallTop
            ? Math.Clamp(raise / IsoProjection.HeightStep, 0f, 1f) * SortBiasPixels
            : SortBiasPixels + (Math.Min(1f, (raise - wallTop) / wallTop) * (TowerSortBiasPixels - SortBiasPixels));
    }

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
