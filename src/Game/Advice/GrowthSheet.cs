using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Game.Advice;

/// <summary>What one row of the growth sheet counts.</summary>
public enum GrowthRowKind
{
    /// <summary>The residents the next era opens with (the era's minimum population).</summary>
    Residents = 0,

    /// <summary>An item of the center's cost (boards, blocks, gold…), against what the storages, the backpack and the treasury hold.</summary>
    Item = 1,

    /// <summary>Finished buildings of a type a requirement of the center asks for.</summary>
    Building = 2,

    /// <summary>A resident of a specialist profession a requirement asks for.</summary>
    Specialist = 3,

    /// <summary>The chief's level a requirement asks for (no data asks for it since wave 1a of the concept rework).</summary>
    HeroLevel = 4,

    /// <summary>Step 3a, wave 3а.3 (A1-09): the town's prosperity a requirement asks for (the town hall II and III).</summary>
    Prosperity = 5,
}

/// <summary>One row of the growth sheet.</summary>
/// <param name="Kind">What it counts.</param>
/// <param name="Id">The item, building or profession it names (empty for the residents and the chief's level).</param>
/// <param name="Have">What the settlement has now.</param>
/// <param name="Need">What the next era asks for.</param>
public readonly record struct GrowthRow(GrowthRowKind Kind, string Id, long Have, long Need)
{
    /// <summary>True when the settlement has enough.</summary>
    public bool Met => Have >= Need;
}

/// <summary>The way to the next era (see <see cref="GrowthSheet"/>).</summary>
/// <param name="Era">The next era.</param>
/// <param name="Center">The settlement center whose level opens it (the town hall).</param>
/// <param name="Level">That level, 1-based (town hall II for a town).</param>
/// <param name="Paid">True when the center already stands at that level or is being built up to it (its cost is paid).</param>
/// <param name="Rows">The residents, the other requirements and, unless paid, the cost item by item.</param>
public sealed record GrowthOutlook(EraDef Era, string Center, int Level, bool Paid, IReadOnlyList<GrowthRow> Rows)
{
    /// <summary>True when every row is met (only the build itself is left, or the era comes with the next tick).</summary>
    public bool Ready => Rows.All(r => r.Met);
}

/// <summary>
/// The growth sheet (concept rework step 1, wave 1b, A1-34): what the next era asks for and how much is left — the residents, the
/// town's prosperity (step 3a, wave 3а.3), the materials and the gold of the center's next level (the town hall without the chief's level
/// since wave 1a) — read from the content
/// and the settlement, never changing anything. The advisor's panel shows it in its details; Godot-free, so the tests read it too.
/// </summary>
public static class GrowthSheet
{
    /// <summary>The way to the era after the current one, or null when the settlement is in the last era or no center opens the next.</summary>
    public static GrowthOutlook? Next(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        EraDef now = Construction.CurrentEra(sim);
        EraDef? next = null;
        foreach (EraDef era in content.Eras)
        {
            if (era.Order > now.Order && (next is null || era.Order < next.Order))
            {
                next = era;
            }
        }

        if (next is null || !TryCenterOf(content, next.Id, out BuildingDef center, out int level))
        {
            return null;
        }

        var rows = new List<GrowthRow> { new(GrowthRowKind.Residents, string.Empty, Construction.SettlementPopulation(sim), next.MinPopulation) };
        BuildingLevelDef def = center.Levels[level - 1];
        foreach (RequirementDef requirement in def.Requirements)
        {
            GrowthRow? row = requirement.Kind switch
            {
                Construction.BuildingRequirement => new GrowthRow(GrowthRowKind.Building, requirement.Value, Construction.CountFinished(sim, requirement.Value),
                    requirement.Count ?? 1),
                Construction.SpecialistRequirement => new GrowthRow(GrowthRowKind.Specialist, requirement.Value,
                    Construction.HasResidentOf(sim, requirement.Value) ? 1 : 0, 1),
                Construction.HeroLevelRequirement => new GrowthRow(GrowthRowKind.HeroLevel, string.Empty, Core.Heroes.ChiefRules.Level(sim), requirement.Count ?? 1),
                Construction.ProsperityRequirement => new GrowthRow(GrowthRowKind.Prosperity, string.Empty, Core.Economy.Prosperity.Of(sim), requirement.Count ?? 0),
                _ => null, // the population row stands first; an era requirement is the era itself
            };
            if (row is { } r)
            {
                rows.Add(r);
            }
        }

        bool paid = CenterLevel(sim, center) >= level;
        if (!paid)
        {
            foreach (IGrouping<string, ItemAmountDef> item in def.Cost.GroupBy(c => c.Item, StringComparer.Ordinal))
            {
                long have = content.TryGetId(item.Key, out DefId id) ? Construction.CountAvailable(sim, id) : 0;
                rows.Add(new GrowthRow(GrowthRowKind.Item, item.Key, have, item.Sum(c => (long)c.Count)));
            }
        }

        return new GrowthOutlook(next, center.Id, level, paid, rows);
    }

    // The center building and its level whose finished level lets the settlement reach `era`.
    private static bool TryCenterOf(ContentCatalog content, string era, out BuildingDef center, out int level)
    {
        foreach (BuildingDef def in content.Buildings)
        {
            for (int i = 0; i < def.Levels.Count; i++)
            {
                if (string.Equals(def.Levels[i].Era, era, StringComparison.Ordinal))
                {
                    (center, level) = (def, i + 1);
                    return true;
                }
            }
        }

        (center, level) = (null!, 0);
        return false;
    }

    // The level of the settlement's center of type `center` (an upgrade under way counts at its new level: it is paid), 0 without one.
    private static int CenterLevel(Simulation sim, BuildingDef center)
    {
        EntityId id = Construction.FindCenter(sim);
        if (id == EntityId.None || sim.World is not { } world)
        {
            return 0;
        }

        Building building = world.Buildings.Get(id);
        return sim.Content.Get(building.Def).Id == center.Id ? building.Level : 0;
    }
}

/// <summary>
/// The founding of the settlement (concept rework step 1, wave 1b, PAC-37): for the first <c>foundingDays</c> of <c>hero.json</c> the
/// hero gathers at the gathering table's own pace, then at <c>gatherPermille</c> of it (five times slower) and the residents bring the
/// wood and the stone. The rule is Core's (<see cref="HeroBalanceDef.ActionTicksOf(GatherDef, long)"/>); this only reads it for the
/// panel's countdown and its message at the end. Godot-free.
/// </summary>
public static class FoundingClock
{
    /// <summary>Ticks of the founding left (0 once it is over, or when the content has none).</summary>
    public static long TicksLeft(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long end = (long)sim.Content.Hero.FoundingDays * sim.Calendar.TicksPerDay;
        return Math.Max(0, end - sim.Tick);
    }

    /// <summary>How many times faster the hero gathers in the founding than after it (5 for a gatherPermille of 200; at least 1).</summary>
    public static int Speedup(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Math.Max(1, 1000 / Math.Max(1, sim.Content.Hero.GatherPermille));
    }
}
