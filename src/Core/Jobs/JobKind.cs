using Core.Content;
using Core.WorldGen;

namespace Core.Jobs;

/// <summary>
/// A job type of the job board (ADR 0009, <see cref="JobTypes"/>). Values are part of the state hash; save and data names
/// are <see cref="JobKinds.Names"/>. Append only.
/// </summary>
public enum JobKind : byte
{
    /// <summary>No job.</summary>
    None = 0,

    /// <summary>
    /// Carry the resident's own load to a storage. Not a board job (not in <see cref="JobKinds.WorkTypes"/>, no
    /// priority): a resident that carries something takes it before anything else. Saved as <c>deliver</c>; format v4
    /// called it <c>haul</c> (v5 migration).
    /// </summary>
    Deliver = 1,

    /// <summary>Fell a tree and carry the wood to a storage.</summary>
    Chop = 2,

    /// <summary>
    /// Plant a sapling on a free tile near the last tree the resident felled (FR-WORLD-04, P-70): taken only when it owes
    /// one (<see cref="ResidentJob.FelledTrees"/>), then before anything else of the planting's tier; it grows into a tree.
    /// </summary>
    Plant = 3,

    /// <summary>Break stone off a rock and carry it to a storage.</summary>
    Quarry = 4,

    /// <summary>Pick berries from a bush and carry them to a storage.</summary>
    Forage = 5,

    /// <summary>Work a slot of a field: every cycle puts the yield into the farmer's own load, which it delivers when full.</summary>
    Farm = 6,

    /// <summary>
    /// Work a slot of a workshop (M3b): fetch a recipe input from a storage into the workshop's buffer
    /// (<see cref="JobPhase.ToSource"/>), or run the recipe cycle after cycle, each output going into the worker's own
    /// load, and deliver it like a farmer.
    /// </summary>
    Craft = 7,

    /// <summary>
    /// Work a slot of a mine (M3b): every cycle takes ore from the vein tiles under the mine
    /// (<see cref="Buildings.Mines"/>) into the miner's own load, which it delivers like a farmer. No job while the vein
    /// under the mine is empty.
    /// </summary>
    Mine = 8,

    /// <summary>
    /// A soldier's job (24.10.2026, save format v11): a resident of a soldier's profession (one that lists <c>train</c>,
    /// <see cref="Content.JobTypes.Train"/>) assigned to a garrison building walks to its drill tile next to the building
    /// and trains cycle after cycle (<see cref="Content.CombatBalanceDef.TrainCycleTicks"/>); a shooter at a tower only
    /// stands at its post. Every few cycles its profession's skill grows by one, up to
    /// <see cref="Content.CombatBalanceDef.TrainSkillCap"/> (<see cref="Residents.Resident.TrainCycles"/>). No reservation,
    /// no load.
    /// </summary>
    Train = 9,

    /// <summary>
    /// The haul of an outpost's convoy (27.10.2026, save format v16; a convoy since 28.10.2026, ADR 0014 «Аванпост: вывоз»): a
    /// member of the convoy (a soldier of the outpost's garrison, a worker of a workplace on its land) walks to the outpost
    /// (<see cref="JobPhase.ToSource"/>, holding a <see cref="ReservationLayer.Stock"/> reservation on it and a
    /// <see cref="ReservationLayer.Storage"/> one on the main storage), takes a load of its stock, waits there for the others
    /// (<see cref="JobPhase.Waiting"/>) and carries it to the main storage with the convoy (<see cref="JobPhase.ToStorage"/>).
    /// Not a board job (no priority): a member takes it before any work, and the alarm takes it away like any job. Saved as
    /// <c>haul</c> (the name of v4's <c>deliver</c>, which no save after v4 holds).
    /// </summary>
    Haul = 10,

    /// <summary>
    /// Hands work "build" (wave 1b, К12, save format v22): a resident without work of its own (a laborer, or a trade whose stock
    /// reached its limit) helps at a construction or upgrade site of the player (<see cref="Buildings.BuildingState.Constructing"/>,
    /// <see cref="Buildings.BuildingState.Upgrading"/>), holding one of its <see cref="Content.LaborBalanceDef.BuildHelpersPerSite"/>
    /// work slots; every finished action (<see cref="Content.LaborBalanceDef.BuildActionTicks"/> at its construction speed) takes
    /// construction ticks off the site. Not a board job (no priority).
    /// </summary>
    Build = 11,

