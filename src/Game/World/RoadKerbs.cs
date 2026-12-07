using Core.Tiles;

namespace Game.World;

/// <summary>How a road tile runs (step 3a): straight along one axis, or neither (a crossing, a bend, an end, a lone tile).</summary>
public enum RoadRun
{
    /// <summary>Not straight.</summary>
    None = 0,

    /// <summary>Along the map's x axis: a road on the left or the right, none above or below.</summary>
    AlongX = 1,

    /// <summary>Along the map's y axis: a road above or below, none on the left or the right.</summary>
    AlongY = 2,
}

/// <summary>
/// Step 3a (A1-18, «город с улицами»): where a road gets its kerb — the dark line along the edge of a street that makes it read on any
/// ground (grass, stone, steppe, the winter's pale light). Plain C# without Godot (the tests link it): only the look, Core does not know it.
/// </summary>
public static class RoadKerbs
{
    /// <summary>
    /// The kerb mask of a road tile of class <paramref name="own"/>, from its four edge neighbours' classes in the order of the edge
    /// overlays (x−1, y−1, x+1, y+1 → bits 1, 2, 4, 8): a bit for each side whose neighbour is a lesser road or none, so a street has an
    /// outline and the tiles inside it join without a line, and a paved square inside a dirt road shows where it ends. Only a road the
    /// player built (<paramref name="built"/>) or a road of class <see cref="RoadClass.Road"/> and up has kerbs: a trail trodden by walking
    /// stays a ragged path.
    /// </summary>
    public static int MaskOf(RoadClass own, bool built, RoadClass left, RoadClass up, RoadClass right, RoadClass down)
    {
        if (own == RoadClass.None || (!built && own < RoadClass.Road))
        {
            return 0;
        }

        return (left < own ? 1 : 0) | (up < own ? 2 : 0) | (right < own ? 4 : 0) | (down < own ? 8 : 0);
    }

    /// <summary>
    /// How a road tile runs from its four edge neighbours' classes (x−1, y−1, x+1, y+1): along x when a road of any class adjoins it on the
    /// left or the right and none above or below, along y the other way round, otherwise not straight. A straight packed road shows its wheel
    /// ruts along the street (<c>WorldArt.RoadTile</c>); a crossing stays plain.
    /// </summary>
    public static RoadRun RunOf(RoadClass left, RoadClass up, RoadClass right, RoadClass down)
    {
        bool alongX = left != RoadClass.None || right != RoadClass.None;
        bool alongY = up != RoadClass.None || down != RoadClass.None;
        return alongX == alongY ? RoadRun.None : alongX ? RoadRun.AlongX : RoadRun.AlongY;
    }
}
