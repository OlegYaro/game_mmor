using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Factions;
using Core.Logging;
using Core.Siege.Assault;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// A captive becomes a witness (concept rework step 3b, wave 3б.6, A2-20; <c>data/balance/captives.json</c>): the player asks it once
/// (<see cref="CaptiveOrderCommand"/> with <see cref="CaptiveOrder.Intimidate"/>, <see cref="CaptiveOrder.Bribe"/> or <see cref="CaptiveOrder.Feed"/>), and
/// its answer goes into the investigation of the camp it came from (<see cref="SearchRules.OnCaptiveAnswer"/>).
/// </summary>
/// <remarks>
/// <para><b>The ways.</b> Intimidated, it answers at once, as true as <see cref="CaptivesBalanceDef.IntimidateAccuracy"/>, and the relation with its
/// faction gets <see cref="CaptivesBalanceDef.IntimidatedReason"/> (−5). Bribed with <see cref="CaptivesBalanceDef.BribeGold"/> gold of the treasury, it
/// answers after <see cref="CaptivesBalanceDef.BribeHours"/> game hours, as true as <see cref="CaptivesBalanceDef.BribeAccuracy"/>. Fed, it answers after
/// <see cref="CaptivesBalanceDef.FeedDays"/> game days, as true as <see cref="CaptivesBalanceDef.FeedAccuracy"/>, and the relation gets
/// <see cref="CaptivesBalanceDef.FedReason"/> (+3). One captive, one interrogation (<see cref="AlreadyAsked"/>); an answer that would come after the captive
/// is let go is refused (<see cref="NoTime"/>); while its answer is to come it is neither set free nor handed back
/// (<see cref="CaptiveRules.Answering"/>). The answers due come in the hourly pass of the factions, before the captives held their days go home.</para>
/// <para><b>The answer</b> (<see cref="FactionEventKind.CaptiveAnswered"/>). Its clan (a brand, always true); the distance from the town's center to its
/// camp, off by at most <c>1000 − accuracy</c> thousandths, within <see cref="SearchDef.DistanceBandPermille"/> widened as far as the camp needs; the
/// biome of the camp's tile and the fighters of the camp (off like the distance), each told with the chance of the accuracy. The letter names the
/// distance in game hours of the raiders' march (<see cref="RaidBalanceDef.StrategicTicksPerTile"/>).</para>
/// <para><b>The cunning clan</b> (<see cref="CaptivesBalanceDef.CunningPersonality"/>, the camp's character <see cref="AssaultCommander.PersonalityOf"/>)
/// lies about the distance with <see cref="CaptivesBalanceDef.CunningLiePermille"/>: the band is set just off the camp (beyond it by the way's own error),
/// not widened. Its captive's distance and biome are «the captive's words» (<see cref="SearchRules.IsUnverified"/>): kept, but they cross nothing out, so
/// the investigation never loses its camp to a lie.</para>
/// <para>Integers only; every roll is a hash of the seed, a salt, the captive's number and the tick it was taken (<see cref="Roll"/>).</para>
/// </remarks>
public static class Interrogation
{
    /// <summary>Refusal: the captive was asked already (one captive, one interrogation).</summary>
    public const string AlreadyAsked = "already_asked";

    /// <summary>Refusal of a bribe: the treasury holds less than <see cref="CaptivesBalanceDef.BribeGold"/>.</summary>
    public const string NoGold = "no_gold";

    /// <summary>Refusal: the answer would come when the captive is let go already.</summary>
    public const string NoTime = "no_time";

    private const int Permille = 1000;
    private const ulong AnswerSalt = 0xA54F_F53A_5F1D_36F1UL;