    /// <summary>
    /// Hands work "unload" (wave 1b, К12, ECO-053, save format v22): a resident without work of its own takes goods waiting in a
    /// storage's yard (<see cref="Sim.GameWorld.Yard"/>; <see cref="JobPhase.ToSource"/>, holding a <see cref="ReservationLayer.Yard"/>
    /// reservation on them and a <see cref="ReservationLayer.Storage"/> one on the room elsewhere) and carries them to a storage
    /// with room (<see cref="JobPhase.ToStorage"/>). Not a board job (no priority).
    /// </summary>
    Tidy = 12,
}

/// <summary>Where a resident is in its job (ADR 0009: the linear job body). Values are hashed; save names are <see cref="JobKinds.PhaseNames"/>. Append only.</summary>
public enum JobPhase : byte
{
    /// <summary>No job.</summary>
    None = 0,

    /// <summary>Walking to the job's target (a node, a field, a tile to plant).</summary>
    ToTarget = 1,

    /// <summary>Working next to the target; <see cref="ResidentJob.WorkLeft"/> counts down.</summary>
    Working = 2,

    /// <summary>Carrying the load to the reserved storage, where it is handed in on arrival.</summary>
    ToStorage = 3,

    /// <summary>
    /// Walking to the storage that holds a reserved recipe input (<see cref="JobKind.Craft"/>), to take it to the workshop; or
    /// to the outpost whose stock a <see cref="JobKind.Haul"/> takes.
    /// </summary>
    ToSource = 4,

    /// <summary>
    /// A member of an outpost's convoy (<see cref="JobKind.Haul"/>, 28.10.2026) stands at the outpost with its load and waits
    /// for the others; <see cref="ResidentJob.WorkLeft"/> counts the ticks it still waits. The convoy leaves together
    /// (<see cref="ToStorage"/>).
    /// </summary>
    Waiting = 5,
}

/// <summary>Names, order and data links of the job types.</summary>
public static class JobKinds
{
    /// <summary>Number of job kinds (every <see cref="JobKind"/> but <see cref="JobKind.None"/>; <see cref="JobKind.Deliver"/>, <see cref="JobKind.Haul"/> and the hands work included).</summary>
    public const int Count = 12;

    /// <summary>
    /// Stable names indexed by <see cref="JobKind"/> value (index 0 is <see cref="JobKind.None"/>); the job type names of
    /// the data and the saves. Append only; index 1 was <c>haul</c> up to save format v4 (the v4 → v5 migration renames
    /// it, so the name is free for the soldiers' haul of v16 at index 10).
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = ["none", "deliver", "chop", "plant", "quarry", "forage", "farm", "craft", "mine", "train", "haul", "build", "tidy"];

    /// <summary>Stable save names of <see cref="JobPhase"/>, indexed by value. Append only.</summary>
    public static IReadOnlyList<string> PhaseNames { get; } = ["none", "to_target", "working", "to_storage", "to_source", "waiting"];

    /// <summary>
    /// The job types of the job board, the ones with a work priority (<see cref="WorkPriorities"/>), professions'
    /// <see cref="ProfessionDef.JobTypes"/> and building work: every kind but <see cref="JobKind.None"/>,
    /// <see cref="JobKind.Deliver"/> and <see cref="JobKind.Haul"/>. Listed in <see cref="TierOrder"/>. No building work is
    /// <see cref="JobKind.Train"/> (soldiers train at a garrison).
    /// </summary>
    public static IReadOnlyList<JobKind> WorkTypes { get; } =
        [JobKind.Farm, JobKind.Craft, JobKind.Forage, JobKind.Chop, JobKind.Quarry, JobKind.Mine, JobKind.Plant, JobKind.Train];

    /// <summary>
    /// Order of the job types inside one priority tier (ADR 0009: the type order comes right after the tier): food first
    /// (field, then berries), then the workshops (an order of the player waits), then the raw materials (the mine after
    /// the nodes), planting, then training (only soldiers have it, and they have nothing else). Planting is the
    /// exception (P-70): it is only taken when owed (<see cref="ResidentJob.FelledTrees"/>), and then first in its tier.
    /// The same list as <see cref="WorkTypes"/>.
    /// </summary>
    public static IReadOnlyList<JobKind> TierOrder => WorkTypes;

    /// <summary>The stable name of <paramref name="kind"/>.</summary>
    public static string NameOf(JobKind kind) =>
        (int)kind < Names.Count ? Names[(int)kind] : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown job kind.");

    /// <summary>True for a job type of the board (<see cref="WorkTypes"/>): not <see cref="JobKind.None"/>, <see cref="JobKind.Deliver"/> or <see cref="JobKind.Haul"/>.</summary>
    public static bool IsWorkType(JobKind kind) => kind is >= JobKind.Chop and <= JobKind.Train;

