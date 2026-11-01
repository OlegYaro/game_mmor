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
/// <param name="StorageFilters">Storage filter components in ascending entity index order.</param>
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
/// <param name="GarrisonOrders">Garrison order components in ascending entity index order (empty before format v11).</param>
/// <param name="DisabledGather">Items whose gathering is switched off, ascending by definition value (<see cref="GameWorld.DisabledGather"/>; empty before format v13).</param>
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
    IReadOnlyList<ComponentEntry<StorageFilter>> StorageFilters,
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
    IReadOnlyList<ComponentEntry<GarrisonOrder>> GarrisonOrders,
    IReadOnlyList<DefId> DisabledGather);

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
/// the held targets in <see cref="Reservations"/>; storage filters
/// in <see cref="StorageFilters"/> (read-only rules in <see cref="Storages"/>); workshops (orders, input buffers) in
/// <see cref="Workshops"/>, ordered with <see cref="SetWorkshopOrderCommand"/>; the residents assigned to a building (<see cref="AssignWorkerCommand"/>) in <see cref="Crews"/>; a mine's stock is the vein's in the tiles (<see cref="Buildings.Mines"/>). Food and tax: <see cref="DaysWithoutFood"/>,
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

    private readonly List<RevealSource> _sources = [];
    private readonly List<BuildingEvent> _buildingEvents = [];
    private readonly List<ResidentEvent> _residentEvents = [];
    private readonly List<EconomyEvent> _economyEvents = [];
    private readonly List<FactionEvent> _factionEvents = [];
    private readonly List<CombatEvent> _combatEvents = [];
    private readonly List<Trade.TradeEvent> _tradeEvents = [];
    private readonly List<Travel.TravelEvent> _travelEvents = [];

    // The switched-off gathering, ascending by definition value (DisabledGather).
    private readonly List<DefId> _disabledGather = [];

    // Day of the last "nowhere to put" warning per item (presentation, like the events: not saved, not hashed).
    private readonly Dictionary<DefId, long> _refusalWarningDays = [];

    // The outposts whose "full" event was given and not re-armed yet (presentation, like the events: not saved, not hashed).
    private readonly HashSet<EntityId> _fullOutposts = [];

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
        StorageFilters = entities.AddStore<StorageFilter>(Simulation.StorageFilterStoreName);
        Workshops = entities.AddStore<Workshop>(Simulation.WorkshopStoreName);
        Crews = entities.AddStore<WorkCrew>(Simulation.WorkCrewStoreName);
        Combatants = entities.AddStore<Combatant>(Simulation.CombatantStoreName);
        CombatOrders = entities.AddStore<CombatOrder>(Simulation.CombatOrderStoreName);
        PartyMembers = entities.AddStore<PartyMember>(Simulation.PartyMemberStoreName);
        Durabilities = entities.AddStore<Durability>(Simulation.DurabilityStoreName);
        Ladders = entities.AddStore<Ladder>(Simulation.LadderStoreName);
        GarrisonOrders = entities.AddStore<GarrisonOrder>(Simulation.GarrisonOrderStoreName);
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

    /// <summary>Storage filter components (store <see cref="Simulation.StorageFilterStoreName"/>); a storage without one takes everything.</summary>
    public ComponentStore<StorageFilter> StorageFilters { get; }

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

    /// <summary>
    /// Garrison order components (store <see cref="Simulation.GarrisonOrderStoreName"/>, format v11): the wanted soldiers and
    /// the auto recruiting of a barracks or tower (<see cref="SetGarrisonCommand"/>); none means "as many as places, by hand".
    /// </summary>
    public ComponentStore<GarrisonOrder> GarrisonOrders { get; }

    /// <summary>The factions' table (M4, subsystem <see cref="Simulation.FactionsHashName"/>): relations, faction settlements, parties.</summary>
    public FactionTable Factions { get; } = new();

    /// <summary>The fight's own state (M4, subsystem <see cref="Simulation.CombatHashName"/>): the alarm and the projectiles in flight.</summary>
    public CombatState Combat { get; } = new();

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
    /// Which chests and ruins the hero has opened (K1, <see cref="OpenPointOfInterestCommand"/>; subsystem
    /// <see cref="Simulation.PoisHashName"/>). Opening one also moves its chunk's <see cref="TileChanges.GetChunkVersion"/> on,
    /// so the renderer redraws it as open.
    /// </summary>
    public PoiStates Pois { get; }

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
    /// The items whose gathering the player switched off (24.10.2026, P-77, <see cref="SetGatherEnabledCommand"/>), ascending
    /// by definition value; empty in a new game. Saved (format v13) and hashed with the food state (subsystem
    /// <see cref="Simulation.EconomyHashName"/>). Rules: <see cref="Economy.GatherToggles"/>.
    /// </summary>
    public IReadOnlyList<DefId> DisabledGather => _disabledGather;

    /// <summary>True when the gathering of <paramref name="item"/> is switched off.</summary>
    internal bool IsGatherDisabled(DefId item) => _disabledGather.BinarySearch(item, DefIdOrder.Instance) >= 0;

    /// <summary>Switches the gathering of <paramref name="item"/> off (<paramref name="disabled"/>) or on, keeping the order.</summary>
    internal void SetGatherDisabled(DefId item, bool disabled)
    {
        int index = _disabledGather.BinarySearch(item, DefIdOrder.Instance);
        if (disabled && index < 0)
        {
            _disabledGather.Insert(~index, item);
        }
        else if (!disabled && index >= 0)
        {
            _disabledGather.RemoveAt(index);
        }
    }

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
        Raids.CompassDirection direction, long atTick)
    {
        var added = new FactionEvent(++LastFactionEventSequence, tick, kind, faction, settlement, reason, shift, total, direction, atTick);
        if (_factionEvents.Count == FactionEventCapacity)
        {
            _factionEvents.RemoveAt(0);
        }

        _factionEvents.Add(added);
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
    internal ResidentEvent AddResidentEvent(long tick, ResidentEventKind kind, EntityId resident, string name, string profession, EntityId home, int x, int y)
    {
        var added = new ResidentEvent(++LastResidentEventSequence, tick, kind, resident, name, profession, home, x, y);
        if (_residentEvents.Count == ResidentEventCapacity)
        {
            _residentEvents.RemoveAt(0);
        }

        _residentEvents.Add(added);
        return added;
    }

    /// <summary>Appends an economy event (dropping the oldest beyond <see cref="EconomyEventCapacity"/>) and returns it.</summary>
    internal EconomyEvent AddEconomyEvent(long tick, EconomyEventKind kind, string item, int amount, int lost, int daysLeft, EntityId building = default)
    {
        var added = new EconomyEvent(++LastEconomyEventSequence, tick, kind, item, amount, lost, daysLeft, building);
        if (_economyEvents.Count == EconomyEventCapacity)
        {
            _economyEvents.RemoveAt(0);
        }

        _economyEvents.Add(added);
        return added;
    }

    /// <summary>
    /// True (and remembered) when no "nowhere to put" warning for <paramref name="item"/> was given on
    /// <paramref name="day"/> yet; false when one was. Presentation only, like the events: a loaded game starts afresh.
    /// </summary>
    internal bool TryMarkRefusalWarning(DefId item, long day)
    {
        if (_refusalWarningDays.TryGetValue(item, out long last) && last == day)
        {
            return false;
        }

        _refusalWarningDays[item] = day;
        return true;
    }

    /// <summary>True when a "nowhere to put" warning for <paramref name="item"/> was given on <paramref name="day"/>.</summary>
    internal bool WasRefusalWarned(DefId item, long day) => _refusalWarningDays.TryGetValue(item, out long last) && last == day;

    /// <summary>
    /// Remembers whether the "outpost full" event of <paramref name="outpost"/> is armed: true (and remembered) when
    /// <paramref name="full"/> and no event was given since it was last emptied; an empty outpost arms it again.
    /// Presentation only, like the events: a loaded game starts afresh (a full outpost reports once more after a load).
    /// </summary>
    internal bool TryMarkOutpostFull(EntityId outpost, bool full, bool emptied)
    {
        if (full)
        {
            return _fullOutposts.Add(outpost);
        }

        if (emptied)
        {
            _fullOutposts.Remove(outpost);
        }

        return false;
    }

    /// <summary>True while the "outpost full" event of <paramref name="outpost"/> was given and the outpost has not been emptied since.</summary>
    public bool IsOutpostReportedFull(EntityId outpost) => _fullOutposts.Contains(outpost);

    /// <summary>
    /// The walking spots of the materialized faction settlements by settlement number (slice 1d): derived from their buildings
    /// and checked against them before use, so a loaded game that builds them anew walks the same. Not part of the state:
    /// not saved, not hashed.
    /// </summary>
    internal Dictionary<int, Factions.SettlementSpots> SettlementSpots { get; } = [];

    /// <summary>Writes the food state (days without food, the last leave day), then the switched-off gathering (count, then each item's definition value).</summary>
    internal void WriteEconomyState(StateWriter writer)
    {
        writer.WriteInt32(DaysWithoutFood);
        writer.WriteInt64(LastLeaveDay);
        writer.WriteInt32(_disabledGather.Count);
        foreach (DefId item in _disabledGather)
        {
            writer.WriteInt32(item.Value);
        }
    }

    // Orders definition ids by value (the gathering toggles' list).
    private sealed class DefIdOrder : IComparer<DefId>
    {
        public static readonly DefIdOrder Instance = new();

        public int Compare(DefId x, DefId y) => x.Value.CompareTo(y.Value);
    }

    /// <summary>Writes the residents' settlement state: the reached era, then the resident components.</summary>
    internal void WriteResidentState(StateWriter writer)
    {
        writer.WriteInt32(ReachedEra.Value);
        Residents.WriteState(writer);
    }

    /// <summary>
    /// Collects the sight circles of all revealers with a position (ascending entity index) for the current time of
    /// day and updates the fog; it recomputes only when a circle changed.
    /// </summary>
    /// <returns>True when the fog was recomputed.</returns>
    internal bool RefreshFog(FogBalanceDef balance, ComponentStore<Position> positions, bool night)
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

            int radius = Revealer.RadiusOf(balance, values[i].Kind, night);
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
