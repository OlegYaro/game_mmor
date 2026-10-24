namespace Game.Sim;

/// <summary>A category of markers on the big map that the player can switch off (icon and label together; FR-UI-01).</summary>
public enum MapLayer
{
    /// <summary>The player's own settlement.</summary>
    Start,

    /// <summary>Settlement sites of the human factions.</summary>
    HumanSites,

    /// <summary>Camps and settlement sites of the orcs.</summary>
    OrcSites,

    /// <summary>Monster lairs.</summary>
    Lairs,

    /// <summary>Ruins.</summary>
    Ruins,

    /// <summary>Chests.</summary>
    Chests,

    /// <summary>Announced raids and raiders.</summary>
    Raids,
}

/// <summary>Names of <see cref="MapLayer"/> values for the settings file.</summary>
public static class MapLayers
{
    /// <summary>Every layer, in the order of the filter panel.</summary>
    public static readonly MapLayer[] All = Enum.GetValues<MapLayer>();

    /// <summary>Stable lower-case name of a layer (settings key).</summary>
    public static string Name(MapLayer layer) => layer switch
    {
        MapLayer.Start => "start",
        MapLayer.HumanSites => "human_sites",
        MapLayer.OrcSites => "orc_sites",
        MapLayer.Lairs => "lairs",
        MapLayer.Ruins => "ruins",
        MapLayer.Chests => "chests",
        _ => "raids",
    };
}
