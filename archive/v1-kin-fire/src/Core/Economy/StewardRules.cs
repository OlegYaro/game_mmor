using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Economy;

/// <summary>The steward's saved state (<see cref="WorldState.Steward"/>): the course and the player's pins.</summary>
/// <param name="Course">Index of the course in <see cref="StewardBalanceDef.Courses"/>.</param>
/// <param name="Limits">The pinned stock limits, indices ascending.</param>
/// <param name="Buildings">The pinned workplaces, entity index ascending.</param>
public sealed record StewardState(int Course, IReadOnlyList<int> Limits, IReadOnlyList<EntityId> Buildings);

/// <summary>
/// Step 3a, wave 3а.6 (UX-09 «Староста», cut down to the routine and the pins): the steward runs the town's routine for the player, who sets
/// a course of four positions (<c>data/balance/steward.json</c>) and may pin any knob by hand — a stock limit or a workplace — which the
/// steward then never touches.
/// </summary>
/// <remarks>
/// <para><b>Courses.</b> The first one («ровно», the default of a new game) does nothing: a game that never changes the course plays exactly as
/// before the steward. Any other course, at the first tick of every <see cref="StewardBalanceDef.EveryHours"/>-th hour (and at once when
/// chosen), sets every stock limit no pin holds to <see cref="HoldFor"/> — the data's default times the course's share, plus what the town's
/// next center costs of its items for a course with <see cref="StewardCourseDef.UpgradeReserve"/>. The waiting blueprints are
/// not counted here: their shortfall is added on top of every hold by <see cref="StockLimits.Target"/> (one source, <see cref="Blueprints.Shortfall"/>).
/// The course's trades want more residents (<see cref="ScaleWant"/>, read by <see cref="Wants.WantOf"/>). Then the steward sends up to
/// <see cref="StewardBalanceDef.ReleasesPerLook"/> idle hands back to the laborers: the idle craftsman of a workshop whose product is at its hold
/// (it takes a laborer again by itself once it has work), and one of a trade whose stock is full and that has more residents than it wants.
/// Choosing «ровно» again gives every limit no pin holds its default back.</para>
/// <para><b>Pins.</b> <see cref="PinCommand"/>; a hold the player sets by hand (<see cref="SetStockLimitCommand"/>) is pinned by itself. A pinned
/// workplace keeps its crew: neither the steward nor a workshop's own staffing (<see cref="JobRules"/>) changes it. A pinned building that is
/// gone loses its pin at the next look.</para>
/// <para><b>Chronicle.</b> At <see cref="StewardBalanceDef.ReportHour"/> one <see cref="EconomyEventKind.StewardReport"/> tells what the steward
/// did since the last one, when it did anything. No random numbers: the steward draws from no stream.</para>
/// <para><b>State.</b> The course and the pins (<see cref="GameWorld.StewardCourse"/>, <see cref="GameWorld.PinnedLimits"/>,
/// <see cref="GameWorld.PinnedBuildings"/>), saved and hashed only when one differs from a new game's.</para>
/// </remarks>
public static class StewardRules
{
    /// <summary>Log category of the steward.</summary>
    public const string LogCategory = "steward";

    /// <summary>The course of a new game («ровно»).</summary>
    public const int DefaultCourse = 0;

