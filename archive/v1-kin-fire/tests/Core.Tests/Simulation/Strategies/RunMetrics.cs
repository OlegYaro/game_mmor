using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Trade;

namespace Core.Tests.Sim.Strategies;

/// <summary>One raid on the player's settlement, as the bot saw it.</summary>
internal sealed record AuditRaid(long Warned, long Arrived, int Fighters, long Ended, int Stacks, bool Beaten, int SoldiersAtWarning, int PopulationAtWarning,
    bool Broken = false, int Fallen = 0, int CiviliansKilled = 0, bool Hunger = false)
{
    /// <summary>
    /// Wave 2: the raid was repelled — beaten, broken (its fallen reached the retreat line, <see cref="FactionEventKind.RaidRepelled"/>)
    /// or gone without any loot (no stack, no gold).
    /// </summary>
    public bool Repelled => Ended >= 0 && (Beaten || Broken || Stacks == 0);
}

/// <summary>A suspected bug of the game: an exception, a broken invariant, an impossible state.</summary>
internal sealed record AuditBug(long Tick, string Kind, string Message);

/// <summary>One CSV row: the state at the end of a game day and that day's flows.</summary>
internal sealed record AuditDay(IReadOnlyList<(string Column, string Value)> Cells)
{
    public string Get(string column) => Cells.First(c => c.Column == column).Value;

    public long Long(string column) => long.Parse(Get(column), CultureInfo.InvariantCulture);
}

/// <summary>The outcome of one strategy run.</summary>
internal sealed record AuditRun(
    string Strategy,
    ulong Seed,
    Difficulty Difficulty,
    int Days,
    IReadOnlyList<AuditDay> Rows,
    IReadOnlyDictionary<string, long> Milestones,
    IReadOnlyList<AuditRaid> Raids,
    IReadOnlyList<AuditBug> Bugs,
    IReadOnlyList<(long Tick, string Note)> Notes,
    IReadOnlyDictionary<string, long> Waits,
    IReadOnlyList<(string Building, int Count, long Cost, long Output, double PaybackDay)> Payback,
    double Seconds)
{
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Strategy}_{DifficultyNames.ToName(Difficulty)}_s{Seed}");

    public AuditDay Last => Rows[^1];

    /// <summary>Day (fractional, from the start) a milestone was first reached, or null.</summary>
    public double? DayOf(string milestone) => Milestones.TryGetValue(milestone, out long tick) ? tick / (double)TicksPerDay : null;

    public const int TicksPerDay = 9000;
}

/// <summary>
/// The metrics of one run (design audit, stage 1A): events collected every tick by their sequence numbers (the world keeps
/// only the latest 64 of each kind), resident idle time, the decision samples (what the player could do), milestones, and one
/// <see cref="AuditDay"/> per game day; the daily invariant checks of <see cref="BotSimulation.CheckInvariants"/> are turned
/// into <see cref="AuditBug"/>s instead of failing the run.
/// </summary>
internal sealed class RunMetrics
{
    // Ticks between two looks at why an idle resident stands (the limit sums the storages).
    private const int LimitSampleTicks = 10;

    /// <summary>The stock columns of the CSV (backpack plus storages).</summary>
    public static readonly string[] Items =
        ["wood", "stone", "berries", "vegetable", "wheat", "flour", "bread", "lumber", "stone_block", "ore", "ingot", "sword", "bow"];

    /// <summary>Profession columns; every other profession counts as <c>prof_other</c> (the specialists).</summary>
    public static readonly string[] Professions = ["lumberjack", "farmer", "stonemason", "miner", "craftsman", "guard", "archer"];

    // Ledger flows of the daily columns: (column, flow, item).
    private static readonly (string Column, LedgerFlow Flow, string Item)[] _flows =
    [
        ("gathered_wood", LedgerFlow.Gathered, "wood"), ("gathered_stone", LedgerFlow.Gathered, "stone"),
        ("gathered_berries", LedgerFlow.Gathered, "berries"), ("harvested_vegetable", LedgerFlow.Harvested, "vegetable"),
        ("harvested_wheat", LedgerFlow.Harvested, "wheat"), ("mined_ore", LedgerFlow.Gathered, "ore"),
        ("made_lumber", LedgerFlow.Produced, "lumber"), ("made_stone_block", LedgerFlow.Produced, "stone_block"),
        ("made_flour", LedgerFlow.Produced, "flour"), ("made_bread", LedgerFlow.Produced, "bread"),
        ("made_ingot", LedgerFlow.Produced, "ingot"), ("made_sword", LedgerFlow.Produced, "sword"), ("made_bow", LedgerFlow.Produced, "bow"),
        ("taxed_gold", LedgerFlow.Taxed, "gold"), ("found_gold", LedgerFlow.Found, "gold"),
        ("spent_wood", LedgerFlow.Spent, "wood"), ("spent_stone", LedgerFlow.Spent, "stone"), ("lost_items", LedgerFlow.Lost, ""),
        ("eaten", LedgerFlow.Eaten, ""),

        // Wave 6: the gold of the living world — tribute of the subjugated camps, ransoms of the captives.
        ("tribute_gold", LedgerFlow.Tribute, "gold"), ("ransom_gold", LedgerFlow.Ransom, "gold"),
    ];

    // Producing building types and what they make (payback): output item, input items of its recipe.
    private static readonly (string Building, string Output)[] _producers =
    [
        ("field", "vegetable"), ("wheat_field", "wheat"), ("mine", "ore"), ("sawmill", "lumber"), ("stonecutter", "stone_block"),
        ("mill", "flour"), ("bakery", "bread"), ("smelter", "ingot"), ("forge", "sword"), ("house", "gold"),
    ];

    private readonly BotContext _bot;
    private readonly string _strategy;
    private readonly ulong _seed;
    private readonly Difficulty _difficulty;
    private readonly List<AuditDay> _rows = [];
    private readonly Dictionary<string, long> _milestones = new(StringComparer.Ordinal);
    private readonly List<AuditRaid> _raids = [];
    private readonly List<AuditBug> _bugs = [];
    private readonly HashSet<string> _bugKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _sellPrice = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _ledgerAtDayStart = new(StringComparer.Ordinal);
    private readonly List<Dictionary<string, int>> _finishedByDay = [];
    private readonly List<Dictionary<string, long>> _flowByDay = [];
    private long _lastBuilding;
    private long _lastResident;
    private long _lastFaction;
    private long _lastTrade;
    private long _lastCombat;
    private int _arrivals;
    private int _departures;
    private int _otherLeft;
    private int _killed;
    private int _killedSoldiers;
    private int _wounded; // step 4, wave 4.17 (A3-29): carried off wounded, risen again, dead of the wounds
    private int _woundedRisen;
    private int _diedOfWounds;
    private long _residentTicks;
    private long _idleTicks;
    private long _idleLaborerTicks;
    private long _idleLimitTicks;
    private int _samples;
    private int _noOptionSamples;
    private long _optionSum;
    private long _heroSamples;
    private long _heroIdle;
    private long _actionsAtDayStart;
    private long _decisionsAtDayStart;
    private int _refusals;

    // Wave 2b: the militia's calls, villagers called and members who withdrew wounded (cumulative).
    private int _militiaCalls;
    private int _militiaCalled;
    private int _militiaWithdrew;
    private int _caravans;

    // Wave 4: the places of power taken (step 2, wave 2.4a: a one-time find), the healers' treatments, the points opened without a find.
    private long _lastLair;
    private int _lairsTaken;
    private int _treated;
    private int _healerBusy;
    private int _openedSeen;
    private int _emptyOpened;
    private long _lastEconomy;
    private long _soldGold;
    private long _boughtGold;
    private readonly long _started;
    private int _maxPopulation;

    public RunMetrics(BotContext bot, string strategy, ulong seed, Difficulty difficulty)
    {
        _bot = bot;
        _strategy = strategy;
        _seed = seed;
        _difficulty = difficulty;
        foreach (TradeGoodDef good in bot.Content.Trade.Goods)
        {
            _sellPrice[good.Item] = good.Sell * 1000 / TradeBalanceDef.PriceCount; // prices are per ten; thousandths of gold apiece
        }

        _sellPrice["gold"] = 1000;
        _started = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach ((string column, _, _) in _flows)
        {
            _ledgerAtDayStart[column] = 0;
        }
    }

    public IReadOnlyList<AuditDay> Rows => _rows;

