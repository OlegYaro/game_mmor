using Core.Battle;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Raids;
using Core.Residents;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The city's side of the battle port (iteration 2, Б21, step 3a-6, 03_combat_design §17.4 and §17.9, ADR 0038): the one way the battle
/// modules touch the storages, the treasury, the jobs and the residents' records. Every call changes the world at once, exactly as the
/// battle code did it before the port (the same storages in the same order, the same economy ledger flows), and, while a battle theatre
/// covers the place, writes its line in the theatre's ledger (<see cref="BattleRules"/>): the city's calls go to the open defence, the
/// plunder brought home to the open assault, a building's damage to the theatre of its settlement. Nothing rolls; entity order throughout.
/// One port per simulation (<see cref="BattleRules.City"/>).
/// </summary>
public sealed class CityPort : IBattleCity
{
    private const string LogCategory = "battle";
    private readonly Simulation _sim;
    private long _walledTick = -1;
    private WalledArea? _walled;

    /// <summary>The port of <paramref name="sim"/>'s city.</summary>
    public CityPort(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        _sim = sim;
    }

    private GameWorld World => _sim.World ?? throw new InvalidOperationException("The battle port needs a game world.");

    /// <inheritdoc />
    public bool TryTakeLoot(EntityId raider, EntityId storage, out ItemSlot taken)
    {
        GameWorld world = World;
        taken = default;
        int load = _sim.Content.Raids.LootPerFighter;
        if (!world.Inventories.Has(raider))
        {
            world.Inventories.Add(raider, Inventory.Create(1, 0));
        }

        if (load <= 0 || !Storages.IsAvailableStorage(_sim, storage) || !MostValuable(storage, load, out DefId item, out int count))
        {
            return false;
        }

        // Step 2 wave 2.3г: one load of the good worth the most, at most LootPerFighter items, into the raider's one pack slot.
        ref Inventory pack = ref world.Inventories.Get(raider);
        int fits = Math.Min(count, pack.SpaceFor(item, load));
        if (fits <= 0)
        {
            return false;
        }

        int took = Storages.Withdraw(_sim, storage, item, fits);
        pack = pack.Add(item, took, load, out _);
        taken = new ItemSlot(item, took);
        Write(BattleRules.CityTheatre(world), BattleLedgerKind.LootTaken, raider, storage, item, took);
        return took > 0;
    }

    /// <inheritdoc />
    public int ReturnLoot(EntityId storage, ItemSlot stack)
    {
        if (stack.IsEmpty)
        {
            return 0;
        }

        int kept = Treasury.IsGold(_sim.Content, stack.Item) ? Treasury.Restore(_sim, stack.Count) : Store(stack.Item, stack.Count);
        if (kept < stack.Count)
        {
            World.Ledger.Add(LedgerFlow.Lost, stack.Item, stack.Count - kept);
        }

        Write(BattleRules.CityTheatre(World), BattleLedgerKind.LootReturned, EntityId.None, storage, stack.Item, kept);
        return kept;
    }

    /// <inheritdoc />
    public int TakeGold(EntityId raider, int wanted)
    {
        GameWorld world = World;
        if (wanted <= 0 || !Treasury.TryGetGold(_sim.Content, out DefId item))
        {
            return 0;
        }

        if (!world.Inventories.Has(raider))
        {
            world.Inventories.Add(raider, Inventory.Create(1, 0));
        }

        ref Inventory pack = ref world.Inventories.Get(raider);
        int stackSize = _sim.Content.Get<ItemDef>(item).StackSize;
        int gold = Math.Min(Math.Min(wanted, world.Treasury), pack.SpaceFor(item, stackSize));
        if (gold <= 0)
        {
            return 0;
        }

        Treasury.Steal(_sim, gold);
        pack = pack.Add(item, gold, stackSize, out _);
        Write(BattleRules.CityTheatre(world), BattleLedgerKind.GoldTaken, raider, EntityId.None, item, gold);
        return gold;
    }

