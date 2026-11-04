namespace Core.Loot;

/// <summary>What a <see cref="LairEvent"/> reports (wave 4, the places of power). Presentation only; append only.</summary>
public enum LairEventKind : byte
{
    /// <summary>The guard came onto the map (the player's fighters came near): <see cref="LairEvent.Amount"/> fighters.</summary>
    GuardSeen = 0,

    /// <summary>The player took the place (its guard fell): <see cref="LairEvent.Amount"/> is its daily income.</summary>
    Taken = 1,

    /// <summary>A captive was freed and joins the settlement: <see cref="LairEvent.Name"/> is its profession.</summary>
    CaptiveFreed = 2,

    /// <summary>A freed captive found no free house and went to the people: <see cref="LairEvent.Name"/> is its profession.</summary>
    CaptiveLeft = 3,

    /// <summary>The morning income of all places held: <see cref="LairEvent.Amount"/> gold (one event a day, point −1).</summary>
    Income = 4,

    /// <summary>A herald warns of an attack on the place: <see cref="LairEvent.AtTick"/> is the attack, <see cref="LairEvent.Amount"/> its fighters.</summary>
    AttackWarned = 5,

    /// <summary>The orcs came for the place: <see cref="LairEvent.Amount"/> fighters.</summary>
    Attacked = 6,

    /// <summary>The band at the place was beaten.</summary>
    Defended = 7,

    /// <summary>The band held the place and went home with <see cref="LairEvent.Amount"/> gold from the treasury.</summary>
    Plundered = 8,
}

/// <summary>
/// An event of a place of power for the game's messages, letters and chronicle (wave 4; <see cref="Sim.GameWorld.LairEvents"/>).
/// Presentation only: not saved, not hashed, the latest 32 kept.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Point">Index of the point of interest (<see cref="PoiStates"/>), or −1 for the daily income.</param>
/// <param name="X">Column of the place, or −1.</param>
/// <param name="Y">Row of the place, or −1.</param>
/// <param name="Name">The kind id of the place (<c>old_mine</c> …) or, for a captive, its profession id.</param>
/// <param name="Amount">A count of the kind (see <see cref="LairEventKind"/>).</param>
/// <param name="AtTick">Tick of the attack a warning is about, or 0.</param>
public sealed record LairEvent(long Sequence, long Tick, LairEventKind Kind, int Point, int X, int Y, string Name, int Amount, long AtTick);
