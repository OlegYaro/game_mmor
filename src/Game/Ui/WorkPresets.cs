using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;

namespace Game.Ui;

/// <summary>The three ways of the hub «Люди» to set everybody's work at once (UI v2 wave 5, DECISIONS: RES-03 is gone).</summary>
public enum WorkPreset
{
    /// <summary>No preset: every resident works its trade (the profession's defaults).</summary>
    Trade = 0,

    /// <summary>«Сначала еда»: fields and berries first, laborers forage too.</summary>
    Food = 1,

    /// <summary>«Строить»: wood and stone first; laborers stay on the building sites.</summary>
    Build = 2,

    /// <summary>«Оборона»: ore and stone first (weapons, walls); laborers stay on the building sites.</summary>
    Defence = 3,
}

/// <summary>
/// The presets that replace the matrix of priorities (RES-03, removed by the owner's decision of 28.11.2026; CONTROLS §3 «Жители»). A
/// preset only sends the existing <see cref="SetWorkPriorityCommand"/>, so Core, its saves and replays are untouched; what it sends is a
/// pure function of the simulation: for every resident (in Core's entity order) that is not leaving, not a soldier and not a craftsman
/// (they have one job type only), the job types of the preset's focus get priority 1 where the profession may take them, the
/// profession's own job types priority 2, every other job type 0. Laborers (a profession without job types) join only the presets that
/// say so (they forage under «Сначала еда»; otherwise they keep the hands work, the building sites). «Как по ремеслу» (<see
/// cref="WorkPreset.Trade"/>) brings back every profession's defaults (<see cref="WorkPriorities.ForProfession"/>). Godot-free, so the
/// tests check it.
/// </summary>
public static class WorkPresets
{
    /// <summary>The tier of the focus job types.</summary>
    public const int FocusTier = 1;

    /// <summary>The tier of a profession's own job types under a preset.</summary>
    public const int OwnTier = 2;

    /// <summary>The presets the hub offers, in the order of their buttons.</summary>
    public static IReadOnlyList<WorkPreset> Offered { get; } = [WorkPreset.Food, WorkPreset.Build, WorkPreset.Defence];

    /// <summary>The stable id of a preset (translation keys <c>ui.residents.preset.&lt;id&gt;</c>).</summary>
    public static string IdOf(WorkPreset preset) => preset switch
    {
        WorkPreset.Food => "food",
        WorkPreset.Build => "build",
        WorkPreset.Defence => "defence",
        _ => "trade",
    };

    /// <summary>The job types a preset puts first.</summary>
    public static IReadOnlyList<JobKind> FocusOf(WorkPreset preset) => preset switch
    {
        WorkPreset.Food => [JobKind.Farm, JobKind.Forage],
        WorkPreset.Build => [JobKind.Chop, JobKind.Quarry],
        WorkPreset.Defence => [JobKind.Mine, JobKind.Quarry],
        _ => [],
    };

    /// <summary>True when the laborers (a profession without job types of its own) take the preset's focus too.</summary>
    public static bool TakesLaborers(WorkPreset preset) => preset == WorkPreset.Food;

    /// <summary>
    /// The priorities <paramref name="profession"/> gets under <paramref name="preset"/>: its trade's defaults for a soldier, a craftsman
    /// and a laborer outside a preset that takes laborers (so a switch from «Сначала еда» sends the laborers back to the building sites).
    /// </summary>
    public static WorkPriorities Target(ProfessionDef profession, WorkPreset preset)
    {
        ArgumentNullException.ThrowIfNull(profession);
        WorkPriorities own = WorkPriorities.ForProfession(profession);
        if (preset == WorkPreset.Trade || WorkPriorities.IsSoldier(profession) || WorkPriorities.IsCraftsman(profession)
            || (own.Bits == 0 && !TakesLaborers(preset)))
        {
            return own;
        }

        IReadOnlyList<JobKind> focus = FocusOf(preset);
        var target = default(WorkPriorities);
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            if (!WorkPriorities.Allows(profession, kind))
            {
                continue;
            }

            int tier = focus.Contains(kind) ? FocusTier : own.Get(kind) > 0 ? OwnTier : 0;
            if (tier > 0)
            {
                target = target.With(kind, tier);
            }
        }

        return target;
    }

    /// <summary>
    /// The commands that bring every resident of <paramref name="sim"/> to <paramref name="preset"/>: one per job type whose priority
    /// differs, residents in Core's order, job types in <see cref="JobKinds.WorkTypes"/> order. Empty when everybody is there already.
    /// </summary>
    public static IReadOnlyList<SetWorkPriorityCommand> Commands(Simulation sim, WorkPreset preset)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var commands = new List<SetWorkPriorityCommand>();
        if (sim.World is not { } world)
        {
            return commands;
        }

        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].State == ResidentState.Leaving)
            {
                continue;
            }

            WorkPriorities target = Target(sim.Content.Get<ProfessionDef>(residents[i].Profession), preset);
            foreach (JobKind kind in JobKinds.WorkTypes)
            {
                int wanted = target.Get(kind);
                if (residents[i].Priorities.Get(kind) != wanted)
                {
                    commands.Add(new SetWorkPriorityCommand(owners[i], JobKinds.NameOf(kind), wanted));
                }
            }
        }

        return commands;
    }

    /// <summary>
    /// The preset every resident follows now: <see cref="WorkPreset.Trade"/> when all have their trade's defaults, else the first of
    /// <see cref="Offered"/> that all follow; null when the priorities match none (an old save's own settings).
    /// </summary>
    public static WorkPreset? Current(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (Commands(sim, WorkPreset.Trade).Count == 0)
        {
            return WorkPreset.Trade;
        }

        foreach (WorkPreset preset in Offered)
        {
            if (Commands(sim, preset).Count == 0)
            {
                return preset;
            }
        }

        return null;
    }
}