    /// <summary>Records a suspected bug once per kind and message start.</summary>
    public void Bug(string kind, string message)
    {
        string key = kind + ":" + (message.Length > 80 ? message[..80] : message);
        if (_bugKeys.Add(key))
        {
            _bugs.Add(new AuditBug(_bot.Tick, kind, message.Replace('\n', ' ').Replace('\r', ' ')));
        }
    }

    // Wave 5b, step 2 wave 2.4b (CUT-08): the days each decree was on (counted at the first sample of a day) and the era's feasts held.
    private int _edictDays;
    private long _edictDay = -1;
    private int _eraFeasts;
    private int _requestsDone;

    // Wave 5b-1: the assault both ways.
    private int _ownLadders;
    private int _enemyGatesBroken;
    private int _ownPours;
    private int _campPours;
    private int _stones;
    private int _ramsBuilt;
    private int _ramsLost;
    private int _enemyRamsLost;
    private int _sorties;

    // Wave 5b-2: the campaigns (ADR 0029).
    private long _lastCampaign;
    private int _campaigns;
    private int _campaignsHome;
    private int _campaignStorms;
    private int _campaignFallbacks;
    private int _campaignLost;
    private int _campaignSlain;
    private int _campaignTaken;
    private long _campaignTicks;
    private int _campaignsHungry; // step 4, wave 4.10 (A3-19)
    private int _siegeDays; // step 4, wave 4.11 (A3-05)
    private int _surrenders;
    private int _trainsHome;
    private long _trainFoodTenths;
    private string _campaignLast = string.Empty;
    private long _lastChiefEvent;

    // Wave 6: the living world (ADR 0030) — the captives, the subjugated camps (cumulative).
    private int _captivesTaken;
    private int _captivesReleased;
    private int _captivesRansomed;
    private int _captivesLetGo;
    private int _campsSubjugated;
    private int _campsReleased;
    private int _tributeDays;
    private int _subjugatedRaids;
    private int _standsTaken;

    // Step 3b, wave 3б.11 (A2-19): the residents seized on the map, taken away, taken back on the map, come home, and the days the freed were away.
    private int _abductSeized;
    private int _abductTaken;
    private int _abductRescued;
    private int _abductReturned;
    private int _abductWaitDays;

    // Step 3b, wave 3б.13 (A2-18, A2-24): the loads taken back from a camp, the watches sent, the raids a watch told at once.
    private int _lootRecovered;
    private int _watches;
    private int _watchWords;
    private int _foreseen;

    // Step 3b, wave 3б.14 (A2-07): the ways back that forked (trail ids seen with a fork) and the scouts' letters at a fork.
    private readonly HashSet<int> _forked = [];
    private int _forkLetters;

    // Step 3b, wave 3б.15 (A2-39): the bearings on the smoke of a camp sought (from a tower, from the chief).
    private int _bearings;
    private int _chiefBearings;

    // Wave 4b (Г10, 05_progression §6.3 п. 5; step 2 wave 2.5: the advisor «Что мешает?»): the advisor of the run (the same the game
    // shows), the ticks its prologue problems, steps of the way and milestones of the arc were done, the decisions with nothing ahead (P5),
    // the engines built by kind, the units the campaigns stormed with (P8).
    private readonly Game.Advice.Advisor _board = new(GuidedStrategy.Data);
    private readonly List<long> _goalTicks = [];
    private readonly Dictionary<string, int> _enginesBuilt = new(StringComparer.Ordinal);
    private readonly HashSet<string> _stormKinds = new(StringComparer.Ordinal);
    private long _lastGoalTick;
    private int _mediumEmpty;
    private int _shortEmpty;
    private string _shortGoal = "-";
    private string _mediumGoal = "-";
    private int _hordeNotBeaten;

    // Concept rework step 1: the tick somebody went on the track still followed, or null.
    private long? _trackOut;

    // Step 3b (A2-03): the highest level noted of every investigation, by number.
    private readonly Dictionary<int, int> _searchLevels = [];

    // Step 4, wave 4.4 (AX67): raids with an engine of the enemy declared before the player's town.
    private int _engineRaidsBeforeTown;

    private void Reach(string milestone)
    {
        _milestones.TryAdd(milestone, _bot.Tick);
    }

    private int EraOrderOf(string era) => _bot.Content.Eras.First(e => e.Id == era).Order;

    // The advisor of this decision: what got done since the last one (the gap between two is P1/P2 and the gauge's metric 5; step 2
    // wave 2.5: the prologue problems, the steps of the way and the arc's milestones — a problem that stands and goes is no milestone),
    // the decisions with nothing ahead (P5: neither a step of the way nor a milestone of the arc), the problem and the step now.
    private void SampleGoals(GameWorld world)
    {
        _board.Update(_bot.Sim);
        foreach (Game.Advice.AdviceCompletion done in _board.TakeCompleted())
        {
            _goalTicks.Add(_bot.Tick);
            _lastGoalTick = _bot.Tick;
            Reach("goal:" + done.Id);
        }

        if (HordeRules.StrongholdTaken(_bot.Sim))
        {
            Reach("stronghold_taken");
        }

        // Concept rework 1b: «scout_camp» is a plan now, done by its own condition whether or not the ribbon showed it.
        if (_board.IsDone("scout_camp"))
        {
            Reach("camp_scouted");
        }

        _shortGoal = _board.Problem?.Def.Id ?? "-";
        _mediumGoal = _board.Next?.Def.Id ?? "-";
        _shortEmpty += _board.Problem is null ? 1 : 0;
        _mediumEmpty += _board.Next is null && _board.Arc is null && world.Chief.Outcome == PartyRules.None ? 1 : 0;
    }

    // The longest wait between two goals done in the days [from, to) — the start counts as a goal done at tick 0 (P1, P2).
    private long LongestGoalGap(int fromDay, int toDay)
    {
        long from = (long)fromDay * AuditRun.TicksPerDay;
        long to = Math.Min((long)toDay * AuditRun.TicksPerDay, _bot.Tick);
        long previous = from;
        long longest = 0;
        foreach (long tick in _goalTicks)
        {
            if (tick < from)
            {
                previous = from;
                continue;
            }

            if (tick >= to)
            {
                break;
            }

            longest = Math.Max(longest, tick - previous);
            previous = tick;
        }

        return to > from ? Math.Max(longest, to - previous) : 0;
    }