    /// <summary>The board job type (<see cref="WorkTypes"/>) named <paramref name="name"/>; false for anything else, <c>deliver</c> and <c>haul</c> included.</summary>
    public static bool TryParseWorkType(string? name, out JobKind kind)
    {
        if (TryParse(name, out kind) && IsWorkType(kind))
        {
            return true;
        }

        kind = JobKind.None;
        return false;
    }

    /// <summary>The job kind named <paramref name="name"/> (not <c>none</c>; <c>deliver</c> and <c>haul</c> included); false for anything else.</summary>
    public static bool TryParse(string? name, out JobKind kind)
    {
        for (int i = 1; i < Names.Count; i++)
        {
            if (string.Equals(Names[i], name, StringComparison.Ordinal))
            {
                kind = (JobKind)i;
                return true;
            }
        }

        kind = JobKind.None;
        return false;
    }

    /// <summary>The gathering job for nodes of <paramref name="resource"/>, or <see cref="JobKind.None"/>.</summary>
    public static JobKind GatherJobFor(ResourceKind resource) => resource switch
    {
        ResourceKind.Tree => JobKind.Chop,
        ResourceKind.Stone => JobKind.Quarry,
        ResourceKind.BerryBush => JobKind.Forage,
        _ => JobKind.None,
    };

    /// <summary>The node kind a gathering job works on, or <see cref="ResourceKind.None"/> for the other jobs.</summary>
    public static ResourceKind ResourceOf(JobKind kind) => kind switch
    {
        JobKind.Chop => ResourceKind.Tree,
        JobKind.Quarry => ResourceKind.Stone,
        JobKind.Forage => ResourceKind.BerryBush,
        _ => ResourceKind.None,
    };

    /// <summary>True for the jobs that gather from a node (<see cref="ResourceOf"/> is a node kind).</summary>
    public static bool IsGathering(JobKind kind) => ResourceOf(kind) != ResourceKind.None;

    /// <summary>
    /// The skill (index in <see cref="SkillNames.All"/>) that speeds up <paramref name="kind"/>: the skill of the first
    /// profession in the data that lists the job type (hands work: the laborers' profession's skill); -1 when none does.
    /// </summary>
    public static int SkillOf(ContentCatalog content, JobKind kind)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (kind is JobKind.Build or JobKind.Tidy)
        {
            // Wave 1b: hands work goes at the skill of the laborers' profession (construction).
            return content.TryGet(content.Labor.LaborerProfession, out ProfessionDef laborer) ? IndexOf(SkillNames.All, laborer.Skill) : -1;
        }

        string name = NameOf(kind);
        foreach (ProfessionDef profession in content.Professions)
        {
            foreach (string job in profession.JobTypes)
            {
                if (string.Equals(job, name, StringComparison.Ordinal))
                {
                    return IndexOf(SkillNames.All, profession.Skill);
                }
            }
        }

        return -1;
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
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

/// <summary>Why an idle resident's own building work has no place for it (<see cref="JobBoard.IdleReasonOf"/>, wave 1a, UI-016).</summary>
public enum IdleCause : byte
{
    /// <summary>Nothing to say: gathering work, or a place exists and the resident waits for its next look.</summary>
    None = 0,

    /// <summary>No finished building of that work stands (no field, no mine, no workshop).</summary>
    NoWorkplace = 1,

    /// <summary>Every such building has all its work slots taken.</summary>
    WorkplacesFull = 2,

    /// <summary>A workshop has room, but none it may run has an order.</summary>
    NoOrder = 3,

    /// <summary>
    /// Wave 1b: the stock limit of what its trade brings in is reached ("resting: wood enough, 200 of 200"); the resident does
    /// hands work when there is some. <see cref="IdleReason.Limit"/> names the limit.
    /// </summary>
    LimitReached = 4,

    /// <summary>Wave 1b: a laborer without hands work: nothing to build, nothing waits in a yard, the food is not short.</summary>
    NoHandsWork = 5,
}

/// <summary>The cause and the work it is about.</summary>
/// <param name="Cause">Why.</param>
/// <param name="Kind">The work type (<see cref="JobKind.Farm"/>, <see cref="JobKind.Mine"/> or <see cref="JobKind.Craft"/>); a gathering type for <see cref="IdleCause.LimitReached"/>.</param>
/// <param name="Limit">The stock limit index for <see cref="IdleCause.LimitReached"/> (<see cref="Content.LaborBalanceDef.StockLimits"/>); -1 otherwise.</param>
public readonly record struct IdleReason(IdleCause Cause, JobKind Kind, int Limit = -1);
