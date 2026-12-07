namespace Game.World;

/// <summary>The look of the player's town (step 3a, VIS-11): the house and the tints of every building follow the era, not the prosperity.</summary>
public enum BuildingLook
{
    /// <summary>The camp and the village: timber and thatch.</summary>
    Village = 0,

    /// <summary>The town: a stone ground floor under tiles.</summary>
    Town = 1,

    /// <summary>The fortress: walls of stone under slate.</summary>
    Fortress = 2,
}

/// <summary>
/// Step 3a, wave 3а.4 (VIS-10, VIS-11): which look an era gives, which atlas frame a house takes in it, what <c>building.gdshader</c> does to
/// the material marks ArtGen put into the frames, and when a house changes its look in the wave that goes out from the town's centre when a new
/// era comes. Plain C# without Godot (the tests link it): only the look, Core does not know it and nothing is saved.
/// </summary>
public static class BuildingLooks
{
    /// <summary>The building that has a frame of its own per look.</summary>
    public const string HouseId = "house";

    /// <summary>Alpha (of 255) of the first material mark in the buildings atlas; timber, stone, roof, doors follow (ArtGen's <c>Canvas.MaterialMarkBase</c> + 1..4).</summary>
    public const int FirstMark = 247;

    /// <summary>Number of material marks.</summary>
    public const int MarkCount = 4;

    /// <summary>Seconds the recolouring wave takes to reach the farthest building of the town (the rest is in proportion to the distance).</summary>
    public const double WaveSeconds = 3.0;

    /// <summary>The look of the era <paramref name="eraId"/> (the camp and any unknown era look like the village).</summary>
    public static BuildingLook OfEra(string eraId) => eraId switch
    {
        "town" => BuildingLook.Town,
        "fortress" => BuildingLook.Fortress,
        _ => BuildingLook.Village,
    };

    /// <summary>Suffix of the finished house frame of a look: none for the village (the plain frame), <c>_town</c>, <c>_fortress</c>.</summary>
    public static string HouseSuffix(BuildingLook look) => look switch
    {
        BuildingLook.Town => "_town",
        BuildingLook.Fortress => "_fortress",
        _ => string.Empty,
    };

    /// <summary>Id of the finished frame of a house of <paramref name="level"/> in <paramref name="look"/>: <c>house_l2_s3_town</c>.</summary>
    public static string HouseFrameId(int level, BuildingLook look) => $"{HouseId}_l{level}_s3{HouseSuffix(look)}";

    /// <summary>
    /// The multipliers (thousandths of red, green, blue) <c>building.gdshader</c> puts on the material marks of a look, in the order of the marks:
    /// timber, stone, roof, doors and shutters. The village is as drawn; the town paints its shutters and doors blue-green; the fortress turns
    /// them crimson and cools the stone and the roofs.
    /// </summary>
    public static IReadOnlyList<(int R, int G, int B)> TintsOf(BuildingLook look) => look switch
    {
        BuildingLook.Town => [(1000, 1000, 1000), (1000, 1000, 1030), (1000, 1000, 1000), (850, 1000, 1350)],
        BuildingLook.Fortress => [(900, 900, 950), (920, 940, 1000), (950, 980, 1100), (1750, 620, 620)],
        _ => [(1000, 1000, 1000), (1000, 1000, 1000), (1000, 1000, 1000), (1000, 1000, 1000)],
    };

    /// <summary>Name of the shader uniform of material mark <paramref name="mark"/> (0 timber, 1 stone, 2 roof, 3 doors).</summary>
    public static string UniformOf(int mark) => mark switch
    {
        0 => "wood_tint",
        1 => "stone_tint",
        2 => "roof_tint",
        3 => "door_tint",
        _ => throw new ArgumentOutOfRangeException(nameof(mark)),
    };

    /// <summary>
    /// Seconds after the era came that a building <paramref name="distance"/> tiles from the town's centre changes its look, when the farthest
    /// one is <paramref name="farthest"/> tiles away: the wave goes out from the centre at an even pace and ends after <paramref name="seconds"/>.
    /// </summary>
    public static double DelayOf(int distance, int farthest, double seconds) =>
        seconds <= 0 || farthest <= 0 ? 0 : seconds * Math.Clamp(distance, 0, farthest) / farthest;
}
