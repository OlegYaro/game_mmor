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
/// <para><b>Objective.</b> <see cref="ISiegeHooks.PlanAssault"/> names the objective tile (a gate, slice C4; the foot of the
/// first ladder for the habit «weak wall», wave 2) and the walls for ladders; without a plan (no walls) the fighters spread
/// over the meeting tiles next to the settlement center, nearest to the entry first. A fighter without an order that sets
/// up ladders carries one to every planned wall nobody carries to yet (a <see cref="CombatOrderKind.Move"/> order to its
/// foot, wave 2: before, the live raids planned ladders but never set them); on the foot it sets the ladder up, and once it
/// stands it joins the storm. Every other fighter without an order gets an <see cref="CombatOrderKind.Objective"/> order —
/// once a ladder of the party stands, towards the meeting tiles next to the center, over the wall; at most
/// <see cref="OrdersPerTick"/> a tick over all parties, in entity order, so the paths of a large party are planned over a
/// few ticks.</para>
/// <para><b>Retreat.</b> A party retreats once its living fighters are at most
/// <see cref="RaidBalanceDef.RetreatAtPermille"/> of those that came, once it has been on the map for
/// <see cref="RaidBalanceDef.MaxSiegeTicks"/>, or once no defender is left (no fighter of the player that can fight is on
/// the map) and one of its fighters stands at its objective. Retreating, every fighter walks to the target within
/// <see cref="RaidBalanceDef.LootRadiusTiles"/> where it finds the most value (wave 2, К5): a storage of the settlement by its
/// most valuable stack it may take (count × <see cref="RaidGoodsDef.Value"/>), or the settlement center while the raid may
/// still take gold of the treasury (<see cref="TreasuryLootDef"/>: a share of the treasury per raider, at most a share of the
/// treasury it found); ties to the nearer one, then entity order. It takes <see cref="RaidBalanceDef.StacksPerFighter"/>
/// stacks of the highest value (or its gold), walks to the entry tile and leaves the map; a fighter that cannot get there
/// leaves at once. A retreating fighter does not fight. The loot leaves the economy (<see cref="LedgerFlow.Lost"/>) when its
/// carrier leaves the map; when the carrier dies, the loot goes back into the storages and the treasury (MOT-021: kill the
/// thief, get the goods back). After twice <see cref="RaidBalanceDef.MaxSiegeTicks"/> on the map the rest leaves at once. The
/// ways of the retreat are searched within the same budget of <see cref="OrdersPerTick"/> a tick; a fighter waiting for its
/// way stands still.</para>
/// <para><b>Losses.</b> Every fighter of the party killed on the map counts in <see cref="PartyRecord.Fallen"/>; every resident
/// of the player it killed in <see cref="PartyRecord.ResidentsLost"/> (a soldier also in <see cref="PartyRecord.SoldiersLost"/>).</para>
/// <para><b>End.</b> A party with no fighter left on the map has ended: the faction cools down for
/// <see cref="RaidBalanceDef.CooldownTicks"/> (times the difficulty's interval) and adapts (<see cref="RaidDecision.Adapt"/>);
/// a raid the player broke (its fallen reached the retreat line) leaves trophies by the norm (<see cref="TrophiesDef"/>, К18)
/// and is announced as repelled (<see cref="FactionEventKind.RaidRepelled"/>, the hook of the glory of wave 5; wave 6: a share of its
/// fallen is taken captive, <see cref="CaptiveRules"/>); the survivors
/// (the fighters that left) walk home, a party without survivors is gone. Iteration 2 И4: every end is the table's
/// <see cref="FactionTable.LastRaid"/> (repelled or retreated), and the source camp is explored around by
/// <see cref="RaidBalanceDef.TrackRevealTiles"/>.</para>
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

    // The retreat of a party that stands at the settlement's center with no defender left (wave 5b: the center falls).
    private const string UndefendedReason = "undefended";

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
    /// not in a shelter) and whose unit does not flee and is no engine (a soldier or the hero; a villager only while it defends, called
    /// to arms; wave 5b-1: a ram holds nothing).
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
                && sim.Positions.Has(owners[i]) && sim.Content.Get<UnitDef>(c.Unit) is { Flees: false, StructuresOnly: false }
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
                CarryLadders(sim, world, party, members);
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
        int interval = Math.Max(1, raids.DifficultyOf(sim.Difficulty).IntervalPermille);
        List<FactionState> states = world.Factions.StatesList;
        for (int s = 0; s < states.Count; s++)
        {
            if (states[s].Faction == party.Faction)
            {
                (int adapt, long rest) = RaidDecision.Adapt(sim.Content, states[s].AdaptPermille, party);
                states[s] = states[s] with
                {
                    Anger = 0,
                    CycleThreshold = FactionTable.NoThreshold,
                    CooldownUntilTick = sim.Tick + ((long)raids.CooldownTicks * interval / Permille) + rest,
                    LastRaidEndTick = sim.Tick,
                    AdaptPermille = adapt,
                };
            }
        }

        int stacks = party.StacksTaken;
        CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, party.EntryTile);
        int fallen = RaidParty.CountOf(party.FallenList);
        bool repelled = party.InitialCount > 0 && (long)fallen * Permille >= (long)party.InitialCount * (Permille - raids.RetreatAtPermille);
        RecordLastRaid(sim, world, party, repelled ? RaidOutcome.Repelled : RaidOutcome.Retreated, fallen);
        if (repelled)
        {
            int trophies = LeaveTrophies(sim, world, party);
            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRepelled, party.Faction, party.Source, string.Empty, fallen, trophies, direction, 0);

            // Wave 5a: the glory of the defence is the chief's fame, and the raid leaves a trophy for the chief.
            Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.Raid);
            Heroes.GearRules.GiveTrophy(sim);
            Heroes.PartyRules.OnRaidRepelled(sim); // wave 5b: a milestone of the goal
            CaptiveRules.OnRaidRepelled(sim, world, party); // wave 6 (К18): a share of the fallen is taken captive
        }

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

    // Iteration 2 И4: the raid that just ended becomes the faction table's last raid, and the player's scouts follow its track: the
    // circle of RaidBalanceDef.TrackRevealTiles around its source camp is explored, so an answer to it is not refused as unexplored.
    private static void RecordLastRaid(Simulation sim, GameWorld world, PartyRecord party, RaidOutcome outcome, int fallen)
    {
        world.Factions.LastRaid = new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, outcome, fallen);
        if (StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source))
        {
            world.Fog.Explore(source.X, source.Y, sim.Content.Raids.TrackRevealTiles);
        }
    }

    /// <summary>
    /// A fighter that is neither the hero nor a resident died (called by <see cref="CombatRules"/> before it is removed): a
    /// member of a party of an AI faction counts among the party's fallen (<see cref="PartyRecord.Fallen"/>), and what it
    /// carried goes back to the player (MOT-021): gold into the treasury, goods into the main storages, the rest into a yard;
    /// only what finds no place at all is lost. An event per returned item.
    /// </summary>
    internal static void OnFighterKilled(Simulation sim, GameWorld world, EntityId entity)
    {
        if (world.PartyMembers.TryGet(entity, out PartyMember member) && world.Combatants.TryGet(entity, out Combatant fighter))
        {
            List<PartyRecord> parties = world.Factions.PartiesList;
            int at = parties.FindIndex(p => p.Id == member.Party && p.Kind != PartyKind.Player);
            if (at >= 0)
            {
                parties[at] = parties[at] with { Fallen = AddUnit(parties[at].FallenList, fighter.Unit) };
            }
        }

        if (world.Heroes.Has(entity) || !world.Inventories.TryGet(entity, out Inventory carried) || carried.UsedStacks == 0)
        {
            return;
        }

        Position at2 = sim.Positions.TryGet(entity, out Position position) ? position : Position.FromTile(-1, -1);
        int x = sim.Positions.Has(entity) ? at2.TileX : -1;
        int y = sim.Positions.Has(entity) ? at2.TileY : -1;
        foreach (ItemSlot slot in carried.Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int kept = Treasury.IsGold(sim.Content, slot.Item) ? Treasury.Restore(sim, slot.Count) : Store(sim, world, slot.Item, slot.Count);
            if (kept < slot.Count)
            {
                world.Ledger.Add(LedgerFlow.Lost, slot.Item, slot.Count - kept);
            }

            world.AddCombatEvent(sim.Tick, CombatEventKind.LootReturned, entity, EntityId.None, sim.Content.Get(slot.Item).Id,
                kept.ToString(System.Globalization.CultureInfo.InvariantCulture), x, y);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The thief {entity} is dead: {count} {item} back",
                LogField.Of("entity", entity.ToString()), LogField.Of("count", kept), LogField.Of("item", sim.Content.Get(slot.Item).Id));
        }

        world.Inventories.Get(entity) = Inventory.Create(carried.Backpack.Count, carried.Equipment.Count);
    }

    /// <summary>
    /// A resident of the player was killed by <paramref name="killer"/> (called by <see cref="CombatRules"/>): the raid of the
    /// killer, or else the one raid on the player's map, counts it (<see cref="PartyRecord.ResidentsLost"/>, a soldier also in
    /// <see cref="PartyRecord.SoldiersLost"/>).
    /// </summary>
    internal static void OnResidentKilled(Simulation sim, GameWorld world, EntityId killer, bool soldier)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        int at = world.PartyMembers.TryGet(killer, out PartyMember member) ? parties.FindIndex(p => p.Id == member.Party) : -1;
        if (at < 0)
        {
            at = parties.FindIndex(p => p.Target == Building.PlayerSettlement && p.State is PartyState.Engaged or PartyState.Retreating);
        }

        if (at >= 0 && parties[at].Kind != PartyKind.Player && parties[at].Target == Building.PlayerSettlement)
        {
            PartyRecord party = parties[at];
            parties[at] = party with { ResidentsLost = party.ResidentsLost + 1, SoldiersLost = party.SoldiersLost + (soldier ? 1 : 0) };
        }
    }

    // The fallen list with one more fighter of `unit`, in unit order.
    private static PartyUnitCount[] AddUnit(IReadOnlyList<PartyUnitCount> fallen, DefId unit)
    {
        var list = new List<PartyUnitCount>(fallen);
        int at = list.FindIndex(c => c.Unit == unit);
        if (at >= 0)
        {
            list[at] = list[at] with { Count = list[at].Count + 1 };
        }
        else
        {
            list.Add(new PartyUnitCount(unit, 1));
            list.Sort((a, b) => a.Unit.Value.CompareTo(b.Unit.Value));
        }

        return [.. list];
    }

    /// <summary>
    /// The loot of <paramref name="entity"/> (a raider that leaves the map) leaves the economy: every item it carries is
    /// counted <see cref="LedgerFlow.Lost"/>. Nothing for an entity without an inventory.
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
        AssaultPlan? plan = null;
        HashSet<int>? covered = null;
        for (int k = 0; k < members.Count && budget > 0; k++)
        {
            if (world.CombatOrders.Has(members[k]))
            {
                continue;
            }

            if (objectives is null)
            {
                plan = world.SiegeHooks.PlanAssault(sim, party.Id, party.EntryTile);
                covered = CoveredWalls(sim, world, party, members, plan);
                objectives = HasLadderUp(world, party.Id) ? CenterTiles(sim, world, party) : ObjectiveTiles(sim, world, party);
                target = plan.ObjectiveBuilding;
            }

            // Wave 2 (the habits): a fighter that sets up ladders carries one to every planned wall nobody carries to yet.
            if (CarriesLadders(sim, world, members[k]) && plan!.LadderWallTiles.FirstOrDefault(w => !covered!.Contains(w), -1) is int wall and >= 0
                && LadderRules.FootTileOf(sim, wall) is int foot and >= 0)
            {
                covered!.Add(wall);
                CombatRules.SetOrder(sim, members[k], new CombatOrder(CombatOrderKind.Move, foot, EntityId.None, CombatStance.Aggressive, sim.Tick));
                budget--;
                continue;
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

    // Wave 2 (the habits, 03_plan §C п. 3): the ladder carriers of the party — fighters on a move order to the foot of a planned
    // wall — set the ladder up once they stand on the foot; a carrier whose ladder stands (or that cannot set it there) loses its
    // order and joins the storm. Everything follows from the saved orders and ladders: nothing of it is kept elsewhere.
    private static void CarryLadders(Simulation sim, GameWorld world, PartyRecord party, List<EntityId> members)
    {
        AssaultPlan? plan = null;
        foreach (EntityId member in members)
        {
            // A carrier walks on a move order; at the foot the move turns into holding there.
            if (!world.CombatOrders.TryGet(member, out CombatOrder order) || order.Kind is not (CombatOrderKind.Move or CombatOrderKind.Hold) || order.ByPlayer)
            {
                continue;
            }

            // Its ladder stands at the foot it walked to (the foot is taken now, so the plan may name another): release it then.
            EntityId ladder = LadderAtFoot(world, party.Id, order.Tile);
            if (ladder != EntityId.None)
            {
                if (world.Ladders.Get(ladder).State == LadderState.Up)
                {
                    CombatRules.ClearOrder(sim, member);
                }

                continue;
            }

            plan ??= world.SiegeHooks.PlanAssault(sim, party.Id, party.EntryTile);
            int wall = plan.LadderWallTiles.FirstOrDefault(w => LadderRules.FootTileOf(sim, w) == order.Tile, -1);
            if (wall < 0)
            {
                continue;
            }

            Position p = sim.Positions.Get(member);
            if ((p.TileY * world.Size) + p.TileX == order.Tile && !world.Movers.Get(member).IsMoving
                && LadderRules.TryPlace(sim, member, wall) == EntityId.None)
            {
                CombatRules.ClearOrder(sim, member); // no ladder can stand here (another too near, the ground): storm instead
            }
        }
    }

    // The planned walls that have a ladder of the party or a living carrier on its way.
    private static HashSet<int> CoveredWalls(Simulation sim, GameWorld world, PartyRecord party, List<EntityId> members, AssaultPlan plan)
    {
        var covered = new HashSet<int>();
        foreach (Ladder ladder in world.Ladders.Values)
        {
            if (ladder.Party == party.Id)
            {
                covered.Add(ladder.WallTile);
            }
        }

        foreach (EntityId member in members)
        {
            if (world.CombatOrders.TryGet(member, out CombatOrder order) && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold)
            {
                foreach (int wall in plan.LadderWallTiles)
                {
                    if (LadderRules.FootTileOf(sim, wall) == order.Tile)
                    {
                        covered.Add(wall);
                    }
                }
            }
        }

        return covered;
    }

    private static bool CarriesLadders(Simulation sim, GameWorld world, EntityId member) =>
        sim.Content.Get(world.Combatants.Get(member).Unit) is UnitDef { PlacesLadders: true };

    // The ladder of party `party` standing (or being set up) on foot tile `foot`, or None.
    private static EntityId LadderAtFoot(GameWorld world, int party, int foot)
    {
        ReadOnlySpan<EntityId> owners = world.Ladders.Entities;
        Span<Ladder> values = world.Ladders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Party == party && values[i].FootTile == foot)
            {
                return owners[i];
            }
        }

        return EntityId.None;
    }

    // True while a ladder of the party stands up: the way over the wall is open.
    private static bool HasLadderUp(GameWorld world, int party)
    {
        foreach (Ladder ladder in world.Ladders.Values)
        {
            if (ladder.Party == party && ladder.State == LadderState.Up)
            {
                return true;
            }
        }

        return false;
    }

    // The meeting tiles next to the settlement center by squared distance to the entry tile (ties by tile index): where the
    // fighters go once a ladder stands, over the wall into the settlement.
    private static List<int> CenterTiles(Simulation sim, GameWorld world, PartyRecord party)
    {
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

            return defenders == 0 ? UndefendedReason : null;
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

        // Wave 5b (Q2): a raid that stands at the undefended center has taken it; with nobody left the settlement falls.
        if (why == UndefendedReason && party.Target == Building.PlayerSettlement)
        {
            PartyRules.OnCenterFell(sim);
        }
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
                if (!TrySendToLoot(sim, world, index, member) && !SendHome(sim, world, party, member))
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
            if (AgentMovement.Distance(p.TileX, p.TileY, order.Tile % size, order.Tile / size) <= 1)
            {
                if (order.Target == Construction.FindCenter(sim))
                {
                    TakeGold(sim, world, index, member, order.Target);
                }
                else if (Storages.IsAvailableStorage(sim, order.Target))
                {
                    TakeLoot(sim, world, party, member, order.Target);
                }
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

    // Orders the fighter to the target of the most value within the loot radius (a storage by its most valuable stack it may
    // take, the settlement center by the gold the raid may still take; ties to the nearer, then entity order); false when
    // there is none or it cannot get there.
    private static bool TrySendToLoot(Simulation sim, GameWorld world, int index, EntityId member)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        if (raids.StacksPerFighter <= 0 || !sim.Positions.TryGet(member, out Position p))
        {
            return false;
        }

        long radius = (long)raids.LootRadiusTiles * raids.LootRadiusTiles;
        EntityId center = Construction.FindCenter(sim);
        int goldLeft = GoldLeft(sim, world, world.Factions.PartiesList[index]);
        EntityId best = EntityId.None;
        int tile = -1;
        (long Value, long Distance) bestKey = (0, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            long value;
            if (owners[i] == center && goldLeft > 0)
            {
                value = (long)Math.Min(goldLeft, GoldPerRaider(sim, world)) * GoldValue(sim);
            }
            else if (Storages.IsAvailableStorage(sim, owners[i]) && MostValuable(sim, world, owners[i], out _, out _, out long stack))
            {
                value = stack;
            }
            else
            {
                continue;
            }

            long distance = Storages.DistanceSquared(sim.Content, buildings[i], p.TileX, p.TileY);
            if (value <= 0 || distance > radius || value < bestKey.Value || (value == bestKey.Value && distance >= bestKey.Distance))
            {
                continue;
            }

            int approach = RaidParty.ApproachTile(sim.Content, world, AgentMovement.SideOf(world, member), buildings[i], p.TileX, p.TileY);
            if (approach >= 0)
            {
                (best, tile, bestKey) = (owners[i], approach, (value, distance));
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

    // The slot of the storage with something not reserved whose takeable part is worth the most (count × the item's value,
    // RaidBalanceDef.Goods; ties to the first slot): its item, how many may be taken and their value.
    private static bool MostValuable(Simulation sim, GameWorld world, EntityId storage, out DefId item, out int count, out long value)
    {
        (item, count, value) = (default, 0, 0);
        foreach (ItemSlot slot in world.Inventories.Get(storage).Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int available = Math.Min(slot.Count, Storages.AvailableFrom(sim, storage, slot.Item));
            long worth = (long)available * ValueOf(sim, slot.Item);
            if (available > 0 && worth > value)
            {
                (item, count, value) = (slot.Item, available, worth);
            }
        }

        return count > 0;
    }

    // The value of one item to the raiders (RaidBalanceDef.Goods; 1 when not listed).
    private static int ValueOf(Simulation sim, DefId item) => sim.Content.Raids.GoodsOf(sim.Content.Get(item).Id)?.Value ?? 1;

    // The value of one gold coin to the raiders (the item gold's goods entry; 1 when not listed).
    private static int GoldValue(Simulation sim) => Treasury.TryGetGold(sim.Content, out DefId gold) ? ValueOf(sim, gold) : 1;

    // The gold one raider at the center takes: TreasuryLootDef.PerRaiderPermille of the treasury, at most a stack of gold.
    private static int GoldPerRaider(Simulation sim, GameWorld world)
    {
        int stack = Treasury.TryGetGold(sim.Content, out DefId gold) ? sim.Content.Get<ItemDef>(gold).StackSize : 0;
        return (int)Math.Min(stack, (long)world.Treasury * sim.Content.Raids.TreasuryLoot.PerRaiderPermille / Permille);
    }

    // The gold the raid may still take (К5): TreasuryLootDef.MaxPermille of the treasury it found (what is there plus what it
    // took), less what it took.
    private static int GoldLeft(Simulation sim, GameWorld world, PartyRecord party)
    {
        long found = (long)world.Treasury + party.GoldTaken;
        return (int)Math.Max(0, (found * sim.Content.Raids.TreasuryLoot.MaxPermille / Permille) - party.GoldTaken);
    }

    // The fighter takes up to StacksPerFighter stacks of the highest value out of the storage into its pack.
    private static void TakeLoot(Simulation sim, GameWorld world, PartyRecord party, EntityId member, EntityId storage)
    {
        int stacks = sim.Content.Raids.StacksPerFighter;
        if (!world.Inventories.Has(member))
        {
            world.Inventories.Add(member, Inventory.Create(stacks, 0));
        }

        Building building = world.Buildings.Get(storage);
        for (int s = 0; s < stacks && MostValuable(sim, world, storage, out DefId item, out int count, out _); s++)
        {
            ref Inventory pack = ref world.Inventories.Get(member);
            int stackSize = sim.Content.Get<ItemDef>(item).StackSize;
            int fits = Math.Min(Math.Min(count, stackSize), pack.SpaceFor(item, stackSize));
            if (fits <= 0)
            {
                break;
            }

            int taken = Storages.Withdraw(sim, storage, item, fits);
            pack = pack.Add(item, taken, stackSize, out _);
            string itemId = sim.Content.Get(item).Id;
            world.AddCombatEvent(sim.Tick, CombatEventKind.LootTaken, member, storage, itemId, string.Empty, building.X, building.Y);
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{member} of raid {id} takes {count} {item} from storage {storage}",
                LogField.Of("member", member.ToString()), LogField.Of("id", party.Id), LogField.Of("count", taken), LogField.Of("item", itemId),
                LogField.Of("storage", storage.ToString()));
        }
    }

    // The fighter at the settlement center takes its share of the treasury into its pack (К5), within what the raid may still take.
    private static void TakeGold(Simulation sim, GameWorld world, int index, EntityId member, EntityId center)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        int gold = Math.Min(GoldLeft(sim, world, party), GoldPerRaider(sim, world));
        if (gold <= 0 || !Treasury.TryGetGold(sim.Content, out DefId item))
        {
            return;
        }

        if (!world.Inventories.Has(member))
        {
            world.Inventories.Add(member, Inventory.Create(Math.Max(1, sim.Content.Raids.StacksPerFighter), 0));
        }

        ref Inventory pack = ref world.Inventories.Get(member);
        int stackSize = sim.Content.Get<ItemDef>(item).StackSize;
        gold = Math.Min(gold, pack.SpaceFor(item, stackSize));
        if (gold <= 0)
        {
            return;
        }

        Treasury.Steal(sim, gold);
        pack = pack.Add(item, gold, stackSize, out _);
        world.Factions.PartiesList[index] = party with { GoldTaken = party.GoldTaken + gold };
        Building building = world.Buildings.Get(center);
        world.AddCombatEvent(sim.Tick, CombatEventKind.LootTaken, member, center, sim.Content.Get(item).Id, string.Empty, building.X, building.Y);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{member} of raid {id} takes {count} gold from the treasury",
            LogField.Of("member", member.ToString()), LogField.Of("id", party.Id), LogField.Of("count", gold));
    }

    // Trophies of a broken raid (К18): per unit of TrophiesDef.PerUnit one item for every PerKilled of its fallen, at most
    // MaxPerRaid in all (in the data's order), into the storages (the rest into a yard, else lost); the count.
    private static int LeaveTrophies(Simulation sim, GameWorld world, PartyRecord party)
    {
        TrophiesDef trophies = sim.Content.Raids.Trophies;
        int left = trophies.MaxPerRaid;
        int total = 0;
        foreach (TrophyDef trophy in trophies.PerUnit)
        {
            if (left <= 0 || !sim.Content.TryGetId(trophy.Unit, out DefId unit) || !sim.Content.TryGetId(trophy.Item, out DefId item))
            {
                continue;
            }

            int killed = party.FallenList.Where(f => f.Unit == unit).Sum(f => f.Count);
            int count = Math.Min(left, killed / trophy.PerKilled);
            if (count <= 0)
            {
                continue;
            }

            int kept = Store(sim, world, item, count);
            world.Ledger.Add(LedgerFlow.Found, item, kept);
            left -= count;
            total += count;
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Raid {id} leaves {count} {item} as trophies",
                LogField.Of("id", party.Id), LogField.Of("count", count), LogField.Of("item", trophy.Item));
        }

        return total;
    }

    // Puts `count` of `item` into the main storages, the rest into the first yard that takes it; returns how many were kept
    // (the rest is lost, counted by the caller's flow or not at all).
    private static int Store(Simulation sim, GameWorld world, DefId item, int count)
    {
        int put = Storages.DeliverToStorages(sim, item, count);
        int rest = count - put;
        EntityId yard = rest > 0 ? Yards.FirstYard(sim, world, item) : EntityId.None;
        if (yard != EntityId.None)
        {
            Yards.Leave(world, yard, item, rest);
            put = count;
        }

        return put;
    }

    // The fighter leaves the map (through the buffer: the stores are being iterated): its loot is lost to the settlement and
    // it counts among the survivors that walk home.
    private static void Leave(Simulation sim, GameWorld world, int index, EntityId member)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        PartyRecord party = parties[index];
        int carried = world.Inventories.TryGet(member, out Inventory pack) ? pack.UsedStacks : 0;
        LoseLoot(sim, world, member);
        party = party with { StacksTaken = party.StacksTaken + carried };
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
