using System.Text.Json.Serialization;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Residents;

namespace Core.Army;

/// <summary>Where a wounded fighter lies (concept rework step 4, wave 4.17, A3-29, <see cref="WoundedRules"/>). Saved by name; append only.</summary>
public enum WoundedPlace : byte
{
    /// <summary>In the wagon train of the player's campaign out (<see cref="WoundedRecord.Party"/>), carried home.</summary>
    Wagon = 0,

    /// <summary>In a bed of an infirmary (<see cref="WoundedRecord.Bed"/>).</summary>
    Infirmary = 1,

    /// <summary>At home (its house, its barracks, by the fire): no bed was free.</summary>
    Home = 2,
}

/// <summary>
/// A fighter of the player carried off the field wounded (concept rework step 4, wave 4.17, A3-29, <see cref="WoundedRules"/>): its entity left
/// like a fallen one, the record keeps what it was so that it rises again as the same person — its name, trade, skills, house, barracks and
/// whether it served in the levy. It neither fights nor works, eats nor pays.
/// </summary>
/// <param name="Name">Index of its first name (<see cref="Resident.Name"/>).</param>
/// <param name="Profession">Its profession.</param>
/// <param name="Skills">Its skills.</param>
/// <param name="Home">Its house, kept for it (<see cref="Housing"/> counts it); <see cref="EntityId.None"/> when it had none.</param>
/// <param name="Barracks">Its barracks, which keeps its place (<see cref="Resident.HomeBarracks"/>); <see cref="EntityId.None"/> for none.</param>
/// <param name="FormerProfession">The trade it had before the garrison (<see cref="Resident.FormerProfession"/>).</param>
/// <param name="TrainCycles">Its days as an apprentice (<see cref="Resident.TrainCycles"/>).</param>
/// <param name="Serviceman">True for a serviceman of the levy (<see cref="LevyState"/>): no resident of the town.</param>
/// <param name="Place">Where it lies.</param>
/// <param name="Party">The campaign whose wagons carry it (<see cref="WoundedPlace.Wagon"/>); -1 otherwise.</param>
/// <param name="Bed">The infirmary it lies in (<see cref="WoundedPlace.Infirmary"/>); <see cref="EntityId.None"/> otherwise.</param>
/// <param name="Days">Days of care in a bed or a wagon it needs (rolled when it fell).</param>
/// <param name="Care">Care it had, in thousandths of an hour (an hour in a bed with a healer at work counts more).</param>
/// <param name="DiesAtHome">True when it dies of its wounds should it lie them out at home (rolled when it fell).</param>
/// <param name="Tick">Tick it fell.</param>
public readonly record struct WoundedRecord(int Name, DefId Profession, SkillSet Skills, EntityId Home, EntityId Barracks, DefId FormerProfession, int TrainCycles,
    bool Serviceman, WoundedPlace Place, int Party, EntityId Bed, int Days, int Care, bool DiesAtHome, long Tick) : IStateHashable
{
    /// <summary>Writes every field in declaration order (the place as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Name);
        writer.WriteInt32(Profession.Value);
        Skills.WriteState(writer);
        Home.WriteState(writer);
        Barracks.WriteState(writer);
        writer.WriteInt32(FormerProfession.Value);
        writer.WriteInt32(TrainCycles);
        writer.WriteBool(Serviceman);
        writer.WriteByte((byte)Place);
        writer.WriteInt32(Party);
        Bed.WriteState(writer);
        writer.WriteInt32(Days);
        writer.WriteInt32(Care);
        writer.WriteBool(DiesAtHome);
        writer.WriteInt64(Tick);
    }
}

