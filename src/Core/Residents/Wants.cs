using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Sim;

namespace Core.Residents;

/// <summary>One trade as the residents window shows it (<see cref="Wants.Capture"/>).</summary>
/// <param name="Index">Index in <see cref="LaborBalanceDef.Wants"/>.</param>
/// <param name="Profession">The trade's profession id.</param>
/// <param name="Want">The player's "want N", or the automatic one now (<paramref name="Auto"/>).</param>
/// <param name="Have">Residents of the trade now (leaving ones not counted).</param>
/// <param name="Limit">The trade's stock limit, or null.</param>
/// <param name="Auto">True while the want follows <see cref="WantDef.PerResidents"/> (one per that many residents).</param>
public readonly record struct WantView(int Index, string Profession, int Want, int Have, StockLimitView? Limit, bool Auto = false);

/// <summary>
/// The player's "want N" per trade and the laborers' pool (wave 1b, ECO-001, CTRL-001, CTRL-002; replaces the automatic
/// profession pattern <c>lumberjack, farmer, stonemason</c>). A newcomer takes the trade that is short and whose stock is
/// furthest below its limit, or joins the laborers when no trade is short (<see cref="ProfessionForNewcomer"/>). Every tick
/// the trades are balanced (<see cref="Balance"/>): a trade short of its want takes a resident beyond another trade's want
/// first ("Farmer Eilin is a stonemason now, as you wanted"), then a free laborer, the best at the trade's skill first; the
/// rest beyond a want go back to the laborers. Each change is a <see cref="ResidentEventKind.ProfessionChanged"/> event. The
/// wants are state (<see cref="GameWorld.Wants"/>, format v22); a change the player makes by hand ("+", "−", a picked
/// resident, the residents window) moves the wants along so the balance never undoes it. A trade with
/// <see cref="WantDef.PerResidents"/> starts automatic (farmers: one per six residents, the owner's rule of 27.10.2026): its
/// want follows the population and is a floor until the player sets a number.
/// </summary>
public static class Wants
{
    /// <summary>Below this fill of its stock limit (thousandths of the hold) an automatic want is half as large again.</summary>
    public const int ShortFillPermille = 500;

    /// <summary>The wants of a new game (the data's defaults, in data order).</summary>
    public static int[] DefaultWants(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Labor.Wants.Select(w => w.Default).ToArray();
    }

    /// <summary>True when <paramref name="profession"/> is the laborers' (<see cref="LaborBalanceDef.LaborerProfession"/>).</summary>
    public static bool IsLaborer(ContentCatalog content, DefId profession)
    {
        ArgumentNullException.ThrowIfNull(content);
        return profession.Value >= 1 && profession.Value <= content.Count
            && string.Equals(content.Get(profession).Id, content.Labor.LaborerProfession, StringComparison.Ordinal);
    }

    /// <summary>The laborers' profession id.</summary>
    public static DefId LaborerId(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.TryGetId(content.Labor.LaborerProfession, out DefId id)
            ? id
            : throw new InvalidOperationException($"The laborers' profession '{content.Labor.LaborerProfession}' is not in the content.");
    }

