using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Trade;
using Core.WorldGen;

namespace Core.Tests.Sim.Strategies;

/// <summary>What the hero is busy with for the bot (a task spans many ticks: walking, gathering, handing in).</summary>
internal enum HeroTaskKind
{
    /// <summary>Nothing: the strategy may give the next task.</summary>
    None,

    /// <summary>Gathering one item until the backpack holds the target.</summary>
    Gather,

    /// <summary>Walking to the nearest storage and handing the backpack in.</summary>
    Deposit,

    /// <summary>Walking to an explored tile.</summary>
    Walk,

    /// <summary>Walking towards a far tile through the fog, hop by hop.</summary>
    Explore,

    /// <summary>Opening a chest or ruins.</summary>
    Open,
}

/// <summary>
/// The player's hands for a strategy bot (design audit, stage 1A): it reads the state the game's UI shows and gives the
/// commands the game gives (<see cref="ISimCommand"/>s through <see cref="Simulation.Enqueue"/> only, no direct state
/// change and no console gifts). Hero orders are tasks that span ticks (<see cref="UpdateHero"/>); building, trade and
/// recruiting orders check the same rules the game's buttons do, so the bot rarely gets a refusal, and reserve what they
/// spend until the next decision (a command executes in the next tick).
/// </summary>
internal sealed class BotContext
{
    private readonly Dictionary<string, DefId> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _reserved = new(StringComparer.Ordinal);
    private readonly List<(int X, int Y, int W, int H)> _pendingRects = [];
    private readonly HashSet<int> _bannedNodes = [];
    private readonly HashSet<int> _farNodes = [];
    private long _farNodesDay = -1;
    private readonly HashSet<long> _visitedCells = [];
    private readonly Dictionary<string, long> _noSpaceUntil = new(StringComparer.Ordinal);
    private readonly HashSet<EntityId> _pendingRecruits = [];

    // Step 4, wave 4.5: recruits of the levy's pool ordered in this decision (the pool shrinks when the command runs).
    private int _pendingLevy;

    // The command kinds this decision gave already (a decision that places three houses is one decision to build).
    private readonly HashSet<string> _decisionKinds = new(StringComparer.Ordinal);

    // Every command given and its last tick (the commands are records: equal orders are equal), to tell a decision from a repeat.
    private readonly Dictionary<ISimCommand, long> _given = [];
    private string _gatherItem = string.Empty;
    private int _gatherTarget;
    private (int X, int Y) _goal;
    private int _arriveWithin;
    private long _orderTick = -1;
    private (int X, int Y) _orderTarget = (-1, -1);
    private int _stuck;

    public BotContext(Simulation sim, ulong botSeed)
    {
        Sim = sim;
        World = sim.World!;
        Content = sim.Content;
        Random = new BotRandom(botSeed);
        TicksPerDay = sim.Calendar.TicksPerDay;
    }

    public Simulation Sim { get; }

    public GameWorld World { get; }

    public ContentCatalog Content { get; }

    /// <summary>The bot's own dice (never the simulation's streams).</summary>
    public BotRandom Random { get; }

    public int TicksPerDay { get; }

    public long Tick => Sim.Tick;

    /// <summary>Game day of the current tick, 0-based (day 0 is the first day).</summary>
    public long Day => Sim.Tick / TicksPerDay;

    /// <summary>The hero's current task.</summary>
    public HeroTaskKind Task { get; private set; }

    /// <summary>Commands the bot gave so far.</summary>
    public long Actions { get; private set; }

    /// <summary>
    /// Concept rework step 2 (the gauge's «решений в час»): the player's decisions so far — the commands about the settlement, the army
    /// and the world, each kind counted once per decision of the strategy, an order equal to one given less than a game day ago not at
    /// all; the hero's walking, gathering, opening and unloading are none.
    /// </summary>
    public long Decisions { get; private set; }

    /// <summary>Why the bot waited (a target it could not afford or place), counted per decision.</summary>
    public Dictionary<string, long> Waits { get; } = new(StringComparer.Ordinal);

    /// <summary>Free-text notes of the strategy (first occurrence per text): what it could not do and why.</summary>
    public List<(long Tick, string Note)> Notes { get; } = [];

    /// <summary>
    /// Items a higher-priority build of this decision could not afford: later builds that need them wait (the bot saves up
    /// instead of spending the wood on whatever comes next).
    /// </summary>
    public HashSet<string> ShortItems { get; } = new(StringComparer.Ordinal);

    /// <summary>Hero explore tasks that gave up (no explored, reachable way towards the goal).</summary>
    public int ExploreFailures { get; private set; }

    // ---------------------------------------------------------------- queries

    public DefId Id(string id)
    {
        if (!_ids.TryGetValue(id, out DefId value))
        {
            Assert.True(Content.TryGetId(id, out value), $"Unknown content id '{id}'.");
            _ids[id] = value;
        }

        return value;
    }

    /// <summary>What the player can spend: backpack plus available storages, minus what this decision reserved.</summary>
    public int Stock(string item) => (item == FoodSupply.TaxItem ? Treasury.GoldOf(Sim) : Construction.CountAvailable(Sim, Id(item))) - _reserved.GetValueOrDefault(item);

    /// <summary>The hero's backpack count of <paramref name="item"/>.</summary>
    public int Backpack(string item) => World.Inventories.TryGet(World.HeroEntity, out Inventory backpack) ? backpack.Count(Id(item)) : 0;

    /// <summary>Stacks used in the hero's backpack, and its size.</summary>
    public (int Used, int Size) BackpackStacks() => World.Inventories.TryGet(World.HeroEntity, out Inventory backpack)
        ? (backpack.UsedStacks, backpack.Backpack.Count)
        : (0, 0);

