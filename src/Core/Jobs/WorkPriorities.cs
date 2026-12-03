using Core.Content;
using Core.Determinism;

namespace Core.Jobs;

/// <summary>
/// A resident's priority for every job type (ADR 0009, GDD priorities 1–4): 1 is the highest tier, 4 the lowest, 0 means
/// the resident does not take that job. Packed into one word: job type <c>k</c> (its <see cref="JobKind"/> value, 1 to
/// <see cref="JobKinds.Count"/>) is bits <c>3(k − 1) .. 3(k − 1) + 2</c>; the other bits are always 0. Only the board's
/// <see cref="JobKinds.WorkTypes"/> have a priority: the bits of <see cref="JobKind.Deliver"/> are always 0 (a resident
/// delivers its own load before anything else).
/// </summary>
/// <param name="Bits">The packed priorities.</param>
public readonly record struct WorkPriorities(int Bits) : IStateHashable
{
    /// <summary>The lowest tier.</summary>
    public const int Max = 4;

    /// <summary>The priority of a profession's own job types (<see cref="ForProfession"/>).</summary>
    public const int ProfessionDefault = 1;

    /// <summary>
    /// The priority of every other job type (<see cref="ForProfession"/>): 0 since wave 1b (CTRL-005: a lumberjack whose wood
    /// reached its limit no longer quarries stone or mines, it does hands work, <see cref="JobRules"/>). Step 2 wave 2.3в: no
    /// order changes a priority any more; a resident's priorities are its profession's (and 1 for the work of the building it
    /// is assigned to).
    /// </summary>
    public const int OtherWorkDefault = 0;

    /// <summary>
    /// The job kinds that have bits in the packed word: values 1 to this (<see cref="JobKind.Deliver"/> to <see cref="JobKind.Haul"/>,
    /// whose bits stay 0 but for the work types). The hands work of wave 1b (<see cref="JobKind.Build"/>, <see cref="JobKind.Tidy"/>)
    /// has no priority and no bits.
    /// </summary>
    public const int PackedKinds = 10;

    private const int BitsPerKind = 3;
    private const int KindMask = (1 << BitsPerKind) - 1;

    /// <summary>
    /// The defaults of <paramref name="profession"/>: <see cref="ProfessionDefault"/> for each of its
    /// <see cref="ProfessionDef.JobTypes"/>, <see cref="OtherWorkDefault"/> (0) for every other job type. A resident without
    /// work of its own does hands work (wave 1b, <see cref="JobRules"/>), not another trade's.
    /// </summary>
    /// <remarks>
    /// Only the job types the profession may take at all (<see cref="Allows"/>) get a priority. Soldiers (24.10.2026) train and
    /// do nothing else; nobody else trains. Craftsmen (25.10.2026, owner's decision) only craft: when their own workshop has
    /// nothing to do they go to another workshop, never to gathering, farming or mining. Fields (27.10.2026, owner's decision)
    /// are worked by farmers only; the one exception is a laborer's hands work while the food is short of its limit (wave 1b, К12).
    /// </remarks>
    public static WorkPriorities ForProfession(ProfessionDef profession)
    {
        ArgumentNullException.ThrowIfNull(profession);
        var priorities = default(WorkPriorities);
        foreach (string job in profession.JobTypes)
        {
            if (JobKinds.TryParseWorkType(job, out JobKind kind) && Allows(profession, kind))
            {
                priorities = priorities.With(kind, ProfessionDefault);
            }
        }

        return priorities;
    }

    /// <summary>
    /// True when a resident of <paramref name="profession"/> may take jobs of <paramref name="kind"/> at all, whatever its
    /// priorities: a soldier (<see cref="IsSoldier"/>) only <see cref="JobKind.Train"/>, a craftsman (<see cref="IsCraftsman"/>)
    /// only <see cref="JobKind.Craft"/> (at any workshop), everybody else every job type but <see cref="JobKind.Train"/>, and
    /// <see cref="JobKind.Farm"/> only when it is a farmer (<see cref="IsFarmer"/>, 27.10.2026).
    /// The job board never gives a job type that is not allowed. Delivering the own load (<see cref="JobKind.Deliver"/>) is no
    /// job type of the board: everybody does it.
    /// </summary>
    public static bool Allows(ProfessionDef profession, JobKind kind)
    {
        ArgumentNullException.ThrowIfNull(profession);
        return IsSoldier(profession) ? kind == JobKind.Train
            : IsCraftsman(profession) ? kind == JobKind.Craft
            : kind == JobKind.Farm ? IsFarmer(profession)
            : kind != JobKind.Train;
    }

    /// <summary>
    /// True for a farmer's profession (27.10.2026, owner's decision): it lists the job <c>farm</c>
    /// (<see cref="Content.JobTypes.Farm"/>) and is neither a soldier's nor a craftsman's. Only such a resident works fields
    /// (<see cref="Allows"/>); everybody else stays off them even when it has nothing else to do.
    /// </summary>
    public static bool IsFarmer(ProfessionDef profession) =>
        !IsSoldier(profession) && !IsCraftsman(profession) && Lists(profession, Content.JobTypes.Farm);

    /// <summary>True for a soldier's profession: it lists the job <c>train</c> (<see cref="Content.JobTypes.Train"/>).</summary>
    public static bool IsSoldier(ProfessionDef profession) => Lists(profession, Content.JobTypes.Train);

    /// <summary>
    /// True for a craftsman's profession (25.10.2026): it lists the job <c>craft</c> (<see cref="Content.JobTypes.Craft"/>)
    /// and is no soldier's. Such a resident works in workshops only (<see cref="Allows"/>).
    /// </summary>
    public static bool IsCraftsman(ProfessionDef profession) => !IsSoldier(profession) && Lists(profession, Content.JobTypes.Craft);

    /// <summary>The priority of <paramref name="kind"/>, 0 to <see cref="Max"/> (always 0 for <see cref="JobKind.Deliver"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is <see cref="JobKind.None"/> or unknown.</exception>
    public int Get(JobKind kind) => (Bits >> Shift(kind)) & KindMask;

    /// <summary>The same priorities with <paramref name="kind"/> set to <paramref name="priority"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The kind is not one of the <see cref="JobKinds.WorkTypes"/> or the priority is outside 0..<see cref="Max"/>.
    /// </exception>
    public WorkPriorities With(JobKind kind, int priority)
    {
        if (!JobKinds.IsWorkType(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only the board's job types have a priority.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(priority);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(priority, Max);
        int shift = Shift(kind);
        return new WorkPriorities((Bits & ~(KindMask << shift)) | (priority << shift));
    }

    /// <summary>True when every priority is 0..<see cref="Max"/> and the unused bits (<see cref="JobKind.Deliver"/>'s and <see cref="JobKind.Haul"/>'s included) are 0.</summary>
    public bool IsValid()
    {
        if (Bits < 0 || Bits >> (PackedKinds * BitsPerKind) != 0)
        {
            return false;
        }

        for (int k = 1; k <= PackedKinds; k++)
        {
            int priority = Get((JobKind)k);
            if (priority > Max || (priority != 0 && !JobKinds.IsWorkType((JobKind)k)))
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
        writer.WriteInt32(Bits);
    }

    private static bool Lists(ProfessionDef profession, string job)
    {
        ArgumentNullException.ThrowIfNull(profession);
        foreach (string listed in profession.JobTypes)
        {
            if (string.Equals(listed, job, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static int Shift(JobKind kind)
    {
        if (kind is JobKind.None || (int)kind > PackedKinds)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a job type.");
        }

        return ((int)kind - 1) * BitsPerKind;
    }
}
