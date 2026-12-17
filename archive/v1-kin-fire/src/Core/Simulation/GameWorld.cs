using System.Runtime.InteropServices;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Loot;
using Core.Pathfinding;
using Core.Residents;
using Core.Siege;
using Core.Tiles;
using Core.WorldGen;

namespace Core.Sim;

/// <summary>
/// Saved world part of <see cref="SimulationState"/>: what a save needs to rebuild the <see cref="GameWorld"/>. The
/// map itself is not saved; it is regenerated from the seed and checked against <paramref name="MapHash"/>.
/// </summary>
/// <param name="MapSize">Side of the map in tiles.</param>
/// <param name="GeneratorVersion">World generator version the map was made with (<see cref="WorldGenerator.Version"/>).</param>
/// <param name="MapHash"><see cref="WorldMap.ComputeHash"/> of the map.</param>
/// <param name="ExploredBits">Explored fog layer (<see cref="FogOfWar.ExploredBits"/> layout).</param>
/// <param name="Revealers">Revealer components in ascending entity index order.</param>
/// <param name="Heroes">Hero components in ascending entity index order (empty in saves from before M2).</param>
/// <param name="Inventories">Inventory components in ascending entity index order.</param>
/// <param name="Movers">Mover components in ascending entity index order.</param>
/// <param name="Buildings">Building components in ascending entity index order.</param>
/// <param name="Tiles">Tile changes against the generated map (<see cref="TileChanges"/>).</param>
/// <param name="Residents">Resident components in ascending entity index order.</param>
/// <param name="ReachedEra">The highest era the player's settlement has reached (<see cref="GameWorld.ReachedEra"/>).</param>
/// <param name="Jobs">Resident job components in ascending entity index order.</param>
/// <param name="Reservations">Reservations and banned targets of the job board.</param>
/// <param name="DaysWithoutFood">Days in a row the settlement could not eat its fill (<see cref="GameWorld.DaysWithoutFood"/>).</param>
/// <param name="LastLeaveDay">Day the last hungry resident left during this shortage; -1 when none did (<see cref="GameWorld.LastLeaveDay"/>).</param>
/// <param name="Workshops">Workshop components in ascending entity index order (empty in saves from before M3b).</param>
/// <param name="Crews">Work crew components in ascending entity index order (empty in saves from before format v7).</param>
/// <param name="OpenedPois">Tile indices (<c>y * size + x</c>) of the opened chests and ruins, ascending (empty in saves from before format v9).</param>
/// <param name="Combatants">Combatant components in ascending entity index order (empty in saves from before format v10; filled for the hero and the residents on load).</param>
/// <param name="CombatOrders">Combat order components in ascending entity index order (empty before format v10).</param>
/// <param name="PartyMembers">Party member components in ascending entity index order (empty before format v10).</param>
/// <param name="Durabilities">Durability components in ascending entity index order (empty before format v10).</param>
/// <param name="Ladders">Ladder components in ascending entity index order (empty before format v10).</param>
/// <param name="Factions">The factions' table (<see cref="FactionTable.Empty"/> in saves from before format v10).</param>
/// <param name="Combat">The alarm and the projectiles in flight (<see cref="CombatState.Empty"/> before format v10).</param>
/// <param name="Labor">
/// The settlement's treasury and stock limits (<see cref="LaborState"/>, format v22, wave 1b);
/// <see cref="LaborState.Empty"/> keeps the defaults of the data.
/// </param>
/// <param name="Chief">The hero as chief (format v24, frame K-3); null: the defaults (a save before v24, a test state).</param>
/// <param name="Carts">The outposts' carts out (format v104, step 2 wave 2.4б, <see cref="OutpostCarts"/>), in the order they left; null: none.</param>
/// <param name="Blueprints">The sites waiting to start (step 3a, <see cref="Buildings.Blueprints"/>), in placement order; null: none.</param>
/// <param name="ClearOrders">The tiles the clearing orders marked (step 3a, <see cref="Buildings.Clearing"/>), ascending; null: none.</param>
/// <param name="Requests">The townsfolk's open requests (step 3a, wave 3а.3, <see cref="Economy.CityRequests"/>), in order of opening; null: none.</param>
/// <param name="Steward">The steward's course and the player's pins (step 3a, wave 3а.6, <see cref="Economy.StewardRules"/>); null: a new game's.</param>
public sealed record WorldState(
    int MapSize,
    int GeneratorVersion,
    ulong MapHash,
    IReadOnlyList<ulong> ExploredBits,
    IReadOnlyList<ComponentEntry<Revealer>> Revealers,
    IReadOnlyList<ComponentEntry<Hero>> Heroes,
    IReadOnlyList<ComponentEntry<Inventory>> Inventories,
    IReadOnlyList<ComponentEntry<Mover>> Movers,
    IReadOnlyList<ComponentEntry<Building>> Buildings,
    TileChangesState Tiles,
    IReadOnlyList<ComponentEntry<Resident>> Residents,
    DefId ReachedEra,
    IReadOnlyList<ComponentEntry<ResidentJob>> Jobs,
    ReservationsState Reservations,
    int DaysWithoutFood,
    long LastLeaveDay,
    IReadOnlyList<ComponentEntry<Workshop>> Workshops,
    IReadOnlyList<ComponentEntry<WorkCrew>> Crews,
    IReadOnlyList<int> OpenedPois,
    IReadOnlyList<ComponentEntry<Combatant>> Combatants,
    IReadOnlyList<ComponentEntry<CombatOrder>> CombatOrders,
    IReadOnlyList<ComponentEntry<PartyMember>> PartyMembers,
    IReadOnlyList<ComponentEntry<Durability>> Durabilities,
    IReadOnlyList<ComponentEntry<Ladder>> Ladders,
    FactionTableState Factions,
    CombatSnapshot Combat,
    LaborState Labor,
    Heroes.ChiefSnapshot? Chief = null,
    IReadOnlyList<OutpostCart>? Carts = null,
    IReadOnlyList<Blueprint>? Blueprints = null,
    IReadOnlyList<int>? ClearOrders = null,
    IReadOnlyList<Economy.OpenRequest>? Requests = null,
    Economy.StewardState? Steward = null);

