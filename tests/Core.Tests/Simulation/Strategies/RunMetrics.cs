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
internal sealed record AuditRaid(long Warned, long Arrived, int Fighters, long Ended, int Stacks, bool Beaten, int SoldiersAtWarning, int PopulationAtWarning);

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
    private int _samples;
    private int _noOptionSamples;
    private long _optionSum;
    private long _heroSamples;
    private long _heroIdle;
    private long _actionsAtDayStart;
    private int _refusals;
    private int _caravans;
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
            _sellPrice[good.Item] = good.Sell;
        }

        _sellPrice["gold"] = 1;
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

    private void Reach(string milestone)
    {
        _milestones.TryAdd(milestone, _bot.Tick);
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
                canSell |= good.Sell > 0 && partner.Purse >= good.Sell && Construction.CountAvailable(sim, item) > 0;
                canBuy |= partner.StockOf(item) > 0 && gold >= good.Buy;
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
                _idleTicks += world.Jobs.Get(residents[i]).Kind == JobKind.None && values[i].State == ResidentState.Idle ? 1 : 0;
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

        foreach (Core.Combat.CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastCombat)
            {
                _lastCombat = e.Sequence;
                if (e.Kind == Core.Combat.CombatEventKind.HeroDowned)
                {
                    Reach("hero_downed");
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
                    break;
                case FactionEventKind.RaidArrived when _raids.Count > 0:
                    _raids[^1] = _raids[^1] with { Arrived = e.Tick };
                    Reach("raid_arrived");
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

        var cells = new List<(string, string)>();
        void Add(string column, object value) => cells.Add((column, Convert.ToString(value, CultureInfo.InvariantCulture)!));

        Add("day", sim.Now.Day);
        Add("era", _bot.Era.Id);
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
        int gold = Construction.CountAvailable(sim, _bot.Id(FoodSupply.TaxItem));
        Add("gold", gold);
        long worth = gold;
        foreach (string item in Items)
        {
            int stock = Construction.CountAvailable(sim, _bot.Id(item));
            Add(item, stock);
            worth += (long)stock * _sellPrice.GetValueOrDefault(item);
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
        Add("caravan_why_not", Core.Trade.CaravanRules.WhyNoCaravan(sim, out _) is { Length: > 0 } why ? why : "-");
        Add("sold_gold", _soldGold);
        Add("bought_gold", _boughtGold);
        Add("actions", _bot.Actions - _actionsAtDayStart);
        Add("refusals", _refusals);
        Add("raids_warned", _raids.Count);
        Add("raids_arrived", _raids.Count(r => r.Arrived >= 0));
        Add("raids_beaten", _raids.Count(r => r.Beaten));
        Add("stacks_lost", _raids.Sum(r => r.Stacks));
        Add("soldiers", _bot.Soldiers());
        Add("storage_used_permille", _bot.StorageUsedPermille());
        Add("relation_orc", RelationOf("orc"));
        Add("relation_human", RelationOf("human"));
        Add("player_strength", Core.Raids.PlayerStrength.Compute(sim));
        Add("wealth", Core.Raids.RaidDecision.Wealth(sim));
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
        (_soldGold, _boughtGold, _caravans, _killedSoldiers) = (0, 0, 0, 0);
        _actionsAtDayStart = _bot.Actions;

        // Impossible states the ledger check does not see.
        if (_bot.Population > _bot.Content.Economy.MaxResidents)
        {
            Bug("invariant", $"population {_bot.Population} above the most residents {_bot.Content.Economy.MaxResidents}");
        }
    }

    private int RelationOf(string race) =>
        FactionIds.TryOfRace(_bot.Content, race, out byte faction) ? RelationRules.Get(_bot.Sim, FactionIds.Player, faction) : 0;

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
                payback.Add((building, previous, cost, produced, paybackDay));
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
}
