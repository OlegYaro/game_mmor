using System.Runtime.CompilerServices;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.Siege;

namespace Core.Raids;

/// <summary>
/// A raid party on the map (FR-WAR-05, FR-WAR-16, G5, ADR 0014; slice C3): the <c>raid</c> system's part for the parties.
/// Its fighters get their objective, fight on contact (the <c>combat</c> system does the fighting: an objective order
/// engages enemies within <see cref="CombatBalanceDef.ContactTiles"/>), retreat with loot and leave the map at the entry
/// tile; the party then walks home on the strategic layer (<see cref="RaidParty"/>).
/// </summary>
/// <remarks>
/// <para><b>Objective.</b> <see cref="ISiegeHooks.PlanAssault"/> names the objective tile (a gate, slice C4); without a plan
/// (no walls) the fighters spread over the meeting tiles next to the settlement center, nearest to the entry first. A
/// fighter without an order gets an <see cref="CombatOrderKind.Objective"/> order; at most <see cref="OrdersPerTick"/> a
/// tick over all parties, in entity order, so the paths of a large party are planned over a few ticks.</para>
/// <para><b>Retreat.</b> A party retreats once its living fighters are at most
/// <see cref="RaidBalanceDef.RetreatAtPermille"/> of those that came, once it has been on the map for
/// <see cref="RaidBalanceDef.MaxSiegeTicks"/>, or once no defender is left (no fighter of the player that can fight is on
/// the map) and one of its fighters stands at its objective. Retreating, every fighter walks to the nearest storage of the
/// settlement within <see cref="RaidBalanceDef.LootRadiusTiles"/> that holds something it may take, takes
/// <see cref="RaidBalanceDef.StacksPerFighter"/> stacks (the first filled slots in storage order, what is not reserved),
/// walks to the entry tile and leaves the map; a fighter that cannot get there leaves at once. A retreating fighter does
/// not fight. The loot leaves the economy (<see cref="LedgerFlow.Lost"/>) when its carrier leaves the map or dies. After
/// twice <see cref="RaidBalanceDef.MaxSiegeTicks"/> on the map the rest leaves at once. The ways of the retreat are searched
/// within the same budget of <see cref="OrdersPerTick"/> a tick; a fighter waiting for its way stands still.</para>
/// <para><b>End.</b> A party with no fighter left on the map has ended: the faction cools down for
/// <see cref="RaidBalanceDef.CooldownTicks"/>; the survivors (the fighters that left) walk home, a party without survivors
/// is gone.</para>
/// <para>No random numbers: every choice has a full key (distance, then entity index or tile index).</para>
/// </remarks>
public static class RaidTactics
{
    /// <summary>
    /// Path searches for the parties' fighters per tick over all parties: objective orders and the ways of the retreat (an
    /// engine budget that keeps a party of forty from searching forty paths in one tick, not balance).
    /// </summary>
    public const int OrdersPerTick = 4;

    private const int Permille = 1000;

    // Presentation only (events): stacks carried off per party since it began to retreat. Not saved, not hashed.
    private static readonly ConditionalWeakTable<GameWorld, Dictionary<int, int>> _loot = [];