/// <summary>
/// The settlement state of wave 1b (ADR 0021): gold outside the storages and the stock limits "hold N" (step 2 wave 2.3в: the
/// one production knob). Step 2 wave 2.3г: the storages' yards are gone (a storage holds its capacity in units).
/// </summary>
/// <param name="Treasury">Gold of the settlement (<see cref="GameWorld.Treasury"/>).</param>
/// <param name="Holds">
/// The hold of every stock limit of <see cref="Content.LaborBalanceDef.StockLimits"/>, in its order, or empty for the data's
/// defaults (a v21 save that switched nothing off).
/// </param>
public sealed record LaborState(int Treasury, IReadOnlyList<int> Holds)
{
    /// <summary>No gold, the data's defaults.</summary>
    public static LaborState Empty { get; } = new(0, []);
}

/// <summary>
/// The world of a game simulation (<see cref="Simulation.CreateNewGame"/>): the generated map, the tile changes, the
/// fog of war, the revealers and the hero. Simulations made with the plain constructor (the M0 core, tests) have none.
/// </summary>
/// <remarks>
/// <para>Renderer notes: map layers are whole-map spans indexed <c>y * Size + x</c> (<see cref="WorldMap"/>,
/// <see cref="TerrainMap"/>). The map itself never changes; what changed since generation (gathered and vanished
/// nodes, occupied tiles) is in <see cref="Tiles"/>: read resources through <see cref="TileChanges.GetEffectiveResource"/>
/// and <see cref="TileChanges.GetEffectiveAmount"/> (a tree grown from a sapling stands where the map has none), stumps
/// and saplings in both stages through <see cref="TileChanges.GetFlora"/>, trails and roads through <see cref="TileChanges.GetRoadClass"/>,
/// and redraw chunks whose <see cref="TileChanges.GetChunkVersion"/> grew. Fog: <see cref="FogOfWar"/>.</para>
/// <para>Hero: <see cref="HeroEntity"/>, its <see cref="Position"/> (fixed point, updated every tick while walking, so
/// the game interpolates between two ticks), <see cref="Heroes"/>, <see cref="Inventories"/> and <see cref="Movers"/>
/// (the planned path). Orders are <see cref="MoveHeroCommand"/>, <see cref="GatherCommand"/> and
/// <see cref="StopHeroCommand"/> through <see cref="Simulation.Enqueue"/>.</para>
/// <para>Buildings: <see cref="Buildings"/>, the placement check and the territory in <see cref="Construction"/>, the
/// outcome of every building order in <see cref="BuildingEvents"/>.</para>
/// <para>Residents: <see cref="Residents"/> (with a <see cref="Position"/> and a <see cref="Movers"/> entry each, so the
/// game interpolates them like the hero), housing in <see cref="Housing"/>, the arrival odds in <see cref="Arrivals"/>,
/// arrivals and housing changes in <see cref="ResidentEvents"/>; the era never falls below <see cref="ReachedEra"/>.</para>
/// <para>Work (ADR 0009): each resident's job, load and priorities in <see cref="Jobs"/> and <see cref="Resident.Priorities"/>,
/// the held targets in <see cref="Reservations"/>; a storage's stock in <see cref="Inventories"/> (one pile per item, its
/// capacity in units; read-only rules in <see cref="Storages"/>); workshops (recipes, input buffers) in
/// <see cref="Workshops"/>, run by the stock limits (<see cref="SetStockLimitCommand"/>); the residents assigned to a building (<see cref="AssignWorkerCommand"/>) in <see cref="Crews"/>; a mine's stock is the vein's in the tiles (<see cref="Buildings.Mines"/>). Food and tax: <see cref="DaysWithoutFood"/>,
/// the daily outcome in <see cref="EconomyEvents"/>, the numbers in <see cref="FoodSupply"/>.</para>
/// <para>War (M4, ADR 0014): who can be hurt and how much health it has in <see cref="Combatants"/> (the hero and every
/// resident have one), orders in <see cref="CombatOrders"/>, raid fighters' parties in <see cref="PartyMembers"/>, gate and
/// hall health in <see cref="Durabilities"/>, assault ladders in <see cref="Ladders"/>; relations, faction settlements and
/// parties in <see cref="Factions"/>; the alarm and the projectiles in <see cref="Combat"/>; what happened in
/// <see cref="FactionEvents"/> and <see cref="CombatEvents"/>.</para>
/// </remarks>
public sealed class GameWorld
{
    /// <summary>How many of the latest <see cref="BuildingEvents"/> are kept.</summary>
    public const int BuildingEventCapacity = 64;

    /// <summary>How many of the latest <see cref="ResidentEvents"/> are kept.</summary>
    public const int ResidentEventCapacity = 64;

    /// <summary>How many of the latest <see cref="EconomyEvents"/> are kept.</summary>
    public const int EconomyEventCapacity = 64;

    /// <summary>How many of the latest <see cref="FactionEvents"/> are kept.</summary>
    public const int FactionEventCapacity = 64;

    /// <summary>How many of the latest <see cref="CombatEvents"/> are kept.</summary>
    public const int CombatEventCapacity = 64;

    /// <summary>How many of the latest <see cref="TradeEvents"/> are kept.</summary>
    public const int TradeEventCapacity = 64;

