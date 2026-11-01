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
    private readonly HashSet<long> _visitedCells = [];
    private readonly Dictionary<string, long> _noSpaceUntil = new(StringComparer.Ordinal);
    private readonly HashSet<EntityId> _pendingRecruits = [];
    private int _pendingPurse;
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
    public int Stock(string item) => Construction.CountAvailable(Sim, Id(item)) - _reserved.GetValueOrDefault(item);

    /// <summary>The hero's backpack count of <paramref name="item"/>.</summary>
    public int Backpack(string item) => World.Inventories.TryGet(World.HeroEntity, out Inventory backpack) ? backpack.Count(Id(item)) : 0;

    /// <summary>Stacks used in the hero's backpack, and its size.</summary>
    public (int Used, int Size) BackpackStacks() => World.Inventories.TryGet(World.HeroEntity, out Inventory backpack)
        ? (backpack.UsedStacks, backpack.Backpack.Count)
        : (0, 0);

    /// <summary>In storages only (what residents and workshops can use).</summary>
    public int Stored(string item) => Construction.CountAvailable(Sim, Id(item)) - Backpack(item);

    public int Gold => Stock(FoodSupply.TaxItem);

    public int Population => World.Residents.Count;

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

    public TradePartner? Partner => TradePartners.Current(Sim);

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
        _pendingRects.Clear();
        _pendingRecruits.Clear();
        ClearPendingProfessions();
        _pendingPurse = 0;
    }

    public void Enqueue(ISimCommand command)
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
            Wait("materials:" + id + ":" + missing);
            ShortItems.Add(missing);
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

    /// <summary>Places <paramref name="id"/> at a spot already checked (<see cref="FindSpot"/>).</summary>
    public void PlaceAt(string id, int x, int y, int rotation = 0)
    {
        BuildingDef def = Def(id);
        (int w, int h) = Construction.FootprintOf(def, rotation);
        Enqueue(new PlaceBuildingCommand(id, x, y, rotation));
        Reserve(def.Levels[0].Cost);
        _pendingRects.Add((x, y, w, h));
    }

    /// <summary>The nearest valid spot for <paramref name="id"/>, ring by ring around <paramref name="near"/>, or null.</summary>
    public (int X, int Y)? FindSpot(string id, int minDistance, int maxDistance, (int X, int Y) near, bool pad = true, int rotation = 0)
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

                    if ((pad && !PadFree(x, y, w, h)) || OverlapsPending(x, y, w, h)
                        || !Construction.CheckPlacement(Sim, id, x, y, rotation).IsOk)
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

    /// <summary>Sells up to <paramref name="count"/> <paramref name="item"/> to the partner (as many as it can pay); the count sold.</summary>
    public int Sell(string item, int count)
    {
        if (Partner is not { Closed: TradeRefusal.None } partner || Content.Trade.GoodOf(item) is not { Sell: > 0 } good)
        {
            return 0;
        }

        int purse = partner.Purse - _pendingPurse;
        count = Math.Min(count, Math.Min(Stock(item), purse / good.Sell));
        if (count <= 0 || TradeRules.CheckSell(Sim, item, count, out int total) != TradeRefusal.None)
        {
            return 0;
        }

        Enqueue(new TradeSellCommand(item, count));
        Reserve(item, count);
        _pendingPurse += total;
        return count;
    }

    /// <summary>Buys up to <paramref name="count"/> <paramref name="item"/> from the partner (as many as it has and the player can pay); the count bought.</summary>
    public int Buy(string item, int count)
    {
        if (Partner is not { Closed: TradeRefusal.None } partner || Content.Trade.GoodOf(item) is not { } good)
        {
            return 0;
        }

        count = Math.Min(count, Math.Min(partner.StockOf(Id(item)), Gold / good.Buy));
        if (count <= 0 || TradeRules.CheckBuy(Sim, item, count, out int total) != TradeRefusal.None)
        {
            return 0;
        }

        Enqueue(new TradeBuyCommand(item, count));
        Reserve(FoodSupply.TaxItem, total);
        return count;
    }

    /// <summary>Hires a specialist of <paramref name="profession"/> from the partner when it offers one and the gold is there.</summary>
    public bool Hire(string profession)
    {
        if (TradeRules.CheckHire(Sim, profession, out int price) != TradeRefusal.None || Gold < price)
        {
            return false;
        }

        Enqueue(new HireSpecialistCommand(profession));
        Reserve(FoodSupply.TaxItem, price);
        return true;
    }

    /// <summary>Workers assigned to <paramref name="building"/>.</summary>
    public int Crew(EntityId building) => WorkCrews.Of(World, building).Count;

    /// <summary>Work slots of the building's level (0 without work).</summary>
    public int WorkSlots(EntityId building)
    {
        Building b = World.Buildings.Get(building);
        return b.State == BuildingState.Constructing ? 0 : Construction.LevelOf(Content, b).Work?.Slots ?? 0;
    }

    /// <summary>Fills the building's work slots up to <paramref name="target"/> (assign_worker +1, one per call).</summary>
    public bool Staff(EntityId building, int target)
    {
        if (World.Buildings.Get(building).State != BuildingState.Active || Crew(building) >= Math.Min(target, WorkSlots(building)))
        {
            return false;
        }

        Enqueue(new AssignWorkerCommand(building, 1));
        return true;
    }

    /// <summary>
    /// Keeps a workshop on <paramref name="recipe"/> (null: its first) with an unlimited order, paused (order 0) while one of its
    /// inputs is short for a build of this decision (<see cref="ShortItems"/>).
    /// </summary>
    public void KeepWorkshop(EntityId building, string? recipe = null)
    {
        if (!World.Workshops.TryGet(building, out Workshop workshop))
        {
            return;
        }

        if (recipe is not null && Content.Get(workshop.Recipe).Id != recipe)
        {
            Enqueue(new SetWorkshopRecipeCommand(building, recipe));
            return;
        }

        // A careful player pauses a workshop whose input a build of this decision lacks (the sawmill would eat the house's wood).
        RecipeDef current = Content.Get<RecipeDef>(workshop.Recipe);
        bool starving = current.Inputs.Any(i => ShortItems.Contains(i.Item));
        if (starving && workshop.Ordered != 0)
        {
            Enqueue(new SetWorkshopOrderCommand(building, 0));
        }
        else if (!starving && workshop.Ordered != Workshop.Unlimited)
        {
            Enqueue(new SetWorkshopOrderCommand(building, Workshop.Unlimited));
        }
    }

    /// <summary>
    /// Recruits a free resident into <paramref name="garrison"/> as <paramref name="profession"/> (guard: sword, archer: bow)
    /// when the game would accept it; false otherwise.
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

    private readonly HashSet<EntityId> _pendingProfession = [];

    /// <summary>
    /// The residents window: gives one resident of the first of <paramref name="from"/> that has one (an idle one first) the
    /// profession <paramref name="to"/> (set_profession; the game's "+" at a building picks the nearest free resident
    /// instead, whatever its profession). False when nobody of those professions is there.
    /// </summary>
    public bool Reassign(string to, params string[] from)
    {
        foreach (string source in from)
        {
            DefId id = Id(source);
            EntityId pick = EntityId.None;
            ReadOnlySpan<EntityId> residents = World.Residents.Entities;
            Span<Resident> values = World.Residents.Values;
            for (int i = 0; i < residents.Length; i++)
            {
                if (values[i].Profession != id || values[i].State is ResidentState.Arriving or ResidentState.Leaving
                    || _pendingProfession.Contains(residents[i]))
                {
                    continue;
                }

                if (pick == EntityId.None || World.Jobs.Get(residents[i]).Kind == JobKind.None)
                {
                    pick = residents[i];
                }
            }

            if (pick != EntityId.None)
            {
                Enqueue(new SetProfessionCommand(pick, to));
                _pendingProfession.Add(pick);
                return true;
            }
        }

        return false;
    }

    /// <summary>Clears the professions given in earlier decisions from the pending list (they took effect).</summary>
    private void ClearPendingProfessions() => _pendingProfession.Clear();

    /// <summary>Soldiers (guards and archers) of the player.</summary>
    public int Soldiers()
    {
        int count = 0;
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
        Enqueue(command);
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
            Enqueue(new DepositHeroItemsCommand(storage));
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

                    if (World.Tiles.GetEffectiveResource(x, y) == kind && World.Fog.IsExplored(x, y) && !_bannedNodes.Contains((y * World.Size) + x)
                        && World.Pathfinder.TryFindApproachTile(World.Pathfinder.Grid.Index(hx, hy), World.Pathfinder.Grid.Index(x, y), 4000, out _))
                    {
                        return (x, y);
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

    /// <summary>Used share of the main storages' stacks, permille (0 without a storage).</summary>
    public int StorageUsedPermille()
    {
        long used = 0;
        long total = 0;
        ReadOnlySpan<EntityId> owners = World.Buildings.Entities;
        Span<Building> buildings = World.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            BuildingDef def = Construction.DefOf(Content, buildings[i]);
            if (Construction.IsAvailableStorage(World, owners[i], buildings[i]) && Construction.IsStorage(def) && !Outposts.IsOutpost(def))
            {
                Inventory stock = World.Inventories.Get(owners[i]);
                used += stock.UsedStacks;
                total += stock.Backpack.Count;
            }
        }

        return total == 0 ? 0 : (int)(used * 1000 / total);
    }
}
