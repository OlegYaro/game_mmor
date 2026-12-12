using Core.Determinism;

namespace Core.Raids;

/// <summary>
/// What a clue of an investigation says (concept rework step 3b, A2-03; <see cref="SearchRules"/>). Append only: saves name it by
/// <see cref="InvestigationNames.Kinds"/>. The meaning of a clue's numbers <see cref="Clue.A"/>, <see cref="Clue.B"/>, <see cref="Clue.C"/> goes
/// with its kind.
/// </summary>
public enum ClueKind : byte
{
    /// <summary>
    /// The side the raid came from (the watchman, at the warning): a sector from the town's center along (<see cref="Clue.A"/>,
    /// <see cref="Clue.B"/>) whose half is the cosine <see cref="Clue.C"/> in thousandths.
    /// </summary>
    Direction = 0,

    /// <summary>Where the first marks of the raid's trail lead (the watchmen, when the raid ends): a sector like <see cref="Direction"/>.</summary>
    TrailDirection = 1,

    /// <summary>
    /// How far the camp is: the places whose distance from the town's center (whole tiles, Euclidean) lies within <see cref="Clue.B"/> thousandths
    /// of <see cref="Clue.A"/> tiles. Brought by a captive (wave 3б.6).
    /// </summary>
    Distance = 2,

    /// <summary>The ground of the camp (the mud on a trophy, wave 3б.6): the places of biome <see cref="Clue.A"/> (<see cref="WorldGen.Biome"/>).</summary>
    Biome = 3,

    /// <summary>
    /// The clan's brand (on the trophies of a broken raid, A2-15; the hunters' word or the scout who found the camp): the clan of camp
    /// <see cref="Clue.A"/>; when its camp is on the map only it is left, else the name is remembered.
    /// </summary>
    Brand = 4,

    /// <summary>Where a scout lost the trail: a sector like <see cref="Direction"/> along the way to the last mark he read.</summary>
    LostSector = 5,

    /// <summary>The fog over places opened and nothing stands there (an abandoned site): <see cref="Clue.A"/> places crossed out.</summary>
    SiteEmpty = 6,

    /// <summary>The fog over places opened and another clan's camp stands there: <see cref="Clue.A"/> places crossed out.</summary>
    SiteOther = 7,

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17): the map found in a stand plundered or burnt (brought as a trophy) leaves its camp's investigation at most
    /// <see cref="Content.SearchDef.AreaMax"/> places, the nearest to the camp: <see cref="Clue.A"/> places crossed out, <see cref="Clue.B"/> the stand.
    /// </summary>
    StandMap = 8,

    /// <summary>
    /// Step 3b, wave 3б.15 (A2-39): the camp's smoke over the fog, seen from a finished tower or the chief at tile <see cref="Clue.Origin"/>: a sector
    /// from there along (<see cref="Clue.A"/>, <see cref="Clue.B"/>) whose half is the cosine <see cref="Clue.C"/> in thousandths (not from the town's
    /// center like the other sectors).
    /// </summary>
    Bearing = 9,
}

/// <summary>Who brought a clue (step 3b, A2-03). Append only: saves name it by <see cref="InvestigationNames.Sources"/>.</summary>
public enum ClueFrom : byte
{
    /// <summary>The town's watchmen.</summary>
    Watchman = 0,

    /// <summary>A scout (on the trail or a look at a camp), or anybody who opened the fog over a place.</summary>
    Scout = 1,

    /// <summary>The trophies of a broken raid.</summary>
    Trophy = 2,

    /// <summary>A captive (wave 3б.6).</summary>
    Captive = 3,

    /// <summary>The hunters who bring word of the camp at last (the guarantee, decision Р5).</summary>
    Hunters = 4,

    /// <summary>The chief, who saw a camp's smoke on his way (step 3b, wave 3б.15, A2-39).</summary>
    Chief = 5,
}

/// <summary>Save names of the investigations (snake_case, indexed by value, append only).</summary>
public static class InvestigationNames
{
    /// <summary>Names of <see cref="ClueKind"/>.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["direction", "trail_direction", "distance", "biome", "brand", "lost_sector", "site_empty", "site_other", "stand_map", "bearing"];

    /// <summary>Names of <see cref="ClueFrom"/>.</summary>
    public static IReadOnlyList<string> Sources { get; } = ["watchman", "scout", "trophy", "captive", "hunters", "chief"];
}

/// <summary>A clue of an investigation (step 3b, A2-03): what it says, who brought it, when, and the places it crossed out then.</summary>
/// <param name="Kind">What it says.</param>
/// <param name="From">Who brought it.</param>
/// <param name="Tick">The tick it came.</param>
/// <param name="A">The first number of the kind (see <see cref="ClueKind"/>).</param>
/// <param name="B">The second number of the kind.</param>
/// <param name="C">The third number of the kind.</param>
/// <param name="Excluded">
/// The places it crossed out, as bits over the investigation's <see cref="Investigation.Candidates"/> (bit i: candidate i): only those still left
/// when it came.
/// </param>
/// <param name="Origin">
/// Step 3b, wave 3б.15 (A2-39): the tile (<c>y × size + x</c>) a <see cref="ClueKind.Bearing"/> was taken from; <see cref="NoOrigin"/> for every
/// other kind.
/// </param>
public sealed record Clue(ClueKind Kind, ClueFrom From, long Tick, int A, int B, int C, ulong Excluded, int Origin = Clue.NoOrigin) : IStateHashable
{
    /// <summary>The origin of a clue that is no bearing.</summary>
    public const int NoOrigin = -1;

