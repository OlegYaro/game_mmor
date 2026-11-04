using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>Why a decree cannot be issued now (<see cref="EdictRules.Check"/>). Values index <see cref="EdictRules.RefusalNames"/>; append only.</summary>
public enum EdictRefusal : byte
{
    /// <summary>It can be issued.</summary>
    None = 0,

    /// <summary>No such decree.</summary>
    Unknown = 1,

    /// <summary>It is in force already.</summary>
    InForce = 2,

    /// <summary>It ended and rests (<see cref="EdictDef.RestHours"/>).</summary>
    Resting = 3,

    /// <summary><see cref="ChiefBalanceDef.EdictsInForce"/> decrees are in force already.</summary>
    Limit = 4,

    /// <summary>The treasury holds less than its price.</summary>
    NoGold = 5,

    /// <summary>There is no finished settlement center to proclaim it from.</summary>
    NoCenter = 6,

    /// <summary>The party is lost.</summary>
    Over = 7,
}

/// <summary>
/// The chief's decrees (wave 5b, `04_critic.md` К28, plan раздел 7 К26–К31, ADR 0027): the ruler's levers with a visible price.
/// A decree is issued with <see cref="IssueEdictCommand"/> from a finished settlement center, paid at once from the treasury
/// (<see cref="EdictDef.Gold"/>), stays in force for <see cref="EdictDef.Hours"/> game hours and then rests for
/// <see cref="EdictDef.RestHours"/> before it can be issued again; at most <see cref="ChiefBalanceDef.EdictsInForce"/> are in force at
/// once. While in force its effects add to the talents' (<see cref="ChiefRules.Effect"/>: the tax, the drill, the militia, the
/// arrival chance, the building speed, the hero's sight and banner) — no system of its own, no random numbers. The record stays in
/// <see cref="ChiefState.Edicts"/> until its rest is over; the <c>chief</c> system reports the end of each decree and drops the rested
/// ones.
/// </summary>
public static class EdictRules
{
    /// <summary>Save, event and translation names of <see cref="EdictRefusal"/>, indexed by value.</summary>
    public static IReadOnlyList<string> RefusalNames { get; } = ["none", "unknown", "in_force", "resting", "limit", "no_gold", "no_center", "over"];

    /// <summary>Ticks of one game hour.</summary>
    public static long TicksPerHour(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
    }

    /// <summary>The record of the decree <paramref name="edictId"/> (in force or resting), or null.</summary>
    public static EdictRecord? RecordOf(Simulation sim, string edictId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        foreach (EdictRecord record in world.Chief.Edicts)
        {
            if (string.Equals(record.Edict, edictId, StringComparison.Ordinal))
            {
                return record;
            }
        }

        return null;
    }

    /// <summary>True while <paramref name="record"/> is in force.</summary>
    public static bool InForce(Simulation sim, EdictRecord record)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return record.UntilTick > sim.Tick;
    }

    /// <summary>Decrees in force now.</summary>
    public static int InForceCount(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int count = 0;
        foreach (EdictRecord record in sim.World?.Chief.Edicts ?? [])
        {
            count += record.UntilTick > sim.Tick ? 1 : 0;
        }

        return count;
    }

    /// <summary>The first tick <paramref name="record"/> may be issued again (its end plus its rest).</summary>
    public static long RestUntil(Simulation sim, EdictRecord record)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int rest = sim.Content.Chief.EdictOf(record.Edict)?.RestHours ?? 0;
        return record.UntilTick + (rest * TicksPerHour(sim));
    }

    /// <summary>Whether the decree <paramref name="edictId"/> can be issued now (see <see cref="EdictRefusal"/>).</summary>
    public static EdictRefusal Check(Simulation sim, string edictId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Chief.EdictOf(edictId) is not { } edict)
        {
            return EdictRefusal.Unknown;
        }

        if (world.Chief.Outcome == PartyRules.Defeat)
        {
            return EdictRefusal.Over;
        }

        if (RecordOf(sim, edictId) is { } record)
        {
            return InForce(sim, record) ? EdictRefusal.InForce : EdictRefusal.Resting;
        }

        if (InForceCount(sim) >= sim.Content.Chief.EdictsInForce)
        {
            return EdictRefusal.Limit;
        }

        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None || world.Buildings.Get(center).State == BuildingState.Constructing)
        {
            return EdictRefusal.NoCenter;
        }

        return Treasury.GoldOf(sim) < edict.Gold ? EdictRefusal.NoGold : EdictRefusal.None;
    }

    /// <summary>
    /// Executes <see cref="IssueEdictCommand"/>: pays the price from the treasury and puts the decree in force for its hours (an event
    /// and a log line). The refusal otherwise; nothing changes then.
    /// </summary>
    internal static EdictRefusal Issue(Simulation sim, string edictId)
    {
        EdictRefusal refusal = Check(sim, edictId);
        if (refusal != EdictRefusal.None)
        {
            return refusal;
        }

        GameWorld world = sim.World!;
        EdictDef edict = sim.Content.Chief.EdictOf(edictId)!;
        Treasury.Pay(sim, edict.Gold);
        world.Chief.EdictList.Add(new EdictRecord(edict.Id, sim.Tick, sim.Tick + (edict.Hours * TicksPerHour(sim))));
        world.Chief.EdictVersion++;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictIssued, edict.Id, string.Empty, edict.Hours);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief issues the decree {edict} for {hours} h ({gold} gold)",
            LogField.Of("edict", edict.Id), LogField.Of("hours", edict.Hours), LogField.Of("gold", edict.Gold));
        return EdictRefusal.None;
    }

    /// <summary>
    /// The <c>chief</c> system's part for the decrees, every tick while there is one: a decree whose end is this tick is reported as
    /// ended; a decree whose rest is over is dropped.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<EdictRecord> records = world.Chief.EdictList;
        for (int i = 0; i < records.Count;)
        {
            EdictRecord record = records[i];
            if (record.UntilTick == sim.Tick)
            {
                world.Chief.EdictVersion++;
                world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictEnded, record.Edict, string.Empty, 0);
                sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The decree {edict} ends", LogField.Of("edict", record.Edict));
            }

            if (sim.Tick >= RestUntil(sim, record))
            {
                records.RemoveAt(i);
                world.Chief.EdictVersion++;
                continue;
            }

            i++;
        }
    }
}
