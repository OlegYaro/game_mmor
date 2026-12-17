using Core.Content;
using Core.Entities;
using Core.Fog;
using Core.Heroes;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// Read-only building rules shared by the Core commands and the game's previews (FR-BUILD-01, 02, 06, 09, 12, 13,
/// ADR 0012): the placement check, the territory and the era, materials, refunds and construction progress.
/// </summary>
/// <remarks>
/// <para>Renderer notes: buildings are the <see cref="GameWorld.Buildings"/> store (state, level, position, rotation);
/// <see cref="ProgressPermille"/> picks the stage frame (below 250, 500, 800 ‰: s0, s1, s2; from 800 ‰ the finished
/// frame). A storage's stock is its <see cref="Inventory"/> in <see cref="GameWorld.Inventories"/>. Orders are
/// <see cref="PlaceBuildingCommand"/>, <see cref="CancelBuildingCommand"/>, <see cref="UpgradeBuildingCommand"/>,
/// <see cref="MoveBuildingCommand"/> and <see cref="DemolishBuildingCommand"/>; their outcomes, refusals included,
/// appear in <see cref="GameWorld.BuildingEvents"/>.</para>
/// <para>Materials (A2): a cost is taken at once from the hero's backpack first, then from the available storages in
/// ascending entity order. Refunds go to the available storages first, then to the backpack; what still does not fit
/// is lost and reported (E6). A storage is available only while <see cref="BuildingState.Active"/>.</para>
/// </remarks>
public static class Construction
{
    /// <summary>Building category of the settlement center (the campfire).</summary>
    public const string CenterCategory = "settlement_center";

    /// <summary>Building category of storages.</summary>
    public const string StorageCategory = "storage";

    /// <summary>Largest rotation (quarter turns).</summary>
    public const int MaxRotation = 3;

    /// <summary>Requirement kind: the settlement's era must be at least the given one.</summary>
    public const string EraRequirement = "era";

    private static readonly string[] _resultNames =
    [
        "none", "ok", "no_world", "unknown_building", "invalid_rotation", "out_of_map", "not_explored", "water", "not_flat",
        "resource_in_the_way", "occupied", "unit_in_the_way", "no_center", "center_exists", "outside_territory",
        "requirement_not_met", "not_enough_materials", "not_a_building", "busy", "max_level", "nothing_to_cancel",
        "center_not_removable", "last_storage", "center_in_use", "buildings_outside_territory", "same_place", "no_vein",
        "not_a_workplace", "slots_full", "no_free_resident", "no_assigned_worker", "not_buildable", "not_next_to_wall",
        "not_in_wall_line", "foreign_territory", "too_far_from_center", "inside_outpost", "sapling_in_the_way", "no_weapon",
        "disband_forbidden", "not_skilled", "level_too_low", "no_archer", "no_bow", "not_recruitable", "no_disband",
        "not_a_wall", "no_soldier", "no_free_laborer", "seals_center", "recruit_in_alarm", "era_limit", "no_barracks_place", "blueprint_limit",
        "nothing_to_clear", "on_road", "road_exists", "ring_size", "no_levy",
    ];

    private static readonly string[] _stateNames = ["constructing", "active", "upgrading", "moving"];

    /// <summary>Stable snake_case name of a result (console, logs, game messages).</summary>
    public static string NameOf(BuildResult result) =>
        (int)result < _resultNames.Length ? _resultNames[(int)result] : throw new ArgumentOutOfRangeException(nameof(result), result, "Unknown result.");

    /// <summary>Stable snake_case name of a state; also its save name.</summary>
    public static string NameOf(BuildingState state) =>
        (int)state < _stateNames.Length ? _stateNames[(int)state] : throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown state.");

    /// <summary>All state names, indexed by <see cref="BuildingState"/> value.</summary>
    public static IReadOnlyList<string> StateNames => _stateNames;

    /// <summary>Footprint size in tiles for <paramref name="rotation"/>: odd quarter turns swap width and height (E7: the same for every level).</summary>
    public static (int Width, int Height) FootprintOf(BuildingDef def, int rotation)
    {
        ArgumentNullException.ThrowIfNull(def);
        return (rotation & 1) == 0 ? (def.Footprint.Width, def.Footprint.Height) : (def.Footprint.Height, def.Footprint.Width);
    }

    /// <summary>True for the settlement center type.</summary>
    public static bool IsCenter(BuildingDef def) => string.Equals(def?.Category, CenterCategory, StringComparison.Ordinal);

    /// <summary>
    /// True for a storage type: the storage category, or a building of another category whose levels store items (an
    /// outpost's own stock, P-58). Residents deliver to it and take from it like from a storage.
    /// </summary>
    public static bool IsStorage(BuildingDef def) =>
        string.Equals(def?.Category, StorageCategory, StringComparison.Ordinal) || (def is { Levels.Count: > 0 } && def.Levels[0].Storage > 0);

