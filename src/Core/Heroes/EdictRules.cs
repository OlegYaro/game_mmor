using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>Why a decree cannot be switched on, or the era's feast held, now (<see cref="EdictRules.Check"/>, <see cref="EdictRules.CheckFeast"/>).</summary>
public enum EdictRefusal : byte
{
    /// <summary>It can be done.</summary>
    None = 0,

    /// <summary>No such decree.</summary>
    Unknown = 1,

    /// <summary>The decree is on already, or the feast is in force.</summary>
    InForce = 2,

    // 3 and 4 were a decree's rest and the limit of decrees in force (cut in step 2, wave 2.4b, CUT-08); the numbers stay free.

    /// <summary>The treasury holds less than its price (a decree's first day, the feast's gold).</summary>
    NoGold = 5,

    /// <summary>There is no finished settlement center to proclaim it from.</summary>
    NoCenter = 6,

    /// <summary>The party is lost.</summary>
    Over = 7,

    /// <summary>The feast of a new era is not open: the settlement reached no new era since the last feast (wave 4b, Г9).</summary>
    FeastClosed = 8,
}

/// <summary>
/// The chief's decrees (wave 5b, `04_critic.md` К28, ADR 0027; step 2 wave 2.4b, CUT-08): the ruler's levers with a visible price. A
/// decree is a permanent toggle (<see cref="SetEdictCommand"/>): switching it on needs a finished settlement center and pays its first
/// day at once (<see cref="EdictDef.GoldPerDay"/>); every day then starts with its gold from the treasury, after the soldiers' wages
/// (<see cref="PayDay"/>), and a day the treasury cannot pay switches it off with <see cref="ChiefEventKind.EdictEnded"/> — no debt.
/// Switching off is free. While on, its effects add to the talents' (<see cref="ChiefRules.Effect"/>) — no system of its own, no
/// random numbers. Wave 4b (Г9): once per new era the chief may hold its feast (<see cref="HoldFeastCommand"/>, <see cref="EraFeastOpen"/>),
/// paid at once and in force for <see cref="EraFeastDef.Hours"/>; the <c>chief</c> system reports its end.
/// </summary>
public static class EdictRules
{
    /// <summary>The <see cref="ChiefEvent.Reason"/> of <see cref="ChiefEventKind.EdictIssued"/> for the feast of a new era (wave 4b, Г9).</summary>
    public const string EraFeastReason = "era_feast";

    /// <summary>The <see cref="ChiefEvent.Reason"/> of <see cref="ChiefEventKind.EdictEnded"/> when the treasury could not pay the day.</summary>
    public const string UnpaidReason = "unpaid";