    /// <summary>A decision sample: what the player could do now (the "nothing to do" metric) and the milestones.</summary>
    public void Sample()
    {
        GameWorld world = _bot.World;
        int options = CountOptions();
        _samples++;
        _optionSum += options;
        _noOptionSamples += options == 0 ? 1 : 0;

        int population = _bot.Population;
        _maxPopulation = Math.Max(_maxPopulation, population);
        foreach (int threshold in new[] { 1, 5, 10, 20, 40 })
        {
            if (population >= threshold)
            {
                Reach(threshold == 1 ? "resident1" : "pop" + threshold.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (_maxPopulation > 0 && population == 0)
        {
            Reach("settlement_empty");
        }

        string era = _bot.Era.Id;
        if (era != _bot.Content.Eras[0].Id)
        {
            Reach(era);
        }

        // Wave 5a: the chief's levels.
        int level = ChiefRules.Level(_bot.Sim);
        for (int l = 2; l <= level; l++)
        {
            Reach("level" + l.ToString(CultureInfo.InvariantCulture));
        }

        // Wave 5b: the party's milestones, its outcome, the setbacks and the decrees proclaimed (from the chief's events, which keep
        // the latest 32 — more than a decision's 50 ticks bring).
        for (int m = 1; m <= world.Chief.Milestone; m++)
        {
            Reach("milestone" + m.ToString(CultureInfo.InvariantCulture));
        }

        if (world.Chief.Outcome == Core.Heroes.PartyRules.Victory)
        {
            Reach("victory");
        }
        else if (world.Chief.Outcome == Core.Heroes.PartyRules.Defeat)
        {
            Reach("defeat");
        }

        if (world.Chief.Setbacks > 0)
        {
            Reach("setback");
        }

        if (_bot.Sim.Now.Day != _edictDay)
        {
            _edictDay = _bot.Sim.Now.Day;
            _edictDays += world.Chief.Edicts.Count;
        }

        foreach (Core.Heroes.ChiefEvent e in world.ChiefEvents)
        {
            if (e.Sequence <= _lastChiefEvent)
            {
                continue;
            }

            switch (e.Kind)
            {
                case Core.Heroes.ChiefEventKind.EdictIssued:
                    _eraFeasts += e.Reason == Core.Heroes.EdictRules.EraFeastReason ? 1 : 0;
                    Reach("edict");
                    break;
                case Core.Heroes.ChiefEventKind.BlueprintFound:
                    Reach("blueprint:" + e.Name);
                    break;
                case Core.Heroes.ChiefEventKind.HordeDeclared:
                    Reach("horde_announced");
                    break;
                case Core.Heroes.ChiefEventKind.HordeMarched:
                    Reach("horde_marched");
                    break;
                case Core.Heroes.ChiefEventKind.HordeBeaten:
                    Reach("horde_beaten");
                    break;
                case Core.Heroes.ChiefEventKind.HordeNotBeaten:
                    _hordeNotBeaten++;
                    Reach("horde_not_beaten");
                    break;
            }
        }

        _lastChiefEvent = world.LastChiefEventSequence;
        SampleGoals(world);

        foreach (BuildingDef def in _bot.Content.Buildings)
        {
            if (def.PlayerBuildable && !_milestones.ContainsKey(def.Id) && Construction.CountFinished(_bot.Sim, def.Id) > 0)
            {
                Reach(def.Id);
            }
        }

        foreach ((string item, LedgerFlow flow) in new[] { ("ore", LedgerFlow.Gathered), ("ingot", LedgerFlow.Produced), ("sword", LedgerFlow.Produced), ("bow", LedgerFlow.Produced) })
        {
            if (world.Ledger.Get(flow, _bot.Id(item)) > 0)
            {
                Reach("made_" + item);
            }

            if (_bot.Stock(item) > 0)
            {
                Reach("have_" + item);
            }
        }

        if (_bot.CountProfession("guard") > 0)
        {
            Reach("guard1");
        }

        if (_bot.CountProfession("archer") > 0)
        {
            Reach("archer1");
        }

        if (world.DaysWithoutFood > 0)
        {
            Reach("starvation");
        }

        _heroSamples++;
        _heroIdle += _bot.Hero.Activity == HeroActivity.Idle && _bot.Task == HeroTaskKind.None ? 1 : 0;
    }

    /// <summary>
    /// Meaningful things the player could do now, besides walking and gathering with the hero: a building to place (walls and
    /// stairs left out: they are always affordable), an upgrade, a deal, a recruit. 0 means "nothing to do but wait".
    /// </summary>
    public int CountOptions()
    {
        Simulation sim = _bot.Sim;
        GameWorld world = _bot.World;
        int options = 0;
        bool hasCenter = _bot.HasCenter;
        foreach (BuildingDef def in _bot.Content.Buildings)
        {
            if (!def.PlayerBuildable || def.Id is "wall" or "wall_stairs" || (Construction.IsCenter(def) && hasCenter && def.Replaces is null)
                || (!hasCenter && !Construction.IsCenter(def)))
            {
                continue;
            }

            if (Construction.MeetsRequirements(sim, def.Levels[0]) && Construction.CanPay(sim, def.Levels[0].Cost)
                && (def.Replaces is null || Construction.ReplacedCenter(sim, def) != EntityId.None))
            {
                options++;
            }
        }

        var upgradable = new HashSet<DefId>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && !upgradable.Contains(buildings[i].Def)
                && Construction.CheckUpgrade(sim, owners[i]) == BuildResult.Ok)
            {
                upgradable.Add(buildings[i].Def);
            }
        }

        options += upgradable.Count;
        if (TradeRules.IsAvailable(sim))
        {
            bool canSell = false;
            bool canBuy = false;
            foreach (TradeGoodDef good in _bot.Content.Trade.Goods)
            {
                canSell |= TradeRules.Check(sim, good.Item, -1, out _) == TradeRefusal.None;
                canBuy |= TradeRules.Check(sim, good.Item, 1, out _) == TradeRefusal.None;
            }

            options += (canSell ? 1 : 0) + (canBuy ? 1 : 0);
        }

        foreach (string garrison in new[] { "barracks", "tower" })
        {
            foreach (EntityId b in _bot.Own(garrison))
            {
                if (JobBoard.RecruitCheck(sim, b) == BuildResult.Ok)
                {
                    options++;
                    break;
                }
            }
        }

        return options;
    }

    /// <summary>After every tick: events, idle residents, the day's row at a day boundary.</summary>
    public void AfterTick()
    {
        Simulation sim = _bot.Sim;
        GameWorld world = sim.World!;
        CollectEvents(world);
        ReadOnlySpan<EntityId> residents = world.Residents.Entities;
        Span<Resident> values = world.Residents.Values;
        for (int i = 0; i < residents.Length; i++)
        {
            if (values[i].State is not (ResidentState.Arriving or ResidentState.Leaving))
            {
                _residentTicks++;
                if (world.Jobs.Get(residents[i]).Kind == JobKind.None && values[i].State == ResidentState.Idle)
                {
                    // Wave 1b: who stands — a laborer without hands work, or a trade resting at its stock limit. The limit is
                    // asked on every tenth tick only (it sums the storages) and counted ten times.
                    _idleTicks++;
                    _idleLaborerTicks += Wants.IsLaborer(sim.Content, values[i].Profession) ? 1 : 0;
                    _idleLimitTicks += sim.Tick % LimitSampleTicks == 0 && JobBoard.IdleReasonOf(sim, residents[i]).Cause == IdleCause.LimitReached ? LimitSampleTicks : 0;
                }
            }
        }

        if (sim.Now.TickOfDay == 0)
        {
            EndOfDay();
        }
    }

    private void CollectEvents(GameWorld world)
    {
        foreach (Core.Raids.RaidTrail trail in world.Factions.Trails.All)
        {
            if (trail.Fork is { } fork && _forked.Add(trail.Id))
            {
                _bot.Note($"fork: the way back {trail.Id} of camp {trail.Source} forks at mark {fork.At} of {trail.Marks.Count}, {fork.Walkers} aside to tile "
                    + $"{fork.Marks[^1].Tile} on day {_bot.Day}");
            }
        }

        foreach (BuildingEvent e in world.BuildingEvents)
        {
            if (e.Sequence > _lastBuilding)
            {
                _lastBuilding = e.Sequence;
                _refusals += e.Result == BuildResult.Ok ? 0 : 1;
            }
        }

        foreach (ResidentEvent e in world.ResidentEvents)
        {
            if (e.Sequence > _lastResident)
            {
                _lastResident = e.Sequence;
                switch (e.Kind)
                {
                    case ResidentEventKind.Arrived:
                        _arrivals++;
                        break;
                    case ResidentEventKind.LeftHungry:
                        _departures++;
                        Reach("departure_hungry");
                        break;
                    case ResidentEventKind.Left:
                        _otherLeft++;
                        break;
                    case ResidentEventKind.Killed:
                        _killed++;
                        _killedSoldiers += e.Profession is "guard" or "archer" ? 1 : 0;
                        if (e.Profession is not ("guard" or "archer") && _raids.Count > 0 && _raids[^1].Ended < 0)
                        {
                            _raids[^1] = _raids[^1] with { CiviliansKilled = _raids[^1].CiviliansKilled + 1 }; // wave 2: peaceful losses in a raid
                        }

                        Reach("resident_killed");
                        break;
                    case ResidentEventKind.Wounded:
                        _wounded++;
                        Reach("resident_wounded");
                        break;
                    case ResidentEventKind.Recovered:
                        _woundedRisen++;
                        break;
                    case ResidentEventKind.DiedOfWounds:
                        _diedOfWounds++;
                        break;
                }
            }
        }

        foreach (TradeEvent e in world.TradeEvents)
        {
            if (e.Sequence > _lastTrade)
            {
                _lastTrade = e.Sequence;
                switch (e.Kind)
                {
                    case TradeEventKind.CaravanArrived:
                        Reach("caravan");
                        _caravans++;
                        break;
                    case TradeEventKind.CaravanTurnedBack:
                        _bot.Note("caravan turned back: " + e.Reason);
                        break;
                    case TradeEventKind.Sold:
                        _soldGold += e.Gold;
                        Reach("first_sale");
                        break;
                    case TradeEventKind.Bought:
                        _boughtGold += e.Gold;
                        Reach("first_purchase");
                        break;
                    case TradeEventKind.Refused:
                        _refusals++;
                        _bot.Note($"trade refused: {e.Reason} ({e.Item})");
                        break;
                }
            }
        }

        SampleLairs(world);
        SampleCampaigns(world);
        foreach (Core.Combat.CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastCombat)
            {
                _lastCombat = e.Sequence;
                if (e.Kind == Core.Combat.CombatEventKind.HeroDowned)
                {
                    Reach("hero_downed");
                }
                else if (e.Kind == Core.Combat.CombatEventKind.Treated)
                {
                    _treated++; // wave 4: a healer at work
                    Reach("healer_treated");
                }
                else if (e.Kind == Core.Combat.CombatEventKind.MilitiaChanged && e.Name == "on")
                {
                    _militiaCalls++; // wave 2b
                    _militiaCalled += e.X;
                    Reach("militia_called");
                }
                else if (e.Kind == Core.Combat.CombatEventKind.MilitiaChanged && e.Name == "withdrew")
                {
                    _militiaWithdrew++;
                }
                else
                {
                    CountSiege(world, e);
                }
            }
        }

        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence <= _lastFaction)
            {
                continue;
            }

