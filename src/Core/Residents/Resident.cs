using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Jobs;

namespace Core.Residents;

/// <summary>What a resident is doing (ADR 0009). Values are part of the state hash; save names are in the save mapper. Append only.</summary>
public enum ResidentState : byte
{
    /// <summary>A newcomer walking from where it appeared to the settlement center.</summary>
    Arriving = 0,

    /// <summary>In the settlement, waiting for work.</summary>
    Idle = 1,

    /// <summary>Walking: to a job's target, with a load to a storage, or to a free tile next to the center.</summary>
    Walking = 2,

    /// <summary>Working next to a job's target (<see cref="JobPhase.Working"/>).</summary>
    Working = 3,

    /// <summary>Leaving the settlement for good (food shortage): walks to where newcomers come from and disappears there.</summary>
    Leaving = 4,

    /// <summary>Alarm (M4, slice C3): walking to a house or the town hall to take shelter; takes no work.</summary>
    Sheltering = 5,

    /// <summary>Alarm (M4, slice C3): inside a shelter, off the map; takes no work.</summary>
    Sheltered = 6,

    /// <summary>Alarm (M4, slice C3): a soldier at its post or fighting; takes no work.</summary>
    Defending = 7,
}

/// <summary>
/// The twelve skills of a resident (GDD E6, <see cref="SkillNames.All"/> order), each 0 to <see cref="MaxLevel"/>,
/// packed into one word: skill <c>i</c> is bits <c>5i .. 5i + 4</c>. The four high bits are always 0.
/// </summary>
/// <param name="Bits">The packed levels.</param>
public readonly record struct SkillSet(ulong Bits) : IStateHashable
{
    /// <summary>Number of skills.</summary>
    public const int Count = 12;

    /// <summary>Highest skill level.</summary>
    public const int MaxLevel = 20;

    private const int BitsPerSkill = 5;
    private const ulong SkillMask = (1UL << BitsPerSkill) - 1;

    /// <summary>The set with the given levels, in <see cref="SkillNames.All"/> order.</summary>
    /// <exception cref="ArgumentException">Not exactly <see cref="Count"/> levels, or a level outside 0..<see cref="MaxLevel"/>.</exception>
    public static SkillSet From(IReadOnlyList<int> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (levels.Count != Count)
        {
            throw new ArgumentException($"A resident has {Count} skills, not {levels.Count}.", nameof(levels));
        }

        ulong bits = 0;
        for (int i = 0; i < Count; i++)
        {
            if (levels[i] is < 0 or > MaxLevel)
            {
                throw new ArgumentException($"Skill level {levels[i]} is outside 0..{MaxLevel}.", nameof(levels));
            }

            bits |= (ulong)levels[i] << (i * BitsPerSkill);
        }

        return new SkillSet(bits);
    }

    /// <summary>The level of skill <paramref name="skill"/> (index in <see cref="SkillNames.All"/>).</summary>
    public int Get(int skill)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skill);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(skill, Count);
        return (int)((Bits >> (skill * BitsPerSkill)) & SkillMask);
    }

    /// <summary>The same set with skill <paramref name="skill"/> at <paramref name="level"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The skill index or the level is out of range.</exception>
    public SkillSet With(int skill, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skill);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(skill, Count);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, MaxLevel);
        int shift = skill * BitsPerSkill;
        return new SkillSet((Bits & ~(SkillMask << shift)) | ((ulong)level << shift));
    }

    /// <summary>All levels in <see cref="SkillNames.All"/> order.</summary>
    public int[] ToArray()
    {
        int[] levels = new int[Count];
        for (int i = 0; i < Count; i++)
        {
            levels[i] = Get(i);
        }

        return levels;
    }

    /// <summary>True when every level is at most <see cref="MaxLevel"/> and the unused high bits are 0.</summary>
    public bool IsValid()
    {
        if (Bits >> (Count * BitsPerSkill) != 0)
        {
            return false;
        }

        for (int i = 0; i < Count; i++)
        {
            if (Get(i) > MaxLevel)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the packed word.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(Bits);
    }
}

/// <summary>
/// A resident of the player's settlement (FR-NPC-01, FR-NPC-02, ADR 0009). It also has a <see cref="Position"/>, a
/// <see cref="Heroes.Mover"/> (it walks with the shared agent movement), a <see cref="Fog.Revealer"/> of the villager
/// kind and a <see cref="ResidentJob"/> (its job and load).
/// </summary>
/// <param name="Name">Index of the first name in the <c>human_names</c> list (<see cref="NameListDef"/>).</param>
/// <param name="Profession">Profession (<see cref="ProfessionDef"/>).</param>
/// <param name="Skills">The twelve skill levels.</param>
/// <param name="Home">The house it lives in, or <see cref="EntityId.None"/> when homeless.</param>
/// <param name="State">What it is doing.</param>
/// <param name="Priorities">Its priority 0–4 for every job type (FR-NPC-06); the profession's types start at 1.</param>
public readonly record struct Resident(int Name, DefId Profession, SkillSet Skills, EntityId Home, ResidentState State, WorkPriorities Priorities) : IComponent
{
    /// <summary>Most <see cref="TrainCycles"/> a saved resident may hold (above any <c>cyclesPerLevel</c> the data allows).</summary>
    public const int MaxTrainCycles = 1000;

    /// <summary>
    /// The profession it had before a garrison made it a soldier (24.10.2026, format v11): taking it off the garrison
    /// (<see cref="Sim.AssignWorkerCommand"/> −1, a lower <see cref="Sim.SetGarrisonCommand"/> target) gives it back. Default
    /// (none) while it is no soldier, or a soldier that never had another profession (spawned as one, or from a v10 save).
    /// </summary>
    public DefId FormerProfession { get; init; }

    /// <summary>
    /// Training cycles done since its skill last grew (job <see cref="JobKind.Train"/>, format v11); 0 for anybody who
    /// does not train. It stays when the soldier stops training, so an interrupted drill is not lost.
    /// </summary>
    public int TrainCycles { get; init; }

    /// <summary>
    /// The barracks a soldier belongs to (27.10.2026, format v16, ADR 0014 «Казарма держит место»): the garrison building that
    /// recruited it, which keeps a place for it while it stands on a tower or at an outpost (<see cref="Jobs.JobRules"/>: the
    /// barracks counts its crew and its soldiers away on a post against its slots). <see cref="EntityId.None"/> for anybody
    /// who is no soldier, a soldier spawned without a barracks, and a soldier whose barracks is gone (a free soldier: it
    /// waits at the center and a barracks takes it in again without a weapon).
    /// </summary>
    public EntityId HomeBarracks { get; init; }

    /// <summary>
    /// The outpost a barracks soldier was sent to haul for (<see cref="Sim.SendHaulersCommand"/>, format v16): it carries the
    /// outpost's stock to the main storages (<see cref="JobKind.Haul"/>) until the outpost holds nothing, then it is cleared and
    /// the soldier drills at its barracks again. <see cref="EntityId.None"/> otherwise.
    /// </summary>
    public EntityId HaulFor { get; init; }

    /// <summary>Writes the name index, profession, skills, home, state (one byte), priorities, former profession, training cycles, home barracks and haul outpost.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Name);
        writer.WriteInt32(Profession.Value);
        Skills.WriteState(writer);
        Home.WriteState(writer);
        writer.WriteByte((byte)State);
        Priorities.WriteState(writer);
        writer.WriteInt32(FormerProfession.Value);
        writer.WriteInt32(TrainCycles);
        HomeBarracks.WriteState(writer);
        HaulFor.WriteState(writer);
    }
}
