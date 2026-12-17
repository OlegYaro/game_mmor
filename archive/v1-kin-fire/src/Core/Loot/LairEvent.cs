namespace Core.Loot;

/// <summary>What a <see cref="LairEvent"/> reports (wave 4, the places of power). Presentation only; append only.</summary>
public enum LairEventKind : byte
{
    /// <summary>The guard came onto the map (the player's fighters came near): <see cref="LairEvent.Amount"/> fighters.</summary>
    GuardSeen = 0,

    /// <summary>The player took the place (its guard fell) and found its cache.</summary>
    Taken = 1,

    // 2 to 8 were the freed captive, the daily income and the orcs' attacks on a held place (cut in step 2, wave 2.4a, CUT-25); free.
}

/// <summary>
/// An event of a place of power for the game's messages, letters and chronicle (wave 4; <see cref="Sim.GameWorld.LairEvents"/>).
/// Presentation only: not saved, not hashed, the latest 32 kept.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Point">Index of the point of interest (<see cref="PoiStates"/>).</param>
/// <param name="X">Column of the place.</param>
/// <param name="Y">Row of the place.</param>
/// <param name="Name">The kind id of the place (<c>old_mine</c> …).</param>
/// <param name="Amount">A count of the kind (see <see cref="LairEventKind"/>).</param>
public sealed record LairEvent(long Sequence, long Tick, LairEventKind Kind, int Point, int X, int Y, string Name, int Amount);