    /// <summary>How many of the latest <see cref="TravelEvents"/> are kept.</summary>
    public const int TravelEventCapacity = 32;

    /// <summary>How many of the latest <see cref="LairEvents"/> are kept.</summary>
    public const int LairEventCapacity = 32;

    /// <summary>How many of the latest <see cref="CampaignEvents"/> are kept.</summary>
    public const int CampaignEventCapacity = 32;

    private readonly List<RevealSource> _sources = [];
    private readonly List<BuildingEvent> _buildingEvents = [];
    private readonly List<ResidentEvent> _residentEvents = [];
    private readonly List<EconomyEvent> _economyEvents = [];
    private readonly List<FactionEvent> _factionEvents = [];
    private readonly List<CombatEvent> _combatEvents = [];
    private readonly List<Trade.TradeEvent> _tradeEvents = [];
    private readonly List<Travel.TravelEvent> _travelEvents = [];
    private readonly List<Raids.CampaignEvent> _campaignEvents = [];
    private readonly List<Loot.LairEvent> _lairEvents = [];
    private readonly List<Heroes.ChiefEvent> _chiefEvents = [];

    // Wave 1b (format v22): the stock limits in data order.
    private readonly List<int> _holds = [];

    /// <summary>Step 2 wave 2.4б (CUT-11): the outposts' carts out, in the order they left (<see cref="OutpostCarts"/>).</summary>
    internal List<OutpostCart> CartsList { get; } = [];

    /// <summary>Step 3a (A1-03, A1-16): the sites waiting to start, in placement order (<see cref="Buildings.Blueprints"/>).</summary>
    internal List<Blueprint> BlueprintList { get; } = [];

    /// <summary>Step 3a (A1-16): the tiles the clearing orders marked, ascending (<see cref="Buildings.Clearing"/>).</summary>
    internal List<int> ClearOrderList { get; } = [];

    /// <summary>Step 3a, wave 3а.3 (A1-10): the townsfolk's open requests, in order of opening (<see cref="Economy.CityRequests"/>).</summary>
    internal List<Economy.OpenRequest> RequestList { get; } = [];

    /// <summary>Step 3a, wave 3а.6 (UX-09): the stock limits the player pinned (indices ascending; <see cref="Economy.StewardRules"/>).</summary>
    internal List<int> PinnedLimitList { get; } = [];

    /// <summary>Step 3a, wave 3а.6 (UX-09): the workplaces the player pinned (entity index ascending; <see cref="Economy.StewardRules"/>).</summary>
    internal List<EntityId> PinnedBuildingList { get; } = [];

    internal GameWorld(WorldMap map, ulong mapHash, EntityWorld entities, DefId firstEra, RoadsBalanceDef roads, int contentCount)
    {
        Map = map;
        MapHash = mapHash;
        Revealers = entities.AddStore<Revealer>(Simulation.RevealerStoreName);
        Heroes = entities.AddStore<Hero>(Simulation.HeroStoreName);
        Inventories = entities.AddStore<Inventory>(Simulation.InventoryStoreName);
        Movers = entities.AddStore<Mover>(Simulation.MoverStoreName);
        Buildings = entities.AddStore<Building>(Simulation.BuildingStoreName);
        Residents = entities.AddStore<Resident>(Simulation.ResidentStoreName);
        Jobs = entities.AddStore<ResidentJob>(Simulation.JobStoreName);
        Workshops = entities.AddStore<Workshop>(Simulation.WorkshopStoreName);
        Crews = entities.AddStore<WorkCrew>(Simulation.WorkCrewStoreName);
        Combatants = entities.AddStore<Combatant>(Simulation.CombatantStoreName);
        CombatOrders = entities.AddStore<CombatOrder>(Simulation.CombatOrderStoreName);
        PartyMembers = entities.AddStore<PartyMember>(Simulation.PartyMemberStoreName);
        Durabilities = entities.AddStore<Durability>(Simulation.DurabilityStoreName);
        Ladders = entities.AddStore<Ladder>(Simulation.LadderStoreName);
        ReachedEra = firstEra;
        LastLeaveDay = NoLeaveDay;
        Fog = new FogOfWar(map.Size);
        Tiles = new TileChanges(map, roads);
        Pois = new PoiStates(map);
        Ledger = new EconomyLedger(contentCount);
        Trend = new EconomyTrend(contentCount);

        // Slice C4: the fortifications own the two path grids and answer the siege hooks.
        Walls = new Siege.SiegeHooks(this, entities.Store<Position>());
        SiegeHooks = Walls;
    }

    /// <summary>The generated map (immutable).</summary>
    public WorldMap Map { get; }

    /// <summary><see cref="WorldMap.ComputeHash"/> of <see cref="Map"/>, computed once (console <c>worldhash</c>).</summary>
    public ulong MapHash { get; }

    /// <summary>Side of the map in tiles.</summary>
    public int Size => Map.Size;

    /// <summary>Fog of war.</summary>
    public FogOfWar Fog { get; }

    /// <summary>Revealer components (store <see cref="Simulation.RevealerStoreName"/>).</summary>
    public ComponentStore<Revealer> Revealers { get; }

    /// <summary>Hero components (store <see cref="Simulation.HeroStoreName"/>); exactly one in a game.</summary>
    public ComponentStore<Hero> Heroes { get; }

    /// <summary>Inventory components (store <see cref="Simulation.InventoryStoreName"/>).</summary>
    public ComponentStore<Inventory> Inventories { get; }

    /// <summary>Mover components (store <see cref="Simulation.MoverStoreName"/>).</summary>
    public ComponentStore<Mover> Movers { get; }

    /// <summary>Building components (store <see cref="Simulation.BuildingStoreName"/>); see <see cref="Construction"/>.</summary>
    public ComponentStore<Building> Buildings { get; }