    /// <summary>True while a party (any) is on the map: engaged or retreating.</summary>
    public static bool AnyOnMap(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.State is PartyState.Engaged or PartyState.Retreating)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The fighters of party <paramref name="party"/> on the map, in entity order.</summary>
    public static List<EntityId> MembersOf(GameWorld world, int party)
    {
        ArgumentNullException.ThrowIfNull(world);
        var members = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.PartyMembers.Entities;
        Span<PartyMember> values = world.PartyMembers.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Party == party)
            {
                members.Add(owners[i]);
            }
        }

        return members;
    }

    /// <summary>
    /// True when the player has a defender on the map: a fighter of the player's faction that can fight (alive, not down,
    /// not in a shelter) and whose unit does not flee (a soldier or the hero; a villager only while it defends, called to arms).
    /// </summary>
    public static bool HasDefenders(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction == FactionIds.Player && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && sim.Positions.Has(owners[i]) && !sim.Content.Get<UnitDef>(c.Unit).Flees
                && (!Combatants.IsVillager(sim, owners[i]) || world.Residents.Get(owners[i]).State == Residents.ResidentState.Defending))
            {
                // A villager defends only when called to arms (24.10.2026); its club alone does not hold a raid.
                return true;
            }
        }

        return false;
    }

    /// <summary>The <c>raid</c> system's part for the parties on the map (see the class remarks), in party order.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        int budget = OrdersPerTick;
        int defenders = -1;
        for (int i = 0; i < parties.Count; i++)
        {
            PartyRecord party = parties[i];
            if (party.State is not (PartyState.Engaged or PartyState.Retreating) || party.Kind == PartyKind.Player)
            {
                continue; // the player's own raid is PlayerRaidRules' (slice C6)
            }

            List<EntityId> members = MembersOf(world, party.Id);
            if (members.Count == 0)
            {
                if (Finish(sim, world, i))
                {
                    i--;
                }

                continue;
            }

            if (party.State == PartyState.Engaged)
            {
                budget = GiveObjectives(sim, world, party, members, budget);
                string? why = RetreatReason(sim, world, party, members, ref defenders);
                if (why is not null)
                {
                    StartRetreat(sim, world, i, members, why);
                }

                continue;
            }

            RaidBalanceDef raids = sim.Content.Raids;
            bool overdue = sim.Tick >= party.ArriveTick + (2L * raids.MaxSiegeTicks);
            foreach (EntityId member in members)
            {
                if (overdue)
                {
                    Leave(sim, world, i, member);
                }
                else
                {
                    RetreatStep(sim, world, i, member, ref budget);
                }
            }
        }
    }

    /// <summary>
    /// Turns party <paramref name="partyId"/> (engaged on the player's map) to retreat with its loot (see the class remarks).
    /// False when it is not engaged.
    /// </summary>
    internal static bool BeginRetreat(Simulation sim, GameWorld world, int partyId)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        for (int i = 0; i < parties.Count; i++)
        {
            if (parties[i].Id == partyId && parties[i].State == PartyState.Engaged)
            {
                StartRetreat(sim, world, i, MembersOf(world, partyId), "ordered");
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Party <paramref name="index"/> (of the table) has no fighter left on the map: the faction cools down; the survivors
    /// (the fighters that left the map while retreating) walk home, otherwise the party is beaten and removed. True when
    /// the record was removed.
    /// </summary>
    internal static bool Finish(Simulation sim, GameWorld world, int index)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        PartyRecord party = parties[index];
        RaidBalanceDef raids = sim.Content.Raids;
        List<FactionState> states = world.Factions.StatesList;
        for (int s = 0; s < states.Count; s++)
        {
            if (states[s].Faction == party.Faction)
            {
                states[s] = states[s] with
                {
                    Anger = 0,
                    CycleThreshold = FactionTable.NoThreshold,
                    CooldownUntilTick = sim.Tick + raids.CooldownTicks,
                    LastRaidEndTick = sim.Tick,
                };
            }
        }

        int stacks = 0;
        if (_loot.TryGetValue(world, out Dictionary<int, int>? loot) && loot.Remove(party.Id, out int carried))
        {
            stacks = carried;
        }

        CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, party.EntryTile);
        if (party.State == PartyState.Retreating && party.Composition.Count > 0)
        {
            long home = sim.Tick + RaidParty.TravelTicks(sim, world, party.Source, party.EntryTile);
            parties[index] = party with { State = PartyState.Returning, ReturnTick = home };
            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRetreated, party.Faction, party.Source, string.Empty, party.Id, stacks, direction, 0);
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {id} of {faction} left with {stacks} stacks; {survivors} survivors walk home",
                LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)), LogField.Of("stacks", stacks),
                LogField.Of("survivors", RaidParty.CountOf(party.Composition)));
            return false;
        }

        parties.RemoveAt(index);
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidDefeated, party.Faction, party.Source, string.Empty, party.Id, stacks, direction, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {id} of {faction} is beaten: no fighter got away",
            LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)));
        return true;
    }

    /// <summary>
    /// The loot of <paramref name="entity"/> (a raider that dies or leaves the map) leaves the economy: every item it carries
    /// is counted <see cref="LedgerFlow.Lost"/>. Nothing for an entity without an inventory.
    /// </summary>
    internal static void LoseLoot(Simulation sim, GameWorld world, EntityId entity)
    {
        if (world.Heroes.Has(entity) || !world.Inventories.TryGet(entity, out Inventory carried))
        {
            return;
        }

        foreach (ItemSlot slot in carried.Backpack)
        {
            if (!slot.IsEmpty)
            {
                world.Ledger.Add(LedgerFlow.Lost, slot.Item, slot.Count);
            }
        }
    }

    /// <summary>
    /// Tiles the fighters of <paramref name="party"/> head for: the objective of <see cref="ISiegeHooks.PlanAssault"/>, or the
    /// meeting tiles next to the settlement center by squared distance to the entry tile (ties by tile index). Empty without
    /// a center.
    /// </summary>
    public static IReadOnlyList<int> ObjectiveTiles(Simulation sim, GameWorld world, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        AssaultPlan plan = world.SiegeHooks.PlanAssault(sim, party.Id, party.EntryTile);
        if (plan.ObjectiveTile >= 0)
        {
            return [plan.ObjectiveTile];
        }

        int size = world.Size;
        int ex = party.EntryTile % size;
        int ey = party.EntryTile / size;
        var tiles = new List<int>(Arrivals.MeetingTiles(sim));
        tiles.Sort((a, b) =>
        {
            long da = Squared((a % size) - ex, (a / size) - ey);
            long db = Squared((b % size) - ex, (b / size) - ey);
            return da != db ? da.CompareTo(db) : a.CompareTo(b);
        });
        return tiles;
    }

    // Fighters without an order get their objective, within the tick's budget; returns the budget left.
    private static int GiveObjectives(Simulation sim, GameWorld world, PartyRecord party, List<EntityId> members, int budget)
    {
        IReadOnlyList<int>? objectives = null;
        EntityId target = EntityId.None;
        for (int k = 0; k < members.Count && budget > 0; k++)
        {
            if (world.CombatOrders.Has(members[k]))
            {
                continue;
            }

            if (objectives is null)
            {
                objectives = ObjectiveTiles(sim, world, party);
                target = world.SiegeHooks.PlanAssault(sim, party.Id, party.EntryTile).ObjectiveBuilding;
            }

            if (objectives.Count == 0)
            {
                return budget;
            }

            CombatRules.SetOrder(sim, members[k], new CombatOrder(CombatOrderKind.Objective, objectives[k % objectives.Count], target,
                CombatStance.Aggressive, sim.Tick));
            budget--;
        }

        return budget;
    }

    // Why the engaged party turns back now, or null.
    private static string? RetreatReason(Simulation sim, GameWorld world, PartyRecord party, List<EntityId> members, ref int defenders)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        if ((long)members.Count * Permille <= (long)party.InitialCount * raids.RetreatAtPermille)
        {
            return "losses";
        }

        if (sim.Tick >= party.ArriveTick + raids.MaxSiegeTicks)
        {
            return "time";
        }

        int contact = sim.Content.Combat.ContactTiles;
        int size = world.Size;
        foreach (EntityId member in members)
        {
            if (!world.CombatOrders.TryGet(member, out CombatOrder order) || order.Kind != CombatOrderKind.Objective || order.Tile < 0
                || !sim.Positions.TryGet(member, out Position p)
                || AgentMovement.Distance(p.TileX, p.TileY, order.Tile % size, order.Tile / size) > contact)
            {
                continue;
            }

            if (defenders < 0)
            {
                defenders = HasDefenders(sim, world) ? 1 : 0;
            }

            return defenders == 0 ? "undefended" : null;
        }

        return null;
    }

    // The party turns back: every fighter gets a retreat order without a way yet (its path is planned within the tick's
    // budget by RetreatStep, so forty fighters do not search forty paths in one tick).
    private static void StartRetreat(Simulation sim, GameWorld world, int index, List<EntityId> members, string why)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        PartyRecord party = parties[index] with { State = PartyState.Retreating, Composition = [] };
        parties[index] = party;
        foreach (EntityId member in members)
        {
            Order(sim, world, member, new CombatOrder(CombatOrderKind.Retreat, -1, EntityId.None, CombatStance.Hold, sim.Tick), world.Movers.Get(member).Halt());
        }

        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {id} of {faction} retreats ({why}): {count} fighters left of {initial}",
            LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)), LogField.Of("why", why),
            LogField.Of("count", members.Count), LogField.Of("initial", party.InitialCount));
    }

    // One tick of a retreating fighter that stands still. Without a way yet it is sent to a storage to loot, else home; at
    // its storage it takes its loot and turns home; home, it leaves the map. Every path search takes one of the tick's
    // budget; without budget left the fighter waits a tick.
    private static void RetreatStep(Simulation sim, GameWorld world, int index, EntityId member, ref int budget)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (world.Movers.TryGet(member, out Mover mover) && mover.IsMoving)
        {
            return;
        }

        if (!world.CombatOrders.TryGet(member, out CombatOrder order) || order.Kind != CombatOrderKind.Retreat || order.Tile < 0)
        {
            if (budget > 0)
            {
                budget--;
                if (!TrySendToLoot(sim, world, member) && !SendHome(sim, world, party, member))
                {
                    Leave(sim, world, index, member);
                }
            }

            return;
        }

        Position p = sim.Positions.Get(member);
        int size = world.Size;
        if (order.Tile != party.EntryTile && order.Target != EntityId.None)
        {
            if (Storages.IsAvailableStorage(sim, order.Target) && AgentMovement.Distance(p.TileX, p.TileY, order.Tile % size, order.Tile / size) <= 1)
            {
                TakeLoot(sim, world, party, member, order.Target);
            }

            world.CombatOrders.Set(member, order with { Tile = party.EntryTile, Target = EntityId.None, IssuedTick = sim.Tick });
        }

        if (AgentMovement.Distance(p.TileX, p.TileY, party.EntryTile % size, party.EntryTile / size) <= 1)
        {
            Leave(sim, world, index, member);
            return;
        }

        if (budget > 0)
        {
            budget--;
            if (!SendHome(sim, world, party, member))
            {
                Leave(sim, world, index, member);
            }
        }
    }

    // Orders the fighter to the nearest storage with something to take within the loot radius; false when there is none
    // or it cannot get there.
    private static bool TrySendToLoot(Simulation sim, GameWorld world, EntityId member)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        if (raids.StacksPerFighter <= 0 || !sim.Positions.TryGet(member, out Position p))
        {
            return false;
        }

        long radius = (long)raids.LootRadiusTiles * raids.LootRadiusTiles;
        EntityId best = EntityId.None;
        int tile = -1;
        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!Storages.IsAvailableStorage(sim, owners[i]))
            {
                continue;
            }

            long distance = Storages.DistanceSquared(sim.Content, buildings[i], p.TileX, p.TileY);
            if (distance > radius || distance >= bestDistance || !FirstTakeable(sim, world, owners[i], out _, out _))
            {
                continue;
            }

            int approach = RaidParty.ApproachTile(sim.Content, world, AgentMovement.SideOf(world, member), buildings[i], p.TileX, p.TileY);
            if (approach >= 0)
            {
                (best, tile, bestDistance) = (owners[i], approach, distance);
            }
        }

        if (best == EntityId.None || !AgentMovement.TryPlan(sim, world, member, tile, 1, sprint: false, out Mover planned))
        {
            return false;
        }

        Order(sim, world, member, new CombatOrder(CombatOrderKind.Retreat, tile, best, CombatStance.Hold, sim.Tick), planned);
        return true;
    }

    // Orders the fighter to the entry tile; false when it cannot get there (it stands within a tile of it: true).
    private static bool SendHome(Simulation sim, GameWorld world, PartyRecord party, EntityId member)
    {
        if (!AgentMovement.TryPlan(sim, world, member, party.EntryTile, 1, sprint: false, out Mover planned))
        {
            return false;
        }

        Order(sim, world, member, new CombatOrder(CombatOrderKind.Retreat, party.EntryTile, EntityId.None, CombatStance.Hold, sim.Tick), planned);
        if (planned.IsMoving)
        {
            return true;
        }

        Position p = sim.Positions.Get(member);
        return AgentMovement.Distance(p.TileX, p.TileY, party.EntryTile % world.Size, party.EntryTile / world.Size) <= 1;
    }

    private static void Order(Simulation sim, GameWorld world, EntityId member, CombatOrder order, Mover planned)
    {
        world.CombatOrders.Set(member, order);
        world.Movers.Get(member) = planned;
        ref Combatant c = ref world.Combatants.Get(member);
        c = c with { Target = EntityId.None };
    }

    // The first filled slot of the storage with something not reserved: its item and how many may be taken.
    private static bool FirstTakeable(Simulation sim, GameWorld world, EntityId storage, out DefId item, out int count)
    {
        foreach (ItemSlot slot in world.Inventories.Get(storage).Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int available = Storages.AvailableFrom(sim, storage, slot.Item);
            if (available > 0)
            {
                item = slot.Item;
                count = Math.Min(slot.Count, available);
                return true;
            }
        }

        item = default;
        count = 0;
        return false;
    }

    // The fighter takes up to StacksPerFighter stacks out of the storage into its pack.
    private static void TakeLoot(Simulation sim, GameWorld world, PartyRecord party, EntityId member, EntityId storage)
    {
        int stacks = sim.Content.Raids.StacksPerFighter;
        if (!world.Inventories.Has(member))
        {
            world.Inventories.Add(member, Inventory.Create(stacks, 0));
        }

        Building building = world.Buildings.Get(storage);
        for (int s = 0; s < stacks && FirstTakeable(sim, world, storage, out DefId item, out int count); s++)
        {
            ref Inventory pack = ref world.Inventories.Get(member);
            int stackSize = sim.Content.Get<ItemDef>(item).StackSize;
            int fits = Math.Min(count, pack.SpaceFor(item, stackSize));
            if (fits <= 0)
            {
                break;
            }

            int taken = Storages.Withdraw(sim, storage, item, fits);
            pack = pack.Add(item, taken, stackSize, out _);
            Dictionary<int, int> loot = _loot.GetOrCreateValue(world);
            loot[party.Id] = loot.GetValueOrDefault(party.Id) + 1;
            string itemId = sim.Content.Get(item).Id;
            world.AddCombatEvent(sim.Tick, CombatEventKind.LootTaken, member, storage, itemId, string.Empty, building.X, building.Y);
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{member} of raid {id} takes {count} {item} from storage {storage}",
                LogField.Of("member", member.ToString()), LogField.Of("id", party.Id), LogField.Of("count", taken), LogField.Of("item", itemId),
                LogField.Of("storage", storage.ToString()));
        }
    }

    // The fighter leaves the map (through the buffer: the stores are being iterated): its loot is lost to the settlement and
    // it counts among the survivors that walk home.
    private static void Leave(Simulation sim, GameWorld world, int index, EntityId member)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        PartyRecord party = parties[index];
        LoseLoot(sim, world, member);
        DefId unit = world.Combatants.Get(member).Unit;
        var survivors = new List<PartyUnitCount>(party.Composition);
        int at = survivors.FindIndex(c => c.Unit == unit);
        if (at >= 0)
        {
            survivors[at] = survivors[at] with { Count = survivors[at].Count + 1 };
        }
        else
        {
            survivors.Add(new PartyUnitCount(unit, 1));
            survivors.Sort((a, b) => a.Unit.Value.CompareTo(b.Unit.Value));
        }

        parties[index] = party with { Composition = survivors };
        world.PartyMembers.Remove(member);
        sim.Buffer.Destroy(member);
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
