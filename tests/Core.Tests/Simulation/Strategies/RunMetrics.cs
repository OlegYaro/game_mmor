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

        // Wave 6: the gold of the living world — tribute of the subjugated camps, ransoms of the captives, rewards of the neighbours' orders.
        ("tribute_gold", LedgerFlow.Tribute, "gold"), ("ransom_gold", LedgerFlow.Ransom, "gold"), ("order_gold", LedgerFlow.Order, "gold"),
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

    // Wave 4: the places of power (taken, income, attacks), the healers' treatments, the points opened without a find.
    private long _lastLair;
    private int _lairsTaken;
    private int _captivesFreed;
    private long _lairIncome;
    private int _lairAttacks;
    private int _lairPlundered;
    private int _lairDefended;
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
            _sellPrice[good.Item] = good.Sell * 1000 / good.Lot; // wave 3: prices are per lot; thousandths of gold apiece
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

    // Wave 5b: the decrees proclaimed so far and the last chief's event read.
    private int _edictsIssued;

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
    private int _campaignHuts;
    private int _campaignTaken;
    private long _campaignTicks;
    private string _campaignLast = string.Empty;
    private long _lastChiefEvent;

    // Wave 6: the living world (ADR 0030) — the neighbours' orders, the captives, the subjugated camps, the allies' guards (cumulative).
    private int _ordersGiven;
    private int _ordersDone;
    private int _ordersFailed;
    private int _captivesTaken;
    private int _captivesReleased;
    private int _captivesRansomed;
    private int _captivesLetGo;
    private int _campsSubjugated;
    private int _campsReleased;
    private int _tributeDays;
    private int _allyHelps;
    private int _allyArrivals;
    private int _subjugatedRaids;

    // Wave 4b (Г10, 05_progression §6.3 п. 5): the goals panel of the run (the same board the game shows), the ticks its goals were done,
    // the decisions with an empty middle line (P5), the engines built by kind, the engines and riders the campaigns stormed with (P8).
    private readonly Game.Goals.GoalBoard _board = new(GuidedStrategy.Data);
    private readonly List<long> _goalTicks = [];
    private readonly Dictionary<string, int> _enginesBuilt = new(StringComparer.Ordinal);
    private readonly HashSet<string> _stormKinds = new(StringComparer.Ordinal);
    private long _lastGoalTick;
    private int _mediumEmpty;
    private int _shortEmpty;
    private string _shortGoal = "-";
    private string _mediumGoal = "-";
    private int _rumoursBought;
    private int _veteransHired;
    private int _hordeNotBeaten;

    // Concept rework step 1: the tick somebody went on the track still followed, or null.
    private long? _trackOut;

    private void Reach(string milestone)
    {
        _milestones.TryAdd(milestone, _bot.Tick);
    }

    // The panel of this decision: the goals done since the last one (the gap between two is P1/P2), the empty lines (P5), the next goal.
    private void SampleGoals(GameWorld world)
    {
        _board.Update(_bot.Sim);
        foreach (Game.Goals.GoalCompletion done in _board.TakeCompleted())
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

        _shortGoal = _board.ShortGoal?.Def.Id ?? "-";
        _mediumGoal = _board.MediumGoal?.Def.Id ?? "-";
        _shortEmpty += _board.ShortGoal is null ? 1 : 0;
        _mediumEmpty += _board.MediumGoal is null && world.Chief.Outcome == PartyRules.None ? 1 : 0;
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
            if (string.Equals(Core.Heroes.PartyRules.Goal(_bot.Sim).Id, "pacify_realm", StringComparison.Ordinal))
            {
                Reach("pacify_realm"); // wave 6: the goal «Замирить край» reached
            }
        }
        else if (world.Chief.Outcome == Core.Heroes.PartyRules.Defeat)
        {
            Reach("defeat");
        }

        if (world.Chief.Setbacks > 0)
        {
            Reach("setback");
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
                    _edictsIssued++;
                    Reach("edict");
                    break;
                case Core.Heroes.ChiefEventKind.CharterChosen:
                    Reach("charter:" + e.Name); // wave 4b (Г2)
                    break;
                case Core.Heroes.ChiefEventKind.RumourBought:
                    _rumoursBought++;
                    Reach("rumour");
                    break;
                case Core.Heroes.ChiefEventKind.VeteranHired:
                    _veteransHired++;
                    Reach("veteran");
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
    /// stairs left out: they are always affordable), an upgrade, a deal, a hire, a recruit. 0 means "nothing to do but wait".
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
        if (TradePartners.Current(sim) is { Closed: TradeRefusal.None } partner)
        {
            int gold = TradeRules.GoldOf(sim);
            bool canSell = false;
            bool canBuy = false;
            foreach (TradeGoodDef good in _bot.Content.Trade.Goods)
            {
                DefId item = _bot.Id(good.Item);
                canSell |= good.Sell > 0 && TradeRules.CheckSell(sim, good.Item, 1, out _) == TradeRefusal.None;
                canBuy |= TradeRules.CheckBuy(sim, good.Item, 1, out _) == TradeRefusal.None && gold > 0;
            }

            options += (canSell ? 1 : 0) + (canBuy ? 1 : 0);
            foreach (DefId specialist in partner.Specialists)
            {
                if (TradeRules.CheckHire(sim, _bot.Content.Get(specialist).Id, out _) == TradeRefusal.None)
                {
                    options++;
                    break;
                }
            }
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
                    case TradeEventKind.Hired:
                        _boughtGold += e.Gold;
                        Reach("first_hire");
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
                            Reach("raid_with_engine"); // wave 4b (P12): the AI's raids grow by themselves — a ram in the raid by the day 40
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
                case FactionEventKind.SettlementPlundered:
                    Reach("camp_plundered");
                    break;
                case FactionEventKind.SettlementDestroyed:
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
                case FactionEventKind.OrderGiven:
                    _ordersGiven++;
                    Reach("order_given");
                    break;
                case FactionEventKind.OrderDone:
                    _ordersDone++;
                    Reach("order_done");
                    break;
                case FactionEventKind.OrderFailed:
                    _ordersFailed++;
                    break;
                case FactionEventKind.AllyHelpSent:
                    _allyHelps++;
                    Reach("ally_help");
                    break;
                case FactionEventKind.AllyArrived:
                    _allyArrivals++;
                    break;
                case FactionEventKind.RaidTrack:
                    // Concept rework step 1 (Р5): the steps of «Пойти по следу»; the game hours from the setting out (or, for the hunters'
                    // word, from the raid's end) to the camp found go to the notes.
                    Reach("track_" + e.Reason);
                    if (e.Reason == Core.Raids.Scouting.TrackSetOut)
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

                    break;
            }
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

        // Wave 5a (frame K-3): the chief's fame, level, talents, gear and blueprints.
        Add("fame", ChiefRules.Fame(sim));
        Add("hero_level", ChiefRules.Level(sim));
        Add("talents", world.Chief.Talents.Count);
        Add("talent_branches", string.Concat(sim.Content.Chief.Branches.Select(b =>
            b[..1].ToUpperInvariant() + world.Chief.Talents.Count(t => sim.Content.Get<TalentDef>(t).Branch == b).ToString(CultureInfo.InvariantCulture))));
        Add("gear_worn", GearRules.Worn(sim).Count());
        Add("gear_armory", world.Chief.Armory.Count);
        Add("blueprints", world.Chief.Blueprints.Count);
        // Wave 5b: the party.
        Add("goal", Core.Heroes.PartyRules.Goal(sim).Id);
        Add("milestone", world.Chief.Milestone);
        Add("outcome", world.Chief.Outcome);
        Add("setbacks", world.Chief.Setbacks);
        Add("edicts_issued", _edictsIssued);
        Add("edicts_in_force", Core.Heroes.EdictRules.InForceCount(sim));
        // Wave 5b-1: the assault both ways.
        Add("own_ladders", _ownLadders);
        Add("enemy_gates_broken", _enemyGatesBroken);
        Add("own_pours", _ownPours);
        Add("camp_pours", _campPours);
        Add("stones", _stones);
        Add("rams_built", _ramsBuilt);
        Add("rams_lost", _ramsLost);
        Add("enemy_rams_lost", _enemyRamsLost);
        Add("sorties", _sorties);
        // Wave 5b-2: the campaigns.
        Add("campaigns", _campaigns);
        Add("campaigns_home", _campaignsHome);
        Add("campaign_storms", _campaignStorms);
        Add("campaign_fallbacks", _campaignFallbacks);
        Add("campaign_lost", _campaignLost);
        Add("campaign_slain", _campaignSlain);
        Add("campaign_huts", _campaignHuts);
        Add("campaign_taken", _campaignTaken);
        Add("campaign_hours", _campaignTicks / Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay));
        Add("campaign_last", _campaignLast);
        Add("population", _bot.Population);
        Add("arrivals", _arrivals);
        Add("left_hungry", _departures);
        Add("left_other", _otherLeft);
        Add("killed", _killed);
        Add("killed_soldiers", _killedSoldiers);
        Add("free_places", _bot.FreePlaces);
        Add("homeless", Housing.CountHomeless(world));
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
            worth += (long)stock * _sellPrice.GetValueOrDefault(item) / 1000;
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
        Add("captives_freed", _captivesFreed);
        Add("lair_income", _lairIncome);
        Add("lair_attacks", _lairAttacks);
        Add("lair_plundered", _lairPlundered);
        Add("lair_defended", _lairDefended);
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
        Add("orders_given", _ordersGiven);
        Add("orders_done", _ordersDone);
        Add("orders_failed", _ordersFailed);
        Add("captives_taken", _captivesTaken);
        Add("captives_released", _captivesReleased);
        Add("captives_ransomed", _captivesRansomed);
        Add("captives_let_go", _captivesLetGo);
        Add("captives_held", Core.Raids.CaptiveRules.HeldCount(sim));
        Add("camps_subjugated", _campsSubjugated);
        Add("camps_released", _campsReleased);
        Add("tribute_days", _tributeDays);
        Add("ally_helps", _allyHelps);
        Add("ally_arrivals", _allyArrivals);
        Add("subjugated_raids", _subjugatedRaids);
        Add("next_raid_points", NextRaidPoints(sim));
        Add("goods_wealth", Core.Raids.RaidDecision.GoodsWealth(sim));
        Add("camp_level", CampOf(sim) is { } camp ? camp.Level : -1);
        Add("camp_garrison", CampOf(sim) is { } garrison ? garrison.Garrison : -1);

        // Wave 4b (Г10, 05_progression §6.3 п. 5): the goals panel and the new rungs of the ladder.
        Add("short_goal", _shortGoal);
        Add("next_goal", _mediumGoal);
        Add("goal_gap_ticks", sim.Tick - _lastGoalTick);
        Add("goal_gap_max_0_12", LongestGoalGap(0, 12));
        Add("goal_gap_max_12_60", LongestGoalGap(12, 60));
        Add("goals_done", _goalTicks.Count);
        Add("short_empty", _shortEmpty);
        Add("medium_empty", _mediumEmpty);
        Add("charter", Core.Buildings.CharterRules.Chosen(sim)?.Id ?? "-");
        Add("scouted", world.Factions.Intel.Records.Count(r => r.Observer == FactionIds.Player && r.Settlement != Building.PlayerSettlement));
        Add("scouts_out", world.Scouting.Trips.Count);
        foreach (string kind in new[] { "orc_ram", "siege_mantlet", "siege_ballista", "siege_catapult" })
        {
            Add("engines_built_" + kind[(kind.IndexOf('_', StringComparison.Ordinal) + 1)..], _enginesBuilt.GetValueOrDefault(kind));
        }

        Add("engines_alive", world.Combatants.Entities.ToArray().Count(e => Core.Siege.SiegeWorks.IsEngine(sim, e) && world.Combatants.Get(e).Faction == FactionIds.Player));
        Add("riders", Core.Buildings.Stables.Riders(sim));
        Add("rumours_bought", _rumoursBought);
        Add("veterans_hired", _veteransHired);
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
    // negative (tribute, ransoms and orders only add; the prices and the pay never overdraw it).
    private void CheckLivingWorld(Simulation sim, GameWorld world)
    {
        if (Treasury.GoldOf(sim) < 0)
        {
            Bug("invariant", $"negative gold {Treasury.GoldOf(sim)}");
        }

        foreach (Core.Factions.PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind != Core.Factions.PartyKind.Player && Core.Factions.StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source)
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
        return StrategicSettlements.TryGetNearest(world, orc, x, y, out SettlementRecord camp, s => s.State != SettlementState.Destroyed) ? camp : null;
    }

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
                    _campaignSlain += report.Slain;
                    _campaignHuts += report.HutsRazed;
                    _campaignTicks += report.Ticks;
                    _campaignLast = report.Outcome;
                    bool taken = report.Outcome is "plundered" or "destroyed" or "subjugated";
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

    // Wave 4b (P8): the kinds of engine (and the riders) in the campaign the moment it storms — «a new type was used in the campaign».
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
            switch (e.Kind)
            {
                case Core.Loot.LairEventKind.Taken:
                    _lairsTaken++;
                    Reach("lair_taken");
                    break;
                case Core.Loot.LairEventKind.CaptiveFreed:
                    _captivesFreed++;
                    Reach("captive_freed");
                    break;
                case Core.Loot.LairEventKind.Income:
                    _lairIncome += e.Amount;
                    break;
                case Core.Loot.LairEventKind.Attacked:
                    _lairAttacks++;
                    break;
                case Core.Loot.LairEventKind.Plundered:
                    _lairPlundered++;
                    break;
                case Core.Loot.LairEventKind.Defended:
                    _lairDefended++;
                    break;
            }
        }

        bool found = false;
        foreach (EconomyEvent e in world.EconomyEvents)
        {
            if (e.Sequence > _lastEconomy)
            {
                _lastEconomy = e.Sequence;
                found |= e.Kind == EconomyEventKind.Found;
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