    /// <summary>Resident components (store <see cref="Simulation.ResidentStoreName"/>); see <see cref="Housing"/> and <see cref="Arrivals"/>.</summary>
    public ComponentStore<Resident> Residents { get; }

    /// <summary>Resident job components (store <see cref="Simulation.JobStoreName"/>): one per resident.</summary>
    public ComponentStore<ResidentJob> Jobs { get; }

    /// <summary>Workshop components (store <see cref="Simulation.WorkshopStoreName"/>): one per finished building with craft work; see <see cref="WorkshopRules"/>.</summary>
    public ComponentStore<Workshop> Workshops { get; }

    /// <summary>
    /// Work crew components (store <see cref="Simulation.WorkCrewStoreName"/>): the residents assigned to a building with
    /// <see cref="AssignWorkerCommand"/>; only buildings with at least one have one. Read through <see cref="WorkCrews"/>.
    /// </summary>
    public ComponentStore<WorkCrew> Crews { get; }

    /// <summary>
    /// Combatant components (store <see cref="Simulation.CombatantStoreName"/>, M4): everyone who can be hurt. The hero and
    /// every resident have one from the moment they appear (and after loading a save from before format v10).
    /// </summary>
    public ComponentStore<Combatant> Combatants { get; }

    /// <summary>Combat order components (store <see cref="Simulation.CombatOrderStoreName"/>, M4): a fighter without one follows its default behaviour.</summary>
    public ComponentStore<CombatOrder> CombatOrders { get; }

    /// <summary>Party member components (store <see cref="Simulation.PartyMemberStoreName"/>, M4): the fighters of a party on the map.</summary>
    public ComponentStore<PartyMember> PartyMembers { get; }

    /// <summary>Durability components (store <see cref="Simulation.DurabilityStoreName"/>, M4): gates and camp halls.</summary>
    public ComponentStore<Durability> Durabilities { get; }

    /// <summary>Ladder components (store <see cref="Simulation.LadderStoreName"/>, M4): assault ladders.</summary>
    public ComponentStore<Ladder> Ladders { get; }

    /// <summary>The factions' table (M4, subsystem <see cref="Simulation.FactionsHashName"/>): relations, faction settlements, parties.</summary>
    public FactionTable Factions { get; } = new();

    /// <summary>The fight's own state (M4, subsystem <see cref="Simulation.CombatHashName"/>): the alarm and the projectiles in flight.</summary>
    public CombatState Combat { get; } = new();

    /// <summary>
    /// The siege engines of wave 4a (subsystem <see cref="Simulation.CombatHashName"/>, after <see cref="Combat"/>): set-up engines, fitted
    /// ballistas, known engine blueprints; a v25 tail block of the save.
    /// </summary>
    public Siege.Engines.SiegeEngineState Engines { get; } = new();

    /// <summary>The scouts of the scout lodges out to a camp (wave 4b, Г3); a v25 tail block of the save.</summary>
    public Raids.ScoutingState Scouting { get; } = new();

    /// <summary>
    /// The investigations of the raids on the player (concept rework step 3b, A2-03, subsystem <see cref="Simulation.CombatHashName"/>, after
    /// <see cref="Scouting"/>); a v105 tail block of the save.
    /// </summary>
    public Raids.Investigations Investigations { get; } = new();

    /// <summary>
    /// The levy of the countryside (concept rework step 4, wave 4.5, A3-22, subsystem <see cref="Simulation.ResidentsHashName"/>, after the
    /// residents): the pool of recruits, the recruits in training and the servicemen; a v105 tail block of the save.
    /// </summary>
    public Army.LevyState Levy { get; } = new();

    /// <summary>
    /// The wounded of the player (concept rework step 4, wave 4.17, A3-29, subsystem <see cref="Simulation.ResidentsHashName"/>, after the levy):
    /// the fighters carried off the field who rise again; a v105 tail block of the save.
    /// </summary>
    public Army.WoundedState Wounded { get; } = new();

    /// <summary>
    /// The feast of a new era of wave 4b (Г9, subsystem <see cref="Simulation.PoisHashName"/>, after the chief): the last era whose feast was
    /// held; a v25 tail block of the save.
    /// </summary>
    public Heroes.EraFeastState EraFeast { get; } = new();

    /// <summary>
    /// What walls, gates and ladders change in movement and fighting (ADR 0014). <see cref="NoWallsSiegeHooks"/> until slice
    /// C4 sets its implementation; derived state, never saved.
    /// </summary>
    public ISiegeHooks SiegeHooks { get; internal set; }

    /// <summary>
    /// The fortifications (slice C4): the raise layer of walls, towers, stairs, gates and ladders, and the two path grids
    /// (<see cref="PathfinderFor"/>). Derived state, never saved or hashed.
    /// </summary>
    public Siege.SiegeHooks Walls { get; }

    /// <summary>
    /// The latest faction events (relations, raids, settlements), oldest first (at most <see cref="FactionEventCapacity"/>).
    /// Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<FactionEvent> FactionEvents => _factionEvents;

    /// <summary>Sequence of the latest faction event; 0 before the first.</summary>
    public long LastFactionEventSequence { get; private set; }

    /// <summary>
    /// The latest events of the places of power (wave 4: taken, captive freed, income, attacks), oldest first (at most
    /// <see cref="LairEventCapacity"/>). Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<Loot.LairEvent> LairEvents => _lairEvents;

    /// <summary>Sequence of the latest lair event; 0 before the first.</summary>
    public long LastLairEventSequence { get; private set; }

    /// <summary>
    /// The latest combat events (deaths, gates, ladders, loot, orders, alarm), oldest first (at most
    /// <see cref="CombatEventCapacity"/>). Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<CombatEvent> CombatEvents => _combatEvents;

