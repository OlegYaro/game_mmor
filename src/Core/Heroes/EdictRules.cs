using Core.Buildings;
using Core.Content;
using Core.Determinism;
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
/// ones. Wave 4b (Г9): at a new era its feast comes out of turn (<see cref="EraFeastOpen"/>).
/// </summary>
public static class EdictRules
{
    /// <summary>The <see cref="ChiefEvent.Reason"/> of <see cref="ChiefEventKind.EdictIssued"/> for the feast of a new era (wave 4b, Г9).</summary>
    public const string EraFeastReason = "era_feast";

    /// <summary>Save, event and translation names of <see cref="EdictRefusal"/>, indexed by value.</summary>
    public static IReadOnlyList<string> RefusalNames { get; } = ["none", "unknown", "in_force", "resting", "limit", "no_gold", "no_center", "over"];

    /// <summary>
    /// True while the feast of a new era is open (wave 4b, Г9, 05_progression §3.1 «пир эпохи», `00_status` §2.H): the settlement's era is
    /// past the first one and past the last era whose feast was held (<see cref="EraFeastState"/>). A decree with <see cref="EdictDef.EraFeast"/>
    /// may then be issued out of turn — past its rest and the limit of decrees in force; issuing it holds the feast of this era.
    /// </summary>
    public static bool EraFeastOpen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world
            && Construction.CurrentEra(sim).Order > Math.Max(sim.Content.Eras[0].Order, world.EraFeast.FeastedEraOrder);
    }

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

        // Wave 4b (Г9): the feast of a new era comes out of turn — past its rest and the limit of decrees in force.
        bool eraFeast = edict.EraFeast && EraFeastOpen(sim);
        if (RecordOf(sim, edictId) is { } record && (InForce(sim, record) || !eraFeast))
        {
            return InForce(sim, record) ? EdictRefusal.InForce : EdictRefusal.Resting;
        }

        if (!eraFeast && InForceCount(sim) >= sim.Content.Chief.EdictsInForce)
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
        bool eraFeast = edict.EraFeast && EraFeastOpen(sim);
        Treasury.Pay(sim, edict.Gold);
        if (eraFeast)
        {
            // Wave 4b (Г9): the feast of this era is held; a resting record of it gives way to the new one.
            world.EraFeast.FeastedEraOrder = Construction.CurrentEra(sim).Order;
            world.Chief.EdictList.RemoveAll(r => string.Equals(r.Edict, edict.Id, StringComparison.Ordinal));
        }

        world.Chief.EdictList.Add(new EdictRecord(edict.Id, sim.Tick, sim.Tick + (edict.Hours * TicksPerHour(sim))));
        world.Chief.EdictVersion++;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictIssued, edict.Id, eraFeast ? EraFeastReason : string.Empty, edict.Hours);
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

/// <summary>
/// The feast of a new era (wave 4b, Г9, <see cref="EdictRules.EraFeastOpen"/>): the order of the last era whose feast was held. Part of the
/// <c>pois</c> hash after the charter, only once a feast was held, and saved as a tail block of format v25 (the era's id, <see cref="Write"/>,
/// <see cref="Read"/>) whose natural default is «no feast of an era yet».
/// </summary>
public sealed class EraFeastState : IStateHashable
{
    /// <summary>Marks the block in the <c>pois</c> hash.</summary>
    public const int HashMarker = -472;

    /// <summary>The <see cref="EraDef.Order"/> of the last era whose feast was held; 0 before the first.</summary>
    public int FeastedEraOrder { get; internal set; }

    /// <summary>True before the first feast of an era: the state of every game before wave 4b.</summary>
    public bool IsDefault => FeastedEraOrder == 0;

    /// <summary>Writes <see cref="HashMarker"/> and the era's order; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(FeastedEraOrder);
    }

    /// <summary>The save block, the id of the era whose feast was held, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public string? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsDefault ? null : content.Eras.First(e => e.Order == FeastedEraOrder).Id;
    }

    /// <summary>
    /// Loads the save block <paramref name="era"/> into <paramref name="sim"/>'s feast of an era after its world is restored; null for none.
    /// Refused, with no feast held, when it names no era of the data.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, string? era)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return era is null ? null : "a feast of an era in a simulation without a world";
        }

        world.EraFeast.FeastedEraOrder = 0;
        if (era is null)
        {
            return null;
        }

        if (!sim.Content.TryGet(era, out EraDef def))
        {
            return $"feast of the era '{era}': no such era";
        }

        world.EraFeast.FeastedEraOrder = def.Order;
        return null;
    }
}
