using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The first raid as a lesson (step 4, wave 4.3, A2-28, owner's decision Р15 of 03.12.2026, <c>raids.json firstRaid</c>): the first raid the camps
/// decide is small and foreseeable — its force (<see cref="FirstRaidDef.Composition"/>, no wolves, no engines), its step of the ladder and so its
/// target (<see cref="FirstRaidDef.Tier"/>: the thieves go for the storage at the edge), decided at least <see cref="FirstRaidDef.RumourHours"/>
/// ahead (the hunter's rumour comes with the side it comes from) and arriving at <see cref="FirstRaidDef.ArrivalHour"/>. It carries off at most
/// <see cref="FirstRaidDef.MaxStacks"/> loads and, as before, nobody (<see cref="AbductionDef.FirstRaidSafe"/>). No state of its own: the first raid
/// is the one before any raid on the player ended (<see cref="FactionTable.LastRaid"/> is null).
/// </summary>
public static class FirstRaidLesson
{
    /// <summary>True when the data makes the first raid a lesson (<see cref="FirstRaidDef.Composition"/> is not empty).</summary>
    public static bool HasLesson(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Raids.FirstRaid.Composition is { Count: > 0 };
    }

    /// <summary>
    /// True when a raid the camps decide now is the lesson: the data has one, no raid on the player has ended yet and no other party is on its way to
    /// the player or on the map.
    /// </summary>
    public static bool Plans(ContentCatalog content, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return HasLesson(content) && world.Factions.LastRaid is null
            && !world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.Kind != PartyKind.Player);
    }

    /// <summary>
    /// True when <paramref name="party"/> is the lesson: a raid of the camps on the ladder (<see cref="PartyRecord.Tier"/> above 0) against the player
    /// while no raid on the player has ended yet, and the data has a lesson.
    /// </summary>
    public static bool IsLesson(ContentCatalog content, GameWorld world, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        return HasLesson(content) && world.Factions.LastRaid is null && party.Kind == PartyKind.Raid && party.Tier > 0
            && party.Target == Building.PlayerSettlement;
    }

    /// <summary>The lesson party of the game, decided and not ended yet, or null.</summary>
    public static PartyRecord? Party(ContentCatalog content, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (IsLesson(content, world, party) && party.State != PartyState.Returning)
            {
                return party;
            }
        }

        return null;
    }

    /// <summary>The lesson's force by unit (in unit order, as <see cref="RaidParty.Compose"/> lists a force); empty without a lesson.</summary>
    public static List<PartyUnitCount> Force(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var counts = new SortedDictionary<int, int>();
        foreach (FirstRaidUnitDef unit in content.Raids.FirstRaid.Composition ?? [])
        {
            if (content.TryGetId(unit.Unit, out DefId id))
            {
                counts[id.Value] = counts.GetValueOrDefault(id.Value) + unit.Count;
            }
        }

        return [.. counts.Select(c => new PartyUnitCount(new DefId(c.Key), c.Value))];
    }

    /// <summary>
    /// The tick the lesson arrives at when it may arrive from <paramref name="earliest"/> on: the first tick of the clock hour
    /// <see cref="FirstRaidDef.ArrivalHour"/> at or after it; <paramref name="earliest"/> itself without an hour.
    /// </summary>
    public static long ArrivalAt(Simulation sim, long earliest)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Raids.FirstRaid.ArrivalHour is not { } hour || earliest < 0)
        {
            return earliest;
        }

        Calendar calendar = sim.Calendar;
        long day = earliest / calendar.TicksPerDay;
        long at = calendar.FirstTickOf(day, hour);
        return at >= earliest ? at : calendar.FirstTickOf(day + 1, hour);
    }

    /// <summary>
    /// AX66 (в): the tick the lesson aims to arrive at when the ordinary first raid would arrive at <paramref name="ordinary"/> — the first tick of
    /// the clock hour <see cref="FirstRaidDef.ArrivalHour"/> nearest to it (the later one when both are as near), so the raids' calendar does not
    /// move; <paramref name="ordinary"/> itself without an hour.
    /// </summary>
    public static long TargetArrival(Simulation sim, long ordinary)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Raids.FirstRaid.ArrivalHour is not { } hour || ordinary < 0)
        {
            return ordinary;
        }

        // The hour of the same day or of the next one (the day before is never nearer: it is at least as far as the same day's).
        Calendar calendar = sim.Calendar;
        long day = ordinary / calendar.TicksPerDay;
        long same = calendar.FirstTickOf(day, hour);
        long next = calendar.FirstTickOf(day + 1, hour);
        return next - ordinary <= Math.Abs(ordinary - same) ? next : same;
    }

    /// <summary>
    /// AX66 (в): true when the lesson must be decided in this hour to arrive at <see cref="TargetArrival"/> for an ordinary raid arriving at
    /// <paramref name="ordinary"/> — the hour after this one would leave less than <see cref="RumourTicks"/> before it (or it is late already).
    /// </summary>
    public static bool DueNow(Simulation sim, long ordinary)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long hourTicks = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        return ordinary >= 0 && sim.Tick + RumourTicks(sim) + hourTicks > TargetArrival(sim, ordinary);
    }

    /// <summary>The ticks the lesson is decided at least before it arrives (<see cref="FirstRaidDef.RumourHours"/> game hours).</summary>
    public static long RumourTicks(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return (long)sim.Content.Raids.FirstRaid.RumourHours * sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
    }

    /// <summary>
    /// True when the lesson <paramref name="party"/> may take no more loads: what it carried off, what its fighters carry and the loads its fighters are
    /// on their way to reach <see cref="FirstRaidDef.MaxStacks"/>. False for any other party or without the limit.
    /// </summary>
    internal static bool LoadsFull(Simulation sim, GameWorld world, PartyRecord party)
    {
        int most = sim.Content.Raids.FirstRaid.MaxStacks;
        if (most <= 0 || !IsLesson(sim.Content, world, party))
        {
            return false;
        }

        int loads = party.StacksTaken;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            loads += world.Inventories.TryGet(member, out Inventory pack) ? pack.UsedStacks : 0;
            if (world.CombatOrders.TryGet(member, out CombatOrder order) && order.Kind == CombatOrderKind.Retreat && order.Target != EntityId.None)
            {
                loads++;
            }
        }

        return loads >= most;
    }
}