    /// <summary>Sequence of the latest combat event; 0 before the first.</summary>
    public long LastCombatEventSequence { get; private set; }

    /// <summary>
    /// The latest trade events (caravans coming and going, deals, refusals; M5 slice C2), oldest first (at most
    /// <see cref="TradeEventCapacity"/>). Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<Trade.TradeEvent> TradeEvents => _tradeEvents;

    /// <summary>Sequence of the latest trade event; 0 before the first.</summary>
    public long LastTradeEventSequence { get; private set; }

    /// <summary>Appends a trade event (dropping the oldest beyond <see cref="TradeEventCapacity"/>) and returns it.</summary>
    internal Trade.TradeEvent AddTradeEvent(long tick, Trade.TradeEventKind kind, byte faction, int settlement, string item, int count, int gold, string reason,
        int tile)
    {
        var added = new Trade.TradeEvent(++LastTradeEventSequence, tick, kind, faction, settlement, item, count, gold, reason, tile);
        if (_tradeEvents.Count == TradeEventCapacity)
        {
            _tradeEvents.RemoveAt(0);
        }

        _tradeEvents.Add(added);
        return added;
    }

    /// <summary>
    /// The latest travel events (set out, arrived, interrupted, cancelled, refused; M5 slice C5), oldest first (at most
    /// <see cref="TravelEventCapacity"/>). Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<Travel.TravelEvent> TravelEvents => _travelEvents;

    /// <summary>Sequence of the latest travel event; 0 before the first.</summary>
    public long LastTravelEventSequence { get; private set; }

    /// <summary>Appends a travel event (dropping the oldest beyond <see cref="TravelEventCapacity"/>) and returns it.</summary>
    internal Travel.TravelEvent AddTravelEvent(long tick, Travel.TravelEventKind kind, string reason, int tile, long ticks)
    {
        var added = new Travel.TravelEvent(++LastTravelEventSequence, tick, kind, reason, tile, ticks);
        if (_travelEvents.Count == TravelEventCapacity)
        {
            _travelEvents.RemoveAt(0);
        }

        _travelEvents.Add(added);
        return added;
    }

    /// <summary>
    /// The latest events of the player's campaign (wave 5b-2: mustered, set out, camped, storm, horn, home, report, refused), oldest
    /// first (at most <see cref="CampaignEventCapacity"/>). Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<Raids.CampaignEvent> CampaignEvents => _campaignEvents;

    /// <summary>Sequence of the latest campaign event; 0 before the first.</summary>
    public long LastCampaignEventSequence { get; private set; }

    /// <summary>Appends a campaign event (dropping the oldest beyond <see cref="CampaignEventCapacity"/>) and returns it.</summary>
    internal Raids.CampaignEvent AddCampaignEvent(long tick, Raids.CampaignEventKind kind, int settlement, string reason, int tile, long ticks,
        Raids.CampaignReport? report = null)
    {
        var added = new Raids.CampaignEvent(++LastCampaignEventSequence, tick, kind, settlement, reason, tile, ticks, report);
        if (_campaignEvents.Count == CampaignEventCapacity)
        {
            _campaignEvents.RemoveAt(0);
        }

        _campaignEvents.Add(added);
        return added;
    }

    /// <summary>
    /// Which chests and ruins the hero has opened (K1, <see cref="OpenPointOfInterestCommand"/>; subsystem
    /// <see cref="Simulation.PoisHashName"/>). Opening one also moves its chunk's <see cref="TileChanges.GetChunkVersion"/> on,
    /// so the renderer redraws it as open.
    /// </summary>
    public PoiStates Pois { get; }

    /// <summary>
    /// The hero as chief (wave 5a, frame K-3, format v24): fame, talents, the armory, blueprints, the forge's orders, waiting
    /// captives, the places' wounds and the frame of wave 5b. Hashed at the end of the <see cref="Simulation.PoisHashName"/>
    /// subsystem, only once it differs from its defaults (<see cref="ChiefState.WriteStateIfUsed"/>).
    /// </summary>
    public Heroes.ChiefState Chief { get; } = new();

    /// <summary>Reservations and banned targets of the job board (subsystem <see cref="Simulation.JobsHashName"/>).</summary>
    public ReservationManager Reservations { get; } = new();

    /// <summary>
    /// Days in a row the settlement could not eat its fill (FR-ECO-10, A5); 0 when the last meal was complete. While it
    /// is above 0 residents work at <see cref="EconomyBalanceDef.ShortageSlowdownPermille"/>. Saved and hashed
    /// (subsystem <see cref="Simulation.EconomyHashName"/>).
    /// </summary>
    public int DaysWithoutFood { get; internal set; }

    /// <summary>Day the last hungry resident left during the current shortage; <see cref="NoLeaveDay"/> when none did.</summary>
    public long LastLeaveDay { get; internal set; }

    /// <summary>Value of <see cref="LastLeaveDay"/> before anyone left in a shortage.</summary>
    public const long NoLeaveDay = -1;

    /// <summary>
    /// Gold of the settlement (wave 1b, ECO-012, format v22): kept outside the storages, so it takes no stack, the tax never
    /// goes lost for want of room and a raid cannot carry a stack of it away. Saved and hashed with the food state. Rules:
    /// <see cref="Economy.Treasury"/>.
    /// </summary>
    public int Treasury { get; internal set; }

    /// <summary>
    /// Tick of the last answer of <see cref="Economy.Seasons.IsCold"/> (wave 3): a cache of a pure function of the state at the
    /// tick's first question; not saved, not hashed (-1: ask again).
    /// </summary>
    internal long ColdTick { get; set; } = -1;

