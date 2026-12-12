using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Raids;

/// <summary>Where a raid of a step of the ladder goes (concept rework step 3b, wave 3б.7, A2-26, <see cref="RaidTierDef.Objective"/>).</summary>
public enum RaidObjective : byte
{
    /// <summary>The settlement's center, storming walls with the assault's commander (every raid before the ladder).</summary>
    Center = 0,

    /// <summary>The thieves: the storage nearest to the entry that holds something to take (else a field), outside the walls; they flee from soldiers.</summary>
    Edge = 1,

    /// <summary>The foray: the storage with the most valuable load it can walk up to; it holds there as a raid holds the center.</summary>
    Storage = 2,
}

/// <summary>
/// The ladder of threats (concept rework step 3b, wave 3б.7, A2-26, <c>raids.json tiers</c>): the raids grow with the town and change their kind —
/// thieves at the edge, a foray on a storage, a raid with ladders on the center, an assault with siege engines.
/// </summary>
/// <remarks>
/// <para><b>Step.</b> A raid the camps decide by themselves (<see cref="RaidDecision"/>) takes the step <c>min(by era, by camp)</c>: by era the highest
/// step whose <see cref="RaidTierDef.MinPlayerEra"/> the player's era (<see cref="Construction.CurrentEra"/>) has reached, by camp the highest whose
/// <see cref="RaidTierDef.MinCampLevel"/> its source camp has reached. It is kept in <see cref="Factions.PartyRecord.Tier"/> (the step's number
/// from 1; 0: not on the ladder — a retaliation, the Great Horde, the console's raids, a game whose data has no ladder).</para>
/// <para><b>Size.</b> The step caps the fighters (<see cref="RaidTierDef.MaxFighters"/>) and lets the plan buy siege engines only when it has
/// <see cref="RaidTierDef.Engines"/> (<see cref="RaidParty.Compose"/>).</para>
/// <para><b>Objective.</b> <see cref="RaidTactics"/> leads a step without the center to its target and turns it back by the step's
/// <see cref="RaidTierDef.RetreatAtPermille"/>; the thieves also flee once a soldier of the player comes within
/// <see cref="RaidBalanceDef.FleeAtSoldierTiles"/>. Whether the player broke the raid (trophies, captives, the adaptation) stays the raids' common
/// line, <see cref="RaidBalanceDef.RetreatAtPermille"/>.</para>
/// </remarks>
public static class RaidTiers
{
    /// <summary>The objectives' names in the data, by <see cref="RaidObjective"/> value.</summary>
    public static IReadOnlyList<string> Objectives { get; } = ["center", "edge", "storage"];

    /// <summary>Parses an objective's name (<see cref="Objectives"/>); false for anything else.</summary>
    public static bool TryParseObjective(string? name, out RaidObjective objective)
    {
        for (int i = 0; i < Objectives.Count; i++)
        {
            if (string.Equals(Objectives[i], name, StringComparison.Ordinal))
            {
                objective = (RaidObjective)i;
                return true;
            }
        }

        objective = RaidObjective.Center;
        return false;
    }

    /// <summary>
    /// The step (from 1) of a raid the camps decide now from a camp of level <paramref name="campLevel"/> (the record's level, from 0): the lower of
    /// the highest step the player's era reached and the highest the camp reached; 0 when the data has no ladder.
    /// </summary>
    public static int TierFor(Simulation sim, int campLevel)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<RaidTierDef> tiers = sim.Content.Raids.TierList;
        int era = Construction.CurrentEra(sim).Order;
        int byEra = 0;
        int byCamp = 0;
        for (int i = 0; i < tiers.Count; i++)
        {
            if (sim.Content.TryGet(tiers[i].MinPlayerEra, out EraDef needed) && needed.Order <= era)
            {
                byEra = i + 1;
            }

            if (tiers[i].MinCampLevel <= campLevel + 1)
            {
                byCamp = i + 1;
            }
        }

        return Math.Min(byEra, byCamp);
    }

    /// <summary>The definition of step <paramref name="tier"/> (from 1), or null for 0 or a step the data does not have.</summary>
    public static RaidTierDef? Of(ContentCatalog content, int tier)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlyList<RaidTierDef> tiers = content.Raids.TierList;
        return tier >= 1 && tier <= tiers.Count ? tiers[tier - 1] : null;
    }

    /// <summary>The id of step <paramref name="tier"/> (from 1), or empty when the raid is not on the ladder.</summary>
    public static string IdOf(ContentCatalog content, int tier) => Of(content, tier)?.Id ?? string.Empty;

    /// <summary>The step (from 1) whose id is <paramref name="id"/>, or 0 when the ladder has none.</summary>
    public static int NumberOf(ContentCatalog content, string? id)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlyList<RaidTierDef> tiers = content.Raids.TierList;
        for (int i = 0; i < tiers.Count; i++)
        {
            if (string.Equals(tiers[i].Id, id, StringComparison.Ordinal))
            {
                return i + 1;
            }
        }

        return 0;
    }

    /// <summary>Where a raid of step <paramref name="tier"/> goes: its step's objective; the center off the ladder.</summary>
    public static RaidObjective ObjectiveOf(ContentCatalog content, int tier) =>
        Of(content, tier) is { } def && TryParseObjective(def.Objective, out RaidObjective objective) ? objective : RaidObjective.Center;

    /// <summary>The share of its fighters at which a raid of step <paramref name="tier"/> turns back: its step's, the raids' common one off the ladder.</summary>
    public static int RetreatAtPermille(ContentCatalog content, int tier) => Of(content, tier)?.RetreatAtPermille ?? content.Raids.RetreatAtPermille;

    /// <summary>
    /// True when a soldier of the player (a fighter of the player's faction that can fight, not a villager, not fleeing, no engine) stands within
    /// <see cref="RaidBalanceDef.FleeAtSoldierTiles"/> (Chebyshev) of one of <paramref name="members"/>; false when that distance is 0.
    /// </summary>
    public static bool SoldierNear(Simulation sim, GameWorld world, IReadOnlyList<EntityId> members)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(members);
        int reach = sim.Content.Raids.FleeAtSoldierTiles;
        if (reach <= 0 || members.Count == 0)
        {
            return false;
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction != Factions.FactionIds.Player || c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
                || !sim.Positions.TryGet(owners[i], out Position soldier) || Combatants.IsVillager(sim, owners[i])
                || sim.Content.Get<UnitDef>(c.Unit) is not { Flees: false, StructuresOnly: false })
            {
                continue;
            }

            foreach (EntityId member in members)
            {
                if (sim.Positions.TryGet(member, out Position p) && AgentMovement.Distance(p.TileX, p.TileY, soldier.TileX, soldier.TileY) <= reach)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
