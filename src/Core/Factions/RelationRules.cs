using Core.Content;
using Core.Logging;
using Core.Sim;

namespace Core.Factions;

/// <summary>One modifier of a relation as it stands at a tick (for the console and the factions window).</summary>
/// <param name="Reason">Relation reason id.</param>
/// <param name="Param">What it is about (a resident's index, a settlement number, the evil faction of <c>friend_of_evil</c>, or 0).</param>
/// <param name="Delta">The shift when it was made.</param>
/// <param name="Value">What it adds now (after fading or expiring).</param>
/// <param name="CreatedTick">Tick it was made.</param>
/// <param name="DecayKind"><c>none</c>, <c>expiring</c> or <c>fading</c>.</param>
/// <param name="DecayTicks">Duration of the decay; 0 for <c>none</c>.</param>
public readonly record struct RelationPart(string Reason, int Param, int Delta, int Value, long CreatedTick, string DecayKind, int DecayTicks);

/// <summary>
/// Relations between factions (P-18, P-27, ADR 0014 a; FR-FAC-01…03): the race's start relation (the base) plus the sum of
/// the pair's modifiers with their decay, clamped to −100…100. A modifier's value at tick <c>t</c> with age
/// <c>t − created</c>: <c>none</c> keeps its delta; <c>expiring</c> keeps it while the age is below the reason's decay
/// ticks, then 0; <c>fading</c> is <c>delta × max(0, decay − age) / decay</c> truncated towards zero. Zero modifiers are
/// dropped in the hourly pass. Beyond <see cref="FactionBalanceDef.MaxModifiersPerPair"/> the two oldest of one reason merge
/// (sum, the older tick). A positive modifier with an evil faction gives every other good faction a <c>friend_of_evil</c>
/// modifier of minus <see cref="FactionBalanceDef.EvilFriendshipPenaltyPermille"/> of it (rounded towards zero) with the
/// befriending side. No random numbers.
/// </summary>
public static class RelationRules
{
    private const string DecayNone = "none";
    private const string DecayExpiring = "expiring";
    private const string DecayFading = "fading";
    private const string GoodSide = "good";
    private const string EvilSide = "evil";
    private const int Permille = 1000;

    /// <summary>
    /// The relation between factions <paramref name="a"/> and <paramref name="b"/> (either order) now: 100 for a faction
    /// with itself; otherwise the base (the race's <see cref="RaceDef.StartRelation"/> between the player and a race, 0
    /// between two races) plus the modifiers of the pair, clamped to −100…100.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">An unknown faction.</exception>
    public static int Get(Simulation sim, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        CheckFactions(content, a, b);
        if (a == b)
        {
            return FactionBalanceDef.RelationMax;
        }

        long sum = BaseOf(content, a, b);
        if (sim.World is { } world && TryFindPair(world.Factions, a, b, out int index))
        {
            foreach (RelationModifier modifier in world.Factions.RelationsList[index].Modifiers)
            {
                sum += ValueAt(content, modifier, sim.Tick);
            }
        }

        return (int)Math.Clamp(sum, FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax);
    }

    /// <summary>The base of the relation (no modifiers): 100 with itself, the race's start relation with the player, 0 between races.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An unknown faction.</exception>
    public static int BaseOf(ContentCatalog content, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(content);
        CheckFactions(content, a, b);
        if (a == b)
        {
            return FactionBalanceDef.RelationMax;
        }

        if (a == FactionIds.Player || b == FactionIds.Player)
        {
            return FactionIds.RaceOf(content, a == FactionIds.Player ? b : a).StartRelation;
        }

        return 0;
    }

    /// <summary>The modifiers between <paramref name="a"/> and <paramref name="b"/> as they stand now, oldest first.</summary>
    public static IReadOnlyList<RelationPart> Breakdown(Simulation sim, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CheckFactions(sim.Content, a, b);
        if (sim.World is not { } world || !TryFindPair(world.Factions, a, b, out int index))
        {
            return [];
        }

        IReadOnlyList<RelationModifier> modifiers = world.Factions.RelationsList[index].Modifiers;
        var parts = new RelationPart[modifiers.Count];
        for (int i = 0; i < parts.Length; i++)
        {
            RelationModifier m = modifiers[i];
            RelationModifierDef def = sim.Content.Get<RelationModifierDef>(m.Reason);
            parts[i] = new RelationPart(def.Id, m.Param, m.Delta, ValueAt(def, m, sim.Tick), m.CreatedTick, def.DecayKind, def.DecayTicks);
        }

        return parts;
    }