    /// <summary>The type of <paramref name="building"/>.</summary>
    public static BuildingDef DefOf(ContentCatalog content, Building building)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Get<BuildingDef>(building.Def);
    }

    /// <summary>The data of the building's current <see cref="Building.Level"/>.</summary>
    public static BuildingLevelDef LevelOf(ContentCatalog content, Building building) => DefOf(content, building).Levels[building.Level - 1];

    /// <summary>
    /// Ticks the current construction, upgrade or move takes in total (the level's build or move ticks); 0 when active.
    /// </summary>
    public static int TotalTicks(ContentCatalog content, Building building) => building.State switch
    {
        BuildingState.Constructing or BuildingState.Upgrading => LevelOf(content, building).BuildTicks,
        BuildingState.Moving => LevelOf(content, building).MoveTicks,
        _ => 0,
    };

    /// <summary>
    /// Progress of the current construction, upgrade or move in permille, <c>(total − left) × 1000 / total</c>
    /// rounded down; 1000 when active. The game picks the stage frame from it.
    /// </summary>
    public static int ProgressPermille(ContentCatalog content, Building building)
    {
        int total = TotalTicks(content, building);
        return total == 0 ? 1000 : (int)((long)(total - building.TicksLeft) * 1000 / total);
    }

    /// <summary>
    /// Number of residents of the player's settlement: every living resident, newcomers still walking in included. The
    /// era (and with it the territory radius) follows it upwards (<see cref="CurrentEra"/>). Step 4, wave 4.5 (A3-22): the servicemen of the
    /// levy are no residents (<see cref="Army.LevyState"/>): they count neither here nor, through here, in the limit, the era and the arrivals.
    /// </summary>
    public static int SettlementPopulation(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        return world.Levy.Servicemen.Count == 0 ? world.Residents.Count : world.Residents.Count - world.Levy.CountLiving(world.Residents);
    }

    /// <summary>
    /// The era for <paramref name="population"/> residents: the era whose population range holds it. Below the first
    /// era's minimum (no residents yet) it is the first era.
    /// </summary>
    public static EraDef EraFor(ContentCatalog content, int population)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlyList<EraDef> eras = content.Eras;
        foreach (EraDef era in eras)
        {
            if (population >= era.MinPopulation && (era.MaxPopulation is not { } max || population <= max))
            {
                return era;
            }
        }

        return eras[0];
    }

    /// <summary>
    /// Most residents the settlement may grow to now (wave 5a, К9, SIM-015: the era is a gate): the resident limit of the data
    /// (<see cref="EconomyBalanceDef.MaxResidents"/>), and below it the current era's <see cref="EraDef.PopulationCap"/>. Wanderers
    /// and captives stop there; the center of the next era lifts it.
    /// </summary>
    public static int PopulationLimit(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int limit = sim.Content.Economy.MaxResidents;
        return CurrentEra(sim).PopulationCap is { } cap ? Math.Min(limit, cap) : limit;
    }

    /// <summary>
    /// The era of the player's settlement (FR-TECH-03, GDD §6 "gate = population + key building"): the era of the current
    /// <see cref="SettlementPopulation"/> capped by the era the center opens (<see cref="CenterEra"/>), but never below
    /// the highest era reached before (<see cref="GameWorld.ReachedEra"/>). A settlement that loses residents keeps its
    /// era and territory, so no building ends up outside the territory.
    /// </summary>
    public static EraDef CurrentEra(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EraDef byPopulation = EraFor(sim.Content, SettlementPopulation(sim));
        if (sim.World is not { } world)
        {
            return byPopulation;
        }

        EraDef byCenter = CenterEra(sim);
        EraDef gate = byCenter.Order < byPopulation.Order ? byCenter : byPopulation;
        EraDef reached = sim.Content.Get<EraDef>(world.ReachedEra);
        return reached.Order > gate.Order ? reached : gate;
    }

    /// <summary>
    /// The highest era the settlement center lets the settlement reach: the <see cref="BuildingLevelDef.Era"/> of its
    /// finished level (the previous level while upgrading). The first era without a center, while the center is under
    /// construction, or when a center level names no era.
    /// </summary>
    public static EraDef CenterEra(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EraDef first = sim.Content.Eras[0];
        EntityId center = FindCenter(sim);
        if (center == EntityId.None)
        {
            return first;
        }

        Building building = sim.World!.Buildings.Get(center);
        int finished = building.State switch
        {
            BuildingState.Constructing => 0,
            BuildingState.Upgrading => building.Level - 1,
            _ => building.Level,
        };
        return finished > 0 && DefOf(sim.Content, building).Levels[finished - 1].Era is { } id && sim.Content.TryGet(id, out EraDef era) ? era : first;
    }

    /// <summary>
    /// The center that a new center of type <paramref name="def"/> would replace (<see cref="BuildingDef.Replaces"/>): the
    /// settlement's finished center when it is of the replaced type, otherwise <see cref="EntityId.None"/>.
    /// </summary>
    public static EntityId ReplacedCenter(Simulation sim, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        EntityId center = FindCenter(sim);
        if (def.Replaces is not { } replaced || center == EntityId.None)
        {
            return EntityId.None;
        }

        Building building = sim.World!.Buildings.Get(center);
        return building.State == BuildingState.Active && string.Equals(DefOf(sim.Content, building).Id, replaced, StringComparison.Ordinal)
            ? center
            : EntityId.None;
    }

    /// <summary>The player's settlement center (any state), or <see cref="EntityId.None"/> when there is none.</summary>
    public static EntityId FindCenter(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return EntityId.None;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && IsCenter(DefOf(sim.Content, buildings[i])))
            {
                return owners[i];
            }
        }

        return EntityId.None;
    }

    /// <summary>
    /// The tile in the middle of the settlement center's footprint (the campfire, later the town hall), or null without
    /// a center. While the center moves it stays at the current place. Used to mark the settlement on the map.
    /// </summary>
    public static (int X, int Y)? CenterTile(Simulation sim)
    {
        EntityId center = FindCenter(sim);
        if (center == EntityId.None)
        {
            return null;
        }

        Building building = sim.World!.Buildings.Get(center);
        (int width, int height) = FootprintOf(DefOf(sim.Content, building), building.Rotation);
        return (building.X + (width / 2), building.Y + (height / 2));
    }

    /// <summary>
    /// Step 3a (A1-19): the player's finished building of type <paramref name="buildingId"/> (built, not moving) whose footprint's middle
    /// tile is nearest to <see cref="CenterTile"/> (squared distance; ties: the lower entity index), with that middle tile; null without a
    /// center or such a building. The well the army musters by, the market the caravan stands at.
    /// </summary>
    public static (EntityId Building, int X, int Y)? NearestFinished(Simulation sim, string buildingId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (CenterTile(sim) is not { } center || !sim.Content.TryGetId(buildingId, out DefId type))
        {
            return null;
        }

        (EntityId Building, int X, int Y)? best = null;
        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> owners = sim.World!.Buildings.Entities;
        Span<Building> buildings = sim.World.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Def != type || b.Settlement != Building.PlayerSettlement || b.State is not (BuildingState.Active or BuildingState.Upgrading))
            {
                continue;
            }

            (int width, int height) = FootprintOf(DefOf(sim.Content, b), b.Rotation);
            int mx = b.X + ((width - 1) / 2);
            int my = b.Y + ((height - 1) / 2);
            long distance = ((long)(mx - center.X) * (mx - center.X)) + ((long)(my - center.Y) * (my - center.Y));
            if (distance < bestDistance || (distance == bestDistance && best is { } held && owners[i].Index < held.Building.Index))
            {
                best = (owners[i], mx, my);
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// The territory around the center's current place, or null without a center. While the center is moving the
    /// territory stays here until the move ends; placements then must also fit the territory at the new place
    /// (<see cref="IsInTerritory"/>).
    /// </summary>
    public static Territory? GetTerritory(Simulation sim)
    {
        EntityId center = FindCenter(sim);
        if (center == EntityId.None)
        {
            return null;
        }

        Building building = sim.World!.Buildings.Get(center);
        return TerritoryAt(sim, building.Def, building.X, building.Y, building.Rotation);
    }

    /// <summary>The territory around the center's target place while the center is being moved; null otherwise.</summary>
    public static Territory? CenterTargetTerritory(Simulation sim)
    {
        EntityId center = FindCenter(sim);
        if (center == EntityId.None)
        {
            return null;
        }

        Building building = sim.World!.Buildings.Get(center);
        return building.State == BuildingState.Moving ? TerritoryAt(sim, building.Def, building.TargetX, building.TargetY, building.TargetRotation) : null;
    }

    /// <summary>
    /// True when every tile of the <paramref name="width"/> × <paramref name="height"/> area at (<paramref name="x"/>,
    /// <paramref name="y"/>) is inside the territory: the center's (while the center is moving, inside both the current and
    /// the new one) or the disc of one of the player's outposts (<see cref="Outposts"/>, P-58), built or under construction.
    /// False without a center.
    /// </summary>
    public static bool IsInTerritory(Simulation sim, int x, int y, int width, int height)
    {
        EntityId center = FindCenter(sim);
        if (center == EntityId.None)
        {
            return false;
        }

        Building building = sim.World!.Buildings.Get(center);
        Territory now = TerritoryAt(sim, building.Def, building.X, building.Y, building.Rotation);
        Territory? target = CenterTargetTerritory(sim);
        if (now.ContainsArea(x, y, width, height) && (target is not { } t || t.ContainsArea(x, y, width, height)))
        {
            return true;
        }

        // Step 4, wave 4.13 (A3-21): the land of a taken camp is the player's too.
        return (Outposts.HasAny(sim.Content, sim.World) && Outposts.Covered(now, target, Outposts.Zones(sim), x, y, width, height))
            || Raids.TakeRules.Covers(sim, x, y, width, height);
    }

    /// <summary>
    /// True when tile (<paramref name="x"/>, <paramref name="y"/>) lies on the land of a faction settlement that is not
    /// destroyed (the square of <see cref="SettlementTemplateDef.HalfLand"/> around its center, room for its largest layout
    /// moved to fit the ground; slice 1d): foreign land, where the player does not build (slice C6). Iteration 2 (Б20): a subjugated
    /// camp no longer holds its land either (<see cref="Raids.TakeRules.HoldsLand"/>).
    /// </summary>
    public static bool IsForeignSite(Simulation sim, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        foreach (Factions.SettlementRecord settlement in world.Factions.Settlements)
        {
            if (Raids.TakeRules.HoldsLand(settlement) && Math.Abs(x - settlement.X) <= SettlementTemplateDef.HalfLand
                && Math.Abs(y - settlement.Y) <= SettlementTemplateDef.HalfLand)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="building"/> of <paramref name="entity"/> is a storage whose stock can be used (built and active).</summary>
    public static bool IsAvailableStorage(GameWorld world, EntityId entity, Building building)
    {
        ArgumentNullException.ThrowIfNull(world);
        return building.State == BuildingState.Active && building.Settlement == Building.PlayerSettlement && world.Inventories.Has(entity);
    }

    /// <summary>How many <paramref name="item"/> the player can spend: the hero's backpack plus the available storages.</summary>
    public static int CountAvailable(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        // Wave 3 (К13): gold is spent out of the treasury (wave 1b), never out of a storage.
        if (Economy.Treasury.IsGold(sim.Content, item))
        {
            return world.Treasury;
        }

        long total = 0;
        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && world.Inventories.TryGet(hero, out Inventory backpack))
        {
            total += backpack.Count(item);
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsAvailableStorage(world, owners[i], buildings[i]))
            {
                total += world.Inventories.Get(owners[i]).Count(item);
            }
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>
    /// True when the player can pay <paramref name="cost"/> (<see cref="CountAvailable"/>). Entries of the same item
    /// are added up: data never repeats an item in one cost (the content check rejects it), but a cost built in code
    /// may, and paying takes the entries one after another.
    /// </summary>
    public static bool CanPay(Simulation sim, IReadOnlyList<ItemAmountDef> cost)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(cost);
        for (int i = 0; i < cost.Count; i++)
        {
            string id = cost[i].Item;
            if (IndexOfItem(cost, id, 0, i) >= 0)
            {
                continue; // the first entry of this item checked the sum
            }

            long needed = cost[i].Count;
            for (int j = IndexOfItem(cost, id, i + 1, cost.Count); j >= 0; j = IndexOfItem(cost, id, j + 1, cost.Count))
            {
                needed += cost[j].Count;
            }

            if (!sim.Content.TryGetId(id, out DefId item) || CountAvailable(sim, item) < needed)
            {
                return false;
            }
        }

        return true;
    }

    // Index of the first entry of `item` in cost[from..to), or -1.
    private static int IndexOfItem(IReadOnlyList<ItemAmountDef> cost, string item, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            if (string.Equals(cost[i].Item, item, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Requirement kind: a resident of the given specialist profession must live in the settlement.</summary>
    public const string SpecialistRequirement = "specialist";

    /// <summary>Requirement kind: the settlement must have at least the minimum population of the given era.</summary>
    public const string PopulationRequirement = "population";

    /// <summary>Requirement kind: at least <see cref="RequirementDef.Count"/> finished buildings of the type in <see cref="RequirementDef.Value"/> (M4, P6).</summary>
    public const string BuildingRequirement = "building";

    /// <summary>Requirement kind: the chief has reached level <see cref="RequirementDef.Count"/> (wave 5a: the fame gate of an era).</summary>
    public const string HeroLevelRequirement = "hero_level";

    /// <summary>
    /// Requirement kind (step 3a, wave 3а.3, A1-09, P-222/Р4): the town's prosperity (<see cref="Economy.Prosperity"/>) is at least
    /// <see cref="RequirementDef.Count"/>; the value names the prosperity balance. It replaced the chief's fame at the town hall.
    /// </summary>
    public const string ProsperityRequirement = "prosperity";

    /// <summary>
    /// True when the settlement meets every requirement of <paramref name="level"/>: an <c>era</c> requirement needs the
    /// current era's order to be at least the required era's; a <c>population</c> requirement needs at least the required
    /// era's minimum population; a <c>specialist</c> requirement needs a resident of that profession in the settlement
    /// (<see cref="HasResidentOf"/>); a <c>prosperity</c> requirement needs the town's prosperity at its count (step 3a).
    /// </summary>
    public static bool MeetsRequirements(Simulation sim, BuildingLevelDef level) => FirstUnmetRequirement(sim, level) is null;

    /// <summary>The first requirement of <paramref name="level"/> the settlement does not meet (the UI names it), or null.</summary>
    public static RequirementDef? FirstUnmetRequirement(Simulation sim, BuildingLevelDef level)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(level);
        foreach (RequirementDef requirement in level.Requirements)
        {
            bool met = requirement.Kind switch
            {
                EraRequirement => sim.Content.TryGet(requirement.Value, out EraDef era) && CurrentEra(sim).Order >= era.Order,
                PopulationRequirement => sim.Content.TryGet(requirement.Value, out EraDef era) && SettlementPopulation(sim) >= era.MinPopulation,
                SpecialistRequirement => HasResidentOf(sim, requirement.Value),
                BuildingRequirement => CountFinished(sim, requirement.Value) >= (requirement.Count ?? 1),
                HeroLevelRequirement => Heroes.ChiefRules.Level(sim) >= (requirement.Count ?? 1),
                ProsperityRequirement => Economy.Prosperity.Of(sim) >= (requirement.Count ?? 0),
                _ => false,
            };
            if (!met)
            {
                return requirement;
            }
        }

        return null;
    }

    /// <summary>
    /// Finished buildings of type <paramref name="buildingId"/> in the player's settlement: active, or upgrading (it works at
    /// its old level meanwhile), or being moved; not under construction.
    /// </summary>
    public static int CountFinished(Simulation sim, string buildingId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Def == id && building.Settlement == Building.PlayerSettlement && building.State != BuildingState.Constructing ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// Most buildings of type <paramref name="def"/> the player's settlement may have in its current era (wave 3,
    /// <see cref="BuildingDef.EraLimits"/>); -1 without a limit.
    /// </summary>
    public static int EraLimitOf(Simulation sim, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        return def.LimitIn(CurrentEra(sim).Order);
    }

    /// <summary>
    /// The first era (by order) whose limit for <paramref name="def"/> is above <paramref name="count"/>, or null when none is
    /// (the UI says which era raises the limit).
    /// </summary>
    public static EraDef? EraRaisingLimit(ContentCatalog content, BuildingDef def, int count)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(def);
        foreach (EraDef era in content.Eras)
        {
            int limit = def.LimitIn(era.Order);
            if (limit < 0 || limit > count)
            {
                return era;
            }
        }

        return null;
    }

    /// <summary>
    /// Buildings of type <paramref name="buildingId"/> the player's settlement has, finished or not (what an era limit counts).
    /// </summary>
    public static int CountOwned(Simulation sim, string buildingId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Def == id && building.Settlement == Building.PlayerSettlement ? 1 : 0;
        }

        return count;
    }

    /// <summary>True when a resident of <paramref name="profession"/> (a profession id) lives in the settlement and is not leaving it.</summary>
    public static bool HasResidentOf(Simulation sim, string profession)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Content.TryGetId(profession, out DefId id))
        {
            return false;
        }

        foreach (Residents.Resident resident in world.Residents.Values)
        {
            if (resident.Profession == id && resident.State != Residents.ResidentState.Leaving)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// What an upgrade order for <paramref name="entity"/> would answer right now (the order uses this check): not an
    /// active building, last level, requirements of the next level, materials. <see cref="BuildResult.Ok"/> when it would be accepted.
    /// </summary>
    public static BuildResult CheckUpgrade(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(entity, out Building building))
        {
            return BuildResult.NotABuilding;
        }

        if (building.Settlement != Building.PlayerSettlement)
        {
            return BuildResult.ForeignTerritory;
        }

        BuildingDef def = DefOf(sim.Content, building);
        BuildingLevelDef? next = building.Level < def.Levels.Count ? def.Levels[building.Level] : null;
        if (building.State != BuildingState.Active)
        {
            return BuildResult.Busy;
        }

        if (next is null)
        {
            return BuildResult.MaxLevel;
        }

        if (!MeetsRequirements(sim, next))
        {
            return BuildResult.RequirementNotMet;
        }

        return CanPay(sim, next.Cost) ? BuildResult.Ok : BuildResult.NotEnoughMaterials;
    }

    /// <summary>
    /// What a demolish order for <paramref name="entity"/> would answer right now (the order uses this check): busy,
    /// the center (E4), the last built storage (E4). <see cref="BuildResult.Ok"/> when it would be accepted.
    /// </summary>
    public static BuildResult CheckDemolish(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(entity, out Building building))
        {
            return BuildResult.NotABuilding;
        }

        if (building.Settlement != Building.PlayerSettlement)
        {
            return BuildResult.ForeignTerritory;
        }

        BuildingDef def = DefOf(sim.Content, building);
        if (building.State != BuildingState.Active)
        {
            return BuildResult.Busy;
        }

        if (IsCenter(def))
        {
            return BuildResult.CenterNotRemovable;
        }

        // An outpost stays while buildings stand on its territory only (P-58).
        if (Outposts.IsOutpost(def) && Outposts.FirstDependent(sim, entity) is not null)
        {
            return BuildResult.BuildingsOutsideTerritory;
        }

        return IsStorage(def) && !BuildingRules.HasOtherBuiltStorage(sim, world, entity) ? BuildResult.LastStorage : BuildResult.Ok;
    }

    /// <summary>
    /// The refund of levels <paramref name="fromLevel"/>..<paramref name="toLevel"/> (1-based, inclusive) of
    /// <paramref name="def"/> at <paramref name="permille"/>: the costs of those levels are summed per item, then each sum
    /// is multiplied by <paramref name="permille"/> / 1000 and rounded down (E5). Items keep the order of their first
    /// appearance (level by level, cost order); items that round to 0 are left out.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The level range or the permille is invalid.</exception>
    /// <remarks>
    /// Step 3a (A1-26): with <paramref name="discount"/> (the building's <see cref="Building.Discount"/>) level 1 counts what was paid
    /// for it (<see cref="FirstCost(BuildingDef, int)"/>), so a house placed in the posad never gives back more than it took.
    /// </remarks>
    public static IReadOnlyList<ItemAmountDef> Refund(BuildingDef def, int fromLevel, int toLevel, int permille, int discount = 0)
    {
        ArgumentNullException.ThrowIfNull(def);
        ArgumentOutOfRangeException.ThrowIfLessThan(fromLevel, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(toLevel, def.Levels.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fromLevel, toLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(permille);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(permille, 1000);

        var items = new List<string>();
        var sums = new List<long>();
        for (int level = fromLevel; level <= toLevel; level++)
        {
            foreach (ItemAmountDef entry in level == 1 ? FirstCost(def, discount) : def.Levels[level - 1].Cost)
            {
                int index = items.IndexOf(entry.Item);
                if (index < 0)
                {
                    items.Add(entry.Item);
                    sums.Add(entry.Count);
                }
                else
                {
                    sums[index] += entry.Count;
                }
            }
        }

        var refund = new List<ItemAmountDef>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            long count = sums[i] * permille / 1000;
            if (count > 0)
            {
                refund.Add(new ItemAmountDef(items[i], (int)count));
            }
        }

        return refund;
    }

    /// <summary>
    /// Step 3a (A1-26 «Посад»): the level-1 cost of <paramref name="def"/> with <paramref name="discount"/> thousandths off — per item
    /// the count less its share rounded down, so an entry never drops to 0 and the price never rounds in the player's favour twice. The
    /// data's cost itself without a discount.
    /// </summary>
    public static IReadOnlyList<ItemAmountDef> FirstCost(BuildingDef def, int discount)
    {
        ArgumentNullException.ThrowIfNull(def);
        IReadOnlyList<ItemAmountDef> cost = def.Levels[0].Cost;
        if (discount <= 0)
        {
            return cost;
        }

        var reduced = new ItemAmountDef[cost.Count];
        for (int i = 0; i < reduced.Length; i++)
        {
            reduced[i] = cost[i] with { Count = cost[i].Count - (int)((long)cost[i].Count * Math.Min(discount, MaxDiscount) / 1000) };
        }

        return reduced;
    }

    /// <summary>The level-1 cost <paramref name="building"/> was placed for (<see cref="Building.Discount"/>).</summary>
    public static IReadOnlyList<ItemAmountDef> FirstCost(ContentCatalog content, Building building) =>
        FirstCost(DefOf(content, building), building.Discount);

    /// <summary>
    /// Step 3a (A1-26 «Посад»): thousandths off the level-1 cost of a new <paramref name="def"/> at (<paramref name="x"/>,
    /// <paramref name="y"/>): <see cref="ConstructionBalanceDef.PosadHousingDiscountPermille"/> for a house (a building with resident
    /// places, no fortification) whose middle tile lies outside the land the player's standing walls close in with the center
    /// (<see cref="Enclosure.Walled"/>, the test of <see cref="Enclosure.InPosad"/>); 0 without such walls, inside them or for any other
    /// building. Read-only; the order, the blueprint queue and the game's ghost all read this one.
    /// </summary>
    public static int PosadDiscountAt(Simulation sim, BuildingDef def, int x, int y, int rotation)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        int permille = sim.Content.Construction.PosadHousingDiscountPermille;
        if (permille <= 0 || def.Levels[0].Capacity <= 0 || def.Levels[0].Defense is not null || IsCenter(def) || Enclosure.Walled(sim) is not { } walled)
        {
            return 0;
        }

        (int width, int height) = FootprintOf(def, rotation);
        return walled.Contains(x + ((width - 1) / 2), y + ((height - 1) / 2)) ? 0 : permille;
    }

    /// <summary>
    /// Step 3a (A1-26): what moving <paramref name="building"/> to (<paramref name="x"/>, <paramref name="y"/>) costs — nothing, unless it
    /// was placed with the posad's discount and the new place earns none: then the part of the level-1 cost the discount took off (the
    /// order pays it and the building is a full-price one from then on). So a house cannot be placed cheap outside the walls and carried
    /// in for free.
    /// </summary>
    public static IReadOnlyList<ItemAmountDef> MoveSurcharge(Simulation sim, Building building, int x, int y, int rotation)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (building.Discount <= 0)
        {
            return [];
        }

        BuildingDef def = DefOf(sim.Content, building);
        if (PosadDiscountAt(sim, def, x, y, rotation) > 0)
        {
            return [];
        }

        IReadOnlyList<ItemAmountDef> full = def.Levels[0].Cost;
        IReadOnlyList<ItemAmountDef> paid = FirstCost(def, building.Discount);
        var rest = new List<ItemAmountDef>(full.Count);
        for (int i = 0; i < full.Count; i++)
        {
            if (full[i].Count > paid[i].Count)
            {
                rest.Add(full[i] with { Count = full[i].Count - paid[i].Count });
            }
        }

        return rest;
    }

    /// <summary>The largest <see cref="Building.Discount"/> (the bound of the data and of a loaded save).</summary>
    public const int MaxDiscount = 900;

    /// <summary>
    /// The one placement check (FR-BUILD-01): for a new building of type <paramref name="buildingId"/>, or, with
    /// <paramref name="moving"/>, for moving that existing building, with the footprint's top-left tile at
    /// (<paramref name="x"/>, <paramref name="y"/>) and <paramref name="rotation"/> quarter turns. The commands use it,
    /// and the game calls it for the preview every frame (it is cheap: the footprint's tiles and one pass over the
    /// buildings and the walkers).
    /// </summary>
    /// <remarks>
    /// <para>Checks, in this order (the first failure is the result): world, type, (move: the entity is that building
    /// and is active), rotation, (move: not the same place and rotation), map
    /// bounds, fog (every tile explored), center and territory (a center only when there is none, outside the territory
    /// allowed, or when it replaces the finished center (<see cref="ReplacedCenter"/>; it may cover the old center's tiles
    /// and every other building must stay inside its territory); other buildings need a center and, unless the type may stand outside, the whole footprint inside the
    /// territory; moving the center must keep every other building inside the new territory), water and rivers, flat
    /// ground (one height), resource nodes (none under the footprint; a mine may stand on vein tiles), occupancy (other
    /// buildings; a moving building's own tiles are free), units (the hero's tile and the tile it is stepping onto), for a
    /// mine a vein under it (<see cref="BuildResult.NoVein"/>), and for a new building the requirements and the
    /// materials of level 1.</para>
    /// <para>This is the strict check: a site that can be built at once. Resource nodes block it
    /// (<see cref="BuildResult.ResourceInTheWay"/>) and so do saplings: a node is stock on the map (trees, rocks, ore veins), and
    /// removing it silently would destroy resources the player did not gather. The same rule holds for a move target. The one
    /// exception is a mine on a vein (<see cref="Mines"/>): it stands on the vein tiles to mine them, and at least one of its
    /// tiles must be a vein tile with stock left. A placement order is checked by <see cref="CheckOrder"/> (step 3a), which
    /// takes trees, rocks, bushes and saplings and missing materials as work for the site instead.</para>
    /// </remarks>
    public static PlacementResult CheckPlacement(Simulation sim, string buildingId, int x, int y, int rotation, EntityId moving = default) =>
        Check(sim, buildingId, x, y, rotation, moving, order: false);

    /// <summary>
    /// The check of a placement order (<see cref="PlaceBuildingCommand"/>, step 3a «Стройка без отказов»): the checks of
    /// <see cref="CheckPlacement"/>, except that for any building but the settlement center (which keeps the strict rules) a tree,
    /// a rock or a berry bush under the footprint is no refusal but work for the residents (<see cref="PlacementResult.Clearing"/>,
    /// A1-16, <see cref="Clearing"/>), a sapling under it is dug up, and missing materials make the site a blueprint that takes them
    /// as they come (<see cref="PlacementResult.Waits"/>, A1-03, <see cref="Blueprints"/>) while fewer than
    /// <see cref="ConstructionBalanceDef.BlueprintLimit"/> blueprints wait for theirs (<see cref="BuildResult.BlueprintLimit"/>
    /// otherwise). An ore vein under a building that is no mine still refuses it (<see cref="BuildResult.ResourceInTheWay"/>):
    /// nobody clears a vein. <paramref name="plannedWalls"/> (step 3a, A1-18) names the tiles where the same dragged line puts walls before
    /// this piece: a gate set over a road in that line counts them as walls (<see cref="Siege.FortificationPlacement"/>).
    /// </summary>
    public static PlacementResult CheckOrder(Simulation sim, string buildingId, int x, int y, int rotation, Func<int, int, bool>? plannedWalls = null) =>
        Check(sim, buildingId, x, y, rotation, EntityId.None, order: true, plannedWalls);

    private static PlacementResult Check(Simulation sim, string buildingId, int x, int y, int rotation, EntityId moving, bool order,
        Func<int, int, bool>? plannedWalls = null)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return PlacementResult.Refuse(BuildResult.NoWorld);
        }

        if (buildingId is null || !sim.Content.TryGet(buildingId, out BuildingDef def))
        {
            return PlacementResult.Refuse(BuildResult.UnknownBuilding);
        }

        if (!def.PlayerBuildable)
        {
            return PlacementResult.Refuse(BuildResult.NotBuildable);
        }

        Building self = default;
        bool isMove = moving != EntityId.None;
        if (isMove && (!world.Buildings.TryGet(moving, out self) || !string.Equals(DefOf(sim.Content, self).Id, def.Id, StringComparison.Ordinal)))
        {
            return PlacementResult.Refuse(BuildResult.NotABuilding);
        }

        if (isMove && self.Settlement != Building.PlayerSettlement)
        {
            return PlacementResult.Refuse(BuildResult.ForeignTerritory);
        }

        if (isMove && self.State != BuildingState.Active)
        {
            return PlacementResult.Refuse(BuildResult.Busy);
        }

        if (rotation < 0 || rotation > MaxRotation || (!def.Rotatable && rotation != 0))
        {
            return PlacementResult.Refuse(BuildResult.InvalidRotation);
        }

        if (isMove && self.X == x && self.Y == y && self.Rotation == rotation)
        {
            return PlacementResult.Refuse(BuildResult.SamePlace);
        }

        (int width, int height) = FootprintOf(def, rotation);
        int size = world.Size;
        if (x < 0 || y < 0 || (long)x + width > size || (long)y + height > size)
        {
            return new PlacementResult(BuildResult.OutOfMap, x, y);
        }

        bool mine = Mines.IsMine(def);

        // Step 3a: an order (not a move, not the center) takes the nodes and saplings under it as work.
        bool clears = order && !isMove && !IsCenter(def);

        // A center replacing the old one (the town hall the campfire) may stand on the old one's tiles: it goes when this is placed.
        EntityId ownTiles = isMove ? moving : ReplacedCenter(sim, def);
        PlacementResult tiles = CheckTiles(world, sim.Positions, x, y, width, height, ownTiles, mine, clears, out int clearing);
        if (tiles.Reason == BuildResult.NotExplored)
        {
            return tiles;
        }

        PlacementResult territory = CheckSettlement(sim, def, x, y, width, height, moving);
        if (!territory.IsOk)
        {
            return territory;
        }

        if (!tiles.IsOk)
        {
            return tiles;
        }

        // Step 3a (A1-18): nothing but a gate stands on a road the player built.
        if (world.Tiles.BuiltRoadTiles > 0 && !Siege.FortificationPlacement.IsGate(def) && BuiltRoads.FirstIn(world, x, y, width, height) is { } road)
        {
            return new PlacementResult(BuildResult.OnRoad, road.X, road.Y);
        }

        if (mine && !Mines.HasVein(world, x, y, width, height))
        {
            return PlacementResult.Refuse(BuildResult.NoVein);
        }

        // Wall stairs lean on a wall, a gate stands in a wall's line (slice C4) or in the line being dragged (step 3a).
        BuildResult fortification = Siege.FortificationPlacement.Check(sim, def, x, y, width, height, moving, plannedWalls);
        if (fortification != BuildResult.Ok)
        {
            return PlacementResult.Refuse(fortification);
        }

        // Wave 1b (SIM-017): a wall may not close the center off from the land outside the territory.
        if (Enclosure.SealsCenter(sim, def, x, y, width, height))
        {
            return PlacementResult.Refuse(BuildResult.SealsCenter);
        }

        if (!isMove)
        {
            BuildingLevelDef first = def.Levels[0];
            if (!MeetsRequirements(sim, first))
            {
                return PlacementResult.Refuse(BuildResult.RequirementNotMet);
            }

            // Wave 3 (MOT-003): the era's limit of buildings of this type.
            if (EraLimitOf(sim, def) is >= 0 and var limit && CountOwned(sim, def.Id) >= limit)
            {
                return PlacementResult.Refuse(BuildResult.EraLimit);
            }

            // Step 3a (A1-26): a house outside the walls is cheaper; the site remembers the discount it was placed with.
            int discount = PosadDiscountAt(sim, def, x, y, rotation);
            if (!CanPay(sim, FirstCost(def, discount)))
            {
                if (!clears)
                {
                    return PlacementResult.Refuse(BuildResult.NotEnoughMaterials);
                }

                // Step 3a (A1-03): a blueprint that waits for its materials, while the queue has room.
                return Blueprints.WaitingForMaterials(sim) >= sim.Content.Construction.BlueprintLimit
                    ? PlacementResult.Refuse(BuildResult.BlueprintLimit)
                    : PlacementResult.Valid with { Clearing = clearing, Waits = true, Discount = discount };
            }

            return clearing == 0 && discount == 0 ? PlacementResult.Valid : PlacementResult.Valid with { Clearing = clearing, Discount = discount };
        }

        // Step 3a (A1-26): a house placed with the posad's discount pays the rest when it moves to a place that earns none.
        if (self.Discount > 0 && !CanPay(sim, MoveSurcharge(sim, self, x, y, rotation)))
        {
            return PlacementResult.Refuse(BuildResult.NotEnoughMaterials);
        }

        return clearing == 0 ? PlacementResult.Valid : PlacementResult.Valid with { Clearing = clearing };
    }

    /// <summary>The territory around a center of type <paramref name="def"/> placed at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    internal static Territory TerritoryAt(Simulation sim, DefId def, int x, int y, int rotation)
    {
        (int width, int height) = FootprintOf(sim.Content.Get<BuildingDef>(def), rotation);
        return new Territory(x + ((width - 1) / 2), y + ((height - 1) / 2), CurrentEra(sim).TerritoryRadius);
    }

    // Terrain, fog, nodes, occupancy and units, each checked over the whole footprint before the next, so the reason
    // is the most basic one. NotExplored comes back first so the caller can rank it before the settlement rules. Vein
    // tiles are no obstacle for a mine (`onVeins`). An order that clears (`clears`, step 3a) counts the trees, rocks and bushes
    // in `clearing` instead of refusing them and takes saplings.
    private static PlacementResult CheckTiles(GameWorld world, ComponentStore<Position> positions, int x, int y, int width, int height, EntityId moving,
        bool onVeins, bool clears, out int clearing)
    {
        clearing = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            int baseHeight = world.Map.Terrain.GetHeight(x, y);
            for (int ty = y; ty < y + height; ty++)
            {
                for (int tx = x; tx < x + width; tx++)
                {
                    BuildResult reason = pass switch
                    {
                        0 => world.Fog.GetState(tx, ty) == FogState.Unknown ? BuildResult.NotExplored : BuildResult.Ok,
                        1 => world.Map.Terrain.IsWater(tx, ty) || world.Map.Terrain.IsRiver(tx, ty) ? BuildResult.Water : BuildResult.Ok,
                        2 => world.Map.Terrain.GetHeight(tx, ty) != baseHeight ? BuildResult.NotFlat : BuildResult.Ok,
                        // A sapling is a tree to be (P-70): it keeps buildings off like a node; a stump does not.
                        3 => NodeCheck(world, tx, ty, onVeins, clears, ref clearing),
                        _ => world.Tiles.GetOccupant(tx, ty) != EntityId.None && world.Tiles.GetOccupant(tx, ty) != moving ? BuildResult.Occupied : BuildResult.Ok,
                    };
                    if (reason != BuildResult.Ok)
                    {
                        return new PlacementResult(reason, tx, ty);
                    }
                }
            }
        }

        return CheckUnits(world, positions, x, y, width, height);
    }

    private static bool IsInTheWay(WorldGen.ResourceKind node, bool onVeins) =>
        node != WorldGen.ResourceKind.None && !(onVeins && WorldGen.WorldNames.IsVein(node));

    // The node rule of one tile: a node in the way refuses, unless the order clears it (a tree, a rock, a bush: counted); a
    // sapling refuses unless the order clears (it is dug up then).
    private static BuildResult NodeCheck(GameWorld world, int x, int y, bool onVeins, bool clears, ref int clearing)
    {
        WorldGen.ResourceKind node = world.Tiles.GetEffectiveResource(x, y);
        if (IsInTheWay(node, onVeins))
        {
            if (clears && Clearing.IsClearable(node))
            {
                clearing++;
                return BuildResult.Ok;
            }

            return BuildResult.ResourceInTheWay;
        }

        return !clears && world.Tiles.IsSapling(x, y) ? BuildResult.SaplingInTheWay : BuildResult.Ok;
    }

    // A walker standing on a footprint tile, or stepping onto one, would be shut in.
    private static PlacementResult CheckUnits(GameWorld world, ComponentStore<Position> positions, int x, int y, int width, int height)
    {
        ReadOnlySpan<EntityId> owners = world.Movers.Entities;
        Span<Mover> movers = world.Movers.Values;
        int size = world.Size;
        for (int i = 0; i < owners.Length; i++)
        {
            int standing = movers[i].IsMoving ? movers[i].CurrentTile
                : positions.TryGet(owners[i], out Position position) && world.Map.Terrain.Contains(position.TileX, position.TileY)
                    ? (position.TileY * size) + position.TileX
                    : -1;
            int next = movers[i].NextTile;
            if (standing >= 0 && Inside(standing % size, standing / size, x, y, width, height))
            {
                return new PlacementResult(BuildResult.UnitInTheWay, standing % size, standing / size);
            }

            if (next >= 0 && Inside(next % size, next / size, x, y, width, height))
            {
                return new PlacementResult(BuildResult.UnitInTheWay, next % size, next / size);
            }
        }

        return PlacementResult.Valid;
    }

    private static PlacementResult CheckSettlement(Simulation sim, BuildingDef def, int x, int y, int width, int height, EntityId moving)
    {
        // Slice C6: nothing of the player's on the site of a faction settlement (its camp may stand there now or later).
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (IsForeignSite(sim, tx, ty))
                {
                    return new PlacementResult(BuildResult.ForeignTerritory, tx, ty);
                }
            }
        }

        EntityId center = FindCenter(sim);
        if (IsCenter(def))
        {
            if (moving == EntityId.None)
            {
                if (center == EntityId.None)
                {
                    return PlacementResult.Valid;
                }

                // Replacing the center (FR-TECH-03): every other building must stay inside the territory around the new one.
                return ReplacedCenter(sim, def) == center
                    ? KeepsBuildingsInside(sim, new Territory(x + ((width - 1) / 2), y + ((height - 1) / 2), CurrentEra(sim).TerritoryRadius), center)
                    : PlacementResult.Refuse(BuildResult.CenterExists);
            }

            return KeepsBuildingsInside(sim, new Territory(x + ((width - 1) / 2), y + ((height - 1) / 2), CurrentEra(sim).TerritoryRadius), moving);
        }

        if (center == EntityId.None)
        {
            return PlacementResult.Refuse(BuildResult.NoCenter);
        }

        if (def.OutsideTerritory)
        {
            return CheckOutpostPlace(sim, def, x, y, width, height, moving);
        }

        if (IsInTerritory(sim, x, y, width, height))
        {
            return PlacementResult.Valid;
        }

        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (!IsInTerritory(sim, tx, ty, 1, 1))
                {
                    return new PlacementResult(BuildResult.OutsideTerritory, tx, ty);
                }
            }
        }

        return PlacementResult.Refuse(BuildResult.OutsideTerritory);
    }

    // A building that may stand outside the territory: an outpost (P-58) anywhere on explored land (no distance from the
    // center since 24.10.2026, P-75) but not in another outpost's zone; a moved outpost keeps every building that stands on
    // its territory inside some territory. Any other such building (none in the data) stands anywhere.
    private static PlacementResult CheckOutpostPlace(Simulation sim, BuildingDef def, int x, int y, int width, int height, EntityId moving)
    {
        if (!Outposts.IsOutpost(def))
        {
            return PlacementResult.Valid;
        }

        int middleX = x + ((width - 1) / 2);
        int middleY = y + ((height - 1) / 2);
        foreach (OutpostZone zone in Outposts.Zones(sim))
        {
            if (zone.Entity != moving && (zone.Now.Contains(middleX, middleY) || (zone.Target is { } t && t.Contains(middleX, middleY))))
            {
                return new PlacementResult(BuildResult.InsideOutpost, middleX, middleY);
            }
        }

        if (moving != EntityId.None && sim.World!.Buildings.TryGet(moving, out Building self))
        {
            int radius = Outposts.RadiusOf(def, self);
            var next = new OutpostZone(moving, new Territory(middleX, middleY, radius), null);
            if (Outposts.FirstDependent(sim, moving, next) is { } dependent)
            {
                return new PlacementResult(BuildResult.BuildingsOutsideTerritory, dependent.X, dependent.Y);
            }
        }

        return PlacementResult.Valid;
    }

    // Moving or replacing the center: every other building (and the target of a building being moved) must stay in the new
    // territory or on an outpost's (P-58); a building that may stand outside the territory (an outpost) is never in the way.
    private static PlacementResult KeepsBuildingsInside(Simulation sim, Territory next, EntityId center)
    {
        GameWorld world = sim.World!;
        List<OutpostZone> zones = Outposts.Zones(sim);
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building other = buildings[i];
            BuildingDef def = DefOf(sim.Content, other);
            if (owners[i] == center || other.Settlement != Building.PlayerSettlement || def.OutsideTerritory)
            {
                continue;
            }

            (int width, int height) = FootprintOf(def, other.Rotation);
            bool inside = Outposts.Covered(next, null, zones, other.X, other.Y, width, height);
            if (inside && other.State == BuildingState.Moving)
            {
                (int targetWidth, int targetHeight) = FootprintOf(def, other.TargetRotation);
                inside = Outposts.Covered(next, null, zones, other.TargetX, other.TargetY, targetWidth, targetHeight);
            }

            if (!inside)
            {
                return new PlacementResult(BuildResult.BuildingsOutsideTerritory, other.X, other.Y);
            }
        }

        return PlacementResult.Valid;
    }

    private static bool Inside(int tx, int ty, int x, int y, int width, int height) =>
        tx >= x && tx < x + width && ty >= y && ty < y + height;
}