    /// <summary>The course now (<see cref="DefaultCourse"/> without a world).</summary>
    public static StewardCourseDef CourseOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Steward.Courses[sim.World?.StewardCourse ?? DefaultCourse];
    }

    /// <summary>True while the course does something (any course but a quiet one).</summary>
    public static bool IsActive(Simulation sim) => !CourseOf(sim).IsQuiet;

    /// <summary>
    /// The want of trade <paramref name="profession"/> under the course: <paramref name="want"/> times the course's share for it, rounded up;
    /// <paramref name="want"/> itself for a trade the course does not name (and always under «ровно»).
    /// </summary>
    public static int ScaleWant(Simulation sim, string profession, int want)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { StewardCourse: not DefaultCourse })
        {
            return want;
        }

        foreach (StewardTradeDef trade in CourseOf(sim).Trades)
        {
            if (string.Equals(trade.Profession, profession, StringComparison.Ordinal))
            {
                return (int)(((long)want * trade.Permille + 999) / 1000);
            }
        }

        return want;
    }

    /// <summary>
    /// The hold the course gives stock limit <paramref name="index"/>: the data's default times the course's share (rounded), plus what the
    /// town's next center costs of its items under a course with a reserve (<see cref="ReserveOf"/>), at most the limit's maximum; a default of
    /// «no limit» stays «no limit». The waiting blueprints add their shortfall on top (<see cref="StockLimits.Target"/>), not here.
    /// </summary>
    public static int HoldFor(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        StockLimitDef limit = sim.Content.Labor.StockLimits[index];
        if (limit.Hold < 0)
        {
            return limit.Hold;
        }

        StewardCourseDef course = CourseOf(sim);
        long hold = limit.Hold;
        foreach (StewardHoldDef held in course.Holds)
        {
            if (string.Equals(held.Limit, limit.Id, StringComparison.Ordinal))
            {
                hold = ((long)limit.Hold * held.Permille + 500) / 1000;
            }
        }

        if (course.UpgradeReserve && !limit.IsFoodDays)
        {
            hold += ReserveOf(sim, index);
        }

        return (int)Math.Clamp(hold, 0, limit.Max);
    }

    /// <summary>
    /// The units of stock limit <paramref name="index"/> the town's next center costs: the next level of the finished center, or, at its last
    /// level, the first level of the building that replaces it (the campfire → the town hall); 0 without a finished center or a next step.
    /// What a course with <see cref="StewardCourseDef.UpgradeReserve"/> keeps in store on top of its holds.
    /// </summary>
    public static long ReserveOf(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None || sim.World!.Buildings.Get(center) is not { State: BuildingState.Active } building)
        {
            return 0;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        IReadOnlyList<ItemAmountDef>? next = building.Level < def.Levels.Count
            ? def.Levels[building.Level].Cost
            : sim.Content.Buildings.FirstOrDefault(b => string.Equals(b.Replaces, def.Id, StringComparison.Ordinal))?.Levels[0].Cost;
        long units = 0;
        foreach (ItemAmountDef cost in next ?? [])
        {
            if (sim.Content.TryGetId(cost.Item, out DefId item) && StockLimits.IndexOf(sim.Content, item) == index)
            {
                units += cost.Count;
            }
        }

        return units;
    }

    /// <summary>The look in the first tick of every <see cref="StewardBalanceDef.EveryHours"/>-th hour, and the day's line at its hour (economy system).</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        StewardBalanceDef def = sim.Content.Steward;
        if (sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) != sim.Tick)
        {
            return;
        }

        if (sim.Now.Hour % def.EveryHours == 0)
        {
            Look(sim, world);
        }

        if (sim.Now.Hour == def.ReportHour)
        {
            Report(sim, world);
        }
    }

    // One look: the pins of buildings that are gone go; under a course that does something, the holds, then the idle hands.
    private static void Look(Simulation sim, GameWorld world)
    {
        world.PinnedBuildingList.RemoveAll(b => !world.Buildings.Has(b));
        if (!IsActive(sim))
        {
            return;
        }

        SetHolds(sim, world);
        int left = sim.Content.Steward.ReleasesPerLook;
        left -= FreeIdleCraftsmen(sim, world, left);
        FreeFullTrades(sim, world, left);
    }

    // Every limit no pin holds gets the course's hold; counted for the day's line.
    private static void SetHolds(Simulation sim, GameWorld world)
    {
        IReadOnlyList<StockLimitDef> limits = sim.Content.Labor.StockLimits;
        for (int i = 0; i < limits.Count && i < world.StockHolds.Count; i++)
        {
            if (!world.IsPinned(i))
            {
                SetHold(sim, world, i, HoldFor(sim, i));
            }
        }
    }

    private static void SetHold(Simulation sim, GameWorld world, int index, int hold)
    {
        if (world.StockHolds[index] == hold)
        {
            return;
        }

        StockLimits.Apply(sim, world, index, hold);
        world.StewardHoldChanges++;
        Log(sim, $"hold of {sim.Content.Labor.StockLimits[index].Id}: {hold}");
    }

    // The idle craftsmen of the workshops whose product is at its hold, in entity order, up to `left`; how many went.
    private static int FreeIdleCraftsmen(Simulation sim, GameWorld world, int left)
    {
        int freed = 0;
        foreach (EntityId entity in world.Workshops.Entities.ToArray())
        {
            if (freed >= left)
            {
                break;
            }

            if (!world.Crews.Has(entity) || world.IsPinned(entity) || !world.Buildings.TryGet(entity, out Building building)
                || building.Settlement != Building.PlayerSettlement || building.State != BuildingState.Active
                || sim.Content.Get(world.Workshops.Get(entity).Recipe) is not RecipeDef recipe || WorkshopRules.CyclesWanted(sim, recipe) > 0)
            {
                continue;
            }

            if (JobRules.FreeIdleCraftsman(sim, world, entity))
            {
                freed++;
                world.StewardReleases++;
            }
        }

        return freed;
    }

    // One resident of each trade (data order) whose stock is full and that has more residents than it wants, up to `left`: the idle first,
    // then the least skilled, then the lowest id; only one in no crew and with no load.
    private static void FreeFullTrades(Simulation sim, GameWorld world, int left)
    {
        IReadOnlyList<WantDef> wants = sim.Content.Labor.Wants;
        for (int i = 0; i < wants.Count && left > 0; i++)
        {
            int limit = sim.Content.Labor.LimitIndexOf(wants[i].Limit);
            if (limit < 0 || !sim.Content.TryGetId(wants[i].Profession, out DefId trade)
                || Wants.CountOf(world, trade) <= Wants.WantOf(sim, i) || StockLimits.FillPermille(sim, limit) < 1000)
            {
                continue;
            }

            EntityId member = SurplusOf(sim, world, trade);
            if (member != EntityId.None)
            {
                JobRules.FreeTradesman(sim, world, member);
                world.StewardReleases++;
                left--;
            }
        }
    }

    private static EntityId SurplusOf(Simulation sim, GameWorld world, DefId trade)
    {
        int skill = SkillIndex(sim.Content.Get<ProfessionDef>(trade).Skill);
        EntityId best = EntityId.None;
        (int Busy, int Skill) bestKey = (int.MaxValue, int.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident r = residents[i];
            ResidentJob job = world.Jobs.Get(owners[i]);
            if (r.Profession != trade || r.State is ResidentState.Leaving or ResidentState.Travelling || job.IsCarrying
                || WorkCrews.WorkplaceOf(world, owners[i]) != EntityId.None)
            {
                continue;
            }

            (int, int) key = (job.Kind == JobKind.None ? 0 : 1, skill < 0 ? 0 : r.Skills.Get(skill));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    private static int SkillIndex(string skill)
    {
        for (int i = 0; i < SkillNames.All.Count; i++)
        {
            if (string.Equals(SkillNames.All[i], skill, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    // The day's line: what the steward did since the last one, when it did anything.
    private static void Report(Simulation sim, GameWorld world)
    {
        if (world.StewardReleases == 0 && world.StewardHoldChanges == 0)
        {
            return;
        }

        world.AddEconomyEvent(sim.Tick, EconomyEventKind.StewardReport, CourseOf(sim).Id, world.StewardReleases, world.StewardHoldChanges, 0);
        Log(sim, $"the day: {world.StewardReleases} sent to the laborers, {world.StewardHoldChanges} holds set");
        world.StewardReleases = 0;
        world.StewardHoldChanges = 0;
    }

    /// <summary>
    /// Executes <see cref="SetStewardCourseCommand"/>: the course becomes <paramref name="courseId"/>; a course that does something sets the
    /// holds no pin holds at once (the idle hands wait for the next look), the quiet one gives them their defaults back. The same course again
    /// changes nothing. Ignored (logged) without a world or for an unknown course.
    /// </summary>
    public static void OrderCourse(Simulation sim, string courseId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int course = sim.Content.Steward.IndexOf(courseId ?? string.Empty);
        if (sim.World is not { } world || course < 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{message}", LogField.Of("message", $"{SetStewardCourseCommand.KindName} ignored: '{courseId}' is no course"));
            return;
        }

        if (world.StewardCourse == course)
        {
            return;
        }

        world.StewardCourse = course;
        Log(sim, $"course {courseId}");
        if (IsActive(sim))
        {
            SetHolds(sim, world);
            return;
        }

        IReadOnlyList<StockLimitDef> limits = sim.Content.Labor.StockLimits;
        for (int i = 0; i < limits.Count && i < world.StockHolds.Count; i++)
        {
            if (!world.IsPinned(i))
            {
                SetHold(sim, world, i, limits[i].Hold);
            }
        }
    }

    /// <summary>
    /// Executes <see cref="PinCommand"/>: pins (<paramref name="on"/>) or unpins stock limit <paramref name="limitId"/>, or, when it is empty,
    /// workplace <paramref name="building"/> (a finished or unfinished building of the player where residents work). A limit given back to a
    /// steward whose course does something gets the course's hold at once. Ignored (logged) without a world, for an unknown limit or a building
    /// that is no workplace of the player.
    /// </summary>
    public static void OrderPin(Simulation sim, string? limitId, EntityId building, bool on)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            Warn(sim, "the simulation has no world");
            return;
        }

        if (!string.IsNullOrEmpty(limitId))
        {
            int index = sim.Content.Labor.LimitIndexOf(limitId);
            if (index < 0)
            {
                Warn(sim, $"'{limitId}' is not a stock limit");
                return;
            }

            Pin(world, index, on);
            if (!on && IsActive(sim))
            {
                SetHold(sim, world, index, HoldFor(sim, index));
            }

            Log(sim, $"{(on ? "pinned" : "unpinned")} the limit {limitId}");
            return;
        }

        if (!world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement
            || (!WorkCrews.TryGetWork(sim.Content, b, out _, out _) && !WorkCrews.TryGetGarrison(sim.Content, b, out _, out _)))
        {
            Warn(sim, $"{building} is no workplace of the settlement");
            return;
        }

        int at = world.PinnedBuildingList.FindIndex(p => p == building);
        if (on && at < 0)
        {
            int before = world.PinnedBuildingList.FindIndex(p => p.Index > building.Index);
            world.PinnedBuildingList.Insert(before < 0 ? world.PinnedBuildingList.Count : before, building);
        }
        else if (!on && at >= 0)
        {
            world.PinnedBuildingList.RemoveAt(at);
        }

        Log(sim, $"{(on ? "pinned" : "unpinned")} {building}");
    }

    /// <summary>Pins (or unpins) stock limit <paramref name="index"/>: a hold the player sets by hand is his (<see cref="StockLimits.OrderSet"/>).</summary>
    internal static void Pin(GameWorld world, int index, bool on)
    {
        int at = world.PinnedLimitList.BinarySearch(index);
        if (on && at < 0)
        {
            world.PinnedLimitList.Insert(~at, index);
        }
        else if (!on && at >= 0)
        {
            world.PinnedLimitList.RemoveAt(at);
        }
    }

    /// <summary>
    /// Loads the saved steward: a known course, the limits ascending in the data's range, the buildings ascending, each a living building of
    /// the player; nothing for a new game's.
    /// </summary>
    /// <exception cref="ArgumentException">The state does not fit the data or the world.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        if (state.Steward is not { } saved)
        {
            return;
        }

        if ((uint)saved.Course >= (uint)sim.Content.Steward.Courses.Count)
        {
            throw new ArgumentException($"The steward's course {saved.Course} is not in the data.", nameof(state));
        }

        for (int i = 0; i < saved.Limits.Count; i++)
        {
            if ((uint)saved.Limits[i] >= (uint)sim.Content.Labor.StockLimits.Count || (i > 0 && saved.Limits[i] <= saved.Limits[i - 1]))
            {
                throw new ArgumentException($"Pinned stock limit {saved.Limits[i]} is out of range or out of order.", nameof(state));
            }
        }

        for (int i = 0; i < saved.Buildings.Count; i++)
        {
            EntityId building = saved.Buildings[i];
            if (!world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement
                || (i > 0 && building.Index <= saved.Buildings[i - 1].Index))
            {
                throw new ArgumentException($"Pinned building {building} is no building of the settlement, or out of order.", nameof(state));
            }
        }

        world.StewardCourse = saved.Course;
        world.PinnedLimitList.AddRange(saved.Limits);
        world.PinnedBuildingList.AddRange(saved.Buildings);
    }

    /// <summary>The state to save: null for a new game's (the default course, no pins).</summary>
    internal static StewardState? Capture(GameWorld world) =>
        world.StewardCourse == DefaultCourse && world.PinnedLimitList.Count == 0 && world.PinnedBuildingList.Count == 0
            ? null
            : new StewardState(world.StewardCourse, world.PinnedLimitList.ToArray(), world.PinnedBuildingList.ToArray());

    private static void Warn(Simulation sim, string why) =>
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{message}", LogField.Of("message", $"{PinCommand.KindName} ignored: {why}"));

    private static void Log(Simulation sim, string message) =>
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{message}", LogField.Of("message", message));
}
