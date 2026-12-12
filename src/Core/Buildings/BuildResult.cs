using Core.Content;
using Core.Entities;

namespace Core.Buildings;

/// <summary>
/// Outcome of a placement check (<see cref="Construction.CheckPlacement"/>) or a building order. <see cref="Ok"/> means
/// accepted; every other value but <see cref="None"/> is a reason for a refusal. Not saved; names for the console and the
/// game are <see cref="Construction.NameOf(BuildResult)"/>. Append only.
/// </summary>
public enum BuildResult : byte
{
    /// <summary>No result.</summary>
    None = 0,

    /// <summary>Accepted (the placement is valid).</summary>
    Ok = 1,

    /// <summary>The simulation has no world.</summary>
    NoWorld = 2,

    /// <summary>The building id is not a building type.</summary>
    UnknownBuilding = 3,

    /// <summary>The rotation is not 0..3, or not 0 for a type that cannot be rotated.</summary>
    InvalidRotation = 4,

    /// <summary>A footprint tile is outside the map.</summary>
    OutOfMap = 5,

    /// <summary>A footprint tile is still unknown in the fog of war.</summary>
    NotExplored = 6,

    /// <summary>A footprint tile is water or a river.</summary>
    Water = 7,

    /// <summary>The footprint tiles are not all of the same height.</summary>
    NotFlat = 8,

    /// <summary>A footprint tile holds a resource node (a tree, a rock, a bush, a vein): gather it first.</summary>
    ResourceInTheWay = 9,

    /// <summary>A footprint tile is occupied by another building.</summary>
    Occupied = 10,

    /// <summary>A unit (the hero) stands on, or is stepping onto, a footprint tile.</summary>
    UnitInTheWay = 11,

    /// <summary>The settlement has no center (campfire) yet; only a center can be placed.</summary>
    NoCenter = 12,

    /// <summary>The settlement already has a center; there is exactly one.</summary>
    CenterExists = 13,

    /// <summary>A footprint tile is outside the settlement territory.</summary>
    OutsideTerritory = 14,

    /// <summary>A requirement of the level (era, specialist) is not met.</summary>
    RequirementNotMet = 15,

    /// <summary>The hero's backpack and the available storages do not hold the level's cost.</summary>
    NotEnoughMaterials = 16,

    /// <summary>The entity is not a building.</summary>
    NotABuilding = 17,

    /// <summary>The building is under construction, being upgraded or being moved.</summary>
    Busy = 18,

    /// <summary>The building is already at its last level.</summary>
    MaxLevel = 19,

    /// <summary>Cancel: the building is active, there is nothing to cancel.</summary>
    NothingToCancel = 20,

    /// <summary>Demolish: the settlement center cannot be demolished (E4).</summary>
    CenterNotRemovable = 21,

    /// <summary>Demolish: the last built storage of the settlement cannot be demolished (E4).</summary>
    LastStorage = 22,

    /// <summary>Cancel: the center under construction already has other buildings around it.</summary>
    CenterInUse = 23,

    /// <summary>
    /// Move of the center: another building would end up outside the territory around the new place. Also an outpost's
    /// demolition, cancel or move while a building stands on its territory only (P-58).
    /// </summary>
    BuildingsOutsideTerritory = 24,

    /// <summary>Move: the target is the building's current place and rotation.</summary>
    SamePlace = 25,

    /// <summary>A mine needs at least one tile of its footprint on a vein tile that still has stock (<see cref="Mines"/>).</summary>
    NoVein = 26,

    /// <summary>Assign a worker: residents are not assigned to this building (it has no field, mine or workshop work, or nobody's profession does it).</summary>
    NotAWorkplace = 27,

    /// <summary>Assign a worker: every work slot of the building already has an assigned resident.</summary>
    SlotsFull = 28,

    /// <summary>
    /// Assign a worker: no resident is free for it (every one is assigned elsewhere, leaving or a specialist; or, for a recipe
    /// that needs a specialist, no such specialist is free).
    /// </summary>
    NoFreeResident = 29,

    /// <summary>Unassign a worker: nobody is assigned to the building.</summary>
    NoAssignedWorker = 30,

    /// <summary>
    /// The player cannot place this building type (<see cref="Content.BuildingDef.PlayerBuildable"/> is false: a faction
    /// camp building, or an M4 building whose slice is not in this build yet).
    /// </summary>
    NotBuildable = 31,

    /// <summary>Wall stairs must stand next to a wall or a tower of the settlement (slice C4).</summary>
    NotNextToWall = 32,

    /// <summary>A gate must continue a wall: a wall or a tower at one of its ends, along its length (slice C4).</summary>
    NotInWallLine = 33,

    /// <summary>
    /// The building would stand on the site of a faction settlement, or the building belongs to one: the player builds,
    /// works and orders only in its own settlement (slice C6).
    /// </summary>
    ForeignTerritory = 34,

    /// <summary>
    /// Retired on 24.10.2026 (P-75): an outpost had a farthest distance from the settlement center (P-58); it now stands
    /// at any distance, so this is never returned. The value and its name stay (append only).
    /// </summary>
    TooFarFromCenter = 35,