    /// <summary>
    /// Writes every field in declaration order, the kind and the source as one byte each; the origin only for a bearing (the clues of the kinds
    /// before wave 3б.15 hash as they did).
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)Kind);
        writer.WriteByte((byte)From);
        writer.WriteInt64(Tick);
        writer.WriteInt32(A);
        writer.WriteInt32(B);
        writer.WriteInt32(C);
        writer.WriteUInt64(Excluded);
        if (Kind == ClueKind.Bearing)
        {
            writer.WriteInt32(Origin);
        }
    }
}

/// <summary>
/// The investigation of one raid on the player (concept rework step 3b, A2-03; <see cref="SearchRules"/>, <see cref="Investigations"/>): the
/// places its camp may stand at, the clues that crossed some out, and how much the player knows.
/// </summary>
/// <param name="Id">The investigation's number (from 1, in the order opened).</param>
/// <param name="Source">The camp the raid came from: the answer, never shown to the player before it is found.</param>
/// <param name="Faction">The raid's faction.</param>
/// <param name="Party">The raid's party number.</param>
/// <param name="OpenedTick">The tick of the raid's warning.</param>
/// <param name="Candidates">
/// The keys of the places when it opened (<see cref="SearchRules.KeyOfSite"/>, <see cref="SearchRules.KeyOfSettlement"/>), in strict order: the
/// generator's sites of the race by index, then the camps of the faction standing off them by number; at most
/// <see cref="Investigations.MostCandidates"/>.
/// </param>
/// <param name="Alive">The places still left, as bits over <paramref name="Candidates"/>.</param>
/// <param name="Clues">The clues, in the order they came.</param>
/// <param name="Level">
/// What the player knows (<see cref="SearchRules.LevelOf"/>): 0 nothing, 1 the side, 2 the area (at most <see cref="Content.SearchDef.AreaMax"/>
/// places left), 3 the camp is found, 4 it is scouted (the player has intel of it).
/// </param>
/// <param name="ClosedTick">The tick it was closed (the camp found, or the camp gone); <see cref="Factions.FactionTable.Never"/> while open.</param>
public sealed record Investigation(int Id, int Source, byte Faction, int Party, long OpenedTick, IReadOnlyList<int> Candidates, ulong Alive,
    IReadOnlyList<Clue> Clues, byte Level, long ClosedTick) : IStateHashable
{
    /// <summary>Level: nothing is known.</summary>
    public const byte Nothing = 0;

    /// <summary>Level: the side the raid came from is known.</summary>
    public const byte Side = 1;

    /// <summary>Level: few places are left.</summary>
    public const byte Area = 2;

    /// <summary>Level: the camp is found (its center is explored).</summary>
    public const byte Found = 3;

    /// <summary>Level: the camp is scouted (the player has intel of it).</summary>
    public const byte Scouted = 4;

    /// <summary>True while it gathers clues.</summary>
    public bool IsOpen => ClosedTick == Factions.FactionTable.Never;

    /// <summary>The places still left.</summary>
    public int AliveCount => System.Numerics.BitOperations.PopCount(Alive);

    /// <summary>True while candidate <paramref name="index"/> is left.</summary>
    public bool IsAlive(int index) => index >= 0 && index < Candidates.Count && (Alive & (1UL << index)) != 0;

    /// <summary>The clue that crossed out candidate <paramref name="index"/>, or null while it is left.</summary>
    public Clue? ExcludedBy(int index)
    {
        if (index < 0 || index >= Candidates.Count)
        {
            return null;
        }

        ulong bit = 1UL << index;
        foreach (Clue clue in Clues)
        {
            if ((clue.Excluded & bit) != 0)
            {
                return clue;
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the fields in declaration order (the candidates with their count first), then <see cref="Investigations.CluesMarker"/> and the clues
    /// with their count first, then the level and the tick it closed.
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteInt32(Source);
        writer.WriteByte(Faction);
        writer.WriteInt32(Party);
        writer.WriteInt64(OpenedTick);
        writer.WriteInt32(Candidates.Count);
        foreach (int key in Candidates)
        {
            writer.WriteInt32(key);
        }

        writer.WriteUInt64(Alive);
        writer.WriteInt32(Investigations.CluesMarker);
        writer.WriteInt32(Clues.Count);
        foreach (Clue clue in Clues)
        {
            clue.WriteState(writer);
        }

        writer.WriteByte(Level);
        writer.WriteInt64(ClosedTick);
    }

    /// <inheritdoc />
    public bool Equals(Investigation? other) =>
        other is not null && Id == other.Id && Source == other.Source && Faction == other.Faction && Party == other.Party && OpenedTick == other.OpenedTick
        && Candidates.SequenceEqual(other.Candidates) && Alive == other.Alive && Clues.SequenceEqual(other.Clues) && Level == other.Level
        && ClosedTick == other.ClosedTick;

    /// <inheritdoc />
    public override int GetHashCode() => (((Id * 31) + Source) * 31) + Clues.Count;
}
