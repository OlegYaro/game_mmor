namespace Core.Raids;

/// <summary>
/// One of the eight directions from the settlement center (raid warnings show where a raid comes from, e1). North is
/// towards row 0 of the map, east towards the last column. Append only.
/// </summary>
public enum CompassDirection : byte
{
    /// <summary>Towards row 0.</summary>
    North = 0,

    /// <summary>North-east.</summary>
    NorthEast = 1,

    /// <summary>Towards the last column.</summary>
    East = 2,

    /// <summary>South-east.</summary>
    SouthEast = 3,

    /// <summary>Towards the last row.</summary>
    South = 4,

    /// <summary>South-west.</summary>
    SouthWest = 5,

    /// <summary>Towards column 0.</summary>
    West = 6,

    /// <summary>North-west.</summary>
    NorthWest = 7,
}