    /// <summary>How true an answer of <paramref name="way"/> is, in thousandths (0 for <see cref="InterrogationWay.None"/>).</summary>
    public static int AccuracyOf(CaptivesBalanceDef rules, InterrogationWay way)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return way switch
        {
            InterrogationWay.Intimidate => rules.IntimidateAccuracy,
            InterrogationWay.Bribe => rules.BribeAccuracy,
            InterrogationWay.Feed => rules.FeedAccuracy,
            _ => 0,
        };
    }

    /// <summary>Ticks from the question to the answer of <paramref name="way"/>: none when intimidated, the bribe's hours, the food's days.</summary>
    public static long DelayOf(Simulation sim, InterrogationWay way)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CaptivesBalanceDef rules = sim.Content.Captives;
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        return way switch
        {
            InterrogationWay.Bribe => rules.BribeHours * perHour,
            InterrogationWay.Feed => (long)rules.FeedDays * sim.Calendar.TicksPerDay,
            _ => 0,
        };
    }

    /// <summary>True when the camp <paramref name="source"/> has the character that lies and notices the tail (<see cref="CaptivesBalanceDef.CunningPersonality"/>).</summary>
    public static bool IsCunning(Simulation sim, int source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return source > 0 && sim.Content.Assault.Personalities.Count > 0
            && string.Equals(AssaultCommander.PersonalityOf(sim, source).Id, sim.Content.Captives.CunningPersonality, StringComparison.Ordinal);
    }

    /// <summary>
    /// Why asking captive <paramref name="captive"/> by <paramref name="way"/> would be refused now (<see cref="CaptiveRules.UnknownOrder"/>,
    /// <see cref="CaptiveRules.NoCaptive"/>, <see cref="AlreadyAsked"/>, <see cref="Scouting.CampGone"/> when its camp is gone or unknown,
    /// <see cref="NoGold"/>, <see cref="NoTime"/>), or null (read only).
    /// </summary>
    public static string? WhyNot(Simulation sim, int captive, InterrogationWay way)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (way == InterrogationWay.None || !Enum.IsDefined(way))
        {
            return CaptiveRules.UnknownOrder;
        }

        if (!CaptiveRules.TryGet(sim, captive, out CaptiveRecord c))
        {
            return CaptiveRules.NoCaptive;
        }

        if (c.Way != InterrogationWay.None)
        {
            return AlreadyAsked;
        }

        if (!StrategicSettlements.TryGet(sim.World!, c.Source, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            return Scouting.CampGone;
        }

        if (way == InterrogationWay.Bribe && sim.World!.Treasury < sim.Content.Captives.BribeGold)
        {
            return NoGold;
        }

        long delay = DelayOf(sim, way);
        return delay > 0 && sim.Tick + delay >= CaptiveRules.ReleaseTickOf(sim, c) ? NoTime : null;
    }

    /// <summary>Executes the question of <see cref="CaptiveOrderCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Ask(Simulation sim, int captive, InterrogationWay way)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WhyNot(sim, captive, way) is { } why)
        {
            CaptiveRules.Refuse(sim, captive, why);
            return;
        }

        GameWorld world = sim.World!;
        CaptivesBalanceDef rules = sim.Content.Captives;
        CaptiveRules.TryGet(sim, captive, out CaptiveRecord c);
        if (way == InterrogationWay.Bribe)
        {
            Treasury.Pay(sim, rules.BribeGold);
        }

        int shift = way switch
        {
            InterrogationWay.Intimidate => CaptiveRules.AddRelation(sim, c, rules.IntimidatedReason),
            InterrogationWay.Feed => CaptiveRules.AddRelation(sim, c, rules.FedReason),
            _ => 0,
        };
        long delay = DelayOf(sim, way);
        CaptiveRecord asked = c with { Way = way, AnswerTick = delay > 0 ? sim.Tick + delay : FactionTable.Never };
        CaptiveRules.Set(world, asked);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Captive {id} of camp {camp} is asked ({way}): relation {shift}, answers at {tick}",
            LogField.Of("id", c.Id), LogField.Of("camp", c.Source), LogField.Of("way", CaptiveOrderNames.Ways[(int)way]), LogField.Of("shift", shift),
            LogField.Of("tick", sim.Tick + delay));
        if (delay == 0)
        {
            Answer(sim, world, asked);
        }
    }

    /// <summary>The hourly pass (see the class remarks): every captive whose answer is due answers, in number order.</summary>
    internal static void AnswerDue(Simulation sim, GameWorld world)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            CaptiveRecord c = captives[i];
            if (c.Holder == FactionIds.Player && c.Answering && sim.Tick >= c.AnswerTick)
            {
                Answer(sim, world, c);
            }
        }
    }

    /// <summary>
    /// The distance a captive names (see the class remarks): the true <paramref name="distance"/> off by the roll <paramref name="errorRoll"/>
    /// (0…2 × (1000 − accuracy)) thousandths around it, at least 1 tile; with <paramref name="lie"/> set just off the band
    /// <paramref name="band"/> around the truth — beyond it when <paramref name="far"/>, short of it otherwise; and the band that goes with it
    /// (widened to hold the truth unless it lies). A lie that cannot be told (a band too wide, a camp too near) is the truth.
    /// </summary>
    public static (int Told, int Band) Tell(int distance, int accuracy, int errorRoll, int band, bool lie, bool far)
    {
        long truth = Math.Max(1, distance);
        long spread = Permille - Math.Clamp(accuracy, 0, Permille);
        long error = spread == 0 ? 0 : Math.Clamp(errorRoll, 0, (int)(2 * spread)) - spread;
        long told = Math.Max(1, truth + (truth * error / Permille));
        long beyond = (truth * spread / Permille) + 1;
        if (lie && far)
        {
            long lied = band < Permille ? (truth * Permille / (Permille - band)) + beyond : 0;
            if (lied > 0 && !Within(truth, lied, band))
            {
                return ((int)Math.Min(int.MaxValue, lied), band);
            }
        }
        else if (lie)
        {
            long lied = (truth * Permille / (Permille + band)) - beyond;
            if (lied >= 1 && !Within(truth, lied, band))
            {
                return ((int)lied, band);
            }
        }

        long held = band;
        if (!Within(truth, told, band))
        {
            held = ((Math.Abs(truth - told) * Permille) + told - 1) / told;
        }

        return ((int)Math.Min(int.MaxValue, told), (int)Math.Min(int.MaxValue, held));
    }

    // The answer of captive `c` (see the class remarks): the event, then its words for the investigation.
    private static void Answer(Simulation sim, GameWorld world, CaptiveRecord c)
    {
        CaptiveRules.Set(world, c with { AnswerTick = FactionTable.Never });
        CaptivesBalanceDef rules = sim.Content.Captives;
        string way = CaptiveOrderNames.Ways[(int)c.Way];
        if (!StrategicSettlements.TryGet(world, c.Source, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveAnswered, c.Origin, c.Source, way, 0, -1, CompassDirection.North, c.Id);
            return;
        }

        int accuracy = AccuracyOf(rules, c.Way);
        int spread = Permille - accuracy;
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        long dx = camp.X - cx;
        long dy = camp.Y - cy;
        int distance = (int)Math.Max(1, RaidParty.ISqrt((dx * dx) + (dy * dy)));
        bool cunning = IsCunning(sim, c.Source);
        bool lie = cunning && Roll(sim, c, 2, Permille) < rules.CunningLiePermille;
        int band = sim.Content.Campaign.Scouting?.Search?.DistanceBandPermille ?? 0;
        (int told, int held) = Tell(distance, accuracy, Roll(sim, c, 1, (2 * spread) + 1), band, lie, Roll(sim, c, 3, 2) == 0);
        int biome = Roll(sim, c, 4, Permille) < accuracy ? (int)world.Map.Terrain.GetBiome(camp.X, camp.Y) : -1;
        int fighters = -1;
        if (Roll(sim, c, 5, Permille) < accuracy && Scouting.Look(sim, camp) is { } seen)
        {
            long count = (seen.GarrisonLow + seen.GarrisonHigh) / 2;
            long error = spread == 0 ? 0 : Roll(sim, c, 6, (2 * spread) + 1) - spread;
            fighters = (int)Math.Max(0, count + (count * error / Permille));
        }

        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        int hours = (int)Math.Max(1, Math.Min(int.MaxValue, ((long)told * sim.Content.Raids.StrategicTicksPerTile) + perHour - 1) / perHour);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveAnswered, c.Origin, camp.Id, way, hours, fighters, CompassDirection.North, c.Id);
        SearchRules.OnCaptiveAnswer(sim, world, camp.Id, told, held, biome, cunning);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory,
            "Captive {id} answers ({way}): camp {camp} at {told} tiles (truly {distance}, band {band}){lie}, biome {biome}, fighters {fighters}",
            LogField.Of("id", c.Id), LogField.Of("way", way), LogField.Of("camp", camp.Id), LogField.Of("told", told), LogField.Of("distance", distance),
            LogField.Of("band", held), LogField.Of("lie", lie ? " — a lie" : string.Empty), LogField.Of("biome", biome), LogField.Of("fighters", fighters));
    }

    // True when `truth` lies within `band` thousandths of `told` (the same test as SearchRules.Holds for a distance).
    private static bool Within(long truth, long told, long band) => Math.Abs(truth - told) * Permille <= told * band;

    // 0…range−1 from the seed, the salt, the captive's number, the tick it was taken and `k`.
    private static int Roll(Simulation sim, CaptiveRecord c, int k, int range) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(AnswerSalt ^ ((ulong)(uint)c.Id * SplitMix64.Gamma) ^ (ulong)c.TakenTick ^ SplitMix64.Mix((ulong)k)))
            % (ulong)Math.Max(1, range));
}