    /// <summary>An outpost: its middle tile lies on another outpost's territory (P-58).</summary>
    InsideOutpost = 36,

    /// <summary>A footprint tile holds a sapling or a young tree (P-70): it cannot be gathered, wait until it is a tree.</summary>
    SaplingInTheWay = 37,

    /// <summary>
    /// A swordsman (guard) is recruited out of an ordinary resident only with a sword for it in a storage
    /// (<see cref="Content.SoldierRulesDef.Recruits"/>, 24.10.2026, P-64), and there is none.
    /// </summary>
    NoWeapon = 38,

    /// <summary>
    /// Retired on 25.10.2026 (owner's decision: soldiers are never disbanded): guards could not be disbanded during the alarm
    /// or right after a raid (P-66); there is no disbanding any more (<see cref="NoDisband"/>), so this is never returned.
    /// The value and its name stay (append only).
    /// </summary>
    DisbandForbidden = 39,

    /// <summary>
    /// Retired on 25.10.2026: a promotion to an archer needed a skilled guard (P-65); archers are now recruited with a bow
    /// (<see cref="Sim.RecruitSoldierCommand"/>), so this is never returned. The value and its name stay (append only).
    /// </summary>
    NotSkilled = 40,

    /// <summary>
    /// Retired on 25.10.2026: a promotion to an archer needed a barracks II (P-65); never returned now. The value and its
    /// name stay (append only).
    /// </summary>
    LevelTooLow = 41,

    /// <summary>"+" on a tower: no free archer and no archer in a barracks to take up there (25.10.2026).</summary>
    NoArcher = 42,

    /// <summary>An archer is recruited out of an ordinary resident only with a bow for it in a storage (25.10.2026), and there is none.</summary>
    NoBow = 43,

    /// <summary>
    /// <see cref="Sim.RecruitSoldierCommand"/>: the chosen resident cannot be recruited (it is gone, arriving or leaving, a
    /// specialist, a soldier of another profession, or already in a garrison; 25.10.2026).
    /// </summary>
    NotRecruitable = 44,

    /// <summary>
    /// A soldier is never disbanded (25.10.2026, owner's decision): "−" on a garrison, a lower garrison target than its crew
    /// and another profession for a soldier are refused.
    /// </summary>
    NoDisband = 45,

    /// <summary>
    /// <see cref="Sim.UpgradeWallLineCommand"/>: the chosen building is not a wall segment (a tower, a gate, stairs or any
    /// other building is upgraded on its own).
    /// </summary>
    NotAWall = 46,
    /// <summary>
    /// A post (an outpost, a tower) takes soldiers out of a barracks only (27.10.2026, «казарма держит место»): no free
    /// soldier of the garrison's profession and none in a barracks. A tower's refusal is <see cref="NoArcher"/>.
    /// </summary>
    NoSoldier = 47,

    /// <summary>
    /// "+" at a workplace (wave 1b, CTRL-002, SIM-010): there is no free laborer. "+" never takes another trade's resident by
    /// itself; the player picks one (<see cref="Sim.AssignResidentCommand"/>), or raises a want so a newcomer joins.
    /// </summary>
    NoFreeLaborer = 48,

    /// <summary>
    /// A wall, gate or tower placed here would close the settlement's center off from the land outside the territory
    /// (wave 1b, SIM-017): the residents could not walk out to the forests and fields. Leave a gap or put a gate in the line.
    /// </summary>
    SealsCenter = 49,

    /// <summary>
    /// A barracks recruits nobody while the alarm is on (wave 2, BUG-2): a new recruit would walk out of the shelter into the
    /// fight unarmed and untrained. Recruit after the alarm; a post still takes soldiers that have their weapon.
    /// </summary>
    RecruitInAlarm = 50,

    /// <summary>
    /// The settlement has as many buildings of this type as its era allows (wave 3, MOT-003; <see cref="Content.BuildingDef.EraLimits"/>):
    /// the next era raises the limit.
    /// </summary>
    EraLimit = 51,

    /// <summary>
    /// <see cref="Sim.RecruitSoldierCommand"/> of an ordinary resident into a post (wave 4, SIM-009: «в гарнизон поста можно
    /// нанять из казармы по выбору»): the recruit is hired through a barracks, which keeps its place, and no barracks has one free.
    /// </summary>
    NoBarracksPlace = 52,

    /// <summary>
    /// Step 3a (A1-03): the placement would be a blueprint waiting for its materials, and as many blueprints wait already as the data
    /// allows (<see cref="Content.ConstructionBalanceDef.BlueprintLimit"/>). Build one of them first, or cancel one.
    /// </summary>
    BlueprintLimit = 53,

    /// <summary>
    /// Step 3a (A1-16): <see cref="Sim.ClearAreaCommand"/> found no tree, rock or bush to mark in the area (inside the territory, explored,
    /// not under a building), or the clearing orders are full (<see cref="Content.ConstructionBalanceDef.ClearOrderLimit"/>).
    /// </summary>
    NothingToClear = 54,