    /// <inheritdoc />
    public int Deliver(DefId item, int count)
    {
        GameWorld world = World;
        if (count <= 0)
        {
            return 0;
        }

        int stored = Storages.DeliverToStorages(_sim, item, count);
        int carried = 0;
        EntityId hero = world.HeroEntity;
        if (stored < count && hero != EntityId.None && world.Inventories.Has(hero))
        {
            ref Inventory backpack = ref world.Inventories.Get(hero);
            backpack = backpack.Add(item, count - stored, _sim.Content.Get<ItemDef>(item).StackSize, out carried);
        }

        world.Ledger.Add(LedgerFlow.Found, item, stored + carried);
        int lost = count - stored - carried;
        if (lost > 0)
        {
            _sim.Log.Write(_sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Plunder: {lost} {item} found no room and are lost",
                LogField.Of("lost", lost), LogField.Of("item", _sim.Content.Get(item).Id));
        }

        Write(BattleRules.AssaultTheatre(world), BattleLedgerKind.Delivered, EntityId.None, EntityId.None, item, stored + carried);
        return stored + carried;
    }

    /// <inheritdoc />
    public int DeliverGold(int gold)
    {
        if (gold <= 0)
        {
            return 0;
        }

        // Wave 1b (ECO-012): the camp's treasury goes into the settlement's.
        int added = Treasury.Add(_sim, gold, LedgerFlow.Found);
        Treasury.TryGetGold(_sim.Content, out DefId item);
        Write(BattleRules.AssaultTheatre(World), BattleLedgerKind.Delivered, EntityId.None, EntityId.None, item, added);
        return added;
    }

    /// <inheritdoc />
    public int TakeSupplies(DefId item, int wanted)
    {
        GameWorld world = World;
        int taken = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && taken < wanted; i++)
        {
            if (!Construction.IsAvailableStorage(world, owners[i], buildings[i]))
            {
                continue;
            }

            ref Inventory stock = ref world.Inventories.Get(owners[i]);
            stock = stock.Remove(item, Math.Min(wanted - taken, stock.Count(item)), out int removed);
            taken += removed;
        }

        if (taken > 0)
        {
            Write(BattleRules.AssaultTheatre(world), BattleLedgerKind.SuppliesTaken, EntityId.None, EntityId.None, item, taken);
        }