    /// <summary>The cached answer of <see cref="Economy.Seasons.IsCold"/> for <see cref="ColdTick"/>.</summary>
    internal bool ColdNow { get; set; }

    /// <summary>Tick of the last answer of <see cref="Economy.ArmyMorale.InDebt"/> (wave 3, step 2 wave 2.4a): a cache like <see cref="ColdTick"/>.</summary>
    internal long DebtTick { get; set; } = -1;

    /// <summary>The cached answer of <see cref="Economy.ArmyMorale.InDebt"/> for <see cref="DebtTick"/>.</summary>
    internal bool DebtNow { get; set; }

    /// <summary>
    /// The hold of every stock limit (<see cref="Content.LaborBalanceDef.StockLimits"/> order; -1 no limit); set by
    /// <see cref="SetStockLimitCommand"/>, the one production knob. Saved and hashed. Rules: <see cref="Economy.StockLimits"/>.
    /// </summary>
    public IReadOnlyList<int> StockHolds => _holds;

    /// <summary>Sets the holds to <paramref name="holds"/> (new game, load).</summary>
    internal void SetHolds(IReadOnlyList<int> holds)
    {
        _holds.Clear();
        _holds.AddRange(holds);
    }

    /// <summary>Sets the hold of stock limit <paramref name="index"/>.</summary>
    internal void SetHold(int index, int hold) => _holds[index] = hold;

    /// <summary>
    /// The latest economy events (food warnings and shortages, tax, the hero's deposits), oldest first (at most
    /// <see cref="EconomyEventCapacity"/>). Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<EconomyEvent> EconomyEvents => _economyEvents;

    /// <summary>Sequence of the latest economy event; 0 before the first.</summary>
    public long LastEconomyEventSequence { get; private set; }

    /// <summary>
    /// Cumulative item flows (gathered, harvested, taxed, given, refunded, eaten, spent, lost) since this simulation object
    /// was created. Presentation only: not part of the state, not saved (zero after a load), not hashed.
    /// </summary>
    public EconomyLedger Ledger { get; }

    /// <summary>
    /// Daily snapshots of <see cref="Ledger"/> for the top bar's trends (inflow minus outflow per day). Presentation only, like
    /// the ledger: not part of the state, not saved (empty after a load), not hashed.
    /// </summary>
    public EconomyTrend Trend { get; }

    /// <summary>
    /// The highest era (<see cref="EraDef"/>) the player's settlement has reached. The era grows with the population but
    /// never falls back (<see cref="Construction.CurrentEra"/>), so the territory never shrinks under existing buildings.
    /// Part of the state: saved and hashed (subsystem <see cref="Simulation.ResidentsHashName"/>).
    /// </summary>
    public DefId ReachedEra { get; internal set; }

    /// <summary>
    /// The latest resident events (arrivals, spawns, evictions, housing), oldest first (at most
    /// <see cref="ResidentEventCapacity"/>), for the game's event panel. Presentation only: not part of the state, not
    /// saved (empty after a load), not hashed.
    /// </summary>
    public IReadOnlyList<ResidentEvent> ResidentEvents => _residentEvents;

    /// <summary>Sequence of the latest resident event; 0 before the first.</summary>
    public long LastResidentEventSequence { get; private set; }

    /// <summary>
    /// The latest processed building orders, oldest first (at most <see cref="BuildingEventCapacity"/>), for the game's
    /// messages. Presentation only: not part of the state, not saved (empty after a load), not hashed.
    /// </summary>
    public IReadOnlyList<BuildingEvent> BuildingEvents => _buildingEvents;

    /// <summary>Sequence of the latest building event; 0 before the first.</summary>
    public long LastBuildingEventSequence { get; private set; }

    /// <summary>
    /// Changes of the tiles against the generated map (FR-WORLD-05): resource stocks, occupancy, flora (stumps, saplings,
    /// grown trees; FR-WORLD-04) and walk counters with trails and roads (FR-WORLD-15).
    /// </summary>
    public TileChanges Tiles { get; }

    /// <summary>
    /// The hero: the entity with the lowest index among those with a <see cref="Hero"/> (the only one in M2), or
    /// <see cref="EntityId.None"/> when there is none (it was destroyed).
    /// </summary>
    public EntityId HeroEntity => Heroes.Count > 0 ? Heroes.Entities[0] : EntityId.None;

    /// <summary>
    /// Path search of the player's side over this map (<see cref="PathfinderFor"/> of <see cref="PathSide.Player"/>):
    /// <see cref="Tiles"/> is the blocking layer (occupied tiles are impassable, except the finished fortifications one
    /// walks on), the cost layer makes trails and roads cheaper and the other side's gates dear. Built on first use
    /// (derived state: never saved or hashed).
    /// </summary>
    public Pathfinder Pathfinder => Walls.PathfinderFor(PathSide.Player);

    /// <summary>
    /// The path search of <paramref name="side"/> (ADR 0014 b, slice C4): two grids over the same raised tiles that differ
    /// only at gates (a side's own gates cost like the ground, the other side's are breach tiles), sharing the
    /// connectivity map and the A* node arrays.
    /// </summary>
    public Pathfinder PathfinderFor(PathSide side) => side switch
    {
        PathSide.Player or PathSide.Ai => Walls.PathfinderFor(side),
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Unknown path side."),
    };

    /// <summary>Appends a faction event (dropping the oldest beyond <see cref="FactionEventCapacity"/>) and returns it.</summary>
    internal FactionEvent AddFactionEvent(long tick, FactionEventKind kind, byte faction, int settlement, string reason, int shift, int total,
        Raids.CompassDirection direction, long atTick, string tier = "")
    {
        var added = new FactionEvent(++LastFactionEventSequence, tick, kind, faction, settlement, reason, shift, total, direction, atTick, tier);
        if (_factionEvents.Count == FactionEventCapacity)
        {
            _factionEvents.RemoveAt(0);
        }

        _factionEvents.Add(added);
        return added;
    }