    /// <summary>In storages only (what residents and workshops can use).</summary>
    public int Stored(string item) => Construction.CountAvailable(Sim, Id(item)) - Backpack(item);

    public int Gold => Stock(FoodSupply.TaxItem);

    public int Population => Construction.SettlementPopulation(Sim); // step 4, wave 4.5: the levy's servicemen are no residents

    public EraDef Era => Construction.CurrentEra(Sim);

    public EntityId Center => Construction.FindCenter(Sim);

    public bool HasCenter => Center != EntityId.None;

    /// <summary>True when the center is built (not under construction).</summary>
    public bool CenterReady => HasCenter && World.Buildings.Get(Center).State != BuildingState.Constructing;

    public (int X, int Y) CenterTile => Construction.CenterTile(Sim) ?? HeroTile;

    public (int X, int Y) HeroTile
    {
        get
        {
            Position p = Sim.Positions.Get(World.HeroEntity);
            return (p.TileX, p.TileY);
        }
    }

    /// <summary>Free places in active houses minus the homeless.</summary>
    public int FreePlaces => Math.Max(0, Housing.TotalFreePlaces(Sim) - Housing.CountHomeless(World));

    public long Food => FoodSupply.Stored(Sim);

    public long FoodNeed => FoodSupply.DailyNeed(Sim);

    public bool AlarmOn => AlarmRules.IsOn(Sim);

    public Hero Hero => World.Heroes.Get(World.HeroEntity);

    /// <summary>True while the hero can take orders (alive, not sheltered, not travelling).</summary>
    public bool HeroFree => Hero.Activity is not (HeroActivity.Sheltering or HeroActivity.Sheltered or HeroActivity.Downed or HeroActivity.Travelling)
        && CombatRules.IsAlive(Sim, World.HeroEntity);

    public bool HeroMoving => World.Movers.Get(World.HeroEntity).IsMoving;

    /// <summary>The caravan standing at the storage (the only trade partner since step 2 wave 2.4б), or null.</summary>
    public CaravanRecord? Partner => TradeRules.Partner(Sim);

    public BuildingDef Def(string id)
    {
        Assert.True(Content.TryGet(id, out BuildingDef def), $"Unknown building '{id}'.");
        return def;
    }

    public string IdOf(Building building) => Construction.DefOf(Content, building).Id;

