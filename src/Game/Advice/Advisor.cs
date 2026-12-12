using System.Text.Json;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;

namespace Game.Advice;

/// <summary>One condition of a problem or a step as it stands now.</summary>
/// <param name="Condition">The condition.</param>
/// <param name="Current">What the settlement has (residents, buildings, days of food, permille of the storage…).</param>
/// <param name="Target">What the condition needs.</param>
/// <param name="Met">True when it holds.</param>
public readonly record struct ConditionState(AdviceCondition Condition, long Current, long Target, bool Met);

/// <summary>Step 4, wave 4.3 (A2-28): a tick of the first raid's lesson as it stands now.</summary>
/// <param name="Id">The tick's id (text <c>goal.first_raid.&lt;id&gt;</c>).</param>
/// <param name="State">Its condition now.</param>
public readonly record struct LessonTickState(string Id, ConditionState State);

/// <summary>A problem with every condition as it stands now.</summary>
/// <param name="Def">The problem.</param>
/// <param name="Conditions">Its conditions, in data order.</param>
public sealed record ProblemState(ProblemDef Def, IReadOnlyList<ConditionState> Conditions)
{
    /// <summary>True when every condition holds (nothing is in the way).</summary>
    public bool Met => Conditions.All(c => c.Met);
}

/// <summary>A step of the way with every condition as it stands now.</summary>
/// <param name="Def">The step.</param>
/// <param name="Conditions">Its conditions, in data order.</param>
public sealed record StepState(StepDef Def, IReadOnlyList<ConditionState> Conditions)
{
    /// <summary>True when every condition holds.</summary>
    public bool Met => Conditions.All(c => c.Met);
}

/// <summary>What got done: a problem of the prologue, a step of the way or a milestone of the arc.</summary>
public enum AdviceKind
{
    /// <summary>A problem of the prologue done, or a problem that was the main one and holds again (fixed).</summary>
    Problem = 0,

    /// <summary>A step of the way.</summary>
    Step = 1,

    /// <summary>A milestone of Core's arc «Летопись в трёх актах».</summary>
    Arc = 2,
}

/// <summary>Something the advisor showed that got done (the panel ticks it off, the bell rings).</summary>
/// <param name="Id">The problem, step or milestone.</param>
/// <param name="Kind">What it is.</param>
/// <param name="PartyDone">True when it was the arc's last milestone (the party is won).</param>
public readonly record struct AdviceCompletion(string Id, AdviceKind Kind, bool PartyDone);

/// <summary>
/// The advisor «Что мешает?» (step 2 wave 2.5, STEP2-PLAN row 24, UX-13; it replaces the goals panel of wave 1a): one main problem with
/// its fix and up to <see cref="MaxOthers"/> more, the next step of the way, and the next milestone of Core's arc. Everything is read from
/// the simulation (Core) and nothing is changed: the panel only shows it, its «Исправить» button gives the command of
/// <see cref="AdvisorFixes"/> like any other button.
/// <para><b>Problems</b> (data order is priority). The prologue's (<see cref="ProblemDef.Once"/>: wood, the fire, a house, a storage, a
/// field) stand first while not done: done once, a problem of the prologue stays done for the game, and a later one done marks the
/// earlier ones done (the player found his own way). Every other problem stands while one of its conditions fails and its
/// <c>when</c> holds, as often as that happens. A problem whose fix is already under way (<see cref="IsUnderWay"/>: the house it asks
/// for is being built, the hold it asks for is set and somebody gathers) yields to the next one, so the advisor never nags about what
/// the player already did and never loops.</para>
/// <para><b>The way</b> (the economy's ladder of the concept rework 1b, A1-32): its first step not done, plans (a step with a
/// <c>when</c>) only while their <c>when</c> holds; a step done stays done, and only a later era reached sweeps the steps before
/// it. <b>The arc</b> is the party's of Core (<see cref="PartyRules"/>, saved with the game); its milestones are ticked off as Core
/// reaches them.</para>
/// <para>The done prologue problems and steps are written to a small file next to the saves (<see cref="ToJson"/>, <see cref="Load"/>;
/// cut to the loaded tick like the chronicle). Godot-free: the tests and the bot «novice who follows the hints» run it on real
/// simulations.</para>
/// </summary>
public sealed class Advisor
{
    /// <summary>Problems shown besides the main one at most (under «ещё»).</summary>
    public const int MaxOthers = 2;

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Dictionary<string, long> _done = new(StringComparer.Ordinal);
    private readonly List<AdviceCompletion> _completed = [];
    private readonly List<string> _watched = [];
    private Simulation? _seen;
    private bool _primed;
    private int _arcSeen = -1;
    private string? _shownStep;

