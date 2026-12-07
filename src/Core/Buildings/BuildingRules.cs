using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// The building orders and the construction system (FR-BUILD-02, 06, 09, 12, 13, ADR 0012): placing, cancelling,
/// upgrading (one building or a wall line), moving and demolishing, the countdown of construction, upgrade and move, and loading saved buildings.
/// Stateless: everything lives in the components, the tile layer and the content. The read-only rules (placement
/// check, territory, materials, refunds) are in <see cref="Construction"/>.
/// </summary>
/// <remarks>
/// <para>Orders are checked when they execute; a refusal changes nothing and is reported in
/// <see cref="GameWorld.BuildingEvents"/> and the log. Accepted orders take their materials at once (A2) and the work
/// runs for the level's build or move ticks without workers or the hero (A2, A3); since step 3a a placement without its materials
/// or on trees and rocks waits in the queue of <see cref="Blueprints"/> before its countdown starts.</para>
/// <para>A placement creates its entity and reserves its footprint at once, and a demolition or a cancelled
/// construction destroys it at once, instead of going through the entity command buffer: a second order of the same
/// tick must see the reserved or freed tiles and must not refund the same building twice. Nothing iterates the stores
/// while commands run, so this is safe.</para>
/// <para>Moving keeps both footprints occupied until the move ends: the new place is reserved when the order is
/// accepted (so no other order can take it) and the old place stays blocked while the building is in transit (nothing
/// can be built into the gap and nobody walks through a site that is still being taken down). The old tiles are freed
/// when the move ends; tiles shared by both footprints stay occupied throughout.</para>
/// </remarks>
internal static class BuildingRules
{
    /// <summary>Log category of building events.</summary>
    public const string LogCategory = "build";

    /// <summary>
    /// Executes <see cref="PlaceBuildingCommand"/> (checked by <see cref="Construction.CheckOrder"/>). A center that replaces the
    /// finished one (<see cref="BuildingDef.Replaces"/>, the town hall the campfire) takes the old one down in the same order: its
    /// demolition refund goes to the storages, what does not fit is lost and listed in the place event (one event per order). Step 3a:
    /// a site on trees and rocks or without its materials joins the queue of <see cref="Blueprints"/> (a grown tree under it stays for
    /// the residents to fell); with its materials there it pays them at once as before.
    /// </summary>
    public static void OrderPlace(Simulation sim, string buildingId, int x, int y, int rotation)
    {
        if (!TryGetWorld(sim, PlaceBuildingCommand.KindName, out GameWorld? world))
        {
            return;
        }

        PlacementResult check = Construction.CheckOrder(sim, buildingId, x, y, rotation);
        if (!check.IsOk)
        {
            Report(sim, PlaceBuildingCommand.KindName, check.Reason, EntityId.None, buildingId, x, y);
            return;
        }

        sim.Content.TryGetId(buildingId, out DefId defId);
        BuildingDef def = sim.Content.Get<BuildingDef>(defId);
        BuildingLevelDef first = def.Levels[0];
        EntityId replaced = Construction.ReplacedCenter(sim, def);

        // Step 3a (A1-26): a house in the posad is placed for less; the building keeps the discount it was paid with.
        IReadOnlyList<ItemAmountDef> cost = Construction.FirstCost(def, check.Discount);
        if (!check.Waits)
        {
            Spend(sim, cost);
        }

        IReadOnlyList<ItemAmountDef> lost = [];
        if (replaced != EntityId.None)
        {
            // The new center takes the old one's place as the settlement center (FR-TECH-03): the old one is taken down at
            // once with the demolition refund, so its tiles are free for the new footprint.
            Building old = world.Buildings.Get(replaced);
            BuildingDef oldDef = Construction.DefOf(sim.Content, old);
            IReadOnlyList<ItemAmountDef> refund = Refund(sim, Construction.Refund(oldDef, 1, old.Level, sim.Content.Construction.DemolishRefundPermille));
            Remove(sim, world, replaced, old, oldDef);
            lost = Deliver(sim, refund);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{building} {id} replaced by {new}",
                LogField.Of("building", replaced.ToString()), LogField.Of("id", oldDef.Id), LogField.Of("new", buildingId));
        }