    /// <summary>
    /// What happened to the chief lately (wave 5a: fame, levels, talents, gear, blueprints; the latest <see cref="LairEventCapacity"/>).
    /// Presentation only: not part of the state, not saved, not hashed.
    /// </summary>
    public IReadOnlyList<Heroes.ChiefEvent> ChiefEvents => _chiefEvents;

    /// <summary>Sequence number of the latest chief event; 0 before the first.</summary>
    public long LastChiefEventSequence { get; private set; }

    /// <summary>Appends a chief event (dropping the oldest beyond <see cref="LairEventCapacity"/>) and returns it.</summary>
    internal Heroes.ChiefEvent AddChiefEvent(long tick, Heroes.ChiefEventKind kind, string name, string reason, int amount)
    {
        var added = new Heroes.ChiefEvent(++LastChiefEventSequence, tick, kind, name, reason, amount);
        if (_chiefEvents.Count == LairEventCapacity)
        {
            _chiefEvents.RemoveAt(0);
        }

        _chiefEvents.Add(added);
        return added;
    }

    /// <summary>Appends a lair event (dropping the oldest beyond <see cref="LairEventCapacity"/>) and returns it.</summary>
    internal Loot.LairEvent AddLairEvent(long tick, Loot.LairEventKind kind, int point, int x, int y, string name, int amount)
    {
        var added = new Loot.LairEvent(++LastLairEventSequence, tick, kind, point, x, y, name, amount);
        if (_lairEvents.Count == LairEventCapacity)
        {
            _lairEvents.RemoveAt(0);
        }

        _lairEvents.Add(added);
        return added;
    }

    /// <summary>Appends a combat event (dropping the oldest beyond <see cref="CombatEventCapacity"/>) and returns it.</summary>
    internal CombatEvent AddCombatEvent(long tick, CombatEventKind kind, EntityId subject, EntityId other, string name, string reason, int x, int y)
    {
        var added = new CombatEvent(++LastCombatEventSequence, tick, kind, subject, other, name, reason, x, y);
        if (_combatEvents.Count == CombatEventCapacity)
        {
            _combatEvents.RemoveAt(0);
        }

        _combatEvents.Add(added);
        return added;
    }

    /// <summary>Appends a building event (dropping the oldest beyond <see cref="BuildingEventCapacity"/>) and returns it.</summary>
    internal BuildingEvent AddBuildingEvent(long tick, string command, BuildResult result, EntityId building, string buildingId, int x, int y,
        IReadOnlyList<ItemAmountDef> lost, int upgraded = 0, int missing = 0)
    {
        var added = new BuildingEvent(++LastBuildingEventSequence, tick, command, result, building, buildingId, x, y, lost, upgraded, missing);
        if (_buildingEvents.Count == BuildingEventCapacity)
        {
            _buildingEvents.RemoveAt(0);
        }

        _buildingEvents.Add(added);
        return added;
    }

    /// <summary>Appends a resident event (dropping the oldest beyond <see cref="ResidentEventCapacity"/>) and returns it.</summary>
    internal ResidentEvent AddResidentEvent(long tick, ResidentEventKind kind, EntityId resident, string name, string profession, EntityId home, int x, int y,
        string formerProfession = "", ProfessionChange change = ProfessionChange.None)
    {
        var added = new ResidentEvent(++LastResidentEventSequence, tick, kind, resident, name, profession, home, x, y, formerProfession, change);
        if (_residentEvents.Count == ResidentEventCapacity)
        {
            _residentEvents.RemoveAt(0);
        }

        _residentEvents.Add(added);
        return added;
    }

    /// <summary>Appends an economy event (dropping the oldest beyond <see cref="EconomyEventCapacity"/>) and returns it.</summary>
    internal EconomyEvent AddEconomyEvent(long tick, EconomyEventKind kind, string item, int amount, int lost, int daysLeft)
    {
        var added = new EconomyEvent(++LastEconomyEventSequence, tick, kind, item, amount, lost, daysLeft);
        if (_economyEvents.Count == EconomyEventCapacity)
        {
            _economyEvents.RemoveAt(0);
        }

        _economyEvents.Add(added);
        return added;
    }

    /// <summary>
    /// The walking spots of the materialized faction settlements by settlement number (slice 1d): derived from their buildings
    /// and checked against them before use, so a loaded game that builds them anew walks the same. Not part of the state:
    /// not saved, not hashed.
    /// </summary>
    internal Dictionary<int, Factions.SettlementSpots> SettlementSpots { get; } = [];

    /// <summary>The outposts' carts out, in the order they left (step 2 wave 2.4б, <see cref="OutpostCarts"/>).</summary>
    public IReadOnlyList<OutpostCart> Carts => CartsList;

    /// <summary>
    /// Step 3a (A1-03, A1-16): the sites that wait before their construction starts — for their materials or for the trees and rocks
    /// under them — in placement order, the queue in which they take the materials (<see cref="Buildings.Blueprints"/>).
    /// </summary>
    public IReadOnlyList<Blueprint> BlueprintQueue => BlueprintList;

    /// <summary>Step 3a (A1-16): the tiles (<c>y * size + x</c>) the clearing orders marked, ascending (<see cref="Buildings.Clearing"/>).</summary>
    public IReadOnlyList<int> ClearOrders => ClearOrderList;

    /// <summary>Step 3a, wave 3а.3 (A1-10): the townsfolk's open requests, in order of opening (<see cref="Economy.CityRequests"/>).</summary>
    public IReadOnlyList<Economy.OpenRequest> OpenRequests => RequestList;

