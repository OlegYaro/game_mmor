using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>What a milestone of the arc counts now (the advisor, the chief's window, the bots).</summary>
/// <param name="Current">What the settlement has (the era's order; 0 or 1 for a deed and a camp, the Horde, the stronghold).</param>
/// <param name="Target">What the milestone needs.</param>
/// <param name="Met">True when it is reached (a milestone reached stays reached).</param>
public readonly record struct MilestoneProgress(long Current, long Target, bool Met);

/// <summary>A milestone of the arc with the act it belongs to (<see cref="PartyRules.Arc"/>).</summary>
/// <param name="Act">The act.</param>
/// <param name="Milestone">The milestone.</param>
public sealed record ArcStep(ArcActDef Act, MilestoneDef Milestone);

/// <summary>
/// The party (wave 5b, plan §2.K, owner's decisions Q1 and Q2, ADR 0027; step 2 wave 2.5, CUT-27): the one arc «Летопись в трёх актах»
/// with its milestones, the mode, victory, the fall of the settlement and defeat. State in <see cref="ChiefState"/> (frame K-3): mode,
/// milestone, outcome and its tick, the ruin clock and the setbacks.
/// </summary>
/// <remarks>
/// <para><b>Arc</b> (step 2 wave 2.5, STEP2-PLAN row 23: the three goals of the party, their choice and the peaceful victory are gone).
/// The acts of <see cref="ChiefBalanceDef.Arc"/> in order — the founding (a town), the raids (a raid beaten, its source found and punished),
/// the war (the Great Horde beaten off, its stronghold taken); an act of the raids is skipped on a difficulty without raids, so a peaceful
/// party ends its arc with the town. The milestones are reached one after another: only the next one counts — a deed (a raid repelled, a
/// camp plundered) when it happens, a state (the era, a camp known, the Horde, the stronghold) every game hour and right after a camp falls
/// or the Horde is beaten; a state that already holds when its milestone comes up counts at once. A deed nobody is left to do it to
/// counts like such a state: every camp of a raiding race destroyed — no raid to repel; every camp of the side destroyed — none to
/// plunder (and no Horde, no stronghold), so the arc never stalls when the camps fell early. The last one wins the party
/// (<see cref="Victory"/>) and the game goes on as free play: nothing more is counted, nothing ends it. A Horde not beaten off sets the
/// settlement back in any mode (<see cref="OnHordeNotBeaten"/>).</para>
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

    /// <summary>
    /// The milestones of the arc this party plays, over its acts in order: every act on a difficulty with raids, only the acts that are not
    /// of the raids without them (<see cref="ArcActDef.Raids"/>).
    /// </summary>
    public static IReadOnlyList<ArcStep> Arc(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool raids = HasRaids(sim);
        var steps = new List<ArcStep>();
        foreach (ArcActDef act in sim.Content.Chief.Arc)
        {
            if (raids || !act.Raids)
            {
                steps.AddRange(act.Milestones.Select(m => new ArcStep(act, m)));
            }
        }

        return steps;
    }

    /// <summary>The acts of the arc this party plays, in order (<see cref="Arc"/>).</summary>
    public static IReadOnlyList<ArcActDef> Acts(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool raids = HasRaids(sim);
        return [.. sim.Content.Chief.Arc.Where(a => raids || !a.Raids)];
    }

    /// <summary>True unless the party's difficulty has no raids (<see cref="RaidDifficultyDef.IntervalPermille"/> 0).</summary>
    public static bool HasRaids(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille > 0;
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

    /// <summary>Milestones of the arc reached.</summary>
    public static int Milestone(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Chief.Milestone ?? 0;
    }

    /// <summary>The next milestone of the arc with its act, or null once every one is reached.</summary>
    public static ArcStep? NextStep(Simulation sim)
    {
        IReadOnlyList<ArcStep> arc = Arc(sim);
        int reached = Milestone(sim);
        return reached < arc.Count ? arc[reached] : null;
    }

    /// <summary>The next milestone of the arc, or null once every one is reached.</summary>
    public static MilestoneDef? NextMilestone(Simulation sim) => NextStep(sim)?.Milestone;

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
        IReadOnlyList<ArcStep> arc = Arc(sim);
        int index = -1;
        for (int i = 0; i < arc.Count; i++)
        {
            if (ReferenceEquals(arc[i].Milestone, milestone))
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

    /// <summary>A raid on the settlement was repelled (<see cref="Raids.RaidTactics"/>): a deed milestone of the arc.</summary>
    internal static void OnRaidRepelled(Simulation sim) => OnDeed(sim, MilestoneKinds.RaidRepelled, -1);

    /// <summary>
    /// The player's raid plundered the camp of <paramref name="faction"/> (<see cref="Raids.PlunderRules"/>); step 3b, wave 3б.9: a raid's forward stand
    /// (<paramref name="stand"/>) counts only for a milestone that counts stands (<see cref="MilestoneDef.Stands"/>).
    /// </summary>
    internal static void OnCampPlundered(Simulation sim, int faction, bool stand = false) => OnDeed(sim, MilestoneKinds.CampPlundered, faction, stand);

    /// <summary>
    /// The player's raid destroyed the camp of <paramref name="faction"/> (a stand: <paramref name="stand"/>, as in <see cref="OnCampPlundered"/>): it
    /// counts as plundered too, and the state milestones are counted at once (the stronghold taken wins the party in the tick it falls).
    /// </summary>
    internal static void OnCampDestroyed(Simulation sim, int faction, bool stand = false)
    {
        OnDeed(sim, MilestoneKinds.CampPlundered, faction, stand);
        if (sim.World is { } world && world.Chief.Outcome == None)
        {
            CheckState(sim, world);
        }
    }

    /// <summary>
    /// The player's raid took a camp (<see cref="Raids.TakeRules"/>): the state milestones are counted at once (a stronghold
    /// subjugated is taken), so a release later cannot take the milestone back (a reached milestone stays reached).
    /// </summary>
    internal static void OnCampSubjugated(Simulation sim)
    {
        if (sim.World is { } world && world.Chief.Outcome == None)
        {
            CheckState(sim, world);
        }
    }

    /// <summary>
    /// Step 4, wave 4.14 (A3-33): a stronghold fell with its chief fallen, fled or yielded (<see cref="ChiefHallRules.OnFell"/>): the state milestones
    /// are counted at once (the hall won is «stronghold taken»).
    /// </summary>
    internal static void OnHallWon(Simulation sim)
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
        if (sim.World is not { } world || world.Chief.Outcome != None || world.Chief.Milestone >= Arc(sim).Count)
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

        Reach(sim, world, Arc(sim).Count - 1);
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

    // A deed: the next milestone is reached when it is of the deed's kind (and side; a deed on a stand only when it counts stands); then the states
    // that hold after it count too.
    private static void OnDeed(Simulation sim, string kind, int faction, bool stand = false)
    {
        if (sim.World is not { } world || world.Chief.Outcome != None || NextMilestone(sim) is not { } m)
        {
            return;
        }

        if (string.Equals(m.Kind, kind, StringComparison.Ordinal) && (!stand || m.Stands) && (m.Side is null || (faction >= 0 && IsOfSide(sim.Content, faction, m.Side))))
        {
            Reach(sim, world, world.Chief.Milestone);
            CheckState(sim, world);
        }
    }

    // The state milestones: while the next one is a state the settlement meets, it is reached (several can come in one tick).
    private static void CheckState(Simulation sim, GameWorld world)
    {
        IReadOnlyList<ArcStep> arc = Arc(sim);
        while (world.Chief.Outcome == None && world.Chief.Milestone < arc.Count)
        {
            MilestoneDef m = arc[world.Chief.Milestone].Milestone;
            (long current, long target) = Measure(sim, m);
            if (current < target)
            {
                return;
            }

            Reach(sim, world, world.Chief.Milestone);
        }
    }

    // Milestones up to `index` are reached (an event each, its act as the reason); the last one wins the party, which plays on freely.
    private static void Reach(Simulation sim, GameWorld world, int index)
    {
        IReadOnlyList<ArcStep> arc = Arc(sim);
        ChiefState chief = world.Chief;
        for (int i = chief.Milestone; i <= index && i < arc.Count; i++)
        {
            chief.Milestone = i + 1;
            ArcStep step = arc[i];
            world.AddChiefEvent(sim.Tick, ChiefEventKind.MilestoneReached, step.Milestone.Id, step.Act.Id, i + 1);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Milestone {milestone} of the act {act} reached ({n}/{count})", LogField.Of("milestone", step.Milestone.Id),
                LogField.Of("act", step.Act.Id), LogField.Of("n", i + 1), LogField.Of("count", arc.Count));
        }

        if (chief.Milestone >= arc.Count && chief.Outcome == None)
        {
            string last = arc.Count > 0 ? arc[^1].Act.Id : string.Empty;
            chief.Outcome = Victory;
            chief.OutcomeTick = sim.Tick;
            chief.RuinSinceTick = -1;
            world.AddChiefEvent(sim.Tick, ChiefEventKind.Victory, last, string.Empty, (int)sim.Now.Day);
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The arc is played through with the act {act} on day {day}: free play",
                LogField.Of("act", last), LogField.Of("day", sim.Now.Day));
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

    // What a state milestone counts now and what it needs; a deed counts 0 of 1 (it is reached when it happens) until nobody is left to
    // do it to: then it counts 1 of 1 and is reached like a state when it is next.
    private static (long Current, long Target) Measure(Simulation sim, MilestoneDef m)
    {
        switch (m.Kind)
        {
            case MilestoneKinds.RaidRepelled:
                // With every camp of a raiding race destroyed no raid comes any more, so the arc cannot stall on it.
                return (NoRaiderLeft(sim) ? 1 : 0, 1);
            case MilestoneKinds.CampPlundered:
                // With every camp of the side destroyed there is none to plunder, so the arc cannot stall on it. Step 3b, wave 3б.9 (P-314): for a
                // milestone that counts stands, a stand the player took stays taken — it counts even when it burnt before the milestone came next.
                return (NoCampLeft(sim, m.Side!) || (m.Stands && StandTaken(sim, m.Side!)) ? 1 : 0, 1);
            case MilestoneKinds.Era:
                int wanted = sim.Content.TryGet(m.Era!, out EraDef era) ? era.Order : int.MaxValue;
                return (sim.World is null ? 0 : Construction.CurrentEra(sim).Order, wanted);
            case MilestoneKinds.CampFound:
                return (CampFound(sim, m.Side!, m.Stands) ? 1 : 0, 1);
            case MilestoneKinds.HordeBeaten:
                // Step 2 wave 2.5: with no camp of the side left nobody calls a Horde, so that counts too (the arc never stalls on it).
                return (HordeRules.IsBeaten(sim) || NoCampLeft(sim, m.Side!) ? 1 : 0, 1);
            case MilestoneKinds.StrongholdTaken:
                // Wave 4b (Г7): the beaten Horde's stronghold taken; with no camp of the side left nobody calls a Horde, so that counts too.
                // Step 4, wave 4.14 (A3-33, small decision 24): a stronghold of the side plundered or taken with its chief fallen, fled or yielded.
                return (HordeRules.StrongholdTaken(sim) || NoCampLeft(sim, m.Side!) || HallWon(sim, m.Side!) ? 1 : 0, 1);
            default:
                return (0, 1);
        }
    }

    // Step 4, wave 4.14 (A3-33): the hall of a stronghold of `side` is won (ChiefHallRules.OnFell).
    private static bool HallWon(Simulation sim, string side)
    {
        foreach (ChiefHall hall in sim.World?.Factions.ChiefHalls.Halls ?? [])
        {
            if (hall.Won && StrategicSettlements.TryGet(sim.World!, hall.Settlement, out SettlementRecord s) && IsOfSide(sim.Content, s.Faction, side))
            {
                return true;
            }
        }

        return false;
    }

    // Step 3b, wave 3б.9: the player plundered or burnt a stand of `side`.
    private static bool StandTaken(Simulation sim, string side) =>
        sim.World is { } world && world.Factions.Settlements.Any(s => Raids.StandRules.IsTaken(s) && IsOfSide(sim.Content, s.Faction, side));

    // Every camp of `side` is destroyed or taken, and there was one. Step 4, wave 4.13 (A3-21): a taken camp never raids, calls or joins a
    // Horde, so with the rest burnt nobody is left to do what the milestone waits for and the arc must not stall on it.
    private static bool NoCampLeft(Simulation sim, string side)
    {
        int camps = 0;
        int gone = 0;
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            if (IsOfSide(sim.Content, s.Faction, side) && !s.IsStand)
            {
                camps++;
                gone += s.State == SettlementState.Destroyed || s.IsSubjugated ? 1 : 0;
            }
        }

        return camps > 0 && gone == camps;
    }

    // Every camp of a race that raids (races.json "raids") is destroyed or taken (wave 4.13), and there was one: nobody is left to send a raid.
    private static bool NoRaiderLeft(Simulation sim)
    {
        int camps = 0;
        int gone = 0;
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            if (FactionIds.IsAi(sim.Content, s.Faction) && FactionIds.RaceOf(sim.Content, s.Faction).Raids && !s.IsStand)
            {
                camps++;
                gone += s.State == SettlementState.Destroyed || s.IsSubjugated ? 1 : 0;
            }
        }

        return camps > 0 && gone == camps;
    }

    // Step 2 wave 2.5: a camp of `side` the player knows (its mark on the map: a scout's report, the hunters' word, a sight), or one he
    // destroyed already (a destroyed camp leaves the map but was found). Step 3b, wave 3б.8: a raid's stand is no camp of the arc (a left stand is
    // «destroyed» without being found). Wave 3б.9 (P-314): for a milestone that counts stands (`stands`), a stand the player knows standing, or one
    // he took (StandRules.IsTaken: he found it to take it), counts too.
    private static bool CampFound(Simulation sim, string side, bool stands)
    {
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            bool counts = s.IsStand ? stands && (Raids.StandRules.IsTaken(s) || Raids.Scouting.IsKnownCamp(sim, s.Id))
                : s.State == SettlementState.Destroyed || Raids.Scouting.IsKnownCamp(sim, s.Id);
            if (IsOfSide(sim.Content, s.Faction, side) && counts)
            {
                return true;
            }
        }

        return false;
    }

    private static int CountCamps(Simulation sim, string side, bool destroyedOnly)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(side);
        int count = 0;
        foreach (SettlementRecord s in sim.World?.Factions.Settlements ?? [])
        {
            if (IsOfSide(sim.Content, s.Faction, side) && !s.IsStand && (!destroyedOnly || s.State == SettlementState.Destroyed))
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsOfSide(ContentCatalog content, int faction, string side) =>
        FactionIds.IsAi(content, faction) && string.Equals(FactionIds.RaceOf(content, faction).Side, side, StringComparison.Ordinal);
}
