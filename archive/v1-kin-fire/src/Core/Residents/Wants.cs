using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;

namespace Core.Residents;

/// <summary>
/// The automatic want of the gathering trades and the laborers' pool (wave 1b, ECO-001, CTRL-002; step 2 wave 2.3в, CUT-01:
/// the player's "want N" is gone, the one production knob is the stock limit "hold N"). Every trade of
/// <see cref="LaborBalanceDef.Wants"/> wants one of its residents per <see cref="WantDef.PerResidents"/> residents (farmers: the
/// owner's rule of 27.10.2026), half as many again while its stock is short. A newcomer takes the trade that is short and whose
/// stock is furthest below its limit, or joins the laborers when no trade is short (<see cref="ProfessionForNewcomer"/>). Every
/// tick a short trade takes a free laborer, the best at the trade's skill first (<see cref="Balance"/>); each change is a
/// <see cref="ResidentEventKind.ProfessionChanged"/> event. The want is a floor, never a ceiling: a resident the player put into
/// a trade by hand ("+", a picked resident) stays. Stateless: the want follows the population and the stock.
/// </summary>
public static class Wants
{
    /// <summary>Below this fill of its stock limit (thousandths of the hold) the want is half as large again.</summary>
    public const int ShortFillPermille = 500;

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

    /// <summary>
    /// The want of trade <paramref name="index"/> now: one per <see cref="WantDef.PerResidents"/> residents (leaving ones not
    /// counted; for the trade whose hold is days of food the soldiers' extra food counts as more residents, wave 3), rounded up,
    /// and half as many again while the trade's stock is below <see cref="ShortFillPermille"/> of its hold (0 without a world).
    /// </summary>
    public static int WantOf(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        WantDef def = sim.Content.Labor.Wants[index];
        int residents = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            residents += resident.State != ResidentState.Leaving ? 1 : 0;
        }

        // Wave 3 (К8): the trade that feeds counts mouths, not heads — a soldier eats a resident's share and more.
        int food = sim.Content.Economy.FoodPerResidentPerDay;
        int limit = sim.Content.Labor.LimitIndexOf(def.Limit);
        if (limit >= 0 && sim.Content.Labor.StockLimits[limit].IsFoodDays && food > 0)
        {
            long extra = FoodSupply.ArmyFoodPerDay(sim);
            residents += (int)((extra + food - 1) / food);
        }

        // While the trade's stock is below half its hold (food for fewer than six days), half as many again: the margin a raid's
        // theft or a hungry, slower week eats (the extra residents stay: the want is a floor).
        int want = (residents + def.PerResidents - 1) / def.PerResidents;
        if (limit >= 0 && StockLimits.FillPermille(sim, limit) < ShortFillPermille)
        {
            want += (want + 1) / 2;
        }

        // Step 3a, wave 3а.6 (UX-09): the steward's course may want more of a trade («строить»: lumberjacks and stonemasons); «ровно» changes nothing.
        return StewardRules.ScaleWant(sim, def.Profession, want);
    }

    /// <summary>
    /// The profession of a newcomer: the trade that is short of its want and ranks first (<see cref="ShortTrades"/>), else the
    /// laborers'. A trade whose <see cref="WantDef.MinLaborers"/> are not there yet is passed over: the newcomer fills the
    /// laborers first (step 1, P0-01).
    /// </summary>
    public static DefId ProfessionForNewcomer(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        int[] counts = Counts(sim, world);
        int free = FreeLaborers(sim, world);
        foreach (int trade in ShortTrades(sim, counts))
        {
            // Step 1 (P0-01): a trade with a floor of free laborers lets the newcomer fill the laborers first (as many as the floor
            // and the trades without one still need: they take theirs from the laborers).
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

    // True when trade `index` may take one of `free` free laborers now (step 1, P0-01): always for a trade without a floor; a
    // floored one only while its MinLaborers stay after the trades without a floor got the laborers they are still short of
    // (they go first: food before wood).
    private static bool MayTakeLaborer(Simulation sim, int index, int free, int unfloored) =>
        free > 0 && (Floor(sim, index) == 0 || free - unfloored > Floor(sim, index));

    // The floor of free laborers of trade `index`.
    private static int Floor(Simulation sim, int index) => sim.Content.Labor.Wants[index].MinLaborers;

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
    /// Every tick (residents system): while a trade is short of its want and a free laborer may take it, the best of them does
    /// (out of a crew, empty-handed and idle first, then the best at the trade's skill, ties to the lower id). Leaving and
    /// travelling residents never change. A trade with <see cref="WantDef.MinLaborers"/> never takes a laborer that would leave
    /// fewer free laborers (step 1, P0-01); the next short trade may still take one.
    /// </summary>
    internal static void Balance(Simulation sim)
    {
        if (sim.World is not { } world || sim.Content.Labor.Wants.Count == 0)
        {
            return;
        }

        int[] counts = Counts(sim, world);
        DefId laborer = LaborerId(sim.Content);
        int free = FreeLaborers(sim, world);
        int guard = world.Residents.Count + 1;
        while (guard-- > 0)
        {
            // The short trades in rank order: the first one that may take a laborer and finds one.
            EntityId taker = EntityId.None;
            int trade = -1;
            List<int> shortTrades = ShortTrades(sim, counts);
            int unfloored = shortTrades.Count == 0 ? 0 : Unfloored(sim, counts);
            foreach (int shortTrade in shortTrades)
            {
                taker = MayTakeLaborer(sim, shortTrade, free, unfloored) ? PickTaker(sim, world, laborer, shortTrade) : EntityId.None;
                if (taker != EntityId.None)
                {
                    trade = shortTrade;
                    break;
                }
            }

            if (taker == EntityId.None)
            {
                return;
            }

            free--;
            counts[trade]++;
            JobRules.ChangeTrade(sim, world, taker, sim.Content.Get<ProfessionDef>(TradeId(sim.Content, trade)), ProfessionChange.Want);
        }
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

    // The free laborer who takes trade `trade`: out of a crew, empty-handed and idle first, then the best at the trade's skill,
    // ties to the lower id; None when there is none.
    private static EntityId PickTaker(Simulation sim, GameWorld world, DefId laborer, int trade)
    {
        int skill = SkillOf(sim.Content, TradeId(sim.Content, trade));
        EntityId best = EntityId.None;
        (int Crew, int Busy, int Skill) bestKey = (int.MaxValue, 0, 0);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident r = residents[i];
            if (r.Profession != laborer || r.State is ResidentState.Leaving or ResidentState.Travelling)
            {
                continue;
            }

            ResidentJob job = world.Jobs.Get(owners[i]);
            (int, int, int) key = (WorkCrews.WorkplaceOf(world, owners[i]) == EntityId.None ? 0 : 1,
                (job.IsCarrying ? 1 : 0) + (job.Kind == JobKind.None ? 0 : 1), skill < 0 ? 0 : -r.Skills.Get(skill));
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
}
