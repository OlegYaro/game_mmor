namespace Core.Travel;

/// <summary>What a <see cref="TravelEvent"/> reports (M5 slice C5). Presentation only; append only.</summary>
public enum TravelEventKind : byte
{
    /// <summary>The party set out (<see cref="TravelEvent.Ticks"/>: travel time, <see cref="TravelEvent.Tile"/>: the target).</summary>
    Started = 0,

    /// <summary>The party arrived and stands at <see cref="TravelEvent.Tile"/>.</summary>
    Arrived = 1,

    /// <summary>
    /// A threat at home stopped the party on its way (<see cref="TravelEvent.Reason"/>: <c>alarm</c> or <c>raid</c>); it stands at
    /// <see cref="TravelEvent.Tile"/>.
    /// </summary>
    Interrupted = 2,

    /// <summary>The player called the travel off; the party stands at <see cref="TravelEvent.Tile"/>, where it had got to.</summary>
    Cancelled = 3,

    /// <summary>A travel command was refused: <see cref="TravelEvent.Reason"/> is the <see cref="TravelRefusal"/> name.</summary>
    Refused = 4,
}

/// <summary>Why a travel command was refused (M5 slice C5). Names in <see cref="TravelRefusals.Names"/>; append only.</summary>
public enum TravelRefusal : byte
{
    /// <summary>Not refused.</summary>
    None = 0,

    /// <summary>There is no hero on the map.</summary>
    NoHero = 1,

    /// <summary>The hero is down or in a shelter.</summary>
    HeroBusy = 2,

    /// <summary>The target is outside the map.</summary>
    OutsideMap = 3,

    /// <summary>The target is still unknown in the fog of war: unexplored land can only be reached on foot.</summary>
    Unexplored = 4,

    /// <summary>The target is nearer than the travel data's least distance: walk there.</summary>
    TooNear = 5,

    /// <summary>No tile the hero can reach lies near the target.</summary>
    Unreachable = 6,

    /// <summary>The alarm is on, or a raid on the settlement has been announced or is on the map.</summary>
    Threat = 7,

    /// <summary>The player's own raid is under way.</summary>
    OwnRaid = 8,

    /// <summary>A living hostile fighter is near the hero.</summary>
    InCombat = 9,

    /// <summary>The party is already travelling.</summary>
    AlreadyTravelling = 10,

    /// <summary>A companion is not a living resident of the player's, is the hero, is named twice or is busy (arriving, leaving, in an alarm).</summary>
    BadCompanion = 11,

    /// <summary>More companions than the travel data allows.</summary>
    TooManyCompanions = 12,

    /// <summary>A companion stands too far from the hero.</summary>
    CompanionTooFar = 13,

    /// <summary><c>travel_cancel</c> without a travelling party.</summary>
    NotTravelling = 14,
}

/// <summary>Event, log and translation names of <see cref="TravelRefusal"/>.</summary>
public static class TravelRefusals
{
    /// <summary>Names indexed by value.</summary>
    public static IReadOnlyList<string> Names { get; } =
        ["none", "no_hero", "hero_busy", "outside_map", "unexplored", "too_near", "unreachable", "threat", "own_raid", "in_combat", "already_travelling",
            "bad_companion", "too_many_companions", "companion_too_far", "not_travelling"];

    /// <summary>The name of <paramref name="refusal"/>.</summary>
    public static string NameOf(TravelRefusal refusal) => Names[(int)refusal];
}

/// <summary>
/// A travel event for the game's messages (M5 slice C5; <see cref="Sim.GameWorld.TravelEvents"/>). Presentation only: not saved,
/// not hashed, the latest 32 kept.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Reason">Why (a refusal name, what interrupted the travel), or empty.</param>
/// <param name="Tile">The target, or where the party stands now; -1 for a refusal.</param>
/// <param name="Ticks">Travel time of a start, or 0.</param>
public sealed record TravelEvent(long Sequence, long Tick, TravelEventKind Kind, string Reason, int Tile, long Ticks);