    /// <summary>The player's buildings of <paramref name="id"/> (any state), in entity order.</summary>
    public List<EntityId> Own(string id)
    {
        DefId def = Id(id);
        var list = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = World.Buildings.Entities;
        Span<Building> buildings = World.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Def == def && buildings[i].Settlement == Building.PlayerSettlement)
            {
                list.Add(owners[i]);
            }
        }

        return list;
    }

    /// <summary>The player's buildings of <paramref name="id"/>, those under construction included.</summary>
    public int Count(string id) => Own(id).Count;

    /// <summary>The player's finished buildings of <paramref name="id"/>.</summary>
    public int Finished(string id) => Construction.CountFinished(Sim, id);

    /// <summary>Residents of profession <paramref name="profession"/>.</summary>
    public int CountProfession(string profession)
    {
        DefId id = Id(profession);
        int count = 0;
        foreach (Resident r in World.Residents.Values)
        {
            count += r.Profession == id && r.State != ResidentState.Leaving ? 1 : 0;
        }

        // Step 4, wave 4.5 (A3-22): the levy's recruits in training count as the soldiers they will be.
        foreach (Core.Army.LevyTrainee trainee in World.Levy.Trainees)
        {
            count += trainee.Profession == id ? 1 : 0;
        }

        return count;
    }

    /// <summary>True when the level's requirements hold now.</summary>
    public bool Meets(string id, int level = 1) => Construction.MeetsRequirements(Sim, Def(id).Levels[level - 1]);

    /// <summary>True when the cost can be paid on top of what this decision reserved.</summary>
    public bool CanAfford(IReadOnlyList<ItemAmountDef> cost)
    {
        foreach (ItemAmountDef c in cost)
        {
            if (Stock(c.Item) < c.Count)
            {
                return false;
            }
        }

        return true;
    }

    public bool CanAfford(string id, int level = 1) => CanAfford(Def(id).Levels[level - 1].Cost);

    /// <summary>Requirements met and cost affordable (where it goes is not checked).</summary>
    public bool CanBuild(string id) => Def(id).PlayerBuildable && Meets(id) && CanAfford(id) && (HasCenter || Construction.IsCenter(Def(id)));

    /// <summary>What is missing for level <paramref name="level"/> of <paramref name="id"/>: the first item short, or empty.</summary>
    public string Missing(string id, int level = 1)
    {
        foreach (ItemAmountDef c in Def(id).Levels[level - 1].Cost)
        {
            if (Stock(c.Item) < c.Count)
            {
                return c.Item;
            }
        }

        return string.Empty;
    }

    /// <summary>Records that the bot waits for <paramref name="reason"/> this decision.</summary>
    public void Wait(string reason) => Waits[reason] = Waits.GetValueOrDefault(reason) + 1;

    /// <summary>Records a note once.</summary>
    public void Note(string note)
    {
        if (!Notes.Any(n => n.Note == note))
        {
            Notes.Add((Sim.Tick, note));
        }
    }

    // ---------------------------------------------------------------- orders

    /// <summary>Starts a new decision: reservations of the previous one are paid or refused by now.</summary>
    public void BeginDecision()
    {
        ShortItems.Clear();
        _reserved.Clear();
        _blueprintPlaced = false;
        _pendingRects.Clear();
        _pendingRecruits.Clear();
        _pendingLevy = 0;
        _decisionKinds.Clear();
    }

    public void Enqueue(ISimCommand command)
    {
        EnqueueHero(command);

        // The same order again within a game day (a limit set to the same number, the same building's worker once more) is no new
        // decision: the bot repeats what a player would have decided once.
        bool repeat = _given.TryGetValue(command, out long at) && Sim.Tick - at < TicksPerDay;
        _given[command] = Sim.Tick;
        if (!repeat && _decisionKinds.Add(command.Kind))
        {
            Decisions++;
        }
    }

    // A command of the hero's own task (walk, gather, open, unload): an action, not a decision of the player.
    private void EnqueueHero(ISimCommand command)
    {
        Sim.Enqueue(command);
        Actions++;
    }

    private void Reserve(IReadOnlyList<ItemAmountDef> cost)
    {
        foreach (ItemAmountDef c in cost)
        {
            _reserved[c.Item] = _reserved.GetValueOrDefault(c.Item) + c.Count;
        }
    }

    private void Reserve(string item, int count) => _reserved[item] = _reserved.GetValueOrDefault(item) + count;

    /// <summary>
    /// Places <paramref name="id"/> on the nearest valid spot at a Chebyshev distance of <paramref name="minDistance"/> to
    /// <paramref name="maxDistance"/> (0: 40 tiles) from <paramref name="near"/> (the center by default), leaving a free
    /// tile around it (<paramref name="pad"/>; residents are never walled in). False (with a wait reason) when it cannot be
    /// paid or no spot is found.
    /// </summary>
    public bool TryPlace(string id, int minDistance = 3, int maxDistance = 0, (int X, int Y)? near = null, bool pad = true, int rotation = 0)
    {
        if (!Meets(id))
        {
            Wait("requirement:" + id);
            return false;
        }

        if (Def(id).Levels[0].Cost.Any(c => ShortItems.Contains(c.Item)))
        {
            Wait("saving_for_priority:" + id);
            return false;
        }

        if (!CanAfford(id))
        {
            string missing = Missing(id);
            ShortItems.Add(missing);

            // Step 3a (A1-03): a player short of materials places a blueprint, which takes them as they come and raises the hold of
            // what it lacks; one at a time, and the rest of the decision still saves for it (the short item).
            if (QueueBlueprints && TryPlaceBlueprint(id, minDistance, maxDistance <= 0 ? 40 : maxDistance, near ?? CenterTile, pad, rotation))
            {
                Wait("blueprint:" + id + ":" + missing);
                return true;
            }

            Wait("materials:" + id + ":" + missing);
            return false;
        }

        if (_noSpaceUntil.TryGetValue(id, out long until) && Sim.Tick < until && near is null)
        {
            Wait("no_space:" + id);
            return false;
        }

        if (FindSpot(id, minDistance, maxDistance <= 0 ? 40 : maxDistance, near ?? CenterTile, pad, rotation) is not { } spot)
        {
            Wait("no_space:" + id);
            if (near is null)
            {
                _noSpaceUntil[id] = Sim.Tick + (TicksPerDay / 4);
            }

            return false;
        }

        PlaceAt(id, spot.X, spot.Y, rotation);
        return true;
    }

    /// <summary>
    /// Step 3a (A1-03): places <paramref name="id"/>, whose materials are short, as a blueprint (<see cref="Blueprints"/>) when the bot
    /// lets it (<see cref="QueueBlueprints"/>): not the center (it keeps the strict rules), while none of the settlement's blueprints
    /// waits for materials and the queue has room, on the nearest spot that only the materials keep from being ready. Nothing is
    /// reserved: the site takes the materials itself. False when it does not.
    /// </summary>
    private bool TryPlaceBlueprint(string id, int minDistance, int maxDistance, (int X, int Y) near, bool pad, int rotation)
    {
        if (Construction.IsCenter(Def(id)) || _blueprintPlaced || Blueprints.WaitingForMaterials(Sim) > 0
            || (_noSpaceUntil.TryGetValue(id, out long until) && Sim.Tick < until))
        {
            return false;
        }

        if (FindSpot(id, minDistance, maxDistance, near, pad, rotation, blueprint: true) is not { } spot)
        {
            return false;
        }

        (int w, int h) = Construction.FootprintOf(Def(id), rotation);
        Enqueue(new PlaceBuildingCommand(id, spot.X, spot.Y, rotation));
        _pendingRects.Add((spot.X, spot.Y, w, h));
        _blueprintPlaced = true;
        return true;
    }

    /// <summary>
    /// Step 3a (A1-03): true when the bot places a blueprint for a building it cannot afford (<see cref="TryPlace"/>) instead of
    /// waiting for the materials. Off by default: the ladder bot with it no longer beats its first raid within a month
    /// (<c>LadderPacingTests</c>); <c>design</c> turns it on (<see cref="SettlerOptions.Blueprints"/>).
    /// </summary>
    public bool QueueBlueprints { get; set; }

    // A blueprint went out in this decision (its site stands from the next tick).
    private bool _blueprintPlaced;

    /// <summary>Places <paramref name="id"/> at a spot already checked (<see cref="FindSpot"/>).</summary>
    public void PlaceAt(string id, int x, int y, int rotation = 0)
    {
        BuildingDef def = Def(id);
        (int w, int h) = Construction.FootprintOf(def, rotation);
        Enqueue(new PlaceBuildingCommand(id, x, y, rotation));
        Reserve(def.Levels[0].Cost);
        _pendingRects.Add((x, y, w, h));
    }

    /// <summary>
    /// The nearest valid spot for <paramref name="id"/>, ring by ring around <paramref name="near"/>, or null; with
    /// <paramref name="blueprint"/> also a spot that only the materials keep from being ready (step 3a).
    /// </summary>
    public (int X, int Y)? FindSpot(string id, int minDistance, int maxDistance, (int X, int Y) near, bool pad = true, int rotation = 0, bool blueprint = false)
    {
        BuildingDef def = Def(id);
        (int w, int h) = Construction.FootprintOf(def, rotation);
        int size = World.Size;
        for (int ring = minDistance; ring <= maxDistance; ring++)
        {
            for (int y = near.Y - ring; y <= near.Y + ring; y++)
            {
                for (int x = near.X - ring; x <= near.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - near.X), Math.Abs(y - near.Y)) != ring || x < 1 || y < 1 || x + w >= size - 1 || y + h >= size - 1)
                    {
                        continue;
                    }

                    if ((pad && !PadFree(x, y, w, h)) || OverlapsPending(x, y, w, h))
                    {
                        continue;
                    }

                    PlacementResult check = Construction.CheckPlacement(Sim, id, x, y, rotation);
                    if (!(check.IsOk || (blueprint && check.Reason == BuildResult.NotEnoughMaterials)))
                    {
                        continue;
                    }

                    return (x, y);
                }
            }
        }

        return null;
    }

    // No building on the ring around the footprint (so every building keeps a corridor next to it).
    private bool PadFree(int x, int y, int w, int h)
    {
        for (int ty = y - 1; ty <= y + h; ty++)
        {
            for (int tx = x - 1; tx <= x + w; tx++)
            {
                if (World.Tiles.IsOccupied(tx, ty))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool OverlapsPending(int x, int y, int w, int h)
    {
        foreach ((int px, int py, int pw, int ph) in _pendingRects)
        {
            if (x - 1 < px + pw && px - 1 < x + w && y - 1 < py + ph && py - 1 < y + h)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Upgrades <paramref name="building"/> when the game would accept it now (false otherwise).</summary>
    public bool Upgrade(EntityId building)
    {
        if (Construction.CheckUpgrade(Sim, building) != BuildResult.Ok)
        {
            return false;
        }

        Building b = World.Buildings.Get(building);
        IReadOnlyList<ItemAmountDef> cost = Construction.DefOf(Content, b).Levels[b.Level].Cost;
        if (!CanAfford(cost))
        {
            return false;
        }

        Enqueue(new UpgradeBuildingCommand(building));
        Reserve(cost);
        return true;
    }

    public bool Demolish(EntityId building)
    {
        if (Construction.CheckDemolish(Sim, building) != BuildResult.Ok)
        {
            return false;
        }

        Enqueue(new DemolishBuildingCommand(building));
        return true;
    }

    /// <summary>Sells up to <paramref name="count"/> <paramref name="item"/> to the caravan (the one trade command with −n); the count sold.</summary>
    public int Sell(string item, int count)
    {
        if (Partner is null || Content.Trade.GoodOf(item) is not { Sell: > 0 })
        {
            return 0;
        }

        // Step 2 wave 2.4б (CUT-12): constant prices and no purse; what this decision has not reserved yet.
        count = Math.Min(Math.Min(count, Stock(item)), TradeRules.MaxDealCount);
        if (count <= 0 || TradeRules.Check(Sim, item, -count, out _) != TradeRefusal.None)
        {
            return 0;
        }

        Enqueue(new TradeCommand(item, -count));
        Reserve(item, count);
        return count;
    }

    /// <summary>Buys up to <paramref name="count"/> <paramref name="item"/> from the caravan (the one trade command with +n; as many as the gold and the room allow); the count bought.</summary>
    public int Buy(string item, int count)
    {
        if (Partner is null || Content.Trade.GoodOf(item) is null)
        {
            return 0;
        }

        // The most the gold (less this decision's spending) pays for and the storages take.
        int gold = Gold;
        count = Largest(Math.Min(count, TradeRules.MaxDealCount), n => TradeRules.Check(Sim, item, n, out int t) == TradeRefusal.None && t <= gold);
        if (count <= 0 || TradeRules.Check(Sim, item, count, out int total) != TradeRefusal.None)
        {
            return 0;
        }

        Enqueue(new TradeCommand(item, count));
        Reserve(FoodSupply.TaxItem, total);
        return count;
    }

    // The largest n in 0..max for which `ok` holds (ok is monotone: true up to some n, false above).
    private static int Largest(int max, Func<int, bool> ok)
    {
        int low = 0;
        int high = Math.Max(0, max);
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (ok(mid))
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return low;
    }

    /// <summary>Workers assigned to <paramref name="building"/>.</summary>
    public int Crew(EntityId building) => WorkCrews.Of(World, building).Count;

    /// <summary>Work slots of the building's level (0 without work).</summary>
    public int WorkSlots(EntityId building)
    {
        Building b = World.Buildings.Get(building);
        return b.State == BuildingState.Constructing ? 0 : Construction.LevelOf(Content, b).Work?.Slots ?? 0;
    }

    /// <summary>
    /// False for a player who does not plan the trades (the naive design): "+" takes the picker's first line, farmers aside only
    /// while the fields lack them; true: only a hand its trade can spare.
    /// </summary>
    public bool Plans { get; set; } = true;

    /// <summary>Fills the building's work slots up to <paramref name="target"/> (assign_worker +1, one per call).</summary>
    public bool Staff(EntityId building, int target, bool planned = true)
    {
        planned &= Plans;
        if (World.Buildings.Get(building).State != BuildingState.Active || Crew(building) >= Math.Min(target, WorkSlots(building)))
        {
            return false;
        }

        // A planning player fills the farmers the food needs first (wave 3: past the camp the harvest decides the newcomers): no
        // workshop takes a hand while the farmers are short of their want, nor a farmer the want needs. A player who only presses
        // "+" (planned: false, the novice of the goals panel) takes the free laborer whatever the fields need.
        int farmerWant = Core.Residents.Wants.WantOf(Sim, Content.Labor.WantIndexOf("farmer"));
        if (planned && (CountProfession("farmer") < farmerWant || (!IsField(building) && FloorWaits())))
        {
            return false;
        }

        // Wave 1b: "+" takes a free laborer; without one it opens the picker, and the player takes its first line (the best at
        // the work) and confirms the question.
        if (JobBoard.FreeWorkerFor(Sim, building) == EntityId.None)
        {
            // Only a hand its trade can spare: a trade of the residents window above its want, or one without a want (wave 3: taking
            // the only lumberjack while the wood ran out freed a laborer who became the lumberjack the next workshop took, forever).
            bool spareFarmer = CountProfession("farmer") > farmerWant;
            DefId farmer = Id("farmer");
            EntityId pick = JobBoard.Candidates(Sim, building).Select(w => w.Resident).FirstOrDefault(c => planned
                ? Spare(World.Residents.Get(c).Profession)
                : spareFarmer || World.Residents.Get(c).Profession != farmer);
            if (pick == EntityId.None)
            {
                return false;
            }

            Enqueue(new AssignResidentCommand(building, pick));
            return true;
        }

        Enqueue(new AssignWorkerCommand(building, 1));
        return true;
    }

    private const int FloorWaitsBelow = 12;

    private bool IsField(EntityId building) => WorkCrews.TryGetWork(Content, World.Buildings.Get(building), out JobKind kind, out _) && kind == JobKind.Farm;

    // Step 2 wave 2.3в (no "want N" to set any more): true while a trade with a floor of free laborers (wood, stone) has nobody yet
    // although the settlement wants it, and the free laborers are no more than that floor, so it cannot take one; a planning
    // player then leaves the laborers to it instead of taking one by the "+" of a workshop or a mine (the camp's first lumberjack
    // and stonemason; the farmers have no floor and go first anyway). Past the camp (FloorWaitsBelow residents) it never waits: a
    // trade the farmers keep short of laborers would hold every workshop back.
    private bool FloorWaits()
    {
        if (Population >= FloorWaitsBelow)
        {
            return false;
        }

        IReadOnlyList<WantDef> wants = Content.Labor.Wants;
        int free = Core.Residents.Wants.FreeLaborers(Sim, World);
        for (int i = 0; i < wants.Count; i++)
        {
            if (wants[i].MinLaborers > 0 && free <= wants[i].MinLaborers && CountProfession(wants[i].Profession) == 0 && Core.Residents.Wants.WantOf(Sim, i) > 0)
            {
                return true;
            }
        }

        return false;
    }

    // True when a resident of `profession` can leave it: its trade has no want or more residents than the want.
    private bool Spare(DefId profession)
    {
        string id = Content.Get(profession).Id;
        int index = Content.Labor.WantIndexOf(id);
        return index < 0 || CountProfession(id) > Core.Residents.Wants.WantOf(Sim, index);
    }

    /// <summary>Assigns <paramref name="resident"/> to <paramref name="building"/> by the "whom?" picker (wave 4: the smith at the forge).</summary>
    public void Assign(EntityId building, EntityId resident) => Enqueue(new AssignResidentCommand(building, resident));

    /// <summary>Takes one worker off <paramref name="building"/> by its "−" (it becomes a laborer); false without a crew.</summary>
    public bool Unstaff(EntityId building)
    {
        if (Crew(building) == 0)
        {
            return false;
        }

        Enqueue(new AssignWorkerCommand(building, -1));
        return true;
    }

    /// <summary>
    /// Keeps a workshop on <paramref name="recipe"/> (null: its first) and its product without a limit (step 2 wave 2.3в: the
    /// product's "hold N" is the workshop's only order), at «держать 0» while one of its inputs is short for a build of this
    /// decision (<see cref="ShortItems"/>). The food limit (days of food, not items) keeps its hold: the bakery bakes up to it.
    /// </summary>
    public void KeepWorkshop(EntityId building, string? recipe = null)
    {
        if (ProductLimit(building, recipe) is not { } limit)
        {
            return;
        }

        // A careful player stops a workshop whose input a build of this decision lacks (the sawmill would eat the house's wood).
        SetHold(limit.Id, IsStarving(building) ? 0 : -1);
    }

    /// <summary>
    /// Like <see cref="KeepWorkshop"/>, but the product's hold is its stock and <paramref name="want"/> more (wave 2: the bows for
    /// the archers the towers need, not the whole lumber of the town); 0 when an input is short.
    /// </summary>
    public void KeepWorkshopUpTo(EntityId building, string recipe, int want)
    {
        if (ProductLimit(building, recipe) is not { } limit)
        {
            return;
        }

        SetHold(limit.Id, IsStarving(building) ? 0 : (int)Math.Min(limit.Max, Core.Economy.StockLimits.Stored(Sim, Content.Labor.LimitIndexOf(limit.Id)) + Math.Max(0, want)));
    }

    // The stock limit of the product of `building` once it runs `recipe` (switching it first: null until the switch took effect);
    // null for no workshop or a food-days limit.
    private StockLimitDef? ProductLimit(EntityId building, string? recipe)
    {
        if (!World.Workshops.TryGet(building, out Workshop workshop))
        {
            return null;
        }

        if (recipe is not null && Content.Get(workshop.Recipe).Id != recipe)
        {
            Enqueue(new SetWorkshopRecipeCommand(building, recipe));
            return null;
        }

        int index = Core.Economy.StockLimits.IndexOf(Content, WorkshopRules.OutputOf(Content, Content.Get<RecipeDef>(workshop.Recipe)));
        return index < 0 || Content.Labor.StockLimits[index].IsFoodDays ? null : Content.Labor.StockLimits[index];
    }

    private bool IsStarving(EntityId building) => Content.Get<RecipeDef>(World.Workshops.Get(building).Recipe).Inputs.Any(i => ShortItems.Contains(i.Item));

    /// <summary>
    /// Recruits into <paramref name="garrison"/> as <paramref name="profession"/> (guard: sword, archer: bow) when the game would accept it: a
    /// recruit of the levy's pool first (step 4, wave 4.5, A3-22: the town keeps its residents at work), a free resident when the pool is
    /// empty; false otherwise.
    /// </summary>
    public bool Recruit(EntityId garrison, string profession)
    {
        if (!World.Buildings.Has(garrison) || World.Buildings.Get(garrison).State != BuildingState.Active)
        {
            return false;
        }

        // A post (tower, outpost) takes soldiers who have their weapon; a barracks arms ordinary residents out of the storage.
        bool post = JobBoard.IsPostGarrison(Sim, garrison);
        string? weapon = Content.Combat.SoldierRules.WeaponFor(profession);
        if (!post && TrainLevy(garrison, profession, weapon))
        {
            return true;
        }

        if (weapon is null || (!post && Stored(weapon) - _reserved.GetValueOrDefault(weapon) < 1))
        {
            return false;
        }

        foreach (RecruitCandidate candidate in JobBoard.RecruitCandidates(Sim, garrison))
        {
            if (candidate.IsSoldier != post || _pendingRecruits.Contains(candidate.Resident)
                || JobBoard.RecruitCheck(Sim, garrison, candidate.Resident, profession) != BuildResult.Ok)
            {
                continue;
            }

            Enqueue(new RecruitSoldierCommand(garrison, candidate.Resident, profession));
            _pendingRecruits.Add(candidate.Resident);
            if (!post)
            {
                Reserve(weapon, 1);
            }

            return true;
        }

        return false;
    }

    /// <summary>Recruits of the levy waiting in the pool and not yet ordered in this decision.</summary>
    public int LevyPool => World.Levy.Pool - _pendingLevy;

    // A recruit of the pool trained in barracks `garrison` as `profession` (its weapon reserved), when the pool has one and the game takes it.
    private bool TrainLevy(EntityId garrison, string profession, string? weapon)
    {
        if (LevyPool <= 0 || (weapon is not null && Stored(weapon) - _reserved.GetValueOrDefault(weapon) < 1)
            || Core.Army.LevyRules.Check(Sim, garrison, profession) != BuildResult.Ok
            || JobBoard.GarrisonCount(Sim, garrison) + _pendingLevy >= Construction.LevelOf(Content, World.Buildings.Get(garrison)).Garrison!.Slots)
        {
            return false;
        }

        Enqueue(new RecruitSoldierCommand(garrison, EntityId.None, profession));
        _pendingLevy++;
        if (weapon is not null)
        {
            Reserve(weapon, 1);
        }

        return true;
    }

    /// <summary>The "hold N" of limit <paramref name="limit"/> now (-1: no limit or no such limit).</summary>
    public int Hold(string limit)
    {
        int index = Content.Labor.LimitIndexOf(limit);
        return index < 0 ? -1 : World.StockHolds[index];
    }

    /// <summary>The storage window's "hold N" of limit <paramref name="limit"/> (-1: no limit); false when it is set already.</summary>
    public bool SetHold(string limit, int hold)
    {
        int index = Content.Labor.LimitIndexOf(limit);
        if (index < 0 || World.StockHolds[index] == hold)
        {
            return false;
        }

        Enqueue(new SetStockLimitCommand(limit, hold));
        return true;
    }

    /// <summary>Soldiers (guards, archers, the levy's spearmen) of the player, the levy's recruits in training included.</summary>
    public int Soldiers()
    {
        int count = World.Levy.Trainees.Count;
        foreach (Resident r in World.Residents.Values)
        {
            count += WorkPriorities.IsSoldier(Content.Get<ProfessionDef>(r.Profession)) ? 1 : 0;
        }

        return count;
    }

    /// <summary>The fighters the player can command now.</summary>
    public List<EntityId> Fighters()
    {
        var squad = new List<SquadMember>();
        CommandOrders.CollectSquad(Sim, squad);
        return [.. squad.Select(s => s.Entity)];
    }

    // ---------------------------------------------------------------- the hero

    /// <summary>Gathers <paramref name="item"/> (wood, stone, berries) until the backpack holds <paramref name="backpackTarget"/>.</summary>

    public void GatherUntil(string item, int backpackTarget)
    {
        // Wave 3 (К15): no berries in a season without them; a player does not walk from bare bush to bare bush.
        if (item == "berries" && !Core.Economy.Seasons.CanForage(Sim))
        {
            Wait("no_berries_season");
            return;
        }

        if (Task == HeroTaskKind.Gather && _gatherItem == item)
        {
            _gatherTarget = backpackTarget;
            return;
        }

        Task = HeroTaskKind.Gather;
        _gatherItem = item;
        _gatherTarget = backpackTarget;
        _stuck = 0;
        _visitedCells.Clear();
    }

    /// <summary>Walks to the nearest storage and hands the backpack in.</summary>
    public void DepositAll()
    {
        Task = HeroTaskKind.Deposit;
        _stuck = 0;
    }

    /// <summary>Walks to the explored tile (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void WalkTo(int x, int y)
    {
        Task = HeroTaskKind.Walk;
        _goal = (x, y);
        _stuck = 0;
        _orderTick = -1;
    }

    /// <summary>Walks towards (<paramref name="x"/>, <paramref name="y"/>) through the fog until within <paramref name="within"/> tiles.</summary>
    public void ExploreTo(int x, int y, int within)
    {
        if (Task == HeroTaskKind.Explore && _goal == (x, y))
        {
            return;
        }

        Task = HeroTaskKind.Explore;
        _goal = (x, y);
        _arriveWithin = within;
        _stuck = 0;
        _visitedCells.Clear();
    }

    /// <summary>Opens the chest or ruins at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void Open(int x, int y)
    {
        Task = HeroTaskKind.Open;
        _goal = (x, y);
        _stuck = 0;
        _orderTick = -1;
    }

    public void CancelTask() => Task = HeroTaskKind.None;

    /// <summary>The goal of the current walk, explore or open task.</summary>
    public (int X, int Y) Goal => _goal;

    /// <summary>Carries the hero's task on (called every few ticks by the runner).</summary>
    public void UpdateHero()
    {
        if (Task == HeroTaskKind.None || !HeroFree)
        {
            return;
        }

        Hero hero = Hero;
        bool moving = HeroMoving;
        bool lastRejected = _orderTick >= 0 && Sim.Tick > _orderTick
            && hero.LastOrder is not (HeroOrderResult.Accepted or HeroOrderResult.None);
        switch (Task)
        {
            case HeroTaskKind.Gather:
                UpdateGather(hero, moving, lastRejected);
                break;
            case HeroTaskKind.Deposit:
                UpdateDeposit(moving);
                break;
            case HeroTaskKind.Walk:
                if (lastRejected || (!moving && hero.Activity == HeroActivity.Idle && _orderTick >= 0 && Sim.Tick > _orderTick))
                {
                    Task = HeroTaskKind.None;
                }
                else if (_orderTick < 0)
                {
                    Order(new MoveHeroCommand(_goal.X, _goal.Y), _goal);
                }

                break;
            case HeroTaskKind.Explore:
                UpdateExplore(moving);
                break;
            case HeroTaskKind.Open:
                if (World.Pois.IsOpenedAt(_goal.X, _goal.Y) || lastRejected || ++_stuck > 400)
                {
                    Task = HeroTaskKind.None;
                }
                else if (!moving && hero.Activity == HeroActivity.Idle)
                {
                    Order(new OpenPointOfInterestCommand(_goal.X, _goal.Y), _goal);
                }

                break;
        }
    }

    private void Order(ISimCommand command, (int X, int Y) target)
    {
        EnqueueHero(command);
        _orderTick = Sim.Tick;
        _orderTarget = target;
    }

    private void UpdateGather(Hero hero, bool moving, bool lastRejected)
    {
        (int used, int size) = BackpackStacks();
        if (Backpack(_gatherItem) >= _gatherTarget || (used >= size && size > 0 && hero.Activity != HeroActivity.Gathering))
        {
            Task = HeroTaskKind.None;
            return;
        }

        if (_gatherItem == "berries" && !Core.Economy.Seasons.CanForage(Sim))
        {
            Task = HeroTaskKind.None; // the winter came while the hero picked berries
            return;
        }

        if (lastRejected && _orderTarget.X >= 0)
        {
            _bannedNodes.Add((_orderTarget.Y * World.Size) + _orderTarget.X);
            _orderTick = -1;
        }

        if (moving || hero.Activity is HeroActivity.Gathering or HeroActivity.Walking)
        {
            return;
        }

        // Far from home (after an exploration or a raid) the hero first walks back, hop by hop: it gathers near the center.
        (int hx, int hy) = HeroTile;
        if (HasCenter && Math.Max(Math.Abs(hx - CenterTile.X), Math.Abs(hy - CenterTile.Y)) > HomeRadius)
        {
            _goal = CenterTile;
            _visitedCells.Add(Cell(hx, hy));
            if (Waypoint(hx, hy) is { } hop)
            {
                Order(new MoveHeroCommand(hop.X, hop.Y), (-1, -1));
            }
            else if (++_stuck > 3)
            {
                Note("hero: cannot find the way home to gather");
                Task = HeroTaskKind.None;
            }

            return;
        }

        ResourceKind kind = _gatherItem switch
        {
            "wood" => ResourceKind.Tree,
            "stone" => ResourceKind.Stone,
            _ => ResourceKind.BerryBush,
        };
        if (NearestNode(kind, 48) is not { } node)
        {
            Note($"hero: no reachable {kind} within 48 tiles");
            Wait("hero_no_node:" + _gatherItem);
            Task = HeroTaskKind.None;
            return;
        }

        Order(new GatherCommand(node.X, node.Y), node);
    }

    /// <summary>Failed path searches one <see cref="NearestNode"/> call allows before it gives up for now.</summary>
    public const int MaxFailedSearches = 8;

    /// <summary>How far from the center the hero gathers; farther it walks home first.</summary>
    public const int HomeRadius = 40;

    private void UpdateDeposit(bool moving)
    {
        if (NearestStorage() is not { } storage)
        {
            Task = HeroTaskKind.None;
            return;
        }

        Building b = World.Buildings.Get(storage);
        (int w, int h) = Construction.FootprintOf(Construction.DefOf(Content, b), b.Rotation);
        (int hx, int hy) = HeroTile;
        int dx = Math.Max(Math.Max(b.X - hx, 0), hx - (b.X + w - 1));
        int dy = Math.Max(Math.Max(b.Y - hy, 0), hy - (b.Y + h - 1));
        if (Math.Max(dx, dy) <= Content.Hero.InteractionRange && !moving)
        {
            EnqueueHero(new DepositHeroItemsCommand(storage));
            Task = HeroTaskKind.None;
            return;
        }

        if (moving)
        {
            return;
        }

        if (++_stuck > 5)
        {
            Note("hero: cannot reach a storage to hand the backpack in");
            Task = HeroTaskKind.None;
            return;
        }

        for (int y = b.Y - 1; y <= b.Y + h; y++)
        {
            for (int x = b.X - 1; x <= b.X + w; x++)
            {
                bool ring = x == b.X - 1 || x == b.X + w || y == b.Y - 1 || y == b.Y + h;
                if (ring && World.Pathfinder.Grid.IsPassable(x, y) && World.Pathfinder.IsReachable(hx, hy, x, y))
                {
                    Order(new MoveHeroCommand(x, y), (x, y));
                    return;
                }
            }
        }
    }

    private void UpdateExplore(bool moving)
    {
        (int hx, int hy) = HeroTile;
        if (Math.Max(Math.Abs(hx - _goal.X), Math.Abs(hy - _goal.Y)) <= _arriveWithin)
        {
            Task = HeroTaskKind.None;
            return;
        }

        if (moving)
        {
            return;
        }

        _visitedCells.Add(Cell(hx, hy));
        if (Waypoint(hx, hy) is not { } next)
        {
            if (++_stuck > 3)
            {
                ExploreFailures++;
                Note($"hero: no way through the fog towards {_goal.X},{_goal.Y}");
                Task = HeroTaskKind.None;
            }

            return;
        }

        Order(new MoveHeroCommand(next.X, next.Y), next);
    }

    private static long Cell(int x, int y) => ((long)(y / 6) << 32) | (uint)(x / 6);

    // The explored, passable, reachable tile up to 22 tiles from the hero that is nearest to the goal and not on a visited
    // 6×6 cell (no loops): 24 directions, distances 22 down to 4.
    private (int X, int Y)? Waypoint(int hx, int hy)
    {
        (int X, int Y)? best = null;
        long bestDistance = long.MaxValue;
        long here = Dist2(hx, hy, _goal.X, _goal.Y);
        for (int a = 0; a < 24; a++)
        {
            double angle = a * Math.PI / 12;
            for (int r = 22; r >= 4; r -= 3)
            {
                int x = hx + (int)Math.Round(Math.Cos(angle) * r);
                int y = hy + (int)Math.Round(Math.Sin(angle) * r);
                if (x < 1 || y < 1 || x >= World.Size - 1 || y >= World.Size - 1 || !World.Fog.IsExplored(x, y)
                    || !World.Pathfinder.Grid.IsPassable(x, y) || _visitedCells.Contains(Cell(x, y)))
                {
                    continue;
                }

                long d = Dist2(x, y, _goal.X, _goal.Y);
                if (d < bestDistance && (d < here || _stuck > 0) && World.Pathfinder.IsReachable(hx, hy, x, y))
                {
                    bestDistance = d;
                    best = (x, y);
                }
            }
        }

        return best;
    }

    private static long Dist2(int ax, int ay, int bx, int by) => ((long)(ax - bx) * (ax - bx)) + ((long)(ay - by) * (ay - by));

    /// <summary>The explored node of <paramref name="kind"/> nearest to the hero within <paramref name="radius"/> it can reach.</summary>
    public (int X, int Y)? NearestNode(ResourceKind kind, int radius)
    {
        (int hx, int hy) = HeroTile;
        if (Sim.Now.Day != _farNodesDay)
        {
            _farNodes.Clear();
            _farNodesDay = Sim.Now.Day;
        }

        int failed = 0;
        for (int ring = 1; ring <= radius; ring++)
        {
            for (int y = hy - ring; y <= hy + ring; y++)
            {
                for (int x = hx - ring; x <= hx + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - hx), Math.Abs(y - hy)) != ring || x < 0 || y < 0 || x >= World.Size || y >= World.Size)
                    {
                        continue;
                    }

                    int node = (y * World.Size) + x;
                    if (World.Tiles.GetEffectiveResource(x, y) != kind || !World.Fog.IsExplored(x, y) || _bannedNodes.Contains(node) || _farNodes.Contains(node))
                    {
                        continue;
                    }

                    if (World.Pathfinder.TryFindApproachTile(World.Pathfinder.Grid.Index(hx, hy), World.Pathfinder.Grid.Index(x, y), 4000, out _))
                    {
                        return (x, y);
                    }

                    // Behind a wall or a river the search runs out: skip the tile for the rest of the day and give up after a few, or
                    // a hero boxed in by walls searches every tree around ten times a second (seed 3003, wave 3).
                    _farNodes.Add(node);
                    if (++failed >= MaxFailedSearches)
                    {
                        return null;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>The available main storage nearest to the hero, or null.</summary>
    public EntityId? NearestStorage()
    {
        (int hx, int hy) = HeroTile;
        EntityId? best = null;
        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> owners = World.Buildings.Entities;
        Span<Building> buildings = World.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            BuildingDef def = Construction.DefOf(Content, buildings[i]);
            if (!Construction.IsAvailableStorage(World, owners[i], buildings[i]) || !Construction.IsStorage(def) || Outposts.IsOutpost(def))
            {
                continue;
            }

            long d = Dist2(buildings[i].X, buildings[i].Y, hx, hy);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = owners[i];
            }
        }

        return best;
    }

    /// <summary>
    /// Used share of the main storages' capacity, permille (0 without a storage): step 2 wave 2.3г, the items held against the
    /// capacity in units (<see cref="StorageFill"/>, the top bar's number).
    /// </summary>
    public int StorageUsedPermille() => StorageFill.Capture(Sim).Permille;
}