    // The other problems that were the main one and stand still (or wait for their fix): fixed, they ring.
    private readonly HashSet<string> _fixing = new(StringComparer.Ordinal);

    /// <summary>Creates the advisor for the data <paramref name="data"/>.</summary>
    public Advisor(AdvisorFile data) => Data = data ?? throw new ArgumentNullException(nameof(data));

    /// <summary>The problems and the way.</summary>
    public AdvisorFile Data { get; }

    /// <summary>The main problem now with its fix, or null when nothing is in the way.</summary>
    public ProblemState? Problem { get; private set; }

    /// <summary>The next problems after the main one (at most <see cref="MaxOthers"/>; one per fix).</summary>
    public IReadOnlyList<ProblemState> Others { get; private set; } = [];

    /// <summary>The problems that stand but whose fix is under way (they wait for it; shown nowhere as a problem).</summary>
    public IReadOnlyList<ProblemState> UnderWay { get; private set; } = [];

    /// <summary>The step of the way now, or null when the way has nothing ready (every step done, the plans not ready).</summary>
    public StepState? Next { get; private set; }

    /// <summary>The arc's next milestone with its act, or null once the arc is played through or the party ended.</summary>
    public ArcStep? Arc { get; private set; }

    /// <summary>What the arc's next milestone counts now (default without one).</summary>
    public MilestoneProgress ArcProgress { get; private set; }

    /// <summary>Milestones of the arc reached so far.</summary>
    public int ArcReached { get; private set; }

    /// <summary>Milestones of the arc.</summary>
    public int ArcCount { get; private set; } = 1;

    /// <summary>The id of the arc's act now (the text keys <c>arc.act.&lt;id&gt;.*</c>; the last act once played through); empty before the first update.</summary>
    public string ArcActId { get; private set; } = string.Empty;

    /// <summary>True once every milestone of the arc is reached (the party is won; the game goes on freely).</summary>
    public bool ArcComplete => ArcReached >= ArcCount;

    /// <summary>The plain steps of the way (the plans of war left out): the panel's «3 из 12».</summary>
    public IEnumerable<StepDef> WaySteps => Data.Steps.Where(s => !IsPlan(s));

    /// <summary>Plain steps of the way done so far.</summary>
    public int WayDone => WaySteps.Count(s => IsDone(s.Id));