            _lastFaction = e.Sequence;
            switch (e.Kind)
            {
                case FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning:
                    Reach(e.Kind == FactionEventKind.RaidWarning ? "raid_warning" : "retaliation_warning");
                    _raids.Add(new AuditRaid(e.Tick, -1, e.Total, -1, 0, false, _bot.Soldiers(), _bot.Population));
                    foreach (PartyRecord party in world.Factions.Parties.Where(p => p.Target == Building.PlayerSettlement && p.Kind != PartyKind.Player))
                    {
                        if (party.Composition.Any(u => _bot.Content.Get<UnitDef>(u.Unit).Engine is not null))
                        {
                            // Wave 4b (P12): the AI's raids grow by themselves; step 4, wave 4.4 (CUT-22, AX67): by the player's readiness —
                            // no engine in a raid before the player's town.
                            Reach("raid_with_engine");
                            _engineRaidsBeforeTown += _bot.Era.Order < EraOrderOf("town") ? 1 : 0;
                        }
                    }

                    break;
                case FactionEventKind.RaidArrived when _raids.Count > 0:
                    _raids[^1] = _raids[^1] with { Arrived = e.Tick };
                    Reach("raid_arrived");
                    break;
                case FactionEventKind.RaidRepelled when _raids.Count > 0:
                    _raids[^1] = _raids[^1] with { Broken = true, Fallen = e.Shift };
                    break;
                case FactionEventKind.RaidRetreated or FactionEventKind.RaidDefeated when _raids.Count > 0:
                    bool beaten = e.Kind == FactionEventKind.RaidDefeated;
                    _raids[^1] = _raids[^1] with { Ended = e.Tick, Stacks = e.Total, Beaten = beaten };
                    Reach(beaten ? "raid_beaten" : e.Total > 0 ? "raid_lost" : "raid_repelled");
                    break;
                case FactionEventKind.PlayerRaidStarted:
                    Reach("player_raid");
                    break;
                case FactionEventKind.PlunderStarted:
                    Reach("plunder_started");
                    break;
                // Step 3b, wave 3б.9: a stand taken is no camp taken (its own milestone «stand_taken» below).
                case FactionEventKind.SettlementPlundered when !IsStand(world, e.Settlement):
                    Reach("camp_plundered");
                    break;
                case FactionEventKind.SettlementDestroyed when !IsStand(world, e.Settlement):
                    Reach("camp_destroyed");
                    break;
                case FactionEventKind.PlayerRaidEnded:
                    Reach("player_raid_ended:" + e.Reason);
                    break;
                case FactionEventKind.CampSubjugated:
                    _campsSubjugated++;
                    Reach("camp_subjugated");
                    break;
                case FactionEventKind.CampReleased:
                    _campsReleased++;
                    break;
                case FactionEventKind.TributePaid:
                    _tributeDays++;
                    Reach("tribute");
                    break;
                case FactionEventKind.CaptivesTaken:
                    _captivesTaken += e.Shift;
                    Reach("captives_taken");
                    break;
                case FactionEventKind.CaptiveReleased:
                    _captivesReleased++;
                    break;
                case FactionEventKind.CaptiveRansomed:
                    _captivesRansomed++;
                    break;
                case FactionEventKind.CaptiveLetGo:
                    _captivesLetGo++;
                    break;
                case FactionEventKind.RaidTrack:
                    // Concept rework step 1 (Р5): the steps of «Пойти по следу»; the game hours from the setting out (or, for the hunters'
                    // word, from the raid's end) to the camp found go to the notes.
                    Reach("track_" + e.Reason);
                    _forkLetters += e.Reason == Core.Raids.TrackFork.ForkReached ? 1 : 0;
                    if (e.Reason == Core.Raids.CampWatch.WatchSetOut)
                    {
                        _watches++; // step 3b, wave 3б.13 (A2-24): a watch of a found camp, not a search
                        _bot.Note($"watch: a scout goes to watch settlement {e.Settlement} on day {_bot.Day}");
                    }
                    else if (e.Reason == Core.Raids.Scouting.TrackSetOut)
                    {
                        _trackOut ??= e.Tick;
                    }
                    else if (e.Reason is Core.Raids.Scouting.TrackFound or Core.Raids.Scouting.TrackHunters)
                    {
                        long from = e.Reason == Core.Raids.Scouting.TrackFound && _trackOut is { } setOut ? setOut : world.Factions.LastRaid?.EndTick ?? e.Tick;
                        long perHour = Math.Max(1, AuditRun.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
                        _bot.Note($"track: camp {e.Settlement} {(e.Reason == Core.Raids.Scouting.TrackFound ? "found by the scout" : "told by the hunters")} on day {_bot.Day} after {(e.Tick - from) / perHour} game hours");
                        _trackOut = null;
                    }
                    else if (e.Reason is Core.Raids.Scouting.TrackLostTrail or Core.Raids.Scouting.TrackWounded or Core.Raids.Scouting.TrackNothing)
                    {
                        // Step 3b (A2-06): a trip that ended without the camp, and the mode it ended in; the hours to the camp found still
                        // count from the first setting out.
                        string mode = e.Reason == Core.Raids.Scouting.TrackWounded ? "wounded" : "returning";
                        long perHour = Math.Max(1, AuditRun.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
                        _bot.Note($"track: the trip to camp {e.Settlement} ended {e.Reason} ({mode}) on day {_bot.Day} after {(e.Tick - (_trackOut ?? e.Tick)) / perHour} game hours");
                    }

                    break;
                case FactionEventKind.ClueFound:
                case FactionEventKind.InvestigationClosed:
                    NoteSearch(world, e);
                    break;
                case FactionEventKind.StandPitched:
                    // Step 3b, wave 3б.8 (A2-17): where and when the camps pitch their stands, and when they leave them.
                    Reach("stand_pitched");
                    _bot.Note($"stand: camp {e.Shift} pitches stand {e.Settlement} to the {e.Direction} on day {_bot.Day}, garrison {e.Total}");
                    break;
                case FactionEventKind.StandLeft:
                    Reach("stand_left");
                    _bot.Note($"stand: stand {e.Settlement} of camp {e.Shift} is left ({e.Reason}) on day {_bot.Day}");
                    break;
                case FactionEventKind.StandTaken:
                    // Step 3b, wave 3б.9 (A2-17): the stands the player plundered or burnt, and the first day.
                    _standsTaken++;
                    Reach("stand_taken");
                    _bot.Note($"stand: stand {e.Settlement} of camp {e.Shift} is taken ({e.Reason}) on day {_bot.Day}, {e.Total} days of peace");
                    break;
                case FactionEventKind.ResidentAbducted:
                    // Step 3b, wave 3б.11 (A2-19): seized on the map, then taken away by the raid that left on its own.
                    bool seized = e.Reason == Core.Raids.AbductionRules.Seized;
                    _abductSeized += seized ? 1 : 0;
                    _abductTaken += seized ? 0 : 1;
                    Reach(seized ? "resident_seized" : "resident_abducted");
                    _bot.Note($"abduction: resident {e.Total} {(seized ? "seized" : "taken away to settlement " + e.Settlement.ToString(CultureInfo.InvariantCulture))} on day {_bot.Day}");
                    break;
                case FactionEventKind.ResidentFreed:
                    bool rescued = e.Reason == Core.Raids.AbductionRules.Rescued;
                    _abductRescued += rescued ? 1 : 0;
                    _abductReturned += rescued ? 0 : 1;
                    _abductWaitDays += e.Shift;
                    Reach(rescued ? "resident_rescued" : "resident_returned");
                    _bot.Note($"abduction: resident {e.Total} is back ({e.Reason}) on day {_bot.Day} after {e.Shift} days");
                    break;
                case FactionEventKind.LootRecovered:
                    // Step 3b, wave 3б.13 (A2-18): the loads a camp held came back.
                    _lootRecovered += e.Shift;
                    Reach("loot_recovered");
                    _bot.Note($"loot: {e.Shift} loads ({e.Total} items) back from settlement {e.Settlement} on day {_bot.Day}");
                    break;
                case FactionEventKind.RaidWatched:
                    // Step 3b, wave 3б.13 (A2-24): a watch told a gathering raid at once.
                    _watchWords++;
                    _bot.Note($"watch: raid {e.Shift} of {e.Total} fighters gathers at settlement {e.Settlement} on day {_bot.Day}");
                    break;
                case FactionEventKind.RaidForeseen:
                    // Step 3b, wave 3б.13 (A2-24): a found clan's raid told before its warning.
                    _foreseen++;
                    break;
            }
        }
    }