    /// <summary>The save, event and translation name of <paramref name="refusal"/>.</summary>
    public static string RefusalName(EdictRefusal refusal) => refusal switch
    {
        EdictRefusal.None => "none",
        EdictRefusal.Unknown => "unknown",
        EdictRefusal.InForce => "in_force",
        EdictRefusal.NoGold => "no_gold",
        EdictRefusal.NoCenter => "no_center",
        EdictRefusal.Over => "over",
        EdictRefusal.FeastClosed => "feast_closed",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "Unknown refusal."),
    };

    /// <summary>
    /// True while the feast of a new era is open (wave 4b, Г9, 05_progression §3.1 «пир эпохи», `00_status` §2.H): the settlement's era is
    /// past the first one and past the last era whose feast was held (<see cref="EraFeastState"/>). Holding it holds the feast of this era.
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

    /// <summary>True while the decree <paramref name="edictId"/> is on.</summary>
    public static bool IsOn(Simulation sim, string edictId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Chief.Edicts.Contains(edictId, StringComparer.Ordinal);
    }

    /// <summary>True while the feast of an era is in force.</summary>
    public static bool FeastInForce(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Chief.FeastUntilTick > sim.Tick;
    }

    /// <summary>Gold the decrees that are on take from the treasury each day.</summary>
    public static int GoldPerDay(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int gold = 0;
        foreach (string id in sim.World?.Chief.Edicts ?? [])
        {
            gold += sim.Content.Chief.EdictOf(id)?.GoldPerDay ?? 0;
        }

        return gold;
    }

    /// <summary>Whether the decree <paramref name="edictId"/> can be switched on now (see <see cref="EdictRefusal"/>).</summary>
    public static EdictRefusal Check(Simulation sim, string edictId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is null || sim.Content.Chief.EdictOf(edictId) is not { } edict)
        {
            return EdictRefusal.Unknown;
        }

        return Proclaim(sim, IsOn(sim, edictId), open: true, edict.GoldPerDay);
    }

    /// <summary>Whether the feast of a new era can be held now (see <see cref="EdictRefusal"/>).</summary>
    public static EdictRefusal CheckFeast(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is null
            ? EdictRefusal.Unknown
            : Proclaim(sim, FeastInForce(sim), EraFeastOpen(sim), sim.Content.Chief.EraFeast.Gold);
    }

    /// <summary>
    /// Executes <see cref="SetEdictCommand"/>: on pays the first day and switches the decree on (an event and a log line); off switches it
    /// off for free (a decree that is off stays off). The refusal otherwise; nothing changes then.
    /// </summary>
    internal static EdictRefusal Set(Simulation sim, string edictId, bool on)
    {
        if (on)
        {
            EdictRefusal refusal = Check(sim, edictId);
            if (refusal != EdictRefusal.None)
            {
                return refusal;
            }

            EdictDef edict = sim.Content.Chief.EdictOf(edictId)!;
            GameWorld world = sim.World!;
            Treasury.Pay(sim, edict.GoldPerDay);
            List<string> list = world.Chief.EdictList;
            list.Add(edict.Id);
            list.Sort((a, b) => IndexOf(sim, a).CompareTo(IndexOf(sim, b)));
            world.Chief.EdictVersion++;
            world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictIssued, edict.Id, string.Empty, edict.GoldPerDay);
            sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief proclaims the decree {edict} ({gold} gold a day)",
                LogField.Of("edict", edict.Id), LogField.Of("gold", edict.GoldPerDay));
            return EdictRefusal.None;
        }

        if (sim.World is null || sim.Content.Chief.EdictOf(edictId) is null)
        {
            return EdictRefusal.Unknown;
        }

        if (IsOn(sim, edictId))
        {
            End(sim, sim.World, edictId, string.Empty);
        }

        return EdictRefusal.None;
    }

    /// <summary>
    /// Executes <see cref="HoldFeastCommand"/>: pays the feast, puts it in force for its hours and marks this era's feast held (an event and
    /// a log line). The refusal otherwise; nothing changes then.
    /// </summary>
    internal static EdictRefusal HoldFeast(Simulation sim)
    {
        EdictRefusal refusal = CheckFeast(sim);
        if (refusal != EdictRefusal.None)
        {
            return refusal;
        }

        GameWorld world = sim.World!;
        EraFeastDef feast = sim.Content.Chief.EraFeast;
        Treasury.Pay(sim, feast.Gold);
        world.EraFeast.FeastedEraOrder = Construction.CurrentEra(sim).Order;
        world.Chief.FeastUntilTick = sim.Tick + (feast.Hours * TicksPerHour(sim));
        world.Chief.EdictVersion++;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictIssued, EraFeastDef.Id, EraFeastReason, feast.Hours);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief holds the feast of the era for {hours} h ({gold} gold)",
            LogField.Of("hours", feast.Hours), LogField.Of("gold", feast.Gold));
        return EdictRefusal.None;
    }

    /// <summary>
    /// The economy's part at the start of every day, after the soldiers' wages: each decree that is on, in data order, takes its gold
    /// from the treasury; one the treasury cannot pay is switched off (no debt).
    /// </summary>
    internal static void PayDay(Simulation sim, GameWorld world)
    {
        List<string> on = world.Chief.EdictList;
        for (int i = 0; i < on.Count;)
        {
            string id = on[i];
            int gold = sim.Content.Chief.EdictOf(id)?.GoldPerDay ?? 0;
            if (world.Treasury >= gold)
            {
                Treasury.Pay(sim, gold);
                i++;
                continue;
            }

            End(sim, world, id, UnpaidReason);
        }
    }

    /// <summary>The <c>chief</c> system's part, every tick while the feast is in force: its end is reported in its tick.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (sim.Tick < world.Chief.FeastUntilTick)
        {
            return;
        }

        world.Chief.FeastUntilTick = -1;
        world.Chief.EdictVersion++;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictEnded, EraFeastDef.Id, string.Empty, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The feast of the era ends");
    }

    // The common checks of a decree switched on and of the feast: the party, the decree or feast already on, the feast's era, the
    // center, the gold.
    private static EdictRefusal Proclaim(Simulation sim, bool inForce, bool open, int gold)
    {
        GameWorld world = sim.World!;
        if (world.Chief.Outcome == PartyRules.Defeat)
        {
            return EdictRefusal.Over;
        }

        if (inForce)
        {
            return EdictRefusal.InForce;
        }

        if (!open)
        {
            return EdictRefusal.FeastClosed;
        }

        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None || world.Buildings.Get(center).State == BuildingState.Constructing)
        {
            return EdictRefusal.NoCenter;
        }

        return Treasury.GoldOf(sim) < gold ? EdictRefusal.NoGold : EdictRefusal.None;
    }

    // Switches the decree off: an event (with the reason: empty when the chief did it) and a log line.
    private static void End(Simulation sim, GameWorld world, string edictId, string reason)
    {
        world.Chief.EdictList.Remove(edictId);
        world.Chief.EdictVersion++;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.EdictEnded, edictId, reason, 0);
        sim.Log.Write(sim.Tick, reason.Length == 0 ? LogLevel.Info : LogLevel.Warning, ChiefRules.LogCategory, "The decree {edict} is off{why}",
            LogField.Of("edict", edictId), LogField.Of("why", reason.Length == 0 ? string.Empty : ": the treasury cannot pay the day"));
    }

    private static int IndexOf(Simulation sim, string edictId)
    {
        IReadOnlyList<EdictDef> edicts = sim.Content.Chief.Edicts;
        for (int i = 0; i < edicts.Count; i++)
        {
            if (string.Equals(edicts[i].Id, edictId, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return edicts.Count;
    }
}

/// <summary>
/// The feast of a new era (wave 4b, Г9, <see cref="EdictRules.EraFeastOpen"/>): the order of the last era whose feast was held. Part of the
/// <c>pois</c> hash after the chief, only once a feast was held, and saved as a tail block of format v25 (the era's id, <see cref="Write"/>,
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