    /// <summary>The file next to the saves that keeps the advisor of the game of <paramref name="seed"/> on a map of <paramref name="mapSize"/>.</summary>
    public static string FileName(ulong seed, int mapSize) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"advisor_{seed}_{mapSize}.json");

    /// <summary>True when the prologue problem or the step <paramref name="id"/> is done for good (any other problem never is).</summary>
    public bool IsDone(string id) => _done.ContainsKey(id);

    /// <summary>What was shown and got done since the last call (the panel ticks it off), oldest first.</summary>
    public IReadOnlyList<AdviceCompletion> TakeCompleted()
    {
        if (_completed.Count == 0)
        {
            return [];
        }

        AdviceCompletion[] taken = [.. _completed];
        _completed.Clear();
        return taken;
    }

    /// <summary>
    /// Starts on <paramref name="sim"/> (a new game or a load): forgets the old game, then reads <paramref name="saved"/> (the
    /// advisor's file of this seed and map; null for none) without what happened after the loaded tick. Nothing that is true already
    /// rings the bell.
    /// </summary>
    public void Adopt(Simulation sim, string? saved)
    {
        ArgumentNullException.ThrowIfNull(sim);
        _done.Clear();
        _completed.Clear();
        _watched.Clear();
        _seen = sim;
        _primed = false;
        _arcSeen = -1;
        _shownStep = null;
        _fixing.Clear();
        Problem = null;
        Others = [];
        UnderWay = [];
        Next = null;
        Arc = null;
        ArcReached = 0;
        Requests = [];
        if (saved is not null && sim.Tick > 0)
        {
            Load(saved, sim.Tick);
        }
    }

    /// <summary>Reads the simulation and works out the problems, the way and the arc (call it a few times a second, or each decision).</summary>
    public void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!ReferenceEquals(sim, _seen))
        {
            Adopt(sim, null);
        }

        if (sim.World is not { } world)
        {
            return;
        }

        EvaluateProblems(sim);
        EvaluateWay(sim);
        EvaluateArc(sim, world);
        Requests = CityRequests.Open(sim);
        _primed = true;
    }

    /// <summary>The state of every condition of <paramref name="problem"/> now.</summary>
    public static ProblemState StateOf(Simulation sim, ProblemDef problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        return new ProblemState(problem, Measure(sim, problem.Conditions));
    }

    /// <summary>The state of every condition of <paramref name="step"/> now.</summary>
    public static StepState StateOf(Simulation sim, StepDef step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return new StepState(step, Measure(sim, step.Conditions));
    }

    /// <summary>True when <paramref name="step"/> is a plan (a step with a <c>when</c>): shown only while its <c>when</c> holds, done only by its own conditions.</summary>
    public static bool IsPlan(StepDef step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.When is not null;
    }

    /// <summary>True when the plan <paramref name="step"/> may be shown now (its <c>when</c> holds); always true for a plain step.</summary>
    public static bool IsReady(Simulation sim, StepDef step) => !IsPlan(step) || Applies(sim, step.When);

    /// <summary>True when every one of <paramref name="conditions"/> holds now (none: always).</summary>
    public static bool Applies(Simulation sim, IReadOnlyList<AdviceCondition>? conditions)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return conditions is null || conditions.All(c => Measure(sim, c).Met);
    }

    /// <summary>
    /// True when the fix of <paramref name="problem"/> is under way already, so the problem waits for it instead of asking again:
    /// <see cref="FixKind.Build"/> — a building of the type is being built (or, at the era's limit, upgraded);
    /// <see cref="FixKind.Staff"/> — a building of the type is being built (its worker comes once it stands);
    /// <see cref="FixKind.Upgrade"/> — one of them is being upgraded; <see cref="FixKind.Soldier"/> — no barracks stands yet and one is
    /// being built; <see cref="FixKind.Hold"/> — the limit's «держать N» already covers what the problem asks and somebody gathers or
    /// makes its goods. The other fixes act at once and have no «under way».
    /// </summary>
    public static bool IsUnderWay(Simulation sim, ProblemState problem)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(problem);
        AdviceFix fix = problem.Def.Fix;
        return fix.Kind switch
        {
            FixKind.Build => CountIn(sim, fix.Id!, BuildingState.Constructing) > 0 || (AdvisorFixes.AtLimit(sim, fix.Id!) && CountIn(sim, fix.Id!, BuildingState.Upgrading) > 0),
            FixKind.Staff => CountIn(sim, fix.Id!, BuildingState.Constructing) > 0,
            FixKind.Upgrade => CountIn(sim, fix.Id!, BuildingState.Upgrading) > 0,
            FixKind.Soldier => Construction.CountFinished(sim, fix.Id!) == 0 && CountIn(sim, fix.Id!, BuildingState.Constructing) > 0,
            FixKind.Hold => AdvisorFixes.HoldCovers(sim, fix.Id!, problem) && HasProducer(sim, fix.Id!),
            FixKind.Prosperity => sim.Content.Prosperity.Lifts.Any(l => CountIn(sim, l, BuildingState.Constructing) > 0),
            _ => false,
        };
    }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-10): the townsfolk's open requests with what the town has of each wish (Core's <c>CityRequests</c>), in order
    /// of opening — the hints of what the town needs next.
    /// </summary>
    public IReadOnlyList<RequestState> Requests { get; private set; } = [];

    /// <summary>The advisor's memory as JSON (the done prologue problems and steps, each with its tick).</summary>
    public string ToJson() => JsonSerializer.Serialize(new AdvisorMemory(
        [.. _done.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => new DoneEntry(d.Key, d.Value))]), _json);

    /// <summary>Reads <paramref name="json"/> (from <see cref="ToJson"/>), leaving out what happened after <paramref name="tick"/> and ids the data does not keep.</summary>
    public void Load(string json, long tick)
    {
        ArgumentNullException.ThrowIfNull(json);
        AdvisorMemory file = JsonSerializer.Deserialize<AdvisorMemory>(json, _json) ?? throw new InvalidDataException("The advisor's file is empty.");
        foreach (DoneEntry entry in file.Done ?? [])
        {
            if (entry.Tick <= tick && (Data.Problems.Any(p => p.Id == entry.Id && p.Once) || Data.Steps.Any(s => s.Id == entry.Id)))
            {
                _done[entry.Id] = entry.Tick;
            }
        }
    }

    // The problems: the prologue's sweep (a later one done marks the earlier ones done), then every problem that stands in data order;
    // those whose fix is under way wait. A prologue problem that was on the panel (main, under «ещё» or waiting for its fix) and is done
    // now is ticked off.
    private void EvaluateProblems(Simulation sim)
    {
        IReadOnlyList<ProblemDef> problems = Data.Problems;
        var states = new ProblemState[problems.Count];
        bool laterDone = false;
        for (int i = problems.Count - 1; i >= 0; i--)
        {
            ProblemDef def = problems[i];
            states[i] = StateOf(sim, def);
            if (!def.Once)
            {
                continue;
            }

            if (!_done.ContainsKey(def.Id) && (states[i].Met || laterDone))
            {
                _done[def.Id] = sim.Tick;
            }

            laterDone |= _done.ContainsKey(def.Id);
        }

        if (_primed)
        {
            foreach (string id in _watched.Where(_done.ContainsKey))
            {
                _completed.Add(new AdviceCompletion(id, AdviceKind.Problem, false));
            }
        }

        var standing = new List<ProblemState>();
        var waiting = new List<ProblemState>();
        for (int i = 0; i < problems.Count; i++)
        {
            ProblemDef def = problems[i];
            bool stands = def.Once ? !_done.ContainsKey(def.Id) : !states[i].Met && Applies(sim, def.When);
            if (stands)
            {
                (IsUnderWay(sim, states[i]) ? waiting : standing).Add(states[i]);
            }
        }

        Problem = standing.Count > 0 ? standing[0] : null;

        // A problem that was the main one and is gone because it holds again (and still applies) is fixed: ticked off like the goals
        // panel's warnings were — also after waiting for its fix. One pushed down by another problem, or that no longer applies, is
        // forgotten: it rings nothing.
        foreach (string id in _fixing.ToArray())
        {
            int at = IndexOfProblem(id);
            bool applies = at >= 0 && Applies(sim, problems[at].When);
            if (applies && states[at].Met)
            {
                if (_primed)
                {
                    _completed.Add(new AdviceCompletion(id, AdviceKind.Problem, false));
                }

                _fixing.Remove(id);
            }
            else if (!applies || (Problem?.Def.Id != id && !waiting.Any(p => p.Def.Id == id)))
            {
                _fixing.Remove(id);
            }
        }

        if (Problem is { Def.Once: false } main)
        {
            _fixing.Add(main.Def.Id);
        }

        var others = new List<ProblemState>();
        for (int i = 1; i < standing.Count && others.Count < MaxOthers; i++)
        {
            // One line per fix: «нужен дом» and «ещё один дом» press the same button.
            if (standing[i].Def.Fix != Problem!.Def.Fix && others.All(o => o.Def.Fix != standing[i].Def.Fix))
            {
                others.Add(standing[i]);
            }
        }

        Others = others;
        UnderWay = waiting;
        _watched.Clear();
        _watched.AddRange(standing.Concat(waiting).Where(p => p.Def.Once && (ReferenceEquals(p, Problem) || others.Contains(p) || waiting.Contains(p))).Select(p => p.Def.Id));
    }

    private int IndexOfProblem(string id)
    {
        for (int i = 0; i < Data.Problems.Count; i++)
        {
            if (Data.Problems[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    // The way: the first step not done whose plan is ready (only a later era reached marks the steps before it done, plans aside). A step
    // shown last time and done now is ticked off once, and an era reached rings its bell even while the way showed a step before it.
    private void EvaluateWay(Simulation sim)
    {
        IReadOnlyList<StepDef> chain = Data.Steps;
        bool laterEraDone = false;
        string? eraReached = null;
        var states = new StepState[chain.Count];
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            states[i] = StateOf(sim, chain[i]);
            bool plan = IsPlan(chain[i]);
            bool era = !plan && chain[i].Conditions.Any(c => c.Kind == AdviceConditionKind.Era);
            if (!_done.ContainsKey(chain[i].Id) && (states[i].Met || (!plan && laterEraDone)))
            {
                _done[chain[i].Id] = sim.Tick;
                eraReached ??= era && states[i].Met ? chain[i].Id : null;
            }

            laterEraDone |= era && _done.ContainsKey(chain[i].Id);
        }

        StepState? line = null;
        for (int i = 0; i < chain.Count && line is null; i++)
        {
            if (!_done.ContainsKey(chain[i].Id) && IsReady(sim, chain[i]))
            {
                line = states[i];
            }
        }

        string? before = _shownStep;
        if (_primed && before is not null && before != line?.Def.Id && _done.ContainsKey(before))
        {
            _completed.Add(new AdviceCompletion(before, AdviceKind.Step, false));
        }

        if (_primed && eraReached is not null && eraReached != before)
        {
            _completed.Add(new AdviceCompletion(eraReached, AdviceKind.Step, false));
        }

        Next = line;
        _shownStep = line?.Def.Id;
    }

    // The arc of Core: its next milestone and what it counts; a milestone reached since the last look is ticked off (the last one with
    // the party won).
    private void EvaluateArc(Simulation sim, GameWorld world)
    {
        IReadOnlyList<ArcStep> arc = PartyRules.Arc(sim);
        ArcCount = arc.Count;
        ArcReached = world.Chief.Milestone;
        ArcStep? next = PartyRules.NextStep(sim);
        ArcActId = next?.Act.Id ?? (arc.Count > 0 ? arc[^1].Act.Id : string.Empty);
        if (_primed && _arcSeen >= 0 && ArcReached > _arcSeen)
        {
            for (int i = _arcSeen; i < ArcReached && i < arc.Count; i++)
            {
                _completed.Add(new AdviceCompletion(arc[i].Milestone.Id, AdviceKind.Arc, world.Chief.Outcome == PartyRules.Victory && i == arc.Count - 1));
            }
        }

        _arcSeen = ArcReached;
        if (next is null || world.Chief.Outcome != PartyRules.None)
        {
            Arc = null;
            ArcProgress = default;
            return;
        }

        Arc = next;
        ArcProgress = PartyRules.Progress(sim, next.Milestone);
    }

    private static ConditionState[] Measure(Simulation sim, IReadOnlyList<AdviceCondition> conditions)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var states = new ConditionState[conditions.Count];
        for (int i = 0; i < states.Length; i++)
        {
            states[i] = Measure(sim, conditions[i]);
        }

        return states;
    }

    /// <summary>What <paramref name="c"/> counts now and whether it holds.</summary>
    public static ConditionState Measure(Simulation sim, AdviceCondition c)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(c);
        ContentCatalog content = sim.Content;
        GameWorld? world = sim.World;
        long current;
        long target = c.Count;
        bool met;
        switch (c.Kind)
        {
            case AdviceConditionKind.Item:
                current = world is not null && content.TryGetId(c.Id!, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
                met = current >= target;
                break;
            case AdviceConditionKind.Building:
                current = c.Level <= 1 ? Construction.CountFinished(sim, c.Id!) : world is null ? 0 : CountAtLevel(sim, world, c.Id!, c.Level);
                met = current >= target;
                break;
            case AdviceConditionKind.Population:
                current = world is null ? 0 : Construction.SettlementPopulation(sim); // step 4, wave 4.5: servicemen are no residents
                met = current >= target;
                break;
            case AdviceConditionKind.Era:
                EraDef? wanted = content.Eras.FirstOrDefault(e => e.Id == c.Id);
                current = world is null ? 0 : Construction.CurrentEra(sim).Order;
                target = wanted?.Order ?? int.MaxValue;
                met = current >= target;
                break;
            case AdviceConditionKind.Soldiers:
                current = world is null ? 0 : CountSoldiers(content, world);
                met = current >= target;
                break;
            case AdviceConditionKind.FreePlaces:
                current = world is null ? 0 : Math.Max(0, Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world));
                met = current >= target;
                break;
            case AdviceConditionKind.StorageBelow:
                StorageFill fill = StorageFill.Capture(sim);
                current = fill.Permille;
                met = fill.Capacity == 0 || current < target;
                break;
            case AdviceConditionKind.FoodDays:
                long need = FoodSupply.DailyNeed(sim);
                current = need == 0 ? long.MaxValue : FoodSupply.Stored(sim) / need;
                met = need == 0 || current >= target;
                break;
            case AdviceConditionKind.Workers:
                current = world is null ? 0 : CountWorkers(sim, world, c.Id!);
                met = current >= target;
                break;
            case AdviceConditionKind.Places:
                current = world is null ? 0 : PlacesOf(sim, world, c.Id!);
                target = world is null || !content.TryGetId(c.Id!, out DefId trade) ? 0 : Wants.CountOf(world, trade);
                met = current >= target;
                break;
            case AdviceConditionKind.BelowLimit:
                current = world is null ? 0 : Construction.CountOwned(sim, c.Id!);
                target = world is null || !content.TryGet(c.Id!, out BuildingDef limited) ? -1 : Construction.EraLimitOf(sim, limited);
                met = target < 0 || current < target;
                break;
            case AdviceConditionKind.Harvest:
                // Step 2, wave 2.3a: advice only (no gate of the newcomers any more): in a season with harvest the fields and
                // bakeries should feed everyone with one more mouth, else the stock melts.
                current = FoodSupply.HarvestPerDay(sim);
                target = world is null ? 0 : FoodSupply.NeedOf(sim, FoodSupply.Eaters(world) + 1, FoodSupply.Soldiers(sim));
                met = !Seasons.FieldsGrow(sim) || current >= target;
                break;
            case AdviceConditionKind.Firewood:
                (current, target) = FirewoodFor(sim);
                met = !Seasons.IsCold(sim) && current >= target;
                break;
            case AdviceConditionKind.WinterFood:
                (current, target) = WinterFoodFor(sim);
                met = current >= target;
                break;
            case AdviceConditionKind.Guarded:
                // Step 2, wave 2.3a: advice only (the wanderers' fear is gone): a raid ended within the condition's count of days
                // and not one soldier stands guard.
                current = FoodSupply.Soldiers(sim);
                target = 1;
                met = current >= target || !Core.Raids.RaidDecision.RaidEndedWithin(sim, c.Count);
                break;
            case AdviceConditionKind.Scouted:
                // Only the war camps of the evil races: a human town looked at is no camp scouted.
                current = world?.Factions.Intel.Records.Count(r => r.Observer == FactionIds.Player && r.Settlement != Building.PlayerSettlement
                    && world.Factions.Settlements.Any(s => s.Id == r.Settlement && FactionIds.IsEvil(content, s.Faction))) ?? 0;
                met = current >= target;
                break;
            case AdviceConditionKind.CampTaken:
                // Step 3b, wave 3б.8: a stand left by its clan is destroyed, but nobody took it.
                current = world?.Factions.Settlements.Count(s => FactionIds.IsEvil(content, s.Faction) && !s.IsStand && s.Level + 1 >= c.Level
                    && (s.State is SettlementState.Plundered or SettlementState.Destroyed || s.IsSubjugated)) ?? 0;
                met = current >= target;
                break;
            case AdviceConditionKind.Blueprint:
                current = Core.Siege.Engines.EngineRules.KnowsBlueprint(sim, c.Id!) ? 1 : 0;
                target = 1;
                met = current >= target;
                break;
            case AdviceConditionKind.Militia:
                // Concept rework 1b: raiders fight at the settlement — the villagers with pitchforks beside the soldiers.
                current = world?.Combat.Militia is null ? 0 : 1;
                target = 1;
                met = world is null || current >= target
                    || !world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.State == PartyState.Engaged)
                    || Core.Raids.AlarmRules.QuoteMilitia(sim).Refusal is not null;
                break;
            case AdviceConditionKind.Trade:
                (current, met) = TradeOf(sim, c);
                break;
            case AdviceConditionKind.EnemyNear:
                // Step 2 wave 2.5: an announced raid on its way (the warning raised the alarm; the player rang it off).
                current = world?.Factions.Parties.Count(p => p.Target == Building.PlayerSettlement && p.State is PartyState.Gathering or PartyState.Marching
                    && sim.Tick >= p.WarnTick) ?? 0;
                target = 0;
                met = current == 0 || Core.Raids.AlarmRules.IsOn(sim);
                break;
            case AdviceConditionKind.StockShort:
                int limit = content.Labor.LimitIndexOf(c.Id!);
                current = world is null || limit < 0 ? 0 : StockLimits.FillPermille(sim, limit);
                target = Wants.ShortFillPermille;
                met = world is not null && limit >= 0 && current < target;
                break;
            case AdviceConditionKind.Prosperity:
                // Step 3a, wave 3а.3 (A1-09): prosperity against the next center level's requirement, a problem only once the rest of it holds.
                (current, target, bool alone) = ProsperityFor(sim);
                met = world is null || target == 0 || current >= target || !alone;
                break;
            case AdviceConditionKind.ArmyStrength:
                // Step 3a, wave 3а.3б (AX14): the best strength in words a campaign would be told against a camp the player knows.
                current = world is null ? -1 : BestBand(sim, world);
                met = current >= target;
                break;
            case AdviceConditionKind.StandFound:
                // Step 3b, wave 3б.9 (A2-17): a clan's forward stand the player knows, standing.
                current = Core.Raids.StandRules.Found(sim).Count;
                met = current >= target;
                break;
            case AdviceConditionKind.StandTaken:
                current = world is null ? 0 : Core.Raids.StandRules.Taken(world).Count;
                met = current >= target;
                break;
            case AdviceConditionKind.Abducted:
                // Step 3b, wave 3б.11 (A2-19): the residents held by a camp (the record's raid is over: no carrier walks the map with him).
                current = world is null ? 0 : Core.Raids.AbductionRules.HeldCount(world);
                met = current <= target;
                break;
            case AdviceConditionKind.Defenders:
                // Step 4, wave 4.3 (A2-28): the guards, or a militia at the posts.
                current = world is null ? 0 : CountSoldiers(content, world);
                met = current >= target || world?.Combat.Militia is not null;
                break;
            case AdviceConditionKind.Bell:
                current = Core.Raids.AlarmRules.IsOn(sim) ? 1 : 0;
                target = 1;
                met = current >= target;
                break;
            case AdviceConditionKind.Walled:
                current = world is null ? 0 : CountWalled(sim, world, c.Id!);
                met = current >= target;
                break;
            default:
                throw new InvalidDataException($"Unknown advice condition {c.Kind}.");
        }

        return new ConditionState(c, current, target, met);
    }

    // Step 2 wave 2.5: the residents of the gathering trade against the condition's count; no problem while the settlement is smaller than
    // the trade's perResidents (it wants none yet) or the trade has no want.
    private static (long Current, bool Met) TradeOf(Simulation sim, AdviceCondition c)
    {
        ContentCatalog content = sim.Content;
        if (sim.World is not { } world || !content.TryGetId(c.Id!, out DefId trade))
        {
            return (0, true);
        }

        long current = Wants.CountOf(world, trade);
        int index = content.Labor.WantIndexOf(c.Id!);
        int people = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            people += resident.State != ResidentState.Leaving ? 1 : 0;
        }

        return (current, current >= c.Count || index < 0 || people < content.Labor.Wants[index].PerResidents);
    }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): the town's prosperity now, what the next center level asks for (0 when it asks for none, or once it is
    /// paid: it stands or is being built), and whether every other requirement of that level holds (prosperity alone keeps it back).
    /// </summary>
    public static (long Current, long Target, bool Alone) ProsperityFor(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long current = sim.World is null ? 0 : Core.Economy.Prosperity.Of(sim);
        if (GrowthSheet.Next(sim) is not { Paid: false } outlook || !sim.Content.TryGet(outlook.Center, out BuildingDef center))
        {
            return (current, 0, false);
        }

        BuildingLevelDef level = center.Levels[outlook.Level - 1];
        int need = Core.Economy.Prosperity.RequiredBy(level);
        bool alone = need > 0 && Construction.FirstUnmetRequirement(sim,
            level with { Requirements = [.. level.Requirements.Where(r => r.Kind != Construction.ProsperityRequirement)] }) is null;
        return (current, need, alone);
    }

    /// <summary>
    /// Step 3a, wave 3а.3б (AX14): the best strength in words (Core's <c>StrengthBand</c>, as a number) a campaign of the default fighters
    /// would be told against a camp of the evil races the player knows — scouted, neither destroyed nor subjugated; -1 without one. The
    /// estimate is the camp card's (<c>CampaignEstimate</c>): it reads the intel, never the hidden garrison.
    /// </summary>
    public static int BestBand(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        int best = -1;
        List<EntityId>? fighters = null;
        foreach (SettlementRecord camp in world.Factions.Settlements)
        {
            if (!FactionIds.IsEvil(sim.Content, camp.Faction) || camp.State == SettlementState.Destroyed || camp.IsSubjugated
                || !world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _))
            {
                continue;
            }

            fighters ??= Core.Raids.CampaignRules.DefaultFighters(sim);
            if (Core.Raids.CampaignEstimate.Of(sim, camp.Id, fighters) is { } estimate)
            {
                best = Math.Max(best, (int)estimate.Band);
            }
        }

        return best;
    }

    // Wave 3: the firewood in the storages against what the winter asks: in winter the rest of it, within a season of it the whole of
    // it, else nothing (always enough).
    private static (long Have, long Need) FirewoodFor(Simulation sim)
    {
        int until = Seasons.DaysUntilWinter(sim);
        if (until < 0 || until > sim.Content.Time.DaysPerSeason || !sim.Content.TryGetId(sim.Content.Time.FirewoodItem, out DefId wood))
        {
            return (0, 0);
        }

        SeasonDef winter = until == 0 ? Seasons.Current(sim) : Seasons.OfDay(sim, sim.Now.Day + until);
        int days = until == 0 ? Seasons.DaysLeft(sim) : sim.Content.Time.DaysPerSeason;
        return (Construction.CountAvailable(sim, wood), Seasons.FirewoodPerDay(sim, winter) * days);
    }

    // Wave 3: the food in the storages against the days without harvest ahead (the rest of a winter, or the whole coming one).
    private static (long Have, long Need) WinterFoodFor(Simulation sim)
    {
        int until = Seasons.DaysUntilWinter(sim);
        if (until < 0 || until > sim.Content.Time.DaysPerSeason)
        {
            return (0, 0);
        }

        int days = until == 0 ? Seasons.DaysLeft(sim) : sim.Content.Time.DaysPerSeason;
        return (FoodSupply.Stored(sim), FoodSupply.DailyNeed(sim) * days);
    }

    /// <summary>The player's buildings of type <paramref name="buildingId"/> in <paramref name="state"/>.</summary>
    internal static int CountIn(Simulation sim, string buildingId, BuildingState state)
    {
        if (sim.World is not { } world || !sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Def == id && building.Settlement == Building.PlayerSettlement && building.State == state ? 1 : 0;
        }

        return count;
    }

    // Somebody gathers or makes the goods of stock limit `limitId`: a resident of a trade whose want counts that limit, or a workshop
    // whose recipe makes one of its items with a worker.
    private static bool HasProducer(Simulation sim, string limitId)
    {
        ContentCatalog content = sim.Content;
        if (sim.World is not { } world)
        {
            return false;
        }

        foreach (WantDef want in content.Labor.Wants)
        {
            if (string.Equals(want.Limit, limitId, StringComparison.Ordinal) && content.TryGetId(want.Profession, out DefId trade) && Wants.CountOf(world, trade) > 0)
            {
                return true;
            }
        }

        int index = content.Labor.LimitIndexOf(limitId);
        ReadOnlySpan<EntityId> shops = world.Workshops.Entities;
        Span<Workshop> values = world.Workshops.Values;
        for (int i = 0; i < shops.Length; i++)
        {
            if (content.Get(values[i].Recipe) is RecipeDef recipe && content.TryGetId(recipe.Output.Item, out DefId product) && StockLimits.IndexOf(content, product) == index
                && WorkCrews.Of(world, shops[i]).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    // Finished buildings of the type at the level or higher (an upgrade under way counts at its old level).
    private static int CountAtLevel(Simulation sim, GameWorld world, string buildingId, int level)
    {
        if (!sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Def == id && building.Settlement == Building.PlayerSettlement && building.State != BuildingState.Constructing
                && building.Level >= level ? 1 : 0;
        }

        return count;
    }

    // Step 4, wave 4.3 (A2-28): the player's finished buildings of `buildingId` inside the ring of the fortifications (none without a ring).
    private static int CountWalled(Simulation sim, GameWorld world, string buildingId)
    {
        if (!sim.Content.TryGetId(buildingId, out DefId id) || Enclosure.Walled(sim) is not { } area)
        {
            return 0;
        }

        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Def == id && building.Settlement == Building.PlayerSettlement && building.State != BuildingState.Constructing
                && !Enclosure.InPosad(sim, area, building) ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// Step 4, wave 4.3 (A2-28): the ticks of the first raid's lesson as they stand now — from the hunter's rumour (the lesson decided) until the first
    /// raid on the player ends; empty otherwise or without <paramref name="lesson"/>.
    /// </summary>
    public static IReadOnlyList<LessonTickState> Lesson(Simulation sim, FirstRaidLessonDef? lesson)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (lesson is null || sim.World is not { } world || Core.Raids.FirstRaidLesson.Party(sim.Content, world) is null)
        {
            return [];
        }

        return [.. lesson.Ticks.Select(t => new LessonTickState(t.Id, Measure(sim, t.Condition)))];
    }

    // Work slots of the player's finished buildings whose work makes residents of `profession` (fields for farmers).
    private static int PlacesOf(Simulation sim, GameWorld world, string profession)
    {
        int places = 0;
        foreach (Building building in world.Buildings.Values)
        {
            if (building.Settlement == Building.PlayerSettlement && building.State == BuildingState.Active
                && WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out int slots)
                && WorkCrews.TryGetProfessionFor(sim.Content, kind, out DefId trade) && sim.Content.Get(trade).Id == profession)
            {
                places += slots;
            }
        }

        return places;
    }

    // Workers assigned to the finished buildings of the type, together.
    private static int CountWorkers(Simulation sim, GameWorld world, string buildingId)
    {
        if (!sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Def == id && buildings[i].Settlement == Building.PlayerSettlement && buildings[i].State != BuildingState.Constructing)
            {
                count += WorkCrews.Of(world, owners[i]).Count;
            }
        }

        return count;
    }

    // Step 4, wave 4.5 (A3-22): the levy's recruits in training count already — the hint does not ask for more while they drill.
    private static int CountSoldiers(ContentCatalog content, GameWorld world)
    {
        int count = world.Levy.Trainees.Count;
        foreach (Resident resident in world.Residents.Values)
        {
            count += WorkPriorities.IsSoldier(content.Get<ProfessionDef>(resident.Profession)) ? 1 : 0;
        }

        return count;
    }

    // The advisor's file: the done prologue problems and steps with their ticks (so a load cuts what came later). A file of the goals
    // panel (goals_<seed>_<size>.json, before step 2 wave 2.5) is not read: its name differs.
    private sealed record AdvisorMemory(List<DoneEntry>? Done);

    private sealed record DoneEntry(string Id, long Tick);
}