        return taken;
    }

    /// <inheritdoc />
    public int ReturnSupplies(DefId item, int count)
    {
        if (count <= 0)
        {
            return 0;
        }

        int stored = Storages.DeliverToStorages(_sim, item, count);
        if (stored < count)
        {
            World.Ledger.Add(LedgerFlow.Lost, item, count - stored);
        }

        Write(BattleRules.AssaultTheatre(World), BattleLedgerKind.SuppliesReturned, EntityId.None, EntityId.None, item, stored);
        return stored;
    }

    /// <inheritdoc />
    public void Shelter(bool sheltered)
    {
        GameWorld world = World;
        if (sheltered)
        {
            ShelterVillagers(world);
        }
        else
        {
            BackToWork(world);
        }

        if (BattleRules.CityTheatre(world) is { } theatre && theatre.Ledger.LastShelter != (sheltered ? 1 : 0))
        {
            Write(theatre, BattleLedgerKind.Shelter, EntityId.None, EntityId.None, default, sheltered ? 1 : 0);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<EntityId> DraftMilitia(int count)
    {
        GameWorld world = World;
        if (count <= 0 || _sim.Content.Combat.Militia is not { } rules)
        {
            return [];
        }

        List<EntityId> candidates = AlarmRules.MilitiaCandidates(_sim, world, rules);
        List<EntityId> called = candidates.GetRange(0, Math.Min(count, candidates.Count));
        BattleTheatre? theatre = BattleRules.CityTheatre(world);
        foreach (EntityId member in called.OrderBy(e => e.Index))
        {
            // Out of the shelter or off the job; the workplace (the work crew) is kept, so the member goes back to it (03 §17.7).
            ref Resident resident = ref world.Residents.Get(member);
            if (resident.State == ResidentState.Sheltering)
            {
                world.Movers.Get(member) = world.Movers.Get(member).Halt();
            }

            JobRules.HoldForCombat(_sim, world, member, _sim.Tick);
            world.CombatOrders.Remove(member);
            resident = resident with { State = ResidentState.Defending };
            SetSheltered(world, member, false);
            Write(theatre, BattleLedgerKind.Drafted, member, EntityId.None, default, 1);
        }

        return called;
    }

    /// <inheritdoc />
    public void ReleaseMilitia(IReadOnlyList<EntityId> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        GameWorld world = World;
        BattleTheatre? theatre = BattleRules.CityTheatre(world);
        foreach (EntityId member in members)
        {
            // It loses its order; with the alarm off it stops, steps down from a wall and is free for its own work again (its work
            // crew was never touched), with the alarm on the alarm shelters it in its next tick (it is a villager again).
            world.CombatOrders.Remove(member);
            Write(theatre, BattleLedgerKind.Released, member, EntityId.None, default, 1);
            if (world.Combat.Alarm.On || !world.Residents.Has(member))
            {
                continue;
            }

            world.Movers.Get(member) = world.Movers.Get(member).Halt();
            Posts.StepDown(_sim, world, member);
            ref Resident resident = ref world.Residents.Get(member);
            if (resident.State != ResidentState.Idle)
            {
                resident = resident with { State = ResidentState.Idle };
            }
        }
    }

    /// <inheritdoc />
    public void DamageBuilding(EntityId building, int amount, HitKind cause)
    {
        GameWorld world = World;
        int dealt = Siege.Fortifications.Damage(_sim, building, amount, EntityId.None);
        if (dealt <= 0 || !world.Buildings.TryGet(building, out Building b))
        {
            return;
        }

        int left = world.Durabilities.TryGet(building, out Siege.Durability d) ? d.Hp : 0;
        BattleTheatre? theatre = b.Settlement == Building.PlayerSettlement ? BattleRules.CityTheatre(world) : BattleRules.AssaultTheatre(world, b.Settlement);
        if (theatre is not null)
        {
            theatre.Ledger.Add(new BattleLedgerLine(_sim.Tick, BattleLedgerKind.BuildingHit, building, EntityId.None, default, dealt, left, BattleSide.Defender, cause,
                string.Empty));
        }
    }

    /// <inheritdoc />
    public string NameOf(EntityId entity) =>
        World.Residents.TryGet(entity, out Resident resident) ? ResidentRules.NameOf(_sim.Content, resident) : string.Empty;

    /// <inheritdoc />
    public bool IsResident(EntityId entity) => World.Residents.Has(entity);

    /// <inheritdoc />
    public bool IsCalledToArms(EntityId entity) =>
        World.Residents.TryGet(entity, out Resident resident) && (resident.State == ResidentState.Defending || AlarmRules.IsCampaignMilitia(_sim, entity));

    /// <inheritdoc />
    public bool IsAway(EntityId entity) => World.Residents.TryGet(entity, out Resident resident) && resident.State == ResidentState.Travelling;

    /// <inheritdoc />
    public EntityId HomeBarracksOf(EntityId entity) => World.Residents.TryGet(entity, out Resident resident) ? resident.HomeBarracks : EntityId.None;

    /// <inheritdoc />
    public bool IsSoldierInDebt(EntityId entity) => ArmyMorale.IsSoldierInDebt(_sim, entity);

    /// <inheritdoc />
    public bool IsStorage(EntityId building) => Storages.IsAvailableStorage(_sim, building);

    /// <inheritdoc />
    public bool IsField(EntityId building) =>
        World.Buildings.TryGet(building, out Building b) && b.State == BuildingState.Active && b.Settlement == Building.PlayerSettlement
        && GoodLand.IsField(Construction.DefOf(_sim.Content, b));

    // Villagers to the shelters (the alarm's part of 03 §17.2 «Расстановка»): a villager — unless everyone is called to arms or it
    // stands in the militia — and a unit that never fights leaves its job and walks to its shelter; it is inside once it stands still.
    private void ShelterVillagers(GameWorld world)
    {
        ContentCatalog content = _sim.Content;
        MilitiaState? militia = world.Combat.Militia;

        // Nothing below adds or removes residents, so the store can be walked in place.
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Resident resident = world.Residents.Get(entity);

            // Step 3b, wave 3б.11 (A2-19): one off the map (with the hero's travel, or carried off by a raid) has no shelter to walk to here.
            if (resident.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Travelling || !world.Combatants.TryGet(entity, out Combatant c))
            {
                continue;
            }

            // Iteration 2 (Б11): a villager going with the campaign stays with it.
            bool member = (militia is not null && militia.Contains(entity)) || AlarmRules.IsCampaignMilitia(_sim, entity);
            if (content.Get<UnitDef>(c.Unit).Flees || (!member && Combatants.IsVillager(_sim, entity)))
            {
                ShelterResident(world, entity, resident);
            }
        }
    }

    // The alarm is over: the sheltered and the defenders become idle and go back to their work.
    private static void BackToWork(GameWorld world)
    {
        foreach (EntityId entity in world.Residents.Entities.ToArray())
        {
            ref Resident resident = ref world.Residents.Get(entity);
            if (resident.State is not (ResidentState.Sheltering or ResidentState.Sheltered or ResidentState.Defending))
            {
                continue;
            }

            if (resident.State == ResidentState.Sheltering)
            {
                ref Mover mover = ref world.Movers.Get(entity);
                mover = mover.Halt();
            }

            resident = resident with { State = ResidentState.Idle };
            SetSheltered(world, entity, false);
        }
    }

    // Step 3a, wave 3а.5 (A1-26): true when the building stands in the posad; the walled area is worked out once a tick.
    private bool InPosad(Building building)
    {
        if (_walledTick != _sim.Tick)
        {
            (_walledTick, _walled) = (_sim.Tick, Enclosure.Walled(_sim));
        }

        return Enclosure.InPosad(_sim, _walled, building);
    }

    // A villager walks to its shelter and is inside once it stands still.
    private void ShelterResident(GameWorld world, EntityId entity, Resident resident)
    {
        if (resident.State == ResidentState.Sheltered)
        {
            return;
        }

        if (resident.State == ResidentState.Sheltering)
        {
            if (!world.Movers.Get(entity).IsMoving)
            {
                SetState(world, entity, ResidentState.Sheltered);
                SetSheltered(world, entity, true);
            }

            return;
        }

        JobRules.HoldForCombat(_sim, world, entity, _sim.Tick);
        world.CombatOrders.Remove(entity);
        Position p = _sim.Positions.Get(entity);
        EntityId shelter = ShelterOf(world, resident.Home, p.TileX, p.TileY);
        if (shelter != EntityId.None)
        {
            int door = RaidParty.ApproachTile(_sim.Content, world, AgentMovement.SideOf(world, entity), world.Buildings.Get(shelter), p.TileX, p.TileY);
            if (door >= 0 && AgentMovement.Distance(p.TileX, p.TileY, door % world.Size, door / world.Size) > 1
                && AgentMovement.TryPlan(_sim, world, entity, door, 1, sprint: false, out Mover planned) && planned.IsMoving)
            {
                world.Movers.Get(entity) = planned;
                SetState(world, entity, ResidentState.Sheltering);
                return;
            }
        }

        ref Mover mover = ref world.Movers.Get(entity);
        mover = mover.Halt();
        SetState(world, entity, mover.IsMoving ? ResidentState.Sheltering : ResidentState.Sheltered);
        SetSheltered(world, entity, !mover.IsMoving);
    }

    // The resident's home, the settlement center or a finished outpost of the player (P-58), whichever is nearest (squared distance to
    // the footprint; ties: the home, then the center, then the lower outpost). Step 3a, wave 3а.5 (A1-26): a home in the posad (outside the
    // walls) is no shelter — the posad's folk hide behind the walls.
    private EntityId ShelterOf(GameWorld world, EntityId home, int x, int y)
    {
        EntityId center = Construction.FindCenter(_sim);
        bool hasHome = home != EntityId.None && world.Buildings.TryGet(home, out Building homeBuilding) && !InPosad(homeBuilding);
        EntityId best = hasHome ? home : center;
        long bestDistance = best == EntityId.None ? long.MaxValue : Storages.DistanceSquared(_sim.Content, world.Buildings.Get(best), x, y);
        if (hasHome && center != EntityId.None)
        {
            long toCenter = Storages.DistanceSquared(_sim.Content, world.Buildings.Get(center), x, y);
            if (toCenter < bestDistance)
            {
                (best, bestDistance) = (center, toCenter);
            }
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement || building.State == BuildingState.Constructing
                || !Outposts.IsOutpost(Construction.DefOf(_sim.Content, building)))
            {
                continue;
            }

            long toOutpost = Storages.DistanceSquared(_sim.Content, building, x, y);
            if (toOutpost < bestDistance)
            {
                (best, bestDistance) = (owners[i], toOutpost);
            }
        }

        return best;
    }

    // The good of the storage, not reserved, whose load (at most `load` items) is worth the most (count × the item's value,
    // RaidBalanceDef.Goods; ties to the first pile): its item and how many one raider takes.
    private bool MostValuable(EntityId storage, int load, out DefId item, out int count)
    {
        (item, count) = (default, 0);
        long value = 0;
        foreach (ItemSlot slot in World.Inventories.Get(storage).Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int available = Math.Min(load, Math.Min(slot.Count, Storages.AvailableFrom(_sim, storage, slot.Item)));
            long worth = (long)available * (_sim.Content.Raids.GoodsOf(_sim.Content.Get(slot.Item).Id)?.Value ?? 1);
            if (available > 0 && worth > value)
            {
                (item, count, value) = (slot.Item, available, worth);
            }
        }

        return count > 0;
    }

    // Puts `count` of `item` into the main storages; returns how many were kept (step 2 wave 2.3г: no yard takes the rest).
    private int Store(DefId item, int count) => Storages.DeliverToStorages(_sim, item, count);

    private void Write(BattleTheatre? theatre, BattleLedgerKind kind, EntityId subject, EntityId other, DefId item, int count)
    {
        if (theatre is not null && (count > 0 || kind is BattleLedgerKind.Shelter))
        {
            theatre.Ledger.Add(new BattleLedgerLine(_sim.Tick, kind, subject, other, item, count, 0, BattleSide.Defender, HitKind.Melee, string.Empty));
        }
    }

    private static void SetState(GameWorld world, EntityId entity, ResidentState state)
    {
        ref Resident resident = ref world.Residents.Get(entity);
        if (resident.State != state)
        {
            resident = resident with { State = state };
        }
    }

    private static void SetSheltered(GameWorld world, EntityId entity, bool on)
    {
        if (!world.Combatants.Has(entity))
        {
            return;
        }

        ref Combatant c = ref world.Combatants.Get(entity);
        CombatantConditions flags = on ? c.Flags | CombatantConditions.Sheltered : c.Flags & ~CombatantConditions.Sheltered;
        if (flags != c.Flags)
        {
            c = c with { Flags = flags, Target = on ? EntityId.None : c.Target };
        }
    }
}
