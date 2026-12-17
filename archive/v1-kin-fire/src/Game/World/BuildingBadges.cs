using Core.Jobs;

namespace Game.World;

/// <summary>
/// UX-07: the small sign over a building of the player that stands still for a reason the town can mend — nobody at work, no
/// input, a full storage, an empty vein. The reason is Core's (<see cref="BuildingStatuses.Of"/>); this only picks the icon of the
/// icon atlas. Godot-free for the tests.
/// </summary>
public static class BuildingBadges
{
    /// <summary>How often (in simulation ticks) the layer asks the buildings again: the status is no per-frame matter.</summary>
    public const int CheckTicks = 10;

    /// <summary>Prefix of an item's icon in the icon atlas (<c>item_stone</c>).</summary>
    public const string ItemIconPrefix = "item_";

    /// <summary>
    /// The state icon (<c>data/ui/icons.json</c> <c>states</c>) shown for <paramref name="status"/>, or null when the building needs
    /// no sign (it works, it is being built, its workers rest at a stock limit, or the inspector alone tells about it).
    /// </summary>
    public static string? StateOf(BuildingStatus status) => status.Kind switch
    {
        BuildingStatusKind.NoWorkers => "worker",
        BuildingStatusKind.WaitsForInput => "pause",
        BuildingStatusKind.StorageFull => "alert",
        BuildingStatusKind.VeinEmpty => "fall",
        _ => null,
    };

    /// <summary>
    /// The icon atlas id shown for <paramref name="status"/>: the missing input itself when the atlas has its picture
    /// (<paramref name="hasIcon"/>), else the state icon looked up by <paramref name="stateIcon"/>; null for no sign.
    /// </summary>
    public static string? IconOf(BuildingStatus status, Func<string, bool> hasIcon, Func<string, string?> stateIcon)
    {
        ArgumentNullException.ThrowIfNull(hasIcon);
        ArgumentNullException.ThrowIfNull(stateIcon);
        if (status.Kind == BuildingStatusKind.WaitsForInput && status.Item.Length > 0 && hasIcon(ItemIconPrefix + status.Item))
        {
            return ItemIconPrefix + status.Item;
        }

        return StateOf(status) is { } state ? stateIcon(state) : null;
    }
}