        EntityId entity = sim.Entities.Create();
        (int width, int height) = Construction.FootprintOf(def, rotation);
        Occupy(world, entity, x, y, width, height, keepTrees: check.Clearing > 0);
        world.Buildings.Add(entity, new Building(defId, 1, BuildingState.Constructing, first.BuildTicks, x, y, rotation,
            Building.NoTarget, Building.NoTarget, Building.NoTarget, Building.PlayerSettlement, check.Discount));
        if (check.Clearing > 0 || check.Waits)
        {
            Blueprints.Add(world, entity, cost.Select(c => check.Waits ? 0 : c.Count).ToArray());
        }

        Report(sim, PlaceBuildingCommand.KindName, BuildResult.Ok, entity, buildingId, x, y, lost);
    }

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): a site of a wall ring (<see cref="Rings"/>) whose place <see cref="Construction.CheckOrder"/> accepted:
    /// it is created holding nothing and waits in the queue of <see cref="Blueprints"/> under <paramref name="ring"/> (the queue pays it
    /// as the materials come, in order, and starts it once nothing is left to clear under it). Returns the new site.
    /// </summary>
    internal static EntityId PlaceRingSite(Simulation sim, GameWorld world, BuildingDef def, int x, int y, int rotation, bool keepTrees, int ring)
    {
        sim.Content.TryGetId(def.Id, out DefId defId);
        BuildingLevelDef first = def.Levels[0];
        EntityId entity = sim.Entities.Create();
        (int width, int height) = Construction.FootprintOf(def, rotation);
        Occupy(world, entity, x, y, width, height, keepTrees);
        world.Buildings.Add(entity, new Building(defId, 1, BuildingState.Constructing, first.BuildTicks, x, y, rotation,
            Building.NoTarget, Building.NoTarget, Building.NoTarget, Building.PlayerSettlement));
        Blueprints.Add(world, entity, new int[first.Cost.Count], ring);
        return entity;
    }

    /// <summary>Executes <see cref="UpgradeBuildingCommand"/>.</summary>
    public static void OrderUpgrade(Simulation sim, EntityId entity)
    {
        if (!TryGetBuilding(sim, UpgradeBuildingCommand.KindName, entity, out GameWorld? world, out Building building, out BuildingDef? def))
        {
            return;
        }

        BuildResult result = Construction.CheckUpgrade(sim, entity);
        if (result == BuildResult.Ok)
        {
            StartUpgrade(sim, world, entity);
        }

        Report(sim, UpgradeBuildingCommand.KindName, result, entity, def.Id, building.X, building.Y);
    }

    /// <summary>
    /// Executes <see cref="UpgradeWallLineCommand"/>: the segments of <see cref="WallLines.Plan"/> in its order, each one
    /// through the single upgrade's check and payment (<see cref="Construction.CheckUpgrade"/>), so every segment is either
    /// upgraded and paid in full or left as it was. When the materials run out the rest stays at its level. One event for the
    /// whole order: the chosen segment's result with the numbers of upgraded and missing segments.
    /// </summary>
    public static void OrderUpgradeWallLine(Simulation sim, EntityId entity)
    {
        if (!TryGetBuilding(sim, UpgradeWallLineCommand.KindName, entity, out GameWorld? world, out Building building, out BuildingDef? def))
        {
            return;
        }

        WallLinePlan plan = WallLines.Plan(sim, entity);
        int upgraded = 0;
        if (plan.Result == BuildResult.Ok)
        {
            foreach (EntityId segment in plan.Segments)
            {
                // All segments cost the same, so a refusal here is the materials running out; the check is still the
                // single upgrade's, and the rest is only counted.
                if (Construction.CheckUpgrade(sim, segment) == BuildResult.Ok)
                {
                    StartUpgrade(sim, world, segment);
                    upgraded++;
                }
            }
        }

        int missing = plan.Result is BuildResult.Ok or BuildResult.NotEnoughMaterials ? plan.Count - upgraded : 0;
        if (upgraded > 0 || missing > 0)
        {
            sim.Log.Write(sim.Tick, missing > 0 ? LogLevel.Warning : LogLevel.Info, LogCategory, "{building} wall line: {upgraded} upgraded, {missing} missing materials",
                LogField.Of("building", entity.ToString()), LogField.Of("upgraded", upgraded), LogField.Of("missing", missing));
        }

        Report(sim, UpgradeWallLineCommand.KindName, plan.Result, entity, def.Id, building.X, building.Y, upgraded: upgraded, missing: missing);
    }

    // Starts the upgrade of a building that Construction.CheckUpgrade accepted: pays the next level and sets it upgrading.
    private static void StartUpgrade(Simulation sim, GameWorld world, EntityId entity)
    {
        Building building = world.Buildings.Get(entity);
        BuildingLevelDef next = Construction.DefOf(sim.Content, building).Levels[building.Level];
        Spend(sim, next.Cost);
        world.Buildings.Get(entity) = building with { Level = building.Level + 1, State = BuildingState.Upgrading, TicksLeft = next.BuildTicks };
    }

    /// <summary>Executes <see cref="MoveBuildingCommand"/>.</summary>
    public static void OrderMove(Simulation sim, EntityId entity, int x, int y, int rotation)
    {
        if (!TryGetBuilding(sim, MoveBuildingCommand.KindName, entity, out GameWorld? world, out Building building, out BuildingDef? def))
        {
            return;
        }

        BuildResult result = Construction.CheckPlacement(sim, def.Id, x, y, rotation, entity).Reason;
        if (result == BuildResult.Ok)
        {
            // Step 3a (A1-26): a house placed with the posad's discount pays the rest when it leaves the posad, and is a full-price
            // building from then on (a cancelled move does not give it back).
            IReadOnlyList<ItemAmountDef> surcharge = Construction.MoveSurcharge(sim, building, x, y, rotation);
            if (surcharge.Count > 0)
            {
                Spend(sim, surcharge);
                building = building with { Discount = 0 };
            }

            (int width, int height) = Construction.FootprintOf(def, rotation);
            Occupy(world, entity, x, y, width, height);
            world.Buildings.Get(entity) = building with
            {
                State = BuildingState.Moving,
                TicksLeft = def.Levels[building.Level - 1].MoveTicks,
                TargetX = x,
                TargetY = y,
                TargetRotation = rotation,
            };
            RefreshWalls(sim, world, def);
        }

        Report(sim, MoveBuildingCommand.KindName, result, entity, def.Id, x, y);
    }

    /// <summary>
    /// Executes <see cref="DemolishBuildingCommand"/>: refund (E5), the storage's stock and a workshop's waiting inputs go
    /// to the other storages, then the backpack; a house's residents lose their home and move into other houses with free
    /// places, if any.
    /// </summary>
    public static void OrderDemolish(Simulation sim, EntityId entity)
    {
        if (!TryGetBuilding(sim, DemolishBuildingCommand.KindName, entity, out GameWorld? world, out Building building, out BuildingDef? def))
        {
            return;
        }

        BuildResult result = Construction.CheckDemolish(sim, entity);

        if (result != BuildResult.Ok)
        {
            Report(sim, DemolishBuildingCommand.KindName, result, entity, def.Id, building.X, building.Y);
            return;
        }

        var returned = new List<ItemAmountDef>();
        if (world.Inventories.TryGet(entity, out Inventory stock))
        {
            AddSlots(sim, returned, stock);
        }

        // A workshop's waiting inputs go back like a storage's stock.
        if (world.Workshops.TryGet(entity, out Workshop workshop))
        {
            AddSlots(sim, returned, workshop.Buffer);
        }

        returned.AddRange(Refund(sim, Construction.Refund(def, 1, building.Level, sim.Content.Construction.DemolishRefundPermille, building.Discount)));
        Remove(sim, world, entity, building, def);
        RefreshWalls(sim, world, def);
        Residents.ResidentRules.Evict(sim, entity);
        IReadOnlyList<ItemAmountDef> lost = Deliver(sim, returned);
        Report(sim, DemolishBuildingCommand.KindName, BuildResult.Ok, entity, def.Id, building.X, building.Y, lost);
    }

    /// <summary>
    /// Wave 5b (the setback of the soft mode, <see cref="Heroes.PartyRules"/>): the building falls with no refund — its stock and a
    /// workshop's waiting inputs are lost (ledger), a house's residents lose their home. Only a building that could be demolished
    /// (<see cref="Construction.CheckDemolish"/>: never the center, the last storage or an outpost that holds buildings). True when it
    /// fell.
    /// </summary>
    internal static bool Raze(Simulation sim, EntityId entity)
    {
        if (Construction.CheckDemolish(sim, entity) != BuildResult.Ok)
        {
            return false;
        }

        GameWorld world = sim.World!;
        Building building = world.Buildings.Get(entity);
        BuildingDef def = Construction.DefOf(sim.Content, building);
        var lost = new List<ItemAmountDef>();
        if (world.Inventories.TryGet(entity, out Inventory stock))
        {
            AddSlots(sim, lost, stock);
        }

        if (world.Workshops.TryGet(entity, out Workshop workshop))
        {
            AddSlots(sim, lost, workshop.Buffer);
        }

        foreach (ItemAmountDef entry in lost)
        {
            sim.Content.TryGetId(entry.Item, out DefId item);
            world.Ledger.Add(LedgerFlow.Lost, item, entry.Count);
        }

        Remove(sim, world, entity, building, def);
        RefreshWalls(sim, world, def);
        Residents.ResidentRules.Evict(sim, entity);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{building} at {x},{y} falls in the setback", LogField.Of("building", def.Id),
            LogField.Of("x", building.X), LogField.Of("y", building.Y));
        return true;
    }

    /// <summary>
    /// Executes <see cref="CancelBuildingCommand"/>: a construction is removed and its level-1 cost refunded at
    /// <see cref="ConstructionBalanceDef.CancelRefundPermille"/>; an upgrade goes back to the previous level with the
    /// same refund of the upgrade's cost; a move ends at the old place and frees the reserved new one.
    /// </summary>
    public static void OrderCancel(Simulation sim, EntityId entity)
    {
        if (!TryGetBuilding(sim, CancelBuildingCommand.KindName, entity, out GameWorld? world, out Building building, out BuildingDef? def))
        {
            return;
        }

        int permille = sim.Content.Construction.CancelRefundPermille;
        IReadOnlyList<ItemAmountDef> lost = [];
        BuildResult result = BuildResult.Ok;
        switch (building.State)
        {
            case BuildingState.Constructing when Construction.IsCenter(def) && CountSettlementBuildings(world) > 1:
                result = BuildResult.CenterInUse;
                break;
            case BuildingState.Constructing when Outposts.IsOutpost(def) && Outposts.FirstDependent(sim, entity) is not null:
                // An outpost counts as territory from its placement (P-58): buildings placed on it keep it.
                result = BuildResult.BuildingsOutsideTerritory;
                break;
            case BuildingState.Constructing:
                // Step 3a: a site still waiting to start gives back all it holds (the cancel of a blueprint is free), and the tiles its
                // residents cleared stay cleared land.
                Blueprint? waiting = Blueprints.Of(world, entity);
                Remove(sim, world, entity, building, def);
                lost = Deliver(sim, Refund(sim, waiting is null ? Construction.Refund(def, building.Level, building.Level, permille, building.Discount) : Blueprints.PaidItems(def, waiting)));
                if (waiting is not null)
                {
                    (int siteWidth, int siteHeight) = Construction.FootprintOf(def, building.Rotation);
                    Clearing.MarkSite(world, building.X, building.Y, siteWidth, siteHeight);
                }

                break;
            case BuildingState.Upgrading:
                world.Buildings.Get(entity) = building with { Level = building.Level - 1, State = BuildingState.Active, TicksLeft = 0 };
                lost = Deliver(sim, Refund(sim, Construction.Refund(def, building.Level, building.Level, permille)));
                break;
            case BuildingState.Moving:
                (int width, int height) = Construction.FootprintOf(def, building.Rotation);
                (int targetWidth, int targetHeight) = Construction.FootprintOf(def, building.TargetRotation);
                Release(world, entity, building.TargetX, building.TargetY, targetWidth, targetHeight, building.X, building.Y, width, height);
                world.Buildings.Get(entity) = building with
                {
                    State = BuildingState.Active,
                    TicksLeft = 0,
                    TargetX = Building.NoTarget,
                    TargetY = Building.NoTarget,
                    TargetRotation = Building.NoTarget,
                };
                break;
            default:
                result = BuildResult.NothingToCancel;
                break;
        }

        if (result == BuildResult.Ok)
        {
            RefreshWalls(sim, world, def);
        }

        Report(sim, CancelBuildingCommand.KindName, result, entity, def.Id, building.X, building.Y, lost);
    }

    /// <summary>
    /// Construction system body: the sites waiting to start take their materials and the ready ones start (step 3a,
    /// <see cref="Blueprints"/>, <see cref="Clearing"/>); every other construction, upgrade and move counts down one tick (the tick
    /// of the order counts as the first) and ends at 0: a construction or an upgrade becomes active (a storage gets or grows its
    /// stock, a building where residents work gets its output), a move takes the new place and frees the old tiles.
    /// </summary>
    public static void Update(Simulation sim)
    {
        GameWorld? world = sim.World;
        if (world is null)
        {
            return;
        }

        world.Walls.Bind(sim);

        // Step 3a: the waiting sites take their materials and the ready ones start; cleared order tiles become cleared land.
        bool waiting = world.BlueprintList.Count > 0;
        if (waiting)
        {
            Blueprints.Update(sim, world);
            waiting = world.BlueprintList.Count > 0;
        }

        if (world.ClearOrderList.Count > 0)
        {
            Clearing.Update(world);
        }

        bool fortified = false;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            ref Building building = ref buildings[i];
            if (building.State == BuildingState.Active || (waiting && Blueprints.IsWaiting(world, owners[i])))
            {
                continue;
            }

            // The builder's extra ticks never carry a site past its last tick (it ends at 0 as without the talent).
            int extra = Math.Min(ExtraBuildTicks(sim, building), Math.Max(0, building.TicksLeft - 1));
            building = building with { TicksLeft = building.TicksLeft - 1 - extra };
            if (building.TicksLeft == 0)
            {
                Complete(sim, world, owners[i], ref building);
                fortified |= IsFortification(Construction.DefOf(sim.Content, building));
            }
        }

        if (fortified)
        {
            world.Walls.Refresh(sim);
        }

        // Slice C4: damaged gates restore themselves, ladders are set up, pushed off and fall.
        Siege.Fortifications.Update(sim, world);
        Siege.LadderRules.Update(sim, world);
        Siege.SiegeWorks.Update(sim, world); // wave 5b-1: the cauldrons pour, the engines on order are finished
    }

    /// <summary>
    /// Loads the saved buildings after the hero components and the tile changes, validating each one against the
    /// content, its footprint's occupancy and its storage stock.
    /// </summary>
    /// <exception cref="ArgumentException">A saved building is inconsistent.</exception>
    public static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        int centers = 0;
        foreach (ComponentEntry<Building> entry in state.Buildings)
        {
            if (!sim.Entities.IsAlive(entry.Entity))
            {
                throw new ArgumentException($"Building belongs to {entry.Entity}, which is not alive.", nameof(state));
            }

            Building building = entry.Value;
            if (!IsValid(sim, world, building, out BuildingDef? def)
                || (building.Settlement != Building.PlayerSettlement && !state.Factions.Settlements.Any(s => s.Id == building.Settlement)))
            {
                throw new ArgumentException($"Building of {entry.Entity} is invalid: {building}.", nameof(state));
            }

            centers += Construction.IsCenter(def) && building.Settlement == Building.PlayerSettlement ? 1 : 0;
            CheckFootprint(world, entry.Entity, building.X, building.Y, Construction.FootprintOf(def, building.Rotation));
            if (building.State == BuildingState.Moving)
            {
                CheckFootprint(world, entry.Entity, building.TargetX, building.TargetY, Construction.FootprintOf(def, building.TargetRotation));
            }

            if (Storages.CheckStock(sim, world, entry.Entity, building) is { } problem)
            {
                throw new ArgumentException(problem, nameof(state));
            }

            world.Buildings.Add(entry.Entity, building);
        }

        if (centers > 1)
        {
            throw new ArgumentException("A settlement has at most one center.", nameof(state));
        }

        // The raise layer is derived: the first query after the load rebuilds it (with the ladders loaded later).
        world.Walls.Bind(sim);
    }

    /// <summary>True when <paramref name="entity"/> is a building (<see cref="DestroyEntityCommand"/> must not remove one).</summary>
    public static bool IsBuilding(Simulation sim, EntityId entity) => sim.World?.Buildings.Has(entity) ?? false;

    private static bool IsValid(Simulation sim, GameWorld world, Building b, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BuildingDef? def)
    {
        def = b.Def.Value >= 1 && b.Def.Value <= sim.Content.Count ? sim.Content.Get(b.Def) as BuildingDef : null;
        // A faction camp's building (slice C6) carries its settlement's number; Restore checks it against the table.
        if (def is null || !Enum.IsDefined(b.State) || b.Settlement < Building.PlayerSettlement || b.Level < 1 || b.Level > def.Levels.Count
            || b.Discount < 0 || b.Discount > Construction.MaxDiscount)
        {
            return false;
        }

        bool levelOk = b.State switch
        {
            BuildingState.Constructing => b.Level == 1,
            BuildingState.Upgrading => b.Level >= 2,
            _ => true,
        };
        int total = Construction.TotalTicks(sim.Content, b);
        bool ticksOk = b.State == BuildingState.Active ? b.TicksLeft == 0 : b.TicksLeft >= 1 && b.TicksLeft <= total;
        bool targetOk = b.State == BuildingState.Moving
            ? IsPlaceValid(world, def, b.TargetX, b.TargetY, b.TargetRotation)
            : b.TargetX == Building.NoTarget && b.TargetY == Building.NoTarget && b.TargetRotation == Building.NoTarget;
        return levelOk && ticksOk && targetOk && IsPlaceValid(world, def, b.X, b.Y, b.Rotation);
    }

    private static bool IsPlaceValid(GameWorld world, BuildingDef def, int x, int y, int rotation)
    {
        (int width, int height) = Construction.FootprintOf(def, rotation);
        return rotation >= 0 && rotation <= Construction.MaxRotation && (def.Rotatable || rotation == 0)
            && x >= 0 && y >= 0 && (long)x + width <= world.Size && (long)y + height <= world.Size;
    }

    private static void CheckFootprint(GameWorld world, EntityId entity, int x, int y, (int Width, int Height) size)
    {
        for (int ty = y; ty < y + size.Height; ty++)
        {
            for (int tx = x; tx < x + size.Width; tx++)
            {
                if (world.Tiles.GetOccupant(tx, ty) != entity)
                {
                    throw new ArgumentException($"Tile {tx},{ty} of building {entity} is not occupied by it.", nameof(entity));
                }
            }
        }
    }

    private static void Complete(Simulation sim, GameWorld world, EntityId entity, ref Building building)
    {
        BuildingDef def = Construction.DefOf(sim.Content, building);
        BuildingLevelDef level = def.Levels[building.Level - 1];
        BuildingState was = building.State;
        if (was == BuildingState.Moving)
        {
            (int oldWidth, int oldHeight) = Construction.FootprintOf(def, building.Rotation);
            (int width, int height) = Construction.FootprintOf(def, building.TargetRotation);
            Release(world, entity, building.X, building.Y, oldWidth, oldHeight, building.TargetX, building.TargetY, width, height);
            building = building with
            {
                X = building.TargetX,
                Y = building.TargetY,
                Rotation = building.TargetRotation,
                TargetX = Building.NoTarget,
                TargetY = Building.NoTarget,
                TargetRotation = Building.NoTarget,
            };
        }
        else if (level.Storage > 0 && !world.Inventories.Has(entity))
        {
            // Step 2 wave 2.3г: the stock is one pile per item (Inventory.AddPile) bounded by the level's capacity in units
            // (Storages.CapacityOf), so a storage gets an empty stock once and keeps it over its upgrades.
            sim.Buffer.Add(entity, Inventory.Create(0, 0));
        }

        WorkshopRules.OnCompleted(sim, world, entity, def);
        if (was != BuildingState.Moving)
        {
            Siege.Fortifications.OnCompleted(sim, world, entity, level);
        }

        building = building with { State = BuildingState.Active, TicksLeft = 0 };
        if (Construction.IsCenter(def))
        {
            // A finished center level may open the next era (FR-TECH-03); the reached era keeps it when residents leave.
            if (sim.Content.TryGetId(Construction.CurrentEra(sim).Id, out DefId era))
            {
                world.ReachedEra = era;
            }
        }
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{building} {id} level {level}: {state} done",
            LogField.Of("building", entity.ToString()), LogField.Of("id", def.Id), LogField.Of("level", building.Level),
            LogField.Of("state", Construction.NameOf(was)));
    }

    // Wave 5a: the builder's talent (TalentEffects.BuildPermille) takes extra ticks off the player's sites: over the ticks, value
    // thousandths of a tick more, spread evenly (deterministic, no fractions kept).
    private static int ExtraBuildTicks(Simulation sim, in Building building)
    {
        if (building.Settlement != Building.PlayerSettlement)
        {
            return 0;
        }

        int extra = Heroes.ChiefRules.Effect(sim, TalentEffects.BuildPermille);
        return extra <= 0 ? 0 : (int)(((sim.Tick + 1) * extra / 1000) - (sim.Tick * extra / 1000));
    }

    // Takes a cost that Construction.CanPay accepted: the backpack first, then the available storages in entity order.
    internal static void Spend(Simulation sim, IReadOnlyList<ItemAmountDef> cost)
    {
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        foreach (ItemAmountDef entry in cost)
        {
            sim.Content.TryGetId(entry.Item, out DefId item);
            if (Treasury.IsGold(sim.Content, item))
            {
                // Wave 3 (К13): a gold cost comes out of the treasury (it books the ledger itself).
                Treasury.Pay(sim, entry.Count);
                continue;
            }

            world.Ledger.Add(LedgerFlow.Spent, item, entry.Count);
            int left = entry.Count;
            if (hero != EntityId.None && world.Inventories.Has(hero))
            {
                ref Inventory backpack = ref world.Inventories.Get(hero);
                backpack = backpack.Remove(item, left, out int removed);
                left -= removed;
            }

            ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
            for (int i = 0; i < owners.Length && left > 0; i++)
            {
                left -= Storages.Withdraw(sim, owners[i], item, left);
            }

            if (left > 0)
            {
                throw new InvalidOperationException($"Spent a cost that cannot be paid: {left} {entry.Item} missing.");
            }
        }
    }

    internal static void AddSlots(Simulation sim, List<ItemAmountDef> items, Inventory inventory)
    {
        foreach (ItemSlot slot in inventory.Backpack)
        {
            if (!slot.IsEmpty)
            {
                items.Add(new ItemAmountDef(sim.Content.Get(slot.Item).Id, slot.Count));
            }
        }
    }

    // Counts a refund in the ledger (items that come back into the economy) and returns it.
    private static IReadOnlyList<ItemAmountDef> Refund(Simulation sim, IReadOnlyList<ItemAmountDef> refund)
    {
        foreach (ItemAmountDef entry in refund)
        {
            sim.Content.TryGetId(entry.Item, out DefId item);
            sim.World!.Ledger.Add(LedgerFlow.Refunded, item, entry.Count);
        }

        return refund;
    }

    // Puts items into the main storages with room (entity order, in units), then the hero's backpack;
    // returns what did not fit (E6), one entry per item in first-appearance order. What does not fit is lost (ledger).
    internal static List<ItemAmountDef> Deliver(Simulation sim, IReadOnlyList<ItemAmountDef> items)
    {
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        var lost = new List<ItemAmountDef>();
        foreach (ItemAmountDef entry in items)
        {
            sim.Content.TryGetId(entry.Item, out DefId item);
            if (Treasury.IsGold(sim.Content, item))
            {
                // Wave 3: refunded gold goes back into the treasury, never into a storage.
                Treasury.Restore(sim, entry.Count);
                continue;
            }

            int stackSize = sim.Content.Get<ItemDef>(item).StackSize;
            int left = entry.Count - Storages.DeliverToStorages(sim, item, entry.Count);
            if (left > 0 && hero != EntityId.None && world.Inventories.Has(hero))
            {
                ref Inventory backpack = ref world.Inventories.Get(hero);
                backpack = backpack.Add(item, left, stackSize, out int added);
                left -= added;
            }

            if (left > 0)
            {
                world.Ledger.Add(LedgerFlow.Lost, item, left);
                int index = lost.FindIndex(l => string.Equals(l.Item, entry.Item, StringComparison.Ordinal));
                if (index < 0)
                {
                    lost.Add(new ItemAmountDef(entry.Item, left));
                }
                else
                {
                    lost[index] = lost[index] with { Count = lost[index].Count + left };
                }
            }
        }

        return lost;
    }

    // Frees the footprint and destroys the entity (with its stock) at once, a waiting site leaving the queue and a pinned building
    // losing its pin (a save holds living entities only); see the class remarks.
    private static void Remove(Simulation sim, GameWorld world, EntityId entity, Building building, BuildingDef def)
    {
        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        Release(world, entity, building.X, building.Y, width, height, 0, 0, 0, 0);
        Blueprints.Remove(world, entity);
        world.PinnedBuildingList.Remove(entity);
        sim.Entities.Destroy(entity);
    }

    // True when some level of the building is a fortification (its finishing, moving or removal moves the raise layer).
    private static bool IsFortification(BuildingDef def) => def.Levels.Any(l => l.Defense is not null);

    private static void RefreshWalls(Simulation sim, GameWorld world, BuildingDef def)
    {
        if (IsFortification(def))
        {
            world.Walls.Refresh(sim);
        }
    }

    // `keepTrees`: a site that is cleared first keeps the grown trees under it for its residents to fell (step 3a).
    private static void Occupy(GameWorld world, EntityId entity, int x, int y, int width, int height, bool keepTrees = false)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (!world.Tiles.TryOccupy(tx, ty, entity, keepTrees) && world.Tiles.GetOccupant(tx, ty) != entity)
                {
                    throw new InvalidOperationException($"Tile {tx},{ty} is occupied; the placement check should have refused it.");
                }
            }
        }
    }

    // Frees the entity's tiles of the first rectangle that are not in the second (keep) rectangle.
    private static void Release(GameWorld world, EntityId entity, int x, int y, int width, int height, int keepX, int keepY, int keepWidth, int keepHeight)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                bool kept = tx >= keepX && tx < keepX + keepWidth && ty >= keepY && ty < keepY + keepHeight;
                if (!kept)
                {
                    world.Tiles.Release(tx, ty, entity);
                }
            }
        }
    }

    internal static bool HasOtherBuiltStorage(Simulation sim, GameWorld world, EntityId entity)
    {
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (owners[i] != entity && buildings[i].Settlement == Building.PlayerSettlement && buildings[i].State != BuildingState.Constructing
                && Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i])))
            {
                return true;
            }
        }

        return false;
    }

    private static int CountSettlementBuildings(GameWorld world)
    {
        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Settlement == Building.PlayerSettlement ? 1 : 0;
        }

        return count;
    }

    private static void Report(Simulation sim, string command, BuildResult result, EntityId entity, string? buildingId, int x, int y,
        IReadOnlyList<ItemAmountDef>? lost = null, int upgraded = 0, int missing = 0)
    {
        lost ??= [];
        sim.World!.AddBuildingEvent(sim.Tick, command, result, entity, buildingId ?? string.Empty, x, y, lost, upgraded, missing);
        int lostCount = lost.Sum(l => l.Count);
        sim.Log.Write(sim.Tick, lostCount > 0 ? LogLevel.Warning : LogLevel.Info, LogCategory,
            "{command} {id} at {x},{y} ({building}): {result}{lost}",
            LogField.Of("command", command), LogField.Of("id", buildingId ?? string.Empty), LogField.Of("x", x), LogField.Of("y", y),
            LogField.Of("building", entity.ToString()), LogField.Of("result", Construction.NameOf(result)),
            LogField.Of("lost", lostCount > 0 ? "; lost " + string.Join(", ", lost.Select(l => $"{l.Count} {l.Item}")) : string.Empty));
    }

    private static bool TryGetWorld(Simulation sim, string kind, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameWorld? world)
    {
        world = sim.World;
        if (world is null)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: the simulation has no world", LogField.Of("kind", kind));
        }

        return world is not null;
    }

    private static bool TryGetBuilding(Simulation sim, string kind, EntityId entity, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameWorld? world,
        out Building building, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BuildingDef? def)
    {
        building = default;
        def = null;
        if (!TryGetWorld(sim, kind, out world))
        {
            return false;
        }

        if (!world.Buildings.TryGet(entity, out building))
        {
            Report(sim, kind, BuildResult.NotABuilding, entity, null, -1, -1);
            world = null;
            return false;
        }

        def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            // Slice C6: a faction camp's buildings take no orders of the player.
            Report(sim, kind, BuildResult.ForeignTerritory, entity, def.Id, building.X, building.Y);
            world = null;
            def = null;
            return false;
        }

        return true;
    }
}