    // Step 3b (A2-03): the game hours from a raid's warning to each level its investigation reaches (1 the side, 2 the area, 3 found, 4 scouted)
    // and how it closed, into the notes.
    private void NoteSearch(GameWorld world, FactionEvent e)
    {
        int id = e.Shift;
        long opened = e.Kind == FactionEventKind.InvestigationClosed ? e.AtTick
            : world.Investigations.TryGet(id, out Core.Raids.Investigation investigation) ? investigation.OpenedTick : e.Tick;
        long perHour = Math.Max(1, AuditRun.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        int noted = _searchLevels.GetValueOrDefault(id);
        for (int level = noted + 1; level <= e.Total; level++)
        {
            _bot.Note($"search: investigation {id} reached level {level} on day {_bot.Day} after {(e.Tick - opened) / perHour} game hours");
        }

        _searchLevels[id] = Math.Max(noted, e.Total);
        if (e.Kind == FactionEventKind.ClueFound && e.Reason == "bearing")
        {
            // Step 3b, wave 3б.15 (A2-39): a bearing on a camp's smoke, from a tower or the chief.
            bool chief = world.Investigations.TryGet(id, out Core.Raids.Investigation of) && of.Clues.LastOrDefault(c => c.Kind == Core.Raids.ClueKind.Bearing && c.Tick == e.Tick)?.From == Core.Raids.ClueFrom.Chief;
            _bearings++;
            _chiefBearings += chief ? 1 : 0;
            _bot.Note($"search: investigation {id} takes a bearing on smoke ({(chief ? "chief" : "tower")}) on day {_bot.Day}, level {e.Total}");
        }

        if (e.Kind == FactionEventKind.InvestigationClosed)
        {
            _bot.Note($"search: investigation {id} closed ({e.Reason}) at level {e.Total} on day {_bot.Day} after {(e.Tick - opened) / perHour} game hours");
        }
    }

    private long LedgerValue(LedgerFlow flow, string item)
    {
        EconomyLedger ledger = _bot.World.Ledger;
        if (item.Length > 0)
        {
            return ledger.Get(flow, _bot.Id(item));
        }

        long sum = 0;
        for (int v = 1; v <= _bot.Content.Count; v++)
        {
            sum += ledger.Get(flow, new DefId(v));
        }

        return sum;
    }

    private void EndOfDay()
    {
        Simulation sim = _bot.Sim;
        GameWorld world = _bot.World;
        try
        {
            BotSimulation.CheckInvariants(sim);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Bug("invariant", e.Message);
        }

        CheckLivingWorld(sim, world);

        var cells = new List<(string, string)>();
        void Add(string column, object value) => cells.Add((column, Convert.ToString(value, CultureInfo.InvariantCulture)!));

        // Wave 2 (03_plan §C): a raid that ended up to two days ago left the settlement hungry when a day without food follows.
        for (int r = 0; r < _raids.Count; r++)
        {
            AuditRaid raid = _raids[r];
            if (raid.Ended >= 0 && !raid.Hunger && world.DaysWithoutFood > 0 && sim.Tick - raid.Ended <= 2L * sim.Calendar.TicksPerDay)
            {
                _raids[r] = raid with { Hunger = true };
            }
        }

        Add("day", sim.Now.Day);
        Add("era", _bot.Era.Id);

        // Wave 5a (frame K-3): the chief's fame, level, talents and gear.
        Add("fame", ChiefRules.Fame(sim));
        Add("hero_level", ChiefRules.Level(sim));
        Add("talents", world.Chief.Talents.Count);
        Add("talent_branches", string.Concat(sim.Content.Chief.Branches.Select(b =>
            b[..1].ToUpperInvariant() + world.Chief.Talents.Count(t => sim.Content.Get<TalentDef>(t).Branch == b).ToString(CultureInfo.InvariantCulture))));
        Add("gear_worn", GearRules.Worn(sim).Count());
        Add("gear_armory", world.Chief.Armory.Count);
        // Wave 5b: the party (step 2 wave 2.5: the act of the arc now, the last one once it is played through).
        Add("act", Core.Heroes.PartyRules.NextStep(sim)?.Act.Id ?? (Core.Heroes.PartyRules.Acts(sim) is { Count: > 0 } acts ? acts[^1].Id : "-"));
        Add("milestone", world.Chief.Milestone);
        Add("outcome", world.Chief.Outcome);
        Add("setbacks", world.Chief.Setbacks);
        Add("edict_days", _edictDays);
        Add("edicts_on", world.Chief.Edicts.Count);
        Add("era_feasts", _eraFeasts);
        // Wave 5b-1: the assault both ways.
        Add("own_ladders", _ownLadders);
        Add("enemy_gates_broken", _enemyGatesBroken);
        Add("own_pours", _ownPours);
        Add("camp_pours", _campPours);
        Add("stones", _stones);
        Add("rams_built", _ramsBuilt);
        Add("rams_lost", _ramsLost);
        Add("enemy_rams_lost", _enemyRamsLost);
        Add("enemy_engine_raids_before_town", _engineRaidsBeforeTown); // step 4, wave 4.4 (AX67)
        Add("sorties", _sorties);
        // Wave 5b-2: the campaigns.
        Add("campaigns", _campaigns);
        Add("campaigns_home", _campaignsHome);
        Add("campaign_storms", _campaignStorms);
        Add("campaign_fallbacks", _campaignFallbacks);
        Add("campaign_lost", _campaignLost);
        Add("campaign_slain", _campaignSlain);
        Add("campaign_taken", _campaignTaken);
        Add("campaign_hours", _campaignTicks / Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay));
        Add("campaign_last", _campaignLast);
        // Step 4, wave 4.10 (A3-19): the days of food the trains brought home (average, in tenths of a day) and the campaigns that went hungry.
        Add("campaign_food_tenths_home", _trainsHome == 0 ? -1 : _trainFoodTenths / _trainsHome);
        Add("campaign_hungry", _campaignsHungry);
        // Step 4, wave 4.11 (A3-05): the siege days with an order, the garrisons that surrendered to the envoys.
        Add("campaign_siege_days", _siegeDays);
        Add("campaign_surrenders", _surrenders);
        Add("population", _bot.Population);
        Add("arrivals", _arrivals);
        Add("left_hungry", _departures);
        Add("left_other", _otherLeft);
        Add("killed", _killed);
        Add("killed_soldiers", _killedSoldiers);
        Add("wounded", _wounded);
        Add("wounded_risen", _woundedRisen);
        Add("died_of_wounds", _diedOfWounds);
        // Step 4, wave 4.18 (A3-28, A3-30): the titled regiments now, the camps' and chiefs' banners in the hall.
        Add("regiments_titled", Core.Combat.Regiments.TitledCount(sim));
        Add("camp_banners", world.Chief.CampBanners.Count);
        Add("chief_banners", world.Chief.ChiefBanners);
        Add("free_places", _bot.FreePlaces);
        Add("homeless", Housing.CountHomeless(world));

        // Step 4, wave 4.5 (A3-22): the levy — recruits the countryside sent, trained into servicemen, disbanded; the pool and the servicemen now.
        Add("levy_arrived", world.Levy.Arrived);
        Add("levy_trained", world.Levy.Trained);
        Add("levy_disbanded", world.Levy.Disbanded);
        Add("levy_pool", world.Levy.Pool);
        Add("servicemen", Core.Army.LevyRules.Servicemen(sim));

        // Step 3a, wave 3а.3 (A1-09): the town's prosperity and its parts («food:120 housing:150 …»), the open requests and those fulfilled.
        Core.Economy.ProsperityScore prosperity = Core.Economy.Prosperity.Compute(sim);
        Add("prosperity", prosperity.Total);
        Add("prosperity_parts", string.Join(' ', prosperity.Terms.Select(t => Core.Economy.Prosperity.NameOf(t.Part) + ":" + t.Points.ToString(CultureInfo.InvariantCulture))));
        Add("requests_open", string.Join(' ', world.OpenRequests.Select(r => sim.Content.CityRequests.Requests[r.Request].Id)));
        Add("requests_done", _requestsDone);
        Add("food", _bot.Food);
        Add("food_need", _bot.FoodNeed);
        Add("days_without_food", world.DaysWithoutFood);
        // Raw counts (the bot's reservations of its last decision are not stock that is gone).
        int gold = Treasury.GoldOf(sim);
        Add("gold", gold);
        long worth = gold;
        foreach (string item in Items)
        {
            int stock = Construction.CountAvailable(sim, _bot.Id(item));
            Add(item, stock);

            // Step 2 wave 2.9: the stock at the goods' own value in the data (raids.json goods[].value, the goods wealth of
            // RaidDecision; an item not listed is worth 1), not at the caravan's sale price: a change of the market (P-270 halved
            // the sale prices) must not move the worth the thresholds compare (the army pays, the hero alone).
            worth += (long)stock * (sim.Content.Raids.GoodsOf(item)?.Value ?? 1);
        }

        Add("net_worth", worth);
        var finished = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Building b in world.Buildings.Values)
        {
            if (b.Settlement == Building.PlayerSettlement && b.State != BuildingState.Constructing)
            {
                string id = Construction.DefOf(_bot.Content, b).Id;
                finished[id] = finished.GetValueOrDefault(id) + 1;
            }
        }

