namespace Core.Determinism;

/// <summary>
/// Subsystems that own an independent random stream (ADR 0005). The numeric values take part in seed
/// derivation and in saves: never renumber or reuse them, only append.
/// </summary>
public enum RngStreamId
{
    /// <summary>World generation.</summary>
    WorldGen = 0,

    /// <summary>Combat resolution (M4, ADR 0014 в): damage rolls and cover. Only the <c>combat</c> system draws from it.</summary>
    Combat = 1,

    /// <summary>Gathering, mining, harvesting.</summary>
    Gathering = 2,

    /// <summary>Colonist and creature AI.</summary>
    Ai = 3,

    /// <summary>
    /// Events: newcomers, later caravans (ADR 0005, renamed from "storyteller" on 15.10.2026; the save name stays
    /// <c>storyteller</c>). Faction decisions such as raids use <see cref="Factions"/>, so they do not depend on how
    /// many newcomers came.
    /// </summary>
    Events = 4,

    /// <summary>
    /// Faction behavior on the strategic layer (M4, ADR 0014 в): the anger cycle's threshold, the composition of a raid, the
    /// delay of a retaliation. Only the hourly and event parts of the <c>factions</c> system draw from it.
    /// </summary>
    Factions = 5,

    /// <summary>
    /// Loot of the points of interest the hero opens (chests, ruins; K1, format v9). Its own stream, so a chest opened
    /// earlier or later never shifts the newcomers or the gathering.
    /// </summary>
    Loot = 6,

    /// <summary>
    /// The tactics of a raid on the map (M4, ADR 0014 в, format v10): ties between ladder spots, the stack a raider takes
    /// when the full key gives no order. Only the <c>raid</c> system draws from it, so future creatures on <see cref="Ai"/>
    /// never shift the raids.
    /// </summary>
    Raid = 7,

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-10): which townsfolk's request opens next (<see cref="Economy.CityRequests"/>). Its own stream, so the
    /// requests never shift the newcomers, the raids or the loot.
    /// </summary>
    City = 8,
}
