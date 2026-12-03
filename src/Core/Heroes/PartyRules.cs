using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>What a milestone of the goal counts now (the goal panel, the chief's window, the bots).</summary>
/// <param name="Current">What the settlement has (camps, level, residents, the era's order; 0 or 1 for a deed).</param>
/// <param name="Target">What the milestone needs.</param>
/// <param name="Met">True when it is reached (a milestone reached stays reached).</param>
public readonly record struct MilestoneProgress(long Current, long Target, bool Met);

/// <summary>
/// The party (wave 5b, plan §2.K, owner's decisions Q1 and Q2, ADR 0027): its goal with milestones, its mode, victory, the fall
/// of the settlement and defeat. State in <see cref="ChiefState"/> (frame K-3): goal, mode, milestone, outcome and its tick, the ruin
/// clock and the setbacks.
/// </summary>
/// <remarks>
/// <para><b>Goal</b> (Q1: one goal with milestones in the data, <see cref="ChiefBalanceDef.Goals"/>; «conquer the orcs» by default,
/// «become king» chosen at the start or in the chief's window until the first milestone). A milestone of a deed (a raid repelled, a
/// camp plundered) counts when the deed happens; a milestone of the state (camps destroyed, the era, the chief's level, the
/// residents) every game hour and right after a camp falls. A later milestone reached first marks the earlier ones reached; the
/// last one wins the party (<see cref="Victory"/>). The game goes on after a victory («continue»): nothing more is counted, nothing
/// ends it. Wave 4b (Г7): «conquer the orcs» ends with the Great Horde beaten off and its chief's stronghold taken
/// (<see cref="HordeRules"/>); a Horde not beaten off sets the settlement back in any mode (<see cref="OnHordeNotBeaten"/>).</para>
/// <para><b>Mode</b> (Q2: chosen on the first day, «soft» by default, <see cref="ChiefBalanceDef.Modes"/>). The settlement's center
/// falls when a raid stands at it with no defender left (<see cref="Raids.RaidTactics"/>, the «undefended» retreat); when no
/// resident is left either, the soft mode sets the settlement back — a share of every stack and of the treasury is lost and a share
/// of the buildings falls, the farthest from the center first (<see cref="DefeatDef"/>); the hero rises as always — and the hard
/// mode ends the party. In the hard mode the chief falling in a fight ends it too (no heir).</para>
/// <para><b>Ruin</b> (any mode): after the founding's <see cref="DefeatDef.GraceDays"/>, a settlement without a single resident for
/// <see cref="DefeatDef.RuinDays"/> days in a row is ruined: the party ends. A hero who never founds a settlement (the bot «idle»)
/// loses this way. No random numbers anywhere.</para>
/// </remarks>
public static class PartyRules
{
    /// <summary>Outcome of a party that goes on.</summary>
    public const string None = "none";

    /// <summary>Outcome of a won party.</summary>
    public const string Victory = "victory";

    /// <summary>Outcome of a lost party.</summary>
    public const string Defeat = "defeat";

    /// <summary>Defeat: the settlement stayed without residents (<see cref="DefeatDef.RuinDays"/>).</summary>
    public const string RuinReason = "ruin";

    /// <summary>Defeat: the center fell with nobody left (the hard mode).</summary>
    public const string FallenReason = "fallen";

    /// <summary>Defeat: the chief fell in a fight (the hard mode).</summary>
    public const string HeroReason = "hero";

    /// <summary>Log category of the party.</summary>
    public const string LogCategory = "party";

    private const int Permille = 1000;

    /// <summary>The party's goal (the data's default without a choice).</summary>
    public static PartyGoalDef Goal(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Chief.GoalOf(sim.World?.Chief.Goal) ?? sim.Content.Chief.GoalOf(null)!;
    }

    /// <summary>The party's mode.</summary>
    public static PartyModeDef Mode(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Chief.ModeOf(sim.World?.Chief.Mode ?? ChiefState.DefaultMode) ?? sim.Content.Chief.ModeOf(ChiefState.DefaultMode)!;
    }

    /// <summary>The party's outcome (<see cref="None"/> without a world).</summary>
    public static string Outcome(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Chief.Outcome ?? None;
    }

    /// <summary>Milestones of the goal reached.</summary>
    public static int Milestone(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Chief.Milestone ?? 0;
    }

    /// <summary>The next milestone of the goal, or null once every one is reached.</summary>
    public static MilestoneDef? NextMilestone(Simulation sim)
    {
        IReadOnlyList<MilestoneDef> milestones = Goal(sim).Milestones;
        int reached = Milestone(sim);
        return reached < milestones.Count ? milestones[reached] : null;
    }

    /// <summary>True while the goal may still be changed: the party goes on and no milestone of its goal is reached.</summary>
    public static bool CanChooseGoal(Simulation sim) => Outcome(sim) == None && Milestone(sim) == 0;

    /// <summary>True while the mode may still be changed: the party goes on and it is its first day.</summary>
    public static bool CanChooseMode(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Outcome(sim) == None && sim.Now.Day == 0;
    }

    /// <summary>Game days left of the ruin clock (the settlement has no resident), or -1 while it does not run.</summary>
    public static int RuinDaysLeft(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Chief.RuinSinceTick < 0)
        {
            return -1;
        }

        long end = world.Chief.RuinSinceTick + ((long)sim.Content.Chief.Defeat.RuinDays * sim.Calendar.TicksPerDay);
        return (int)Math.Max(0, (end - sim.Tick + sim.Calendar.TicksPerDay - 1) / sim.Calendar.TicksPerDay);
    }

    /// <summary>What <paramref name="milestone"/> counts now (reached when its index is below <see cref="Milestone"/>).</summary>
    public static MilestoneProgress Progress(Simulation sim, MilestoneDef milestone)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(milestone);
        IReadOnlyList<MilestoneDef> milestones = Goal(sim).Milestones;
        int index = -1;
        for (int i = 0; i < milestones.Count; i++)
        {
            if (ReferenceEquals(milestones[i], milestone))
            {
                index = i;
            }
        }

        bool reached = index >= 0 && index < Milestone(sim);
        (long current, long target) = Measure(sim, milestone);
        return new MilestoneProgress(reached ? Math.Max(current, target) : current, target, reached);
    }

    /// <summary>Camps of the races of <paramref name="side"/> in the factions' table (all of them, seen or not).</summary>
    public static int Camps(Simulation sim, string side) => CountCamps(sim, side, destroyedOnly: false);

    /// <summary>Camps of the races of <paramref name="side"/> destroyed.</summary>
    public static int CampsDestroyed(Simulation sim, string side) => CountCamps(sim, side, destroyedOnly: true);

    /// <summary>
    /// Executes <see cref="ChooseGoalCommand"/>: while <see cref="CanChooseGoal"/>, the goal becomes <paramref name="goalId"/> (stored
    /// empty when it is the default) and the milestones the state already meets are counted at once. False with a reason otherwise.
    /// </summary>
    internal static bool ChooseGoal(Simulation sim, string goalId, out string? refusal)
    {
        refusal = null;
        ChiefBalanceDef rules = sim.Content.Chief;
        if (sim.World is not { } world || rules.GoalOf(goalId) is not { } goal || goalId.Length == 0)
        {
            refusal = $"'{goalId}' is no goal";
            return false;
        }

        if (!CanChooseGoal(sim))
        {
            refusal = world.Chief.Outcome != None ? "the party is over" : "the goal is set once its first milestone is reached";
            return false;
        }

        string stored = string.Equals(goal.Id, rules.DefaultGoal, StringComparison.Ordinal) ? string.Empty : goal.Id;
        if (string.Equals(stored, world.Chief.Goal, StringComparison.Ordinal))
        {
            refusal = $"the goal is '{goal.Id}' already";
            return false;
        }

        world.Chief.Goal = stored;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.GoalChosen, goal.Id, string.Empty, goal.Milestones.Count);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The party's goal: {goal}", LogField.Of("goal", goal.Id));
        CheckState(sim, world);
        return true;
    }

    /// <summary>Executes <see cref="ChooseModeCommand"/>: on the first day, the mode becomes <paramref name="modeId"/>. False with a reason otherwise.</summary>
    internal static bool ChooseMode(Simulation sim, string modeId, out string? refusal)
    {
        refusal = null;
        if (sim.World is not { } world || sim.Content.Chief.ModeOf(modeId) is not { } mode)
        {
            refusal = $"'{modeId}' is no mode";
            return false;
        }

        if (!CanChooseMode(sim))
        {
            refusal = world.Chief.Outcome != None ? "the party is over" : "the mode is chosen at the start";
            return false;
        }

        if (string.Equals(world.Chief.Mode, mode.Id, StringComparison.Ordinal))
        {
            refusal = $"the mode is '{mode.Id}' already";
            return false;
        }

        world.Chief.Mode = mode.Id;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.ModeChosen, mode.Id, string.Empty, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The party's mode: {mode}", LogField.Of("mode", mode.Id));
        return true;
    }

    /// <summary>
    /// Executes <see cref="ChooseScoutingCommand"/> (concept rework step 1, A2-38): on the first day, «лёгкая разведка» is turned on or off.
    /// False with a reason otherwise.
    /// </summary>
    internal static bool ChooseScouting(Simulation sim, bool easy, out string? refusal)
    {
        refusal = null;
        if (sim.World is not { } world)
        {
            refusal = "no world";
            return false;
        }

        if (!CanChooseMode(sim))
        {
            refusal = world.Chief.Outcome != None ? "the party is over" : "the scouting is chosen at the start";
            return false;
        }

        if (world.Chief.EasyScouting == easy)
        {
            refusal = easy ? "easy scouting is on already" : "easy scouting is off already";
            return false;
        }

        world.Chief.EasyScouting = easy;
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The party's scouting: {scouting}", LogField.Of("scouting", easy ? "easy" : "on the track"));
        return true;
    }

    /// <summary>A raid on the settlement was repelled (<see cref="Raids.RaidTactics"/>): a deed milestone of the goal.</summary>
    internal static void OnRaidRepelled(Simulation sim) => OnDeed(sim, MilestoneKinds.RaidRepelled, -1);

    /// <summary>The player's raid plundered the camp of <paramref name="faction"/> (<see cref="Raids.PlunderRules"/>).</summary>
    internal static void OnCampPlundered(Simulation sim, int faction) => OnDeed(sim, MilestoneKinds.CampPlundered, faction);

    /// <summary>
    /// The player's raid destroyed the camp of <paramref name="faction"/>: it counts as plundered too, and the state milestones are
    /// counted at once (the last camp wins the party in the tick it falls).
    /// </summary>
    internal static void OnCampDestroyed(Simulation sim, int faction)
    {
        OnDeed(sim, MilestoneKinds.CampPlundered, faction);
        if (sim.World is { } world && world.Chief.Outcome == None)
        {
            CheckState(sim, world);
        }
    }

    /// <summary>
    /// The player's raid subjugated a camp (<see cref="Raids.SubjugationRules"/>): the state milestones are counted at once, so a
    /// release later cannot take the milestone back (a reached milestone stays reached).
    /// </summary>
    internal static void OnCampSubjugated(Simulation sim)
    {
        if (sim.World is { } world && world.Chief.Outcome == None)
        {
            CheckState(sim, world);
        }
    }

    /// <summary>The Great Horde was beaten off (<see cref="HordeRules"/>, wave 4b): the state milestones are counted at once.</summary>
    internal static void OnHordeBeaten(Simulation sim)
    {
        if (sim.World is { } world && world.Chief.Outcome == None)
        {
            CheckState(sim, world);
        }
    }

    /// <summary>
    /// The Great Horde was not beaten off (<see cref="HordeRules"/>, wave 4b, 05_progression §4.4): the soft defeat — the settlement is set back
    /// as when its center falls in the soft mode (<see cref="DefeatDef"/>), in any mode, and the party goes on. Nothing once the party is lost.
    /// </summary>
    internal static void OnHordeNotBeaten(Simulation sim)
    {
        if (sim.World is { } world && world.Chief.Outcome != Defeat)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The Great Horde was not beaten off: the settlement is set back");
            SetBack(sim, world);
        }
    }

    /// <summary>
    /// A raid stands at the settlement's center with no defender left (the «undefended» retreat): the center falls. With residents left
    /// the raid only takes its loot; with none, the soft mode sets the settlement back and the hard mode ends the party.
    /// </summary>
    internal static void OnCenterFell(Simulation sim)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None || Construction.SettlementPopulation(sim) > 0)
        {
            return;
        }

        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The settlement's center fell and nobody is left");
        if (Mode(sim).Setback)
        {
            SetBack(sim, world);
        }
        else
        {
            Lose(sim, world, FallenReason);
        }
    }

    /// <summary>The chief fell in a fight (<see cref="HeroRules.GoDown"/>): in a mode without an heir the party ends.</summary>
    internal static void OnHeroDown(Simulation sim)
    {
        if (sim.World is { } world && world.Chief.Outcome == None && Mode(sim).HeroFallEnds)
        {
            Lose(sim, world, HeroReason);
        }
    }

    /// <summary>
    /// The <c>chief</c> system's part for the party, every game hour while it goes on: the state milestones, then the ruin clock
    /// (started after the founding when no resident is left, stopped by one; it ends the party after <see cref="DefeatDef.RuinDays"/>).
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Chief.Outcome != None)
        {
            return;
        }

        CheckState(sim, world);
        if (world.Chief.Outcome != None)
        {
            return;
        }

        DefeatDef defeat = sim.Content.Chief.Defeat;
        ChiefState chief = world.Chief;
        if (sim.Now.Day < defeat.GraceDays || Construction.SettlementPopulation(sim) > 0)
        {
            chief.RuinSinceTick = -1;
            return;
        }

        if (chief.RuinSinceTick < 0)
        {
            chief.RuinSinceTick = sim.Tick;
            world.AddChiefEvent(sim.Tick, ChiefEventKind.Deserted, string.Empty, string.Empty, defeat.RuinDays);
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The settlement has no resident: ruined in {days} days unless one comes",
                LogField.Of("days", defeat.RuinDays));
            return;
        }

        if (sim.Tick - chief.RuinSinceTick >= (long)defeat.RuinDays * sim.Calendar.TicksPerDay)
        {
            Lose(sim, world, RuinReason);
        }
    }

    /// <summary>The console's and the smoke's way to the next milestone (<see cref="DevPartyCommand"/>). False when every one is reached.</summary>
    internal static bool Step(Simulation sim)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None || world.Chief.Milestone >= Goal(sim).Milestones.Count)
        {
            return false;
        }

        Reach(sim, world, world.Chief.Milestone);
        return true;
    }

    /// <summary>The console's victory: every milestone left is reached.</summary>
    internal static bool Win(Simulation sim)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None)
        {
            return false;
        }

        Reach(sim, world, Goal(sim).Milestones.Count - 1);
        return true;
    }

    /// <summary>The console's defeat, with <paramref name="reason"/>.</summary>
    internal static bool LoseNow(Simulation sim, string reason)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None)
        {
            return false;
        }

        Lose(sim, world, reason);
        return true;
    }

    /// <summary>The console's setback (as if the center had fallen with nobody left in the soft mode).</summary>
    internal static bool SetBackNow(Simulation sim)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None)
        {
            return false;
        }

        SetBack(sim, world);
        return true;
    }

    // A deed: the first milestone from the next one on of its kind (and side) is reached, with every one before it.
    private static void OnDeed(Simulation sim, string kind, int faction)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None)
        {
            return;
        }

        IReadOnlyList<MilestoneDef> milestones = Goal(sim).Milestones;
        for (int i = world.Chief.Milestone; i < milestones.Count; i++)
        {
            MilestoneDef m = milestones[i];
            if (string.Equals(m.Kind, kind, StringComparison.Ordinal) && (m.Side is null || (faction >= 0 && IsOfSide(sim.Content, faction, m.Side))))
            {
                Reach(sim, world, i);
                return;
            }
        }
    }

    // The state milestones: the last one the state meets is reached, with every one before it.
    private static void CheckState(Simulation sim, GameWorld world)
    {
        IReadOnlyList<MilestoneDef> milestones = Goal(sim).Milestones;
        for (int i = milestones.Count - 1; i >= world.Chief.Milestone; i--)
        {
            MilestoneDef m = milestones[i];
            if (!MilestoneKinds.IsDeed(m.Kind))
            {
                (long current, long target) = Measure(sim, m);
                if (current >= target)
                {
                    Reach(sim, world, i);
                    return;
                }
            }
        }
    }

    // Milestones up to `index` are reached (an event each); the last one wins the party.
    private static void Reach(Simulation sim, GameWorld world, int index)
    {
        PartyGoalDef goal = Goal(sim);
        ChiefState chief = world.Chief;
        for (int i = chief.Milestone; i <= index; i++)
        {
            chief.Milestone = i + 1;
            world.AddChiefEvent(sim.Tick, ChiefEventKind.MilestoneReached, goal.Milestones[i].Id, goal.Id, i + 1);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Milestone {milestone} of {goal} reached ({n}/{count})", LogField.Of("milestone", goal.Milestones[i].Id),
                LogField.Of("goal", goal.Id), LogField.Of("n", i + 1), LogField.Of("count", goal.Milestones.Count));
        }

        if (chief.Milestone >= goal.Milestones.Count && chief.Outcome == None)
        {
            chief.Outcome = Victory;
            chief.OutcomeTick = sim.Tick;
            chief.RuinSinceTick = -1;
            world.AddChiefEvent(sim.Tick, ChiefEventKind.Victory, goal.Id, string.Empty, (int)sim.Now.Day);
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The party is won: {goal} on day {day}", LogField.Of("goal", goal.Id), LogField.Of("day", sim.Now.Day));
        }
    }

    private static void Lose(Simulation sim, GameWorld world, string reason)
    {
        world.Chief.Outcome = Defeat;
        world.Chief.OutcomeTick = sim.Tick;
        world.AddChiefEvent(sim.Tick, ChiefEventKind.Defeat, string.Empty, reason, (int)sim.Now.Day);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The party is lost ({reason}) on day {day}", LogField.Of("reason", reason), LogField.Of("day", sim.Now.Day));
    }

    // The soft mode's setback: the shares of the stacks and the treasury are lost, the buildings farthest from the center fall.
    private static void SetBack(Simulation sim, GameWorld world)
    {
        DefeatDef defeat = sim.Content.Chief.Defeat;
        int items = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        var storages = new List<EntityId>();
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && world.Inventories.Has(owners[i]))
            {
                storages.Add(owners[i]);
            }
        }

        foreach (EntityId storage in storages)
        {
            ref Inventory stock = ref world.Inventories.Get(storage);
            ItemSlot[] slots = [.. stock.Backpack];
            for (int s = 0; s < slots.Length; s++)
            {
                if (slots[s].IsEmpty)
                {
                    continue;
                }

                int lose = (int)(((long)slots[s].Count * defeat.SetbackStockPermille + Permille - 1) / Permille);
                if (lose <= 0)
                {
                    continue;
                }

                world.Ledger.Add(LedgerFlow.Lost, slots[s].Item, lose);
                items += lose;
                slots[s] = lose >= slots[s].Count ? default : slots[s] with { Count = slots[s].Count - lose };
            }

            stock = new Inventory(slots, stock.Equipment);
        }

        int gold = (int)(((long)world.Treasury * defeat.SetbackGoldPermille + Permille - 1) / Permille);
        Treasury.Lose(sim, gold);

        int razed = 0;
        List<EntityId> candidates = RazeOrder(sim, world);
        int wanted = (int)((long)candidates.Count * defeat.SetbackBuildingsPermille / Permille);
        foreach (EntityId building in candidates)
        {
            if (razed >= wanted)
            {
                break;
            }

            razed += BuildingRules.Raze(sim, building) ? 1 : 0;
        }

        world.Chief.Setbacks++;
        string goldText = gold.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string itemsText = items.ToString(System.Globalization.CultureInfo.InvariantCulture);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.Setback, goldText, itemsText, razed);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The settlement is set back: {items} items and {gold} gold lost, {razed} buildings fell",
            LogField.Of("items", items), LogField.Of("gold", gold), LogField.Of("razed", razed));
    }

    // The player's buildings that could fall (not the center, not the last storage, not an outpost that holds buildings), the farthest
    // from the center first (squared distance of the footprint's corner, then entity index).
    private static List<EntityId> RazeOrder(Simulation sim, GameWorld world)
    {
        (int cx, int cy) = Construction.CenterTile(sim) ?? (world.Size / 2, world.Size / 2);
        var found = new List<(long Distance, EntityId Entity)>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && Construction.CheckDemolish(sim, owners[i]) == BuildResult.Ok)
            {
                long dx = buildings[i].X - cx;
                long dy = buildings[i].Y - cy;
                found.Add(((dx * dx) + (dy * dy), owners[i]));
            }
        }

        found.Sort((a, b) => a.Distance != b.Distance ? b.Distance.CompareTo(a.Distance) : a.Entity.Index.CompareTo(b.Entity.Index));
        return found.ConvertAll(f => f.Entity);
    }

    // What a state milestone counts now and what it needs; a deed counts 0 of 1 (it is reached when it happens).
    private static (long Current, long Target) Measure(Simulation sim, MilestoneDef m)
    {
        switch (m.Kind)
        {
            case MilestoneKinds.CampsDestroyed:
                return (CampsDestroyed(sim, m.Side!), m.Count);
            case MilestoneKinds.CampsAllDestroyed:
                int all = Camps(sim, m.Side!);
                return (all == 0 ? 0 : CampsDestroyed(sim, m.Side!), Math.Max(1, all));
            case MilestoneKinds.Era:
                int wanted = sim.Content.TryGet(m.Era!, out EraDef era) ? era.Order : int.MaxValue;
                return (sim.World is null ? 0 : Construction.CurrentEra(sim).Order, wanted);
            case MilestoneKinds.ChiefLevel:
                return (ChiefRules.Level(sim), m.Count);
            case MilestoneKinds.Population:
                return (Construction.SettlementPopulation(sim), m.Count);
            case MilestoneKinds.RelationAtLeast:
                return (BestRelation(sim, m.Side!), m.Count);
            case MilestoneKinds.CampSubjugated:
                return (CountSubjugated(sim, m.Side), m.Count);
            case MilestoneKinds.CampsAllPacified:
                int camps = Camps(sim, m.Side!);
                int held = CountSubjugated(sim, m.Side!);
                return (held == 0 ? 0 : camps - CountFree(sim, m.Side!), Math.Max(1, camps));
            case MilestoneKinds.HordeBeaten:
                return (HordeRules.IsBeaten(sim) ? 1 : 0, 1);
            case MilestoneKinds.StrongholdTaken:
                // Wave 4b (Г7): the beaten Horde's stronghold taken; with no camp of the side left nobody calls a Horde, so that counts too.
                int sideCamps = Camps(sim, m.Side!);
                bool noneLeft = sideCamps > 0 && CampsDestroyed(sim, m.Side!) == sideCamps;
                return (HordeRules.StrongholdTaken(sim) || noneLeft ? 1 : 0, 1);
            default:
                return (0, 1);
        }
    }

    // The player's best relation with a faction of `side` (a side, or a race id: that race's faction); 0 when there is none. For
    // «good» this is «any good faction»: one friendly faction is enough.
    private static int BestRelation(Simulation sim, string side)
    {
        int best = int.MinValue;
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(sim.Content); faction++)
        {
            RaceDef race = FactionIds.RaceOf(sim.Content, faction);
            if (string.Equals(race.Side, side, StringComparison.Ordinal) || string.Equals(race.Id, side, StringComparison.Ordinal))
            {
                best = Math.Max(best, RelationRules.Get(sim, FactionIds.Player, faction));
            }
        }

        return best == int.MinValue ? 0 : best;
    }

    // Camps held now (subjugated and not destroyed) of `side`, or of any faction when it is null.
    private static int CountSubjugated(Simulation sim, string? side)
    {
        int count = 0;
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            if (s.IsSubjugated && s.State != SettlementState.Destroyed && FactionIds.IsAi(sim.Content, s.Faction)
                && (side is null || IsOfSide(sim.Content, s.Faction, side)))
            {
                count++;
            }
        }

        return count;
    }

    // Camps of `side` that are neither destroyed nor subjugated.
    private static int CountFree(Simulation sim, string side)
    {
        int count = 0;
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            if (IsOfSide(sim.Content, s.Faction, side) && s.State != SettlementState.Destroyed && !s.IsSubjugated)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountCamps(Simulation sim, string side, bool destroyedOnly)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(side);
        int count = 0;
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            if (IsOfSide(sim.Content, s.Faction, side) && (!destroyedOnly || s.State == SettlementState.Destroyed))
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsOfSide(ContentCatalog content, int faction, string side) =>
        FactionIds.IsAi(content, faction) && string.Equals(FactionIds.RaceOf(content, faction).Side, side, StringComparison.Ordinal);
}