    /// <summary>Residents of <paramref name="profession"/> now: everybody but the leaving.</summary>
    public static int CountOf(GameWorld world, DefId profession)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            count += resident.Profession == profession && resident.State != ResidentState.Leaving ? 1 : 0;
        }

        return count;
    }

    /// <summary>Every trade with its want, the residents it has and its stock limit.</summary>
    public static IReadOnlyList<WantView> Capture(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        LaborBalanceDef labor = sim.Content.Labor;
        IReadOnlyList<StockLimitView> limits = StockLimits.Capture(sim);
        var views = new WantView[labor.Wants.Count];
        for (int i = 0; i < views.Length; i++)
        {
            WantDef def = labor.Wants[i];
            int have = sim.World is { } world && sim.Content.TryGetId(def.Profession, out DefId id) ? CountOf(world, id) : 0;
            int limit = labor.LimitIndexOf(def.Limit);
            views[i] = new WantView(i, def.Profession, WantOf(sim, i), have, limit >= 0 ? limits[limit] : null, IsAuto(sim, i));
        }

        return views;
    }

    /// <summary>
    /// The want of trade <paramref name="index"/> now: the player's number, or the automatic want — one per
    /// <see cref="WantDef.PerResidents"/> residents (leaving ones not counted; for the trade whose hold is days of food the
    /// soldiers' extra food counts as more residents, wave 3), rounded up, and half as many again while the trade's stock is
    /// below <see cref="ShortFillPermille"/> of its hold (0 without a world).
    /// </summary>
    public static int WantOf(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int stored = sim.World is { } world && index < world.Wants.Count ? world.Wants[index] : sim.Content.Labor.Wants[index].Default;
        return stored != LaborBalanceDef.AutoWant ? stored : AutoWantOf(sim, index);
    }

    /// <summary>True while trade <paramref name="index"/> follows its automatic want.</summary>
    public static bool IsAuto(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int stored = sim.World is { } world && index < world.Wants.Count ? world.Wants[index] : sim.Content.Labor.Wants[index].Default;
        return stored == LaborBalanceDef.AutoWant;
    }

    // One of the trade per PerResidents residents, rounded up.
    private static int AutoWantOf(Simulation sim, int index)
    {
        int per = sim.Content.Labor.Wants[index].PerResidents;
        if (per <= 0 || sim.World is not { } world)
        {
            return 0;
        }

        int residents = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            residents += resident.State != ResidentState.Leaving ? 1 : 0;
        }

        // Wave 3 (К8): the trade that feeds counts mouths, not heads — a soldier eats a resident's share and more.
        int food = sim.Content.Economy.FoodPerResidentPerDay;
        int fed = sim.Content.Labor.LimitIndexOf(sim.Content.Labor.Wants[index].Limit);
        if (fed >= 0 && sim.Content.Labor.StockLimits[fed].IsFoodDays && food > 0)
        {
            long extra = FoodSupply.ArmyFoodPerDay(sim);
            residents += (int)((extra + food - 1) / food);
        }

        // While the trade's stock is below half its hold (food for fewer than three days), half as many again: the margin a
        // raid's theft or a hungry, slower week eats (the extra residents stay: the automatic want is a floor).
        int want = (residents + per - 1) / per;
        int limit = sim.Content.Labor.LimitIndexOf(sim.Content.Labor.Wants[index].Limit);
        if (limit >= 0 && StockLimits.FillPermille(sim, limit) < ShortFillPermille)
        {
            want += (want + 1) / 2;
        }

        return Math.Min(sim.Content.Labor.MaxWant, want);
    }

    // Most residents trade `index` keeps before the rest go back to the laborers: the want, or no bound while it is automatic
    // (the automatic want is a floor: a resident the player put into the trade by hand stays).
    private static int KeepOf(Simulation sim, int index) => IsAuto(sim, index) ? int.MaxValue : WantOf(sim, index);

    /// <summary>
    /// The profession of a newcomer: the trade that is short of its want and ranks first (<see cref="ShortTrades"/>), else the
    /// laborers'. An automatic trade whose <see cref="WantDef.MinLaborers"/> are not there yet is passed over: the newcomer
    /// fills the laborers first (step 1, P0-01).
    /// </summary>
    public static DefId ProfessionForNewcomer(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        int[] counts = Counts(sim, world);
        int free = FreeLaborers(sim, world);
        foreach (int trade in ShortTrades(sim, counts))
        {
            // Step 1 (P0-01): an automatic trade with a floor of free laborers lets the newcomer fill the laborers first (as many as
            // the floor and the trades without one still need: they take theirs from the laborers).
            if (Floor(sim, trade) == 0 || free - Unfloored(sim, counts) >= Floor(sim, trade))
            {
                return TradeId(sim.Content, trade);
            }
        }

        return LaborerId(sim.Content);
    }

    /// <summary>
    /// Free laborers now: residents of the laborers' profession who are neither leaving nor away (the pool the trades and the
    /// workshops take from).
    /// </summary>
    public static int FreeLaborers(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        DefId laborer = LaborerId(sim.Content);
        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            count += resident.Profession == laborer && resident.State is not (ResidentState.Leaving or ResidentState.Travelling) ? 1 : 0;
        }

        return count;
    }

    // True when trade `index` may take one of `free` free laborers now (step 1, P0-01): always for a trade without a floor (a
    // number the player set, an automatic want without MinLaborers); a floored automatic want only while its MinLaborers stay
    // after the trades without a floor got the laborers they are still short of (they go first: food before wood).
    private static bool MayTakeLaborer(Simulation sim, int index, int free, int unfloored) =>
        free > 0 && (Floor(sim, index) == 0 || free - unfloored > Floor(sim, index));

    // The floor of free laborers of trade `index`: its MinLaborers while its want is automatic, else 0.
    private static int Floor(Simulation sim, int index) => IsAuto(sim, index) ? sim.Content.Labor.Wants[index].MinLaborers : 0;

    // Residents the trades without a floor are still short of.
    private static int Unfloored(Simulation sim, int[] counts)
    {
        int missing = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            missing += Floor(sim, i) == 0 ? Math.Max(0, WantOf(sim, i) - counts[i]) : 0;
        }

        return missing;
    }

    /// <summary>
    /// Executes <see cref="SetWantCommand"/>: the want of trade <paramref name="profession"/> becomes <paramref name="count"/>
    /// (0..<see cref="LaborBalanceDef.MaxWant"/>, or <see cref="LaborBalanceDef.AutoWant"/> for a trade with an automatic want);
    /// the trades are balanced in this tick (the residents system runs after the commands). Ignored (logged) without a world,
    /// for a profession that is no trade or a count out of range.
    /// </summary>
    public static void OrderSet(Simulation sim, string profession, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        LaborBalanceDef labor = sim.Content.Labor;
        int index = labor.WantIndexOf(profession ?? string.Empty);
        bool auto = index >= 0 && count == LaborBalanceDef.AutoWant && labor.Wants[index].PerResidents > 0;
        if (sim.World is not { } world || index < 0 || ((count < 0 || count > labor.MaxWant) && !auto))
        {
            Log(sim, LogLevel.Warning, $"{SetWantCommand.KindName} ignored: '{profession}' {count} is not a trade with a want 0..{labor.MaxWant} (or -1 for an automatic one)");
            return;
        }

        world.SetWant(index, count);
        Log(sim, LogLevel.Info, $"want {profession}: {count}");
    }

    /// <summary>
    /// After a change the player made by hand (<paramref name="from"/> → <paramref name="to"/>), the wants follow it: the new
    /// trade's want covers its residents now; the old trade's want is no more than its residents now when the resident went
    /// back to the laborers. So the balance never takes back what the player just did, and a trade the player took somebody
    /// from for a workshop or the army is filled up again from the laborers.
    /// </summary>
    internal static void FollowHand(Simulation sim, GameWorld world, DefId from, DefId to)
    {
        LaborBalanceDef labor = sim.Content.Labor;
        int old = labor.WantIndexOf(sim.Content.Get(from).Id);
        int now = labor.WantIndexOf(sim.Content.Get(to).Id);
        // An automatic want stays automatic: it is a floor, so a resident put in by hand stays and one taken out is replaced.
        // The old trade's want drops only when the resident went back to the laborers ("−"), else a free laborer — maybe the
        // same one — would be made that trade again at once; one taken into a workshop or the army is replaced from the pool.
        if (old >= 0 && from != to && world.Wants[old] != LaborBalanceDef.AutoWant && IsLaborer(sim.Content, to))
        {
            world.SetWant(old, Math.Min(world.Wants[old], CountOf(world, from)));
        }

        if (now >= 0 && world.Wants[now] != LaborBalanceDef.AutoWant)
        {
            world.SetWant(now, Math.Min(labor.MaxWant, Math.Max(world.Wants[now], CountOf(world, to))));
        }
    }

    /// <summary>
    /// Every tick (residents system): while a trade is short of its want and a resident beyond another trade's want or a free
    /// laborer can take it, the best of them does (beyond-want residents first, then laborers; out of a crew, empty-handed and
    /// idle first, then the best at the trade's skill, ties to the lower id); then the residents still beyond a want go back to
    /// the laborers (out of a crew first, the worst at the trade's skill first, ties to the higher id). Leaving and travelling
    /// residents never change. An automatic want with <see cref="WantDef.MinLaborers"/> never takes a laborer that would leave
    /// fewer free laborers (step 1, P0-01); the next short trade may still take one.
    /// </summary>
    internal static void Balance(Simulation sim)
    {
        if (sim.World is not { } world || world.Wants.Count == 0)
        {
            return;
        }

        int[] counts = Counts(sim, world);
        DefId laborer = LaborerId(sim.Content);
        int free = FreeLaborers(sim, world);
        int guard = world.Residents.Count + 1;
        while (guard-- > 0)
        {
            // The short trades in rank order: the first one somebody may take (a trade whose floor of free laborers is reached
            // takes only a resident beyond another trade's want, step 1, P0-01).
            EntityId taker = EntityId.None;
            int trade = -1;
            List<int> shortTrades = ShortTrades(sim, counts);
            int unfloored = shortTrades.Count == 0 ? 0 : Unfloored(sim, counts);
            foreach (int shortTrade in shortTrades)
            {
                taker = PickTaker(sim, world, counts, laborer, shortTrade, MayTakeLaborer(sim, shortTrade, free, unfloored));
                if (taker != EntityId.None)
                {
                    trade = shortTrade;
                    break;
                }
            }

            if (taker != EntityId.None)
            {
                free -= world.Residents.Get(taker).Profession == laborer ? 1 : 0;
                Move(sim, world, counts, taker, trade);
                continue;
            }

            int surplus = SurplusTrade(sim, counts);
            EntityId leaver = surplus < 0 ? EntityId.None : PickLeaver(sim, world, surplus);
            if (leaver == EntityId.None)
            {
                return;
            }

            free++;
            Move(sim, world, counts, leaver, -1);
        }
    }

    // The resident takes trade `trade` (-1: the laborers) and the counts follow.
    private static void Move(Simulation sim, GameWorld world, int[] counts, EntityId entity, int trade)
    {
        DefId from = world.Residents.Get(entity).Profession;
        int old = sim.Content.Labor.WantIndexOf(sim.Content.Get(from).Id);
        if (old >= 0)
        {
            counts[old]--;
        }

        if (trade >= 0)
        {
            counts[trade]++;
        }

        DefId to = trade >= 0 ? TradeId(sim.Content, trade) : LaborerId(sim.Content);
        JobRules.ChangeTrade(sim, world, entity, sim.Content.Get<ProfessionDef>(to), ProfessionChange.Want);
    }

    // Residents of every trade, in data order.
    private static int[] Counts(Simulation sim, GameWorld world)
    {
        IReadOnlyList<WantDef> wants = sim.Content.Labor.Wants;
        int[] counts = new int[wants.Count];
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = CountOf(world, TradeId(sim.Content, i));
        }

        return counts;
    }

    // The trades short of their want, the first to go first: its stock furthest below its limit (FillPermille), then the most
    // residents short, then data order; empty when none is short.
    private static List<int> ShortTrades(Simulation sim, int[] counts)
    {
        IReadOnlyList<WantDef> wants = sim.Content.Labor.Wants;
        var trades = new List<(int Fill, int Gap, int Index)>(counts.Length);
        for (int i = 0; i < counts.Length; i++)
        {
            int gap = WantOf(sim, i) - counts[i];
            if (gap > 0)
            {
                int limit = sim.Content.Labor.LimitIndexOf(wants[i].Limit);
                trades.Add((limit >= 0 ? StockLimits.FillPermille(sim, limit) : 500, -gap, i));
            }
        }

        trades.Sort();
        return trades.ConvertAll(t => t.Index);
    }

    // The first trade (data order) with more residents than it keeps; -1 when none.
    private static int SurplusTrade(Simulation sim, int[] counts)
    {
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] > KeepOf(sim, i))
            {
                return i;
            }
        }

        return -1;
    }

    // Who takes trade `trade`: a resident beyond another trade's want first, then a free laborer while `laborers` allows one
    // (see Balance).
    private static EntityId PickTaker(Simulation sim, GameWorld world, int[] counts, DefId laborer, int trade, bool laborers)
    {
        int skill = SkillOf(sim.Content, TradeId(sim.Content, trade));
        EntityId best = EntityId.None;
        (int Pool, int Crew, int Busy, int Skill) bestKey = (int.MaxValue, 0, 0, 0);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident r = residents[i];
            if (r.State is ResidentState.Leaving or ResidentState.Travelling)
            {
                continue;
            }

            int own = sim.Content.Labor.WantIndexOf(sim.Content.Get(r.Profession).Id);
            int pool = own >= 0 && own != trade && counts[own] > KeepOf(sim, own) ? 0 : r.Profession == laborer && laborers ? 1 : -1;
            if (pool < 0)
            {
                continue;
            }

            ResidentJob job = world.Jobs.Get(owners[i]);
            (int, int, int, int) key = (pool, WorkCrews.WorkplaceOf(world, owners[i]) == EntityId.None ? 0 : 1,
                (job.IsCarrying ? 1 : 0) + (job.Kind == JobKind.None ? 0 : 1), skill < 0 ? 0 : -r.Skills.Get(skill));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    // Who of trade `trade` goes back to the laborers: out of a crew first, the worst at the trade's skill, the higher id.
    private static EntityId PickLeaver(Simulation sim, GameWorld world, int trade)
    {
        DefId profession = TradeId(sim.Content, trade);
        int skill = SkillOf(sim.Content, profession);
        EntityId best = EntityId.None;
        (int Crew, int Skill) bestKey = (int.MaxValue, 0);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = owners.Length - 1; i >= 0; i--)
        {
            if (residents[i].Profession != profession || residents[i].State is ResidentState.Leaving or ResidentState.Travelling)
            {
                continue;
            }

            (int, int) key = (WorkCrews.WorkplaceOf(world, owners[i]) == EntityId.None ? 0 : 1, skill < 0 ? 0 : residents[i].Skills.Get(skill));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    private static DefId TradeId(ContentCatalog content, int index) =>
        content.TryGetId(content.Labor.Wants[index].Profession, out DefId id)
            ? id
            : throw new InvalidOperationException($"Trade '{content.Labor.Wants[index].Profession}' is not in the content.");

    // The skill index of a profession, -1 when unknown.
    private static int SkillOf(ContentCatalog content, DefId profession)
    {
        string skill = content.Get<ProfessionDef>(profession).Skill;
        for (int i = 0; i < SkillNames.All.Count; i++)
        {
            if (string.Equals(SkillNames.All[i], skill, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, ResidentRules.LogCategory, "{message}", LogField.Of("message", message));
}