    /// <summary>
    /// Step 3a (A1-18): a building may not stand on a road the player built (<see cref="BuiltRoads"/>); only a gate does. A wall line
    /// dragged over a road puts a gate there; take the road away to build anything else.
    /// </summary>
    OnRoad = 55,

    /// <summary>
    /// Step 3a (A1-18): <see cref="Sim.BuildRoadCommand"/> found every tile of the line already as good a road as the one ordered (or, to
    /// take roads away, no built road on it).
    /// </summary>
    RoadExists = 56,

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): <see cref="Sim.PlaceRingCommand"/> outlines a ring with a side shorter than <see cref="Rings.MinSide"/>
    /// (nothing inside it) or longer than <see cref="Content.ConstructionBalanceDef.RingMaxSide"/>.
    /// </summary>
    RingSize = 57,

    /// <summary>
    /// Step 4, wave 4.5 (A3-22): <see cref="Sim.RecruitSoldierCommand"/> without a resident takes a recruit of the levy
    /// (<see cref="Army.LevyRules"/>), and the levy's pool is empty (or the data has no levy). Wait for Monday's recruits, or hire a resident.
    /// </summary>
    NoLevy = 58,
}

/// <summary>
/// Result of <see cref="Construction.CheckPlacement"/> and <see cref="Construction.CheckOrder"/>: the reason and, for tile reasons, the
/// first offending tile; for an accepted order also what the site waits for (step 3a).
/// </summary>
/// <param name="Reason"><see cref="BuildResult.Ok"/> or why the placement is refused.</param>
/// <param name="TileX">Column of the first offending tile; -1 when the reason is not about a tile.</param>
/// <param name="TileY">Row of the first offending tile; -1 when the reason is not about a tile.</param>
public readonly record struct PlacementResult(BuildResult Reason, int TileX, int TileY)
{
    /// <summary>A valid placement.</summary>
    public static PlacementResult Valid { get; } = new(BuildResult.Ok, -1, -1);

    /// <summary>True when the placement is valid.</summary>
    public bool IsOk => Reason == BuildResult.Ok;

    /// <summary>
    /// Step 3a (A1-16): trees, rocks and bushes under the footprint that the residents clear before the construction starts
    /// (<see cref="Construction.CheckOrder"/> only; 0 otherwise).
    /// </summary>
    public int Clearing { get; init; }

    /// <summary>
    /// Step 3a (A1-03): the materials are not there; the site becomes a blueprint that takes them as they come
    /// (<see cref="Construction.CheckOrder"/> only; false otherwise).
    /// </summary>
    public bool Waits { get; init; }

    /// <summary>
    /// Step 3a (A1-26): thousandths off the level-1 cost the placement earns (a house in the posad,
    /// <see cref="Construction.PosadDiscountAt"/>); 0 otherwise and for a move.
    /// </summary>
    public int Discount { get; init; }

    /// <summary>True for a valid placement whose construction starts at once (nothing to clear, the materials paid).</summary>
    public bool IsReady => IsOk && Clearing == 0 && !Waits;

    /// <summary>A refusal that is not about a tile.</summary>
    public static PlacementResult Refuse(BuildResult reason) => new(reason, -1, -1);
}

/// <summary>
/// One processed building order, for the game's messages (accepted or refused, with the reason). Presentation only:
/// not part of the state, not saved, not hashed (like the log); <see cref="Sim.GameWorld.BuildingEvents"/> keeps the
/// latest ones.
/// </summary>
/// <param name="Sequence">Running number (1, 2, ...) since the simulation object was created; the game remembers the last one it showed.</param>
/// <param name="Tick">Tick the order ran in.</param>
/// <param name="Command">Command kind, e.g. <c>place_building</c>.</param>
/// <param name="Result">Outcome.</param>
/// <param name="Building">The building concerned (the new one for an accepted placement); <see cref="EntityId.None"/> when there is none.</param>
/// <param name="BuildingId">Building type id; empty when unknown.</param>
/// <param name="X">Tile column of the order (placement or move target); -1 when the order has none.</param>
/// <param name="Y">Tile row of the order; -1 when the order has none.</param>
/// <param name="Lost">Items that found no room after a demolition or cancel (storages and backpack full); empty otherwise.</param>
/// <param name="Upgraded">
/// <see cref="Sim.UpgradeWallLineCommand"/>: segments of the line that started their upgrade; <see cref="Sim.ClearAreaCommand"/>
/// (step 3a): the tiles it marked or unmarked; 0 for the other orders.
/// </param>
/// <param name="Missing">
/// <see cref="Sim.UpgradeWallLineCommand"/>: segments of the line left at their level because the materials ran out; 0 for
/// the other orders.
/// </param>
public sealed record BuildingEvent(
    long Sequence,
    long Tick,
    string Command,
    BuildResult Result,
    EntityId Building,
    string BuildingId,
    int X,
    int Y,
    IReadOnlyList<ItemAmountDef> Lost,
    int Upgraded = 0,
    int Missing = 0);
