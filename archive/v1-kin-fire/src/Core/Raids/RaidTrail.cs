using Core.Determinism;

namespace Core.Raids;

/// <summary>What a mark of a raid's trail shows (concept rework step 3b, A2-01). Append only: saves name it by <see cref="RaidTrailNames.MarkKinds"/>.</summary>
public enum TrailMarkKind : byte
{
    /// <summary>Prints of feet on the way.</summary>
    Path = 0,

    /// <summary>A halt: where the raiders rested (a trodden ring, ashes).</summary>
    Halt = 1,

    /// <summary>Heavy packs: the raiders carried loot off.</summary>
    Pack = 2,

    /// <summary>Blood: the player broke the raid and its wounded fled.</summary>
    Blood = 3,

    /// <summary>Step 3b, wave 3б.11 (A2-19): rags of clothes — the raid carried a resident off this way.</summary>
    Cloth = 4,
}

/// <summary>Which way a trail was walked (step 3b, A2-01). Append only: saves name it by <see cref="RaidTrailNames.Legs"/>.</summary>
public enum TrailLeg : byte
{
    /// <summary>The way there: laid when the raid is decided, from its camp to its entry tile.</summary>
    Approach = 0,

    /// <summary>The way back: laid when the survivors walk home, stronger.</summary>
    Retreat = 1,

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-21): the way home of a captive set free with a scout behind it, from the town's center to its camp — or, when it
    /// noticed the scout, to the place it led him astray to. Never the last raid's trail.
    /// </summary>
    Released = 2,
}

/// <summary>Save names of the trails (snake_case, indexed by value, append only).</summary>
public static class RaidTrailNames
{
    /// <summary>Names of <see cref="TrailMarkKind"/>.</summary>
    public static IReadOnlyList<string> MarkKinds { get; } = ["path", "halt", "pack", "blood", "cloth"];

    /// <summary>Names of <see cref="TrailLeg"/>.</summary>
    public static IReadOnlyList<string> Legs { get; } = ["approach", "retreat", "released"];

    /// <summary>The index of <paramref name="name"/> in <paramref name="names"/>, or -1.</summary>
    internal static int IndexOf(IReadOnlyList<string> names, string? name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>A mark of a raid's trail on the world map (step 3b, A2-01).</summary>
/// <param name="Tile">The tile (index on the map).</param>
/// <param name="Kind">What it shows.</param>
/// <param name="Strength">Its strength when laid, in thousandths of a sure read (it cools when read, <see cref="TrailRules.StrengthAt"/>).</param>
public readonly record struct TrailMark(int Tile, TrailMarkKind Kind, int Strength) : IStateHashable
{
    /// <summary>Writes the tile, the kind as one byte and the strength.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Tile);
        writer.WriteByte((byte)Kind);
        writer.WriteInt32(Strength);
    }
}

/// <summary>
/// Step 3b, wave 3б.14 (A2-07; <see cref="TrackFork"/>): the fork of a way back — at mark <paramref name="At"/> of its trail some of the survivors split
/// off and walked to another place (an abandoned site, or from a stand its camp). Its marks run from the fork (index 0, the tile of the trail's mark
/// <paramref name="At"/>) to that place (the last).
/// </summary>
/// <param name="At">The mark of the trail where it forks (neither its first nor its last).</param>
/// <param name="Marks">The marks of the side way, from the fork.</param>
/// <param name="FurthestRead">The furthest mark a scout has read on the side way (its last: somebody walked it to its end and knows it leads astray).</param>
/// <param name="Walkers">How many walked the side way.</param>
/// <param name="MainWalkers">How many walked on along the trail past the fork.</param>
/// <param name="Letters">Letters the scouts sent about this fork so far (at most <see cref="Content.TrailForkDef.MaxLetters"/>).</param>
public sealed record TrailFork(int At, IReadOnlyList<TrailMark> Marks, int FurthestRead, int Walkers, int MainWalkers, int Letters) : IStateHashable
{
    /// <summary>Marks a fork in the hash of its trail (only a trail that forks writes it, so the others hash as before).</summary>
    public const int HashMarker = -301;

    /// <summary>The index of the side way's last mark (the place it leads to).</summary>
    public int LastMark => Marks.Count - 1;

    /// <summary>True once somebody walked the side way to its end: the scouts know it leads astray.</summary>
    public bool KnownAstray => FurthestRead >= LastMark;