    /// <summary>
    /// Step 3a, wave 3а.6 (UX-09 «Староста»): the steward's course, an index into <see cref="StewardBalanceDef.Courses"/> (0, the default «ровно»,
    /// does nothing). Saved and hashed (<see cref="Economy.StewardRules"/>).
    /// </summary>
    public int StewardCourse { get; internal set; }

    /// <summary>Step 3a, wave 3а.6 (UX-09): the stock limits the player pinned, indices ascending — the steward never sets their hold.</summary>
    public IReadOnlyList<int> PinnedLimits => PinnedLimitList;

    /// <summary>Step 3a, wave 3а.6 (UX-09): the workplaces the player pinned, entity index ascending — nobody but the player changes their crew.</summary>
    public IReadOnlyList<EntityId> PinnedBuildings => PinnedBuildingList;

    /// <summary>True when the player pinned stock limit <paramref name="limit"/>.</summary>
    public bool IsPinned(int limit) => PinnedLimitList.BinarySearch(limit) >= 0;

    /// <summary>True when the player pinned workplace <paramref name="building"/>.</summary>
    public bool IsPinned(EntityId building)
    {
        foreach (EntityId pinned in PinnedBuildingList)
        {
            if (pinned == building)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The steward's deeds since its last line in the chronicle (step 3a, wave 3а.6): residents sent back to the laborers. Presentation only,
    /// like the events: not saved (0 after a load), not hashed.
    /// </summary>
    internal int StewardReleases { get; set; }

    /// <summary>The stock limits whose hold the steward changed since its last line (presentation only, like <see cref="StewardReleases"/>).</summary>
    internal int StewardHoldChanges { get; set; }

    /// <summary>
    /// Writes the food state (days without food, the last leave day), then wave 1b's state: the treasury and the holds (count,
    /// then each), then the outposts' carts (count, then each; step 2 wave 2.4б); step 3a: the blueprints and the clearing orders,
    /// only when there is one (a tag, then each list as count and entries), so a game without them hashes as before; the townsfolk's
    /// requests likewise (wave 3а.3: a tag, the count, each).
    /// </summary>
    internal void WriteEconomyState(StateWriter writer)
    {
        writer.WriteInt32(DaysWithoutFood);
        writer.WriteInt64(LastLeaveDay);
        writer.WriteInt32(Treasury);
        writer.WriteInt32(_holds.Count);
        foreach (int hold in _holds)
        {
            writer.WriteInt32(hold);
        }

        writer.WriteInt32(CartsList.Count);
        foreach (OutpostCart cart in CartsList)
        {
            cart.WriteState(writer);
        }

        if (RequestList.Count > 0)
        {
            writer.WriteString("requests");
            writer.WriteInt32(RequestList.Count);
            foreach (Economy.OpenRequest request in RequestList)
            {
                request.WriteState(writer);
            }
        }

        // Step 3a, wave 3а.6 (UX-09): the steward's course and the pins, only when one differs from a new game's.
        if (StewardCourse != 0 || PinnedLimitList.Count > 0 || PinnedBuildingList.Count > 0)
        {
            writer.WriteString("steward");
            writer.WriteInt32(StewardCourse);
            writer.WriteInt32(PinnedLimitList.Count);
            foreach (int limit in PinnedLimitList)
            {
                writer.WriteInt32(limit);
            }

            writer.WriteInt32(PinnedBuildingList.Count);
            foreach (EntityId building in PinnedBuildingList)
            {
                building.WriteState(writer);
            }
        }

        if (BlueprintList.Count == 0 && ClearOrderList.Count == 0)
        {
            return;
        }

        writer.WriteString("sites");
        writer.WriteInt32(BlueprintList.Count);
        foreach (Blueprint blueprint in BlueprintList)
        {
            blueprint.WriteState(writer);
        }

        writer.WriteInt32(ClearOrderList.Count);
        foreach (int tile in ClearOrderList)
        {
            writer.WriteInt32(tile);
        }
    }

    /// <summary>Writes the residents' settlement state: the reached era, then the resident components.</summary>
    internal void WriteResidentState(StateWriter writer)
    {
        writer.WriteInt32(ReachedEra.Value);
        Residents.WriteState(writer);
        Levy.WriteState(writer, Residents); // step 4, wave 4.5 (A3-22): only once the levy was used
        Wounded.WriteState(writer); // step 4, wave 4.17 (A3-29): only while anybody lies wounded
    }

    /// <summary>
    /// Collects the sight circles of all revealers with a position (ascending entity index) and updates the fog; it
    /// recomputes only when a circle changed.
    /// </summary>
    /// <returns>True when the fog was recomputed.</returns>
    internal bool RefreshFog(FogBalanceDef balance, ComponentStore<Position> positions, int heroSight = 0)
    {
        _sources.Clear();
        ReadOnlySpan<EntityId> owners = Revealers.Entities;
        Span<Revealer> values = Revealers.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!positions.TryGet(owners[i], out Position position))
            {
                continue;
            }

            int radius = Revealer.RadiusOf(balance, values[i].Kind);
            if (values[i].Kind == RevealerKind.Hero && radius > 0)
            {
                radius += Math.Max(0, heroSight); // wave 5a: the chief's sight (talent, gear)
            }
            if (radius > 0)
            {
                _sources.Add(new RevealSource(position.TileX, position.TileY, radius));
            }
        }

        return Fog.Update(CollectionsMarshal.AsSpan(_sources));
    }

    /// <summary>Writes the map identity (size, generator version, map hash); the map content is covered by the hash.</summary>
    internal void WriteMapState(StateWriter writer)
    {
        writer.WriteInt32(Map.Size);
        writer.WriteInt32(Map.Version);
        writer.WriteUInt64(MapHash);
    }
}