        _finishedByDay.Add(new Dictionary<string, int>(finished, StringComparer.Ordinal));
        Add("buildings_total", finished.Values.Sum());
        Add("buildings", string.Join(' ', finished.Select(p => p.Key + ":" + p.Value.ToString(CultureInfo.InvariantCulture))));
        var professions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Resident r in world.Residents.Values)
        {
            string id = _bot.Content.Get(r.Profession).Id;
            string column = Professions.Contains(id) ? id : "other";
            professions[column] = professions.GetValueOrDefault(column) + 1;
        }

        foreach (string p in Professions.Append("other"))
        {
            Add("prof_" + p, professions.GetValueOrDefault(p));
        }

        Add("idle_permille", _residentTicks == 0 ? 0 : _idleTicks * 1000 / _residentTicks);
        Add("idle_laborer_permille", _residentTicks == 0 ? 0 : _idleLaborerTicks * 1000 / _residentTicks);
        Add("idle_limit_permille", _residentTicks == 0 ? 0 : Math.Min(_idleTicks, _idleLimitTicks) * 1000 / _residentTicks);

        // Wave 1b: the real idle — nothing to do — is the idle time without the rest at a stock limit (a chosen pause).
        Add("idle_real_permille", _residentTicks == 0 ? 0 : Math.Max(0, _idleTicks - _idleLimitTicks) * 1000 / _residentTicks);
        Add("no_option_permille", _samples == 0 ? 0 : _noOptionSamples * 1000L / _samples);
        Add("options_avg_x10", _samples == 0 ? 0 : _optionSum * 10 / _samples);
        Add("hero_idle_permille", _heroSamples == 0 ? 0 : _heroIdle * 1000 / _heroSamples);
        var flows = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach ((string column, LedgerFlow flow, string item) in _flows)
        {
            long now = LedgerValue(flow, item);
            flows[column] = now - _ledgerAtDayStart[column];
            Add(column, now - _ledgerAtDayStart[column]);
            _ledgerAtDayStart[column] = now;
        }

        foreach (string item in new[] { "wheat", "flour", "ore", "ingot", "wood", "lumber", "stone" })
        {
            flows["consumed_" + item] = LedgerValue(LedgerFlow.Consumed, item);
        }

        _flowByDay.Add(flows);
        Add("caravans", _caravans);

        // Wave 4: what the map gave (gold and the found items at the caravan's selling price, the places' income included).
        long found = 0;
        foreach ((string item, int price) in _sellPrice)
        {
            found += world.Ledger.Get(LedgerFlow.Found, _bot.Id(item)) * price / 1000;
        }

        Add("found_value", found);
        Add("pois_opened", world.Pois.OpenedCount);
        Add("pois_empty", _emptyOpened);
        Add("lairs_taken", _lairsTaken);
        Add("smith_at_forge", SmithAtForge(sim) ? 1 : 0);
        Add("healer_treated", _treated);
        Add("healer_busy", _healerBusy);
        Add("specialists", _bot.CountProfession("blacksmith") + _bot.CountProfession("healer"));
        Add("caravan_why_not", Core.Trade.CaravanRules.WhyNoCaravan(sim, out _) is { Length: > 0 } why ? why : "-");
        Add("sold_gold", _soldGold);
        Add("bought_gold", _boughtGold);
        Add("actions", _bot.Actions - _actionsAtDayStart);

        // Concept rework step 2 (the gauge): the player's decisions of the day, the hero's own walking and gathering left out.
        Add("decisions", _bot.Decisions - _decisionsAtDayStart);
        Add("refusals", _refusals);
        Add("raids_warned", _raids.Count);
        Add("raids_arrived", _raids.Count(r => r.Arrived >= 0));
        Add("raids_beaten", _raids.Count(r => r.Beaten));
        Add("raids_ended", _raids.Count(r => r.Ended >= 0));
        Add("raids_repelled", _raids.Count(r => r.Repelled));
        Add("raids_hunger", _raids.Count(r => r.Hunger));
        Add("raid_civilians_killed", _raids.Sum(r => r.CiviliansKilled));
        Add("militia_calls", _militiaCalls);
        Add("militia_called", _militiaCalled);
        Add("militia_withdrew", _militiaWithdrew);
        Add("stacks_lost", _raids.Sum(r => r.Stacks));
        Add("soldiers", _bot.Soldiers());
        Add("storage_used_permille", _bot.StorageUsedPermille());
        Add("relation_orc", RelationOf("orc"));
        Add("relation_human", RelationOf("human"));
        if (RelationOf("human") >= 50)
        {
            Reach("relation_human_50"); // wave 6: the «Союз» threshold
        }

        // The goal's milestone «Союз» counts the best relation with any good faction, not the humans' alone.
        int best = BestGoodRelation();
        Add("relation_good_best", best);
        if (best >= 50)
        {
            Reach("relation_good_50");
        }

        // Wave 6: the living world.
        Add("captives_taken", _captivesTaken);
        Add("captives_released", _captivesReleased);
        Add("captives_ransomed", _captivesRansomed);
        Add("captives_let_go", _captivesLetGo);
        Add("captives_held", Core.Raids.CaptiveRules.HeldCount(sim));
        Add("camps_subjugated", _campsSubjugated);
        Add("camps_released", _campsReleased);
        Add("tribute_days", _tributeDays);
        Add("subjugated_raids", _subjugatedRaids);
        Add("stands_taken", _standsTaken); // step 3b, wave 3б.9

        // Step 3b, wave 3б.11 (A2-19): the residents carried off — seized, taken away, back (taken back on the map or home), held now, and the days
        // the freed were away plus the days the held wait so far.
        Add("abduct_seized", _abductSeized);
        Add("abduct_taken", _abductTaken);
        Add("abduct_rescued", _abductRescued);
        Add("abduct_returned", _abductReturned);
        Add("abduct_held", Core.Raids.AbductionRules.HeldCount(world));
        Add("abduct_wait_days", _abductWaitDays + Core.Raids.AbductionRules.All(world).Sum(c => (int)((sim.Tick - c.TakenTick) / Math.Max(1, sim.Calendar.TicksPerDay))));
        // Step 3b, wave 3б.13 (A2-18, A2-24): the loads taken back and held now, the watches and their words.
        Add("loot_recovered", _lootRecovered);
        Add("loot_held", world.Factions.LootHeld.All.Count(l => !l.Carried));
        Add("watches", _watches);
        Add("watch_words", _watchWords);
        Add("raids_foreseen", _foreseen);
        Add("forks", _forked.Count); // step 3b, wave 3б.14 (A2-07): ways back that forked, letters at a fork
        Add("fork_letters", _forkLetters);
        Add("bearings", _bearings); // step 3b, wave 3б.15 (A2-39): bearings on smoke, those of the chief among them
        Add("bearings_chief", _chiefBearings);
        Add("next_raid_points", NextRaidPoints(sim));
        Add("goods_wealth", Core.Raids.RaidDecision.GoodsWealth(sim));
        Add("camp_level", CampOf(sim) is { } camp ? camp.Level : -1);
        Add("camp_garrison", CampOf(sim) is { } garrison ? garrison.Garrison : -1);

        // Wave 4b (Г10, 05_progression §6.3 п. 5): the advisor (step 2 wave 2.5; the old column names: short_goal is the problem,
        // next_goal the step of the way) and the new rungs of the ladder.
        Add("short_goal", _shortGoal);
        Add("next_goal", _mediumGoal);
        Add("goal_gap_ticks", sim.Tick - _lastGoalTick);
        Add("goal_gap_max_0_12", LongestGoalGap(0, 12));
        Add("goal_gap_max_12_60", LongestGoalGap(12, 60));
        Add("goals_done", _goalTicks.Count);
        Add("short_empty", _shortEmpty);
        Add("medium_empty", _mediumEmpty);
        Add("scouted", world.Factions.Intel.Records.Count(r => r.Observer == FactionIds.Player && r.Settlement != Building.PlayerSettlement));
        Add("scouts_out", world.Scouting.Trips.Count);
        foreach (string kind in new[] { "orc_ram", "siege_mantlet", "siege_ballista", "siege_catapult" })
        {
            Add("engines_built_" + kind[(kind.IndexOf('_', StringComparison.Ordinal) + 1)..], _enginesBuilt.GetValueOrDefault(kind));
        }

        Add("engines_alive", world.Combatants.Entities.ToArray().Count(e => Core.Siege.SiegeWorks.IsEngine(sim, e) && world.Combatants.Get(e).Faction == FactionIds.Player));
        Add("blueprint_catapult", Core.Siege.Engines.EngineRules.KnowsBlueprint(sim, "siege_catapult") ? 1 : 0);
        Add("storm_kinds", string.Join('+', _stormKinds.Order(StringComparer.Ordinal)));
        Add("horde_stage", HordeRules.Stage(sim));
        Add("horde_not_beaten", _hordeNotBeaten);
        Add("stronghold_taken", HordeRules.StrongholdTaken(sim) ? 1 : 0);
        (int hx, int hy) = _bot.HeroTile;
        Add("hero_x", hx);
        Add("hero_y", hy);
        Add("hero_activity", _bot.Hero.Activity);
        Add("hero_task", _bot.Task);
        Add("hero_last_order", _bot.Hero.LastOrder);
        Add("hero_last_stop", _bot.Hero.LastStop);
        _rows.Add(new AuditDay(cells));

        (_arrivals, _departures, _otherLeft, _killed, _residentTicks, _idleTicks, _samples, _noOptionSamples, _optionSum, _heroSamples, _heroIdle, _refusals) =
            (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        (_soldGold, _boughtGold, _caravans, _killedSoldiers, _idleLaborerTicks, _idleLimitTicks) = (0, 0, 0, 0, 0, 0);
        _actionsAtDayStart = _bot.Actions;
        _decisionsAtDayStart = _bot.Decisions;

        // Impossible states the ledger check does not see.
        if (_bot.Population > _bot.Content.Economy.MaxResidents)
        {
            Bug("invariant", $"population {_bot.Population} above the most residents {_bot.Content.Economy.MaxResidents}");
        }
    }

    // Wave 6 (ADR 0030): a subjugated camp sends no raid — no party decided after its subjugation comes from it — and the treasury is never
    // negative (tribute, ransoms and orders only add; the prices and the pay never overdraw it). Step 4, wave 4.13 (A3-21): the clan's retake of
    // a taken camp (a retaliation named after it) is its faction's answer, not a raid of the camp.
    private void CheckLivingWorld(Simulation sim, GameWorld world)
    {
        if (Treasury.GoldOf(sim) < 0)
        {
            Bug("invariant", $"negative gold {Treasury.GoldOf(sim)}");
        }

        foreach (Core.Factions.PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind is not (Core.Factions.PartyKind.Player or Core.Factions.PartyKind.Retaliation)
                && Core.Factions.StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source)
                && source.IsSubjugated && party.DecisionTick > source.SubjugatedSinceTick)
            {
                _subjugatedRaids++;
                Bug("invariant", $"party {party.Id} ({party.Kind}) decided at tick {party.DecisionTick} by camp {source.Id}, subjugated since tick {source.SubjugatedSinceTick}");
            }
        }
    }

    private int BestGoodRelation()
    {
        int best = int.MinValue;
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(_bot.Content); faction++)
        {
            if (string.Equals(FactionIds.RaceOf(_bot.Content, faction).Side, "good", StringComparison.Ordinal))
            {
                best = Math.Max(best, RelationRules.Get(_bot.Sim, FactionIds.Player, faction));
            }
        }

        return best == int.MinValue ? 0 : best;
    }

    private int RelationOf(string race) =>
        FactionIds.TryOfRace(_bot.Content, race, out byte faction) ? RelationRules.Get(_bot.Sim, FactionIds.Player, faction) : 0;

    // Wave 2 (V1-C): the orc camp nearest to the settlement (to the start without one) that is not destroyed, or null.
    private static SettlementRecord? CampOf(Simulation sim)
    {
        GameWorld world = sim.World!;
        if (!FactionIds.TryOfRace(sim.Content, "orc", out byte orc))
        {
            return null;
        }

        (int x, int y) = Construction.GetTerritory(sim) is { } t ? (t.CenterX, t.CenterY) : (world.Map.Start.X, world.Map.Start.Y);
        return StrategicSettlements.TryGetNearest(world, orc, x, y, out SettlementRecord camp, s => s.State != SettlementState.Destroyed && !s.IsStand) ? camp : null;
    }

    // Step 3b, wave 3б.9: true when settlement `id` is a raid's stand (the audit keeps the stands taken apart from the camps taken).
    private static bool IsStand(GameWorld world, int id) => StrategicSettlements.TryGet(world, id, out SettlementRecord s) && s.IsStand;

    // The raid points the nearest orc camp would send now (RaidDecision.RaidPoints: its level, the difficulty, the adaptation,
    // the garrison's share and the population cap); 0 without a camp.
    private static int NextRaidPoints(Simulation sim)
    {
        if (CampOf(sim) is not { } camp)
        {
            return 0;
        }

        int adapt = sim.World!.Factions.States.FirstOrDefault(s => s.Faction == camp.Faction).AdaptPermille;
        return Core.Raids.RaidDecision.RaidPoints(sim.Content, FactionIds.RaceOf(sim.Content, camp.Faction), camp, Construction.SettlementPopulation(sim),
            sim.Difficulty, adapt == 0 ? FactionState.NoAdaptation : adapt, retaliation: false);
    }

    /// <summary>The run's outcome, with the payback of the producing building types.</summary>
    public AuditRun Finish(int days)
    {
        var payback = new List<(string, int, long, long, double)>();
        foreach ((string building, string output) in _producers)
        {
            if (!_bot.Content.TryGet(building, out BuildingDef def))
            {
                continue;
            }

            // In thousandths of gold (the sale prices are, wave 3); reported in gold.
            long costValue = def.Levels[0].Cost.Sum(c => (long)c.Count * _sellPrice.GetValueOrDefault(c.Item));
            long cost = 0;
            long produced = 0;
            int previous = 0;
            double paybackDay = -1;
            RecipeDef? recipe = _bot.Content.RecipeOf(building);
            for (int d = 0; d < _finishedByDay.Count; d++)
            {
                int count = _finishedByDay[d].GetValueOrDefault(building);
                cost += Math.Max(0, count - previous) * costValue;
                previous = Math.Max(previous, count);
                string column = output switch
                {
                    "vegetable" => "harvested_vegetable",
                    "wheat" => "harvested_wheat",
                    "ore" => "mined_ore",
                    "gold" => "taxed_gold",
                    _ => "made_" + output,
                };
                long made = _flowByDay[d].GetValueOrDefault(column);
                long inputs = 0;
                if (recipe is not null && recipe.Inputs.Count > 0 && recipe.Outputs.Count > 0)
                {
                    int per = recipe.Outputs[0].Count;
                    inputs = recipe.Inputs.Sum(i => (long)i.Count * _sellPrice.GetValueOrDefault(i.Item)) * made / per;
                }

                produced += (made * _sellPrice.GetValueOrDefault(output)) - inputs;
                if (building == "forge" && _bot.Content.Recipes.FirstOrDefault(r => r.Id == "recipe_bow") is { } bow)
                {
                    // The forge's other recipe (bows out of lumber) counts too.
                    long bows = _flowByDay[d].GetValueOrDefault("made_bow");
                    produced += (bows * _sellPrice.GetValueOrDefault("bow")) - (bow.Inputs.Sum(i => (long)i.Count * _sellPrice.GetValueOrDefault(i.Item)) * bows);
                }
                if (paybackDay < 0 && cost > 0 && produced >= cost)
                {
                    paybackDay = d + 1;
                }
            }

            if (previous > 0)
            {
                payback.Add((building, previous, cost / 1000, produced / 1000, paybackDay));
            }
        }

        return new AuditRun(_strategy, _seed, _difficulty, days, _rows, _milestones, _raids, _bugs, _bot.Notes, _bot.Waits, payback,
            System.Diagnostics.Stopwatch.GetElapsedTime(_started).TotalSeconds);
    }

    /// <summary>The CSV text of the daily rows.</summary>
    public static string Csv(IReadOnlyList<AuditDay> rows)
    {
        var text = new StringBuilder();
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        text.Append(string.Join(',', rows[0].Cells.Select(c => c.Column))).Append('\n');
        foreach (AuditDay row in rows)
        {
            text.Append(string.Join(',', row.Cells.Select(c => c.Value))).Append('\n');
        }

        return text.ToString();
    }

    // Wave 4: the events of the places of power and the points opened since the last sample; a point opened in a sample
    // without a single find counts as empty (the plan's «доля точек интереса с пустым содержимым»).
    // Wave 5b-1: the siege's events (the player's ladders and storms, the cauldrons of both sides, the rams, the camps' sorties).
    private void CountSiege(GameWorld world, Core.Combat.CombatEvent e)
    {
        switch (e.Kind)
        {
            case Core.Combat.CombatEventKind.LadderPlaced when e.Reason == "player":
                _ownLadders++;
                Reach("own_ladder");
                break;
            case Core.Combat.CombatEventKind.GateBroken when e.Reason == "enemy":
                _enemyGatesBroken++;
                Reach("enemy_gate_broken");
                break;
            case Core.Combat.CombatEventKind.OilPoured:
                bool own = world.Buildings.TryGet(e.Subject, out Core.Buildings.Building gate) && gate.Settlement == Core.Buildings.Building.PlayerSettlement;
                _ownPours += own ? 1 : 0;
                _campPours += own ? 0 : 1;
                break;
            case Core.Combat.CombatEventKind.StoneThrown:
                _stones++;
                break;
            case Core.Combat.CombatEventKind.EngineBuilt when e.Reason.Length == 0:
                _ramsBuilt++;
                Reach("ram_built");
                _enginesBuilt[e.Name] = _enginesBuilt.GetValueOrDefault(e.Name) + 1;
                Reach("engine_" + e.Name);
                break;
            case Core.Combat.CombatEventKind.EngineDestroyed:
                _ramsLost += e.Reason == "player" ? 1 : 0;
                _enemyRamsLost += e.Reason == "player" ? 0 : 1;
                break;
            case Core.Combat.CombatEventKind.Sortie:
                _sorties++;
                break;
        }
    }

    // Wave 5b-2: the campaign's events — set out, camp, storms, fallbacks, the report (losses, slain, huts, a camp taken).
    private void SampleCampaigns(GameWorld world)
    {
        foreach (Core.Raids.CampaignEvent e in world.CampaignEvents)
        {
            if (e.Sequence <= _lastCampaign)
            {
                continue;
            }

            _lastCampaign = e.Sequence;
            switch (e.Kind)
            {
                case Core.Raids.CampaignEventKind.SetOut:
                    _campaigns++;
                    Reach("campaign_set_out");
                    break;
                case Core.Raids.CampaignEventKind.Camped:
                    Reach("campaign_camped");
                    break;
                case Core.Raids.CampaignEventKind.Assault:
                    _campaignStorms++;
                    Reach("campaign_storm");
                    NoteStormKinds(world);
                    break;
                case Core.Raids.CampaignEventKind.FellBack:
                    _campaignFallbacks++;
                    break;
                case Core.Raids.CampaignEventKind.Report when e.Report is { } report:
                    _campaignsHome++;
                    _campaignLost += report.Lost;
                    _campaignsHungry += report.Hungry ? 1 : 0;
                    _siegeDays += report.SiegeDays;
                    _surrenders += report.Surrendered ? 1 : 0;
                    if (report.FoodDaysLeft >= 0)
                    {
                        _trainsHome++;
                        _trainFoodTenths += report.FoodDaysLeft;
                    }

                    _campaignSlain += report.Slain;
                    _campaignTicks += report.Ticks;
                    _campaignLast = report.Outcome;
                    // Step 3b, wave 3б.9: a campaign that took a stand took no camp (the night audit's «a campaign takes a camp by day …»).
                    bool taken = report.Outcome is "plundered" or "destroyed" or "subjugated" && !IsStand(world, report.Settlement);
                    _campaignTaken += taken ? 1 : 0;
                    Reach("campaign_home:" + report.Outcome);
                    if (taken)
                    {
                        Reach("campaign_took_camp");
                    }

                    break;
            }
        }
    }

    // Wave 4b (P8): the kinds of unit (the engines among them) in the campaign the moment it storms — «a new type was used in the campaign».
    private void NoteStormKinds(GameWorld world)
    {
        foreach (EntityId member in Core.Raids.PlayerRaidRules.Members(world))
        {
            if (member != world.HeroEntity && world.Combatants.TryGet(member, out Core.Combat.Combatant c))
            {
                string unit = _bot.Content.Get<UnitDef>(c.Unit).Id;
                if (_stormKinds.Add(unit))
                {
                    Reach("storm_with:" + unit);
                }
            }
        }
    }

    private void SampleLairs(GameWorld world)
    {
        foreach (Core.Loot.LairEvent e in world.LairEvents)
        {
            if (e.Sequence <= _lastLair)
            {
                continue;
            }

            _lastLair = e.Sequence;
            if (e.Kind == Core.Loot.LairEventKind.Taken)
            {
                _lairsTaken++;
                Reach("lair_taken");
            }
        }

        bool found = false;
        foreach (EconomyEvent e in world.EconomyEvents)
        {
            if (e.Sequence > _lastEconomy)
            {
                _lastEconomy = e.Sequence;
                found |= e.Kind == EconomyEventKind.Found;
                _requestsDone += e.Kind == EconomyEventKind.RequestFulfilled ? 1 : 0; // step 3a, wave 3а.3 (A1-10)
            }
        }

        int opened = world.Pois.OpenedCount;
        if (opened > _openedSeen && !found)
        {
            _emptyOpened += opened - _openedSeen;
            Bug("empty_poi", $"{opened - _openedSeen} point(s) of interest opened without a find by tick {_bot.Tick}");
        }

        _openedSeen = opened;
        if (SmithAtForge(_bot.Sim))
        {
            Reach("smith_at_forge");
        }

        // A healer at work: it has a wounded to walk to or stands by one (samples, wave 4).
        foreach (Core.Entities.EntityId healer in Core.Combat.Healing.Healers(_bot.Sim))
        {
            if (Core.Combat.Healing.PatientOf(_bot.Sim, healer) != Core.Entities.EntityId.None)
            {
                _healerBusy++;
                Reach("healer_busy");
            }
        }
    }

    // True when a smith works in the crew of a forge of the player (wave 4).
    private static bool SmithAtForge(Simulation sim)
    {
        if (sim.World is not { } world || sim.Content.Combat.Specialists is not { } work || !sim.Content.TryGetId(sim.Content.Combat.ForgeBuilding, out DefId forge))
        {
            return false;
        }

        ReadOnlySpan<Core.Entities.EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Def == forge && buildings[i].Settlement == Building.PlayerSettlement && Core.Combat.WeaponTiers.HasSmith(sim, world, owners[i], work))
            {
                return true;
            }
        }

        return false;
    }
}