/// <summary>The save line of a wounded fighter (<see cref="WoundedRecord"/>): ids by name, entities as (index, generation) pairs, none left out.</summary>
/// <param name="Name">Index of its first name.</param>
/// <param name="Profession">Id of its profession.</param>
/// <param name="Skills">Its packed skills.</param>
/// <param name="Home">Its house, or null for none.</param>
/// <param name="Barracks">Its barracks, or null for none.</param>
/// <param name="FormerProfession">Id of its former trade, or null for none.</param>
/// <param name="TrainCycles">Its days as an apprentice.</param>
/// <param name="Serviceman">True for a serviceman of the levy.</param>
/// <param name="Place">Where it lies: <c>wagon</c>, <c>infirmary</c> or <c>home</c>.</param>
/// <param name="Party">The campaign that carries it, or -1.</param>
/// <param name="Bed">The infirmary it lies in, or null.</param>
/// <param name="Days">Days of care it needs.</param>
/// <param name="Care">Care it had, in thousandths of an hour.</param>
/// <param name="DiesAtHome">True when it dies of its wounds at home.</param>
/// <param name="Tick">Tick it fell.</param>
public sealed record WoundedDto(
    int Name,
    string Profession,
    ulong Skills,
    int TrainCycles,
    bool Serviceman,
    string Place,
    int Party,
    int Days,
    int Care,
    bool DiesAtHome,
    long Tick,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Home = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Barracks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FormerProfession = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Bed = null);

/// <summary>
/// The wounded of the player (concept rework step 4, wave 4.17, A3-29, <see cref="WoundedRules"/>) in the order they fell. Part of the residents'
/// hash after the levy, only while there is any (hash marker <see cref="HashMarker"/>); saved as its own tail block of format v105, only while
/// there is any (<see cref="Write"/>, <see cref="Read"/>).
/// </summary>
public sealed class WoundedState
{
    /// <summary>Marks the block in the residents' hash.</summary>
    public const int HashMarker = -506;

    /// <summary>Save names of <see cref="WoundedPlace"/>, by value.</summary>
    public static IReadOnlyList<string> PlaceNames { get; } = ["wagon", "infirmary", "home"];

    private readonly List<WoundedRecord> _records = [];

    /// <summary>The wounded, in the order they fell.</summary>
    public IReadOnlyList<WoundedRecord> Records => _records;

    /// <summary>Number of the wounded.</summary>
    public int Count => _records.Count;

    /// <summary>The wounded who rose again so far (the bots' journal; not saved, not hashed).</summary>
    public int Risen { get; internal set; }

    /// <summary>The wounded who died of their wounds so far (the bots' journal; not saved, not hashed).</summary>
    public int Died { get; internal set; }

    /// <summary>The fighters carried off wounded so far (the bots' journal; not saved, not hashed).</summary>
    public int Carried { get; internal set; }

    /// <summary>The wounded whose house is <paramref name="house"/> (they keep their place in it).</summary>
    public int CountHome(EntityId house)
    {
        int count = 0;
        foreach (WoundedRecord record in _records)
        {
            count += record.Home == house ? 1 : 0;
        }

        return count;
    }

    /// <summary>The wounded whose barracks is <paramref name="barracks"/> (it keeps their places).</summary>
    public int CountBarracks(EntityId barracks)
    {
        int count = 0;
        foreach (WoundedRecord record in _records)
        {
            count += record.Barracks == barracks ? 1 : 0;
        }

        return count;
    }

    /// <summary>The wounded in the beds of <paramref name="infirmary"/>.</summary>
    public int CountBeds(EntityId infirmary)
    {
        int count = 0;
        foreach (WoundedRecord record in _records)
        {
            count += record.Place == WoundedPlace.Infirmary && record.Bed == infirmary ? 1 : 0;
        }

        return count;
    }

    /// <summary>The wounded the wagons of campaign <paramref name="party"/> carry.</summary>
    public int CountWagon(int party)
    {
        int count = 0;
        foreach (WoundedRecord record in _records)
        {
            count += record.Place == WoundedPlace.Wagon && record.Party == party ? 1 : 0;
        }

        return count;
    }