    /// <summary>Writes every field in declaration order, the marks with their count first.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(At);
        writer.WriteInt32(Marks.Count);
        foreach (TrailMark mark in Marks)
        {
            mark.WriteState(writer);
        }

        writer.WriteInt32(FurthestRead);
        writer.WriteInt32(Walkers);
        writer.WriteInt32(MainWalkers);
        writer.WriteInt32(Letters);
    }

    /// <inheritdoc />
    public bool Equals(TrailFork? other) =>
        other is not null && At == other.At && Marks.SequenceEqual(other.Marks) && FurthestRead == other.FurthestRead && Walkers == other.Walkers
        && MainWalkers == other.MainWalkers && Letters == other.Letters;

    /// <inheritdoc />
    public override int GetHashCode() => (((At * 31) + Marks.Count) * 31) + Walkers;
}

/// <summary>
/// The trail of one way of a raid on the world map (concept rework step 3b, A2-01; <see cref="TrailRules"/>, <see cref="RaidTrails"/>): its
/// marks run from the town's end (the raid's entry tile) to the camp's end (the camp's center), whichever way the raiders walked, so the
/// scout reads them from index 0 on and the last mark lies at the camp.
/// </summary>
/// <param name="Id">The trail's number (from 1, in the order laid).</param>
/// <param name="Source">The camp the raid came from.</param>
/// <param name="Faction">The raid's faction.</param>
/// <param name="Party">The raid's party number.</param>
/// <param name="Leg">The way there or back.</param>
/// <param name="LaidTick">The tick it was laid: it cools from then on.</param>
/// <param name="Marks">The marks, from the town's end to the camp's.</param>
/// <param name="FurthestRead">The furthest mark a scout has read on it (0: only its start, which the scout knows); a new trip starts there.</param>
/// <param name="TownTiles">
/// Step 3b (A2-12): the town stretch of a way back — tiles inside the territory the retreating raiders walked over and tiles where a carrier fell
/// with his loot, in the order written, at most <see cref="Content.RaidTrailDef.TownMaxTiles"/>; null reads as none. A way back is begun with this
/// stretch alone when the raid turns to retreat (<see cref="TrailRules.BeginRetreat"/>) and gets its marks when its survivors walk home.
/// </param>
/// <param name="Fork">Step 3b, wave 3б.14 (A2-07): the fork of a way back (<see cref="TrailFork"/>), or null when it does not fork.</param>
public sealed record RaidTrail(int Id, int Source, byte Faction, int Party, TrailLeg Leg, long LaidTick, IReadOnlyList<TrailMark> Marks, int FurthestRead,
    IReadOnlyList<int>? TownTiles = null, TrailFork? Fork = null)
    : IStateHashable
{
    /// <summary>The index of the last mark (the one at the camp).</summary>
    public int LastMark => Marks.Count - 1;

    /// <summary>The town stretch, never null.</summary>
    public IReadOnlyList<int> TownTileList => TownTiles ?? [];

    /// <summary>
    /// Writes every field in declaration order, the leg as one byte, the marks and the town tiles each with their count first; a fork only when there is
    /// one, behind <see cref="TrailFork.HashMarker"/>.
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteInt32(Source);
        writer.WriteByte(Faction);
        writer.WriteInt32(Party);
        writer.WriteByte((byte)Leg);
        writer.WriteInt64(LaidTick);
        writer.WriteInt32(Marks.Count);
        foreach (TrailMark mark in Marks)
        {
            mark.WriteState(writer);
        }

        writer.WriteInt32(FurthestRead);
        writer.WriteInt32(TownTileList.Count);
        foreach (int tile in TownTileList)
        {
            writer.WriteInt32(tile);
        }

        if (Fork is not null)
        {
            writer.WriteInt32(TrailFork.HashMarker);
            Fork.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(RaidTrail? other) =>
        other is not null && Id == other.Id && Source == other.Source && Faction == other.Faction && Party == other.Party && Leg == other.Leg
        && LaidTick == other.LaidTick && Marks.SequenceEqual(other.Marks) && FurthestRead == other.FurthestRead
        && TownTileList.SequenceEqual(other.TownTileList) && Equals(Fork, other.Fork);

    /// <inheritdoc />
    public override int GetHashCode() => (((((Id * 31) + Source) * 31) + Party) * 31) + Marks.Count;
}