    /// <summary>
    /// Adds a modifier of <paramref name="reason"/> about <paramref name="param"/> with the reason's own delta
    /// (<see cref="RelationModifierDef.Delta"/>) to the pair (<paramref name="a"/>, <paramref name="b"/>) and its mirror for
    /// the good factions; true when it was added (false without a world, for a computed reason whose delta is 0, or for a
    /// faction with itself).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">An unknown faction.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is not a relation reason.</exception>
    public static bool Add(Simulation sim, int a, int b, DefId reason, int param)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Add(sim, a, b, reason, param, ReasonOf(sim.Content, reason).Delta);
    }

    /// <summary>
    /// Adds a modifier of <paramref name="reason"/> about <paramref name="param"/> shifting the relation by
    /// <paramref name="delta"/> (for reasons whose shift is computed, such as <c>debug</c>), with the mirror for the good
    /// factions; true when it was added (false without a world, for a zero shift, or for a faction with itself).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">An unknown faction.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is not a relation reason.</exception>
    public static bool Add(Simulation sim, int a, int b, DefId reason, int param, int delta)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        CheckFactions(content, a, b);
        ReasonOf(content, reason);
        if (sim.World is not { } world || a == b || delta == 0)
        {
            return false;
        }

        AddModifier(sim, world, a, b, reason, param, delta);
        if (delta > 0 && FriendOfEvil(content, a, b, out int friend, out int evil))
        {
            int penalty = -(int)((long)delta * content.Factions.EvilFriendshipPenaltyPermille / Permille);
            if (penalty != 0 && content.TryGetId(content.Factions.FriendOfEvilReason, out DefId mirror))
            {
                for (int good = FactionIds.Player + 1; good < FactionIds.Count(content); good++)
                {
                    if (good != friend && IsSide(content, good, GoodSide))
                    {
                        AddModifier(sim, world, friend, good, mirror, evil, penalty);
                    }
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The value of <paramref name="modifier"/> at <paramref name="tick"/> under its reason's decay (see the class summary).
    /// </summary>
    public static int ValueAt(ContentCatalog content, RelationModifier modifier, long tick)
    {
        ArgumentNullException.ThrowIfNull(content);
        return ValueAt(content.Get<RelationModifierDef>(modifier.Reason), modifier, tick);
    }

    /// <summary>
    /// The value of a modifier of <paramref name="delta"/> at age <paramref name="age"/> (ticks; below 0 counts as 0) under
    /// decay <paramref name="decayKind"/> of <paramref name="decayTicks"/>.
    /// </summary>
    /// <exception cref="ArgumentException">An unknown decay kind.</exception>
    public static int Decay(string decayKind, int decayTicks, int delta, long age)
    {
        age = Math.Max(0, age);
        return decayKind switch
        {
            DecayNone => delta,
            DecayExpiring => age < decayTicks ? delta : 0,
            DecayFading => decayTicks <= 0 ? 0 : (int)((long)delta * Math.Max(0, decayTicks - age) / decayTicks),
            _ => throw new ArgumentException($"Unknown decay kind '{decayKind}'.", nameof(decayKind)),
        };
    }

    /// <summary>Executes <see cref="DevRelationCommand"/>: a <c>debug</c> modifier of <paramref name="delta"/> between the player and <paramref name="faction"/>.</summary>
    internal static void DevAdd(Simulation sim, string faction, int delta)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        if (!FactionIds.TryParse(content, faction, out byte target) || target == FactionIds.Player
            || !content.TryGetId(content.Factions.DebugReason, out DefId debug))
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, "factions", "{kind}: unknown faction {faction}",
                LogField.Of("kind", DevRelationCommand.KindName), LogField.Of("faction", faction ?? string.Empty));
            return;
        }

        Add(sim, FactionIds.Player, target, debug, 0, delta);
    }

    /// <summary>
    /// The hourly pass: drops every modifier whose value is 0 now (expired or faded out). Pairs stay, even when empty.
    /// </summary>
    internal static void DropSpent(Simulation sim, FactionTable table)
    {
        List<RelationPair> pairs = table.RelationsList;
        for (int p = 0; p < pairs.Count; p++)
        {
            IReadOnlyList<RelationModifier> modifiers = pairs[p].Modifiers;
            int spent = 0;
            foreach (RelationModifier modifier in modifiers)
            {
                if (ValueAt(sim.Content, modifier, sim.Tick) == 0)
                {
                    spent++;
                }
            }

            if (spent > 0)
            {
                var kept = new List<RelationModifier>(modifiers.Count - spent);
                foreach (RelationModifier modifier in modifiers)
                {
                    if (ValueAt(sim.Content, modifier, sim.Tick) != 0)
                    {
                        kept.Add(modifier);
                    }
                }

                pairs[p] = pairs[p] with { Modifiers = kept.ToArray() };
            }
        }
    }

    /// <summary>The pair (lower, higher) of every race with the player, without modifiers: the relations of a new table.</summary>
    internal static List<RelationPair> FreshPairs(ContentCatalog content)
    {
        var pairs = new List<RelationPair>();
        for (int race = FactionIds.Player + 1; race < FactionIds.Count(content); race++)
        {
            pairs.Add(new RelationPair(FactionIds.Player, (byte)race, []));
        }

        return pairs;
    }

    /// <summary>
    /// Merges in place, while <paramref name="modifiers"/> holds at least <paramref name="max"/>, the two oldest of one
    /// reason (the first modifier, by age, that has a later one of its reason, with the next of that reason): the delta is
    /// their sum, the tick the older one's, the parameter kept when both agree (else 0). Without two of one reason the
    /// oldest is dropped. Returns how many merges (or drops) it made.
    /// </summary>
    internal static int MergeOldest(List<RelationModifier> modifiers, int max)
    {
        int merges = 0;
        while (modifiers.Count >= max && modifiers.Count > 0)
        {
            merges++;
            if (!MergeOnce(modifiers))
            {
                modifiers.RemoveAt(0);
            }
        }

        return merges;
    }

    private static bool MergeOnce(List<RelationModifier> modifiers)
    {
        for (int i = 0; i < modifiers.Count; i++)
        {
            for (int j = i + 1; j < modifiers.Count; j++)
            {
                if (modifiers[j].Reason == modifiers[i].Reason)
                {
                    RelationModifier older = modifiers[i];
                    RelationModifier younger = modifiers[j];
                    modifiers[i] = older with
                    {
                        Param = older.Param == younger.Param ? older.Param : 0,
                        Delta = (int)Math.Clamp((long)older.Delta + younger.Delta, int.MinValue, int.MaxValue),
                    };
                    modifiers.RemoveAt(j);
                    return true;
                }
            }
        }

        return false;
    }

    private static int ValueAt(RelationModifierDef def, RelationModifier modifier, long tick) =>
        Decay(def.DecayKind, def.DecayTicks, modifier.Delta, tick - modifier.CreatedTick);

    private static void AddModifier(Simulation sim, GameWorld world, int a, int b, DefId reason, int param, int delta)
    {
        FactionTable table = world.Factions;
        byte low = (byte)Math.Min(a, b);
        byte high = (byte)Math.Max(a, b);
        if (!TryFindPair(table, low, high, out int index))
        {
            table.RelationsList.Insert(index, new RelationPair(low, high, []));
        }

        var modifiers = new List<RelationModifier>(table.RelationsList[index].Modifiers);
        if (MergeOldest(modifiers, sim.Content.Factions.MaxModifiersPerPair) > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Debug, "factions", "Relation {a}-{b}: oldest modifiers merged to stay within {max}",
                LogField.Of("a", low), LogField.Of("b", high), LogField.Of("max", sim.Content.Factions.MaxModifiersPerPair));
        }

        modifiers.Add(new RelationModifier(reason, param, delta, sim.Tick));
        table.RelationsList[index] = table.RelationsList[index] with { Modifiers = modifiers.ToArray() };
        FactionEvents.RelationChanged(sim, world, low, high, sim.Content.Get(reason).Id, delta, Get(sim, low, high));
    }

    // Index of the pair (min, max) in the table, or where it would be inserted to keep the (a, b) order.
    private static bool TryFindPair(FactionTable table, int a, int b, out int index)
    {
        int low = Math.Min(a, b);
        int high = Math.Max(a, b);
        List<RelationPair> pairs = table.RelationsList;
        for (index = 0; index < pairs.Count; index++)
        {
            int order = ((int)pairs[index].A, (int)pairs[index].B).CompareTo((low, high));
            if (order == 0)
            {
                return true;
            }

            if (order > 0)
            {
                return false;
            }
        }

        return false;
    }

    // True when exactly one of a, b is evil: friend is the other side, evil the evil one.
    private static bool FriendOfEvil(ContentCatalog content, int a, int b, out int friend, out int evil)
    {
        bool aEvil = IsSide(content, a, EvilSide);
        bool bEvil = IsSide(content, b, EvilSide);
        (friend, evil) = aEvil ? (b, a) : (a, b);
        return aEvil != bEvil;
    }

    private static bool IsSide(ContentCatalog content, int faction, string side) =>
        FactionIds.IsAi(content, faction) && string.Equals(FactionIds.RaceOf(content, faction).Side, side, StringComparison.Ordinal);

    private static RelationModifierDef ReasonOf(ContentCatalog content, DefId reason) =>
        reason.Value >= 1 && reason.Value <= content.Count && content.Get(reason) is RelationModifierDef def
            ? def
            : throw new ArgumentException($"{reason} is not a relation reason.", nameof(reason));

    private static void CheckFactions(ContentCatalog content, int a, int b)
    {
        if (!FactionIds.IsValid(content, a) || !FactionIds.IsValid(content, b))
        {
            throw new ArgumentOutOfRangeException(nameof(a), $"Unknown faction {a} or {b}.");
        }
    }
}