    /// <summary>The wounded lying at <paramref name="place"/>.</summary>
    public int CountAt(WoundedPlace place)
    {
        int count = 0;
        foreach (WoundedRecord record in _records)
        {
            count += record.Place == place ? 1 : 0;
        }

        return count;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every record; nothing while there is none.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_records.Count == 0)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_records.Count);
        foreach (WoundedRecord record in _records)
        {
            record.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while there is none (the file then has none).</summary>
    public IReadOnlyList<WoundedDto>? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_records.Count == 0)
        {
            return null;
        }

        return [.. _records.Select(r => new WoundedDto(r.Name, content.Get(r.Profession).Id, r.Skills.Bits, r.TrainCycles, r.Serviceman, PlaceNames[(int)r.Place],
            r.Party, r.Days, r.Care, r.DiesAtHome, r.Tick, Pair(r.Home), Pair(r.Barracks),
            r.FormerProfession.Value > 0 ? content.Get(r.FormerProfession).Id : null, Pair(r.Bed)))];
    }

    /// <summary>
    /// Loads the save block <paramref name="dtos"/> into the wounded of <paramref name="sim"/> after its world is restored; null for none. Refused,
    /// with none left, when a line names no profession or place, has a number out of range, an entity that is no pair, a wagon without a campaign
    /// or a bed without an infirmary.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Sim.Simulation sim, IReadOnlyList<WoundedDto>? dtos)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dtos is null ? null : "the wounded in a simulation without a world";
        }

        WoundedState state = world.Wounded;
        state._records.Clear();
        if (dtos is null)
        {
            return null;
        }

        var records = new List<WoundedRecord>(dtos.Count);
        foreach (WoundedDto d in dtos)
        {
            if (d is null || !sim.Content.TryGetId(d.Profession, out DefId profession) || sim.Content.Get(profession) is not ProfessionDef
                || PlaceOf(d.Place) is not { } place || d.Name < 0 || d.TrainCycles is < 0 or > Resident.MaxTrainCycles || d.Days is < 1 or > 1000
                || d.Care < 0 || d.Tick < 0 || d.Tick > sim.Tick || !new SkillSet(d.Skills).IsValid()
                || (place == WoundedPlace.Wagon) != (d.Party >= 0) || (place == WoundedPlace.Infirmary) != (d.Bed is not null)
                || !TryEntity(d.Home, out EntityId home) || !TryEntity(d.Barracks, out EntityId barracks) || !TryEntity(d.Bed, out EntityId bed))
            {
                return $"a wounded fighter is invalid: {d}";
            }

            DefId former = default;
            if (d.FormerProfession is { } formerId && (!sim.Content.TryGetId(formerId, out former) || sim.Content.Get(former) is not ProfessionDef))
            {
                return $"the former trade of a wounded fighter is no profession: {formerId}";
            }

            records.Add(new WoundedRecord(d.Name, profession, new SkillSet(d.Skills), home, barracks, former, d.TrainCycles, d.Serviceman, place, d.Party,
                bed, d.Days, d.Care, d.DiesAtHome, d.Tick));
        }

        state._records.AddRange(records);
        return null;
    }

    /// <summary>A fighter is carried off wounded.</summary>
    internal void Add(WoundedRecord record) => _records.Add(record);

    /// <summary>The record at <paramref name="index"/> changes.</summary>
    internal void Set(int index, WoundedRecord record) => _records[index] = record;

    /// <summary>The record at <paramref name="index"/> leaves (it rose or died).</summary>
    internal void RemoveAt(int index) => _records.RemoveAt(index);

    private static int[]? Pair(EntityId entity) => entity == EntityId.None ? null : [entity.Index, entity.Generation];

    private static bool TryEntity(int[]? pair, out EntityId entity)
    {
        entity = EntityId.None;
        if (pair is null)
        {
            return true;
        }

        if (pair is not { Length: 2 } || pair[0] < 0 || pair[1] < 0)
        {
            return false;
        }

        entity = new EntityId(pair[0], pair[1]);
        return true;
    }

    private static WoundedPlace? PlaceOf(string? name)
    {
        for (int i = 0; i < PlaceNames.Count; i++)
        {
            if (string.Equals(PlaceNames[i], name, StringComparison.Ordinal))
            {
                return (WoundedPlace)i;
            }
        }

        return null;
    }
}
