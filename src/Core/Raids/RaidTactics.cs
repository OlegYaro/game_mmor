using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Siege;
using Core.Siege.Assault;

namespace Core.Raids;

/// <summary>
/// A raid party on the map (FR-WAR-05, FR-WAR-16, G5, ADR 0014; slice C3): the <c>raid</c> system's part for the parties.
/// Its fighters get their objective, fight on contact (the <c>combat</c> system does the fighting: an objective order
/// engages enemies within <see cref="CombatBalanceDef.ContactTiles"/>), retreat with loot and leave the map where they came onto it (the
/// party's approach tile, step 3b VIS-25, else the entry tile: <see cref="RaidParty.ExitTileOf"/>); the party then walks home on the strategic
/// layer (<see cref="RaidParty"/>). Step 3b (A2-12): while they walk out, the town stretch of the way back is written (<see cref="TrailRules"/>).
/// </summary>
/// <remarks>
/// <para><b>Objective.</b> Iteration 2 (Б4): against a fortified settlement the commander of the assault leads the party
/// (<see cref="AssaultCommander"/>: fronts, tactics, roles, the withdrawal by the power at its fronts); without walls the fighters
/// spread over the meeting tiles next to the settlement center they can get to, nearest to the entry first. At most <see cref="OrdersPerTick"/>
/// path searches a tick over all parties, in entity order, so the paths of a large party are planned over a few ticks. Step 3b, wave 3б.7
/// (A2-26, <see cref="RaidTiers"/>): a raid on a step of the ladder whose objective is not the center goes for its target instead
/// (<see cref="TargetTile"/>) and needs no commander: the thieves (<c>edge</c>) turn back once one of them stands at it, once a soldier comes within
/// <see cref="RaidBalanceDef.FleeAtSoldierTiles"/> (a chased thief runs home without loot) or when nothing outside the walls is theirs to take; the
/// foray (<c>storage</c>) holds its storage as a raid holds the center (the settlement does not fall) and, with no storage to walk up to, storms the
/// center as before. A step turns back by its own <see cref="RaidTierDef.RetreatAtPermille"/>.</para>
/// <para><b>Retreat.</b> A party retreats once its living fighters are at most
/// <see cref="RaidBalanceDef.RetreatAtPermille"/> of those that came, once it has been on the map for
/// <see cref="RaidBalanceDef.MaxSiegeTicks"/>, or once no defender is left (no fighter of the player that can fight is on
/// the map) and one of its fighters stands at its objective. Retreating, every fighter walks to the target within
/// <see cref="RaidBalanceDef.LootRadiusTiles"/> where it finds the most value (wave 2, К5): a storage of the settlement by the
/// most valuable load it may take (at most <see cref="RaidBalanceDef.LootPerFighter"/> items of one good, count ×
/// <see cref="RaidGoodsDef.Value"/>), or the settlement center while the raid may still take gold of the treasury
/// (<see cref="TreasuryLootDef"/>: a share of the treasury per raider, at most a share of the treasury it found); ties to the
/// nearer one, then entity order (step 3a, wave 3а.5, A1-26: the load of a storage in the posad — outside the walls that close the center
/// in, <see cref="Enclosure.Walled"/> — counts <see cref="RaidBalanceDef.PosadLootPermille"/> of its value, so the posad is robbed first; no
/// fire). It takes one load (step 2 wave 2.3г: at most <see cref="RaidBalanceDef.LootPerFighter"/>
/// items of the good whose load is worth the most) or its gold, walks to the tile it came onto the map at and leaves the map; a fighter that cannot get there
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
/// <see cref="FactionTable.LastRaid"/> (repelled or retreated, with the fighters that fled); concept rework step 1 (Р5): its source camp is
/// found on its track (<see cref="Scouting"/>), and only a party with easy scouting explores it around by
/// <see cref="RaidBalanceDef.TrackRevealTiles"/> at once.</para>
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

    // Step 3b, wave 3б.7 (A2-26): the thieves saw a soldier (and head straight out, without loot), reached their target, or found nothing outside
    // the walls; the foray took its storage unguarded.
    private const string SpottedReason = "spotted";
    private const string StolenReason = "stolen";
    private const string NothingReason = "nothing";
    private const string TakenReason = "taken";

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
                string? why = Command(sim, world, i, members, ref budget, ref defenders);
                if (why is not null)
                {
                    StartRetreat(sim, world, i, members, why);
                }

                continue;
            }

            RaidBalanceDef raids = sim.Content.Raids;
            bool overdue = sim.Tick >= party.ArriveTick + (2L * raids.MaxSiegeTicks);
            TrailRules.RecordTown(sim, world, party, members); // step 3b (A2-12): where they walk out of the town
            AbductionRules.Seize(sim, world, i, members); // step 3b, wave 3б.11 (A2-19): one of them may seize a resident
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

        // Iteration 2 (Б21): a raid a battle theatre follows has its adaptation, last raid, fame and might booked by the theatre's result
        // (BattleOutcomeRules.Apply); the cooldown, the anger, the trophies, the goal's milestone and the captives stay here.
        if (Battle.BattleRules.TheatreOfParty(world, party.Id) is not null)
        {
            party = party with { Booked = true };
            parties[index] = party;
            Battle.BattleRules.OnPartyEnds(world, party);
        }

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
                    AdaptPermille = party.Booked ? states[s].AdaptPermille : adapt,
                };
            }
        }

        int stacks = party.StacksTaken;
        CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, party.EntryTile);
        int fallen = RaidParty.CountOf(party.FallenList);
        bool repelled = IsBroken(sim, party);
        if (!party.Booked)
        {
            int fled = party.State == PartyState.Retreating ? RaidParty.CountOf(party.Composition) : 0;
            RecordLastRaid(sim, world, party, repelled ? RaidOutcome.Repelled : RaidOutcome.Retreated, fallen, fled);
        }

        if (repelled)
        {
            int trophies = LeaveTrophies(sim, world, party);
            SearchRules.OnTrophies(sim, world, party, trophies); // step 3b (A2-15): the clan's brand on the trophies
            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRepelled, party.Faction, party.Source, string.Empty, fallen, trophies, direction, 0);

            // Wave 5a: the glory of the defence is the chief's fame, and the raid leaves a trophy for the chief.
            if (!party.Booked)
            {
                Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.Raid);
            }

            Heroes.GearRules.GiveTrophy(sim);
            Heroes.PartyRules.OnRaidRepelled(sim); // wave 5b: a milestone of the goal
            CaptiveRules.OnRaidRepelled(sim, world, party); // wave 6 (К18): a share of the fallen is taken captive
        }
        else if (FledEmptyHanded(sim, party, stacks))
        {
            Heroes.PartyRules.OnRaidRepelled(sim); // step 3b, wave 3б.12 (AX53): thieves that ran from the soldiers with nothing: the defence held, only the milestone counts
        }

        AbductionRules.OnRaidEnd(sim, world, party, repelled); // step 3b, wave 3б.11 (A2-19): who they carried off goes with them, or stays
        TakeRules.OnRetaliationEnd(sim, world, party, repelled); // step 4, wave 4.13 (A3-21): a retake decides the taken camp
        if (party.State == PartyState.Retreating && party.Composition.Count > 0)
        {
            long home = sim.Tick + WarPathRules.MarchTicks(sim, world, party.Source, party.EntryTile); // step 3b (WLD-11): home along the war path
            parties[index] = party with { State = PartyState.Returning, ReturnTick = home };
            TrailRules.LayRetreat(sim, world, party, repelled); // step 3b (A2-01): the way back, stronger
            SearchRules.OnRaidEnd(sim, world, party); // step 3b (A2-03): the watchmen read where the trail leads

            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRetreated, party.Faction, party.Source, string.Empty, party.Id, stacks, direction, 0);
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {id} of {faction} left with {stacks} loads; {survivors} survivors walk home",
                LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)), LogField.Of("stacks", stacks),
                LogField.Of("survivors", RaidParty.CountOf(party.Composition)));
            return false;
        }

        if (party.InitialCount == 0)
        {
            HordeRules.OnPartyVanished(sim, world, party.Id); // stream 7-F: a party that never stood on the map was not beaten off
        }

        TrailRules.EndTown(world, party.Id); // step 3b (A2-12): nobody walks home; the town stretch stays when it has a tile
        SearchRules.OnRaidEnd(sim, world, party); // step 3b (A2-03): nobody walked home, the way there names the side
        parties.RemoveAt(index);
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidDefeated, party.Faction, party.Source, string.Empty, party.Id, stacks, direction, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {id} of {faction} is beaten: no fighter got away",
            LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)));
        return true;
    }

    /// <summary>
    /// True when <paramref name="party"/>'s fallen reached the line at which its end counts as repelled: at least
    /// <c>1000 − <see cref="RaidBalanceDef.RetreatAtPermille"/></c> thousandths of the fighters that came.
    /// </summary>
    internal static bool IsBroken(Simulation sim, PartyRecord party) =>
        party.InitialCount > 0
        && (long)RaidParty.CountOf(party.FallenList) * Permille >= (long)party.InitialCount * (Permille - sim.Content.Raids.RetreatAtPermille);

    /// <summary>
    /// True when <paramref name="party"/> is a theft (the step of the ladder whose objective is the edge, A2-26) on the player's town that ran from the
    /// soldiers with nothing in its hands (<paramref name="stacks"/> 0): not broken, yet the defence held. Only the goal's milestone counts it as repelled
    /// (step 3b, wave 3б.12, AX53); the glory, the trophies and the captives stay with a raid that was broken.
    /// </summary>
    private static bool FledEmptyHanded(Simulation sim, PartyRecord party, int stacks) =>
        stacks == 0 && party.Kind != PartyKind.Player && party.Target == Building.PlayerSettlement && party.State == PartyState.Retreating
        && party.Composition.Count > 0 && RaidTiers.ObjectiveOf(sim.Content, party.Tier) == RaidObjective.Edge;

    // Iteration 2 И4: the raid that just ended becomes the faction table's last raid (with the fighters that fled, A2-37). Concept rework
    // step 1 (Р5): its camp is found on its track (Scouting); only a party with easy scouting (A2-38) explores the circle of
    // RaidBalanceDef.TrackRevealTiles around it now, as before.
    private static void RecordLastRaid(Simulation sim, GameWorld world, PartyRecord party, RaidOutcome outcome, int fallen, int fled)
    {
        world.Factions.LastRaid = new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, outcome, fallen, fled);
        if (Scouting.EasyScouting(sim) && StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source))
        {
            world.Fog.Explore(source.X, source.Y, sim.Content.Raids.TrackRevealTiles);
        }
    }

    /// <summary>
    /// A fighter that is neither the hero nor a resident died (called by <see cref="CombatRules"/> before it is removed): a
    /// member of a party of an AI faction counts among the party's fallen (<see cref="PartyRecord.Fallen"/>), and what it
    /// carried goes back to the player (MOT-021): gold into the treasury, goods into the main storages as far as they have room;
    /// what finds no room is lost. An event per returned item.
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

        // Step 3b, wave 3б.11 (A2-19): the resident he carried is dropped (whether or not he still stands in his party's list).
        if (world.Factions.CaptivesList.Count > 0)
        {
            AbductionRules.OnCarrierKilled(sim, world, entity);
        }

        if (world.Heroes.Has(entity) || !world.Inventories.TryGet(entity, out Inventory carried) || carried.UsedStacks == 0)
        {
            return;
        }

        Position at2 = sim.Positions.TryGet(entity, out Position position) ? position : Position.FromTile(-1, -1);
        int x = sim.Positions.Has(entity) ? at2.TileX : -1;
        int y = sim.Positions.Has(entity) ? at2.TileY : -1;
        if (x >= 0 && world.PartyMembers.TryGet(entity, out PartyMember carrier))
        {
            TrailRules.RecordDrop(sim, world, carrier.Party, x, y); // step 3b (A2-12): where the loot fell, in the town stretch
        }

        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        foreach (ItemSlot slot in carried.Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int kept = city.ReturnLoot(EntityId.None, slot); // iteration 2 (Б21): back into the city through the battle port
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
    /// meeting tiles next to the settlement center it can get to from its entry tile (<see cref="Arrivals.MeetingTilesReachableFrom"/>),
    /// by squared distance to the entry tile (ties by tile index). Empty without a center.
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

        return CenterTiles(sim, world, party);
    }

    // Iteration 2 (Б4): the engaged raid is led by the commander of the assault (AssaultCommander) against a fortified settlement; against
    // an open one its fighters without an order get their objective at the center as before. The losses and the time turn it back as before,
    // the commander by the power at its fronts and the routed; a raid at the undefended center has taken it.
    private static string? Command(Simulation sim, GameWorld world, int index, List<EntityId> members, ref int budget, ref int defenders)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        RaidBalanceDef raids = sim.Content.Raids;
        if ((long)members.Count * Permille <= (long)party.InitialCount * RaidTiers.RetreatAtPermille(sim.Content, party.Tier))
        {
            return "losses";
        }

        if (sim.Tick >= party.ArriveTick + raids.MaxSiegeTicks)
        {
            return "time";
        }

        // Step 3b, wave 3б.7 (A2-26): the thieves and the foray go for their target, not the center (until the assault's commander took over).
        RaidObjective objective = RaidTiers.ObjectiveOf(sim.Content, party.Tier);
        if (objective != RaidObjective.Center && party.Assault is null)
        {
            if (objective == RaidObjective.Edge && RaidTiers.SoldierNear(sim, world, members))
            {
                return SpottedReason;
            }

            int target = TargetTile(sim, world, party, objective);
            if (target >= 0)
            {
                budget = GiveObjectives(sim, world, members, target, budget);
                return AtTarget(sim, world, members, target, objective);
            }

            if (objective == RaidObjective.Edge)
            {
                return NothingReason; // nothing to take outside the walls: thieves do not storm
            }
        }

        List<int> center = CenterTiles(sim, world, party);
        var context = new AssaultContext(index, members, party.Target, FactionIds.Player, center, EntityId.None, PersonalityOf(sim, party), Player: false);
        string? withdraw = AssaultCommander.Command(sim, context, ref budget, out bool commanded);
        if (withdraw is not null)
        {
            return withdraw;
        }

        if (!commanded)
        {
            budget = GiveObjectives(sim, world, party, members, budget);
        }

        return Undefended(sim, world, members, center, ref defenders); // without walls the objectives are these meeting tiles too
    }

    /// <summary>
    /// The personality of the commander of <paramref name="party"/> (03 §7.5): its camp's (<see cref="AssaultCommander.PersonalityOf"/>); a
    /// raid that comes with a habit of the console's test raid takes the personality of that habit (<c>assault.json personalities[].habit</c>).
    /// </summary>
    public static AssaultPersonalityDef PersonalityOf(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        return party.Habit != RaidHabit.None && sim.Content.Assault.PersonalityOfHabit(RaidHabits.NameOf(party.Habit)) is { } named
            ? named
            : AssaultCommander.PersonalityOf(sim, party.Source);
    }

    // Fighters without an order get their objective at the center (a settlement without fortifications), within the tick's budget; returns
    // the budget left.
    private static int GiveObjectives(Simulation sim, GameWorld world, PartyRecord party, List<EntityId> members, int budget)
    {
        IReadOnlyList<int>? objectives = null;
        for (int k = 0; k < members.Count && budget > 0; k++)
        {
            if (world.CombatOrders.Has(members[k]))
            {
                continue;
            }

            objectives ??= ObjectiveTiles(sim, world, party);
            if (objectives.Count == 0)
            {
                return budget;
            }

            CombatRules.SetOrder(sim, members[k], new CombatOrder(CombatOrderKind.Objective, objectives[k % objectives.Count], EntityId.None,
                CombatStance.Aggressive, sim.Tick));
            budget--;
        }

        return budget;
    }

    // Step 3b, wave 3б.7 (A2-26): fighters without an order, or with an objective elsewhere, get the step's target tile, within the tick's budget;
    // returns the budget left.
    private static int GiveObjectives(Simulation sim, GameWorld world, List<EntityId> members, int target, int budget)
    {
        for (int k = 0; k < members.Count && budget > 0; k++)
        {
            if (world.CombatOrders.TryGet(members[k], out CombatOrder order) && (order.Kind != CombatOrderKind.Objective || order.Tile == target))
            {
                continue;
            }

            CombatRules.SetOrder(sim, members[k], new CombatOrder(CombatOrderKind.Objective, target, EntityId.None, CombatStance.Aggressive, sim.Tick));
            budget--;
        }

        return budget;
    }

    // Step 3b, wave 3б.7 (A2-26): a fighter stands at the step's target (within contact of it, on its way there): the thieves have stolen; the
    // foray has taken its storage once no soldier of the player stands within RaidBalanceDef.FleeAtSoldierTiles of that fighter. A guarded
    // storage is fought for until the step's losses turn the foray back («удержите склад»: the alarm posts the guards there, AlarmRules);
    // either way the settlement does not fall, and what they carry off they grab on the way out (RetreatStep).
    private static string? AtTarget(Simulation sim, GameWorld world, List<EntityId> members, int target, RaidObjective objective)
    {
        int contact = sim.Content.Combat.ContactTiles;
        int size = world.Size;
        foreach (EntityId member in members)
        {
            if (world.CombatOrders.TryGet(member, out CombatOrder order) && order.Kind == CombatOrderKind.Objective && order.Tile == target
                && sim.Positions.TryGet(member, out Position p) && AgentMovement.Distance(p.TileX, p.TileY, target % size, target / size) <= contact)
            {
                return objective == RaidObjective.Edge ? StolenReason : RaidTiers.SoldierNear(sim, world, [member]) ? null : TakenReason;
            }
        }

        return null;
    }

    /// <summary>
    /// Step 3b, wave 3б.7 (A2-26): the tile next to the target a raid of a step with the objective <paramref name="objective"/> goes for, or -1 when it
    /// has none it can walk up to from its entry tile (the AI factions' path search: a wall without a gate shuts a storage off). <c>edge</c>: the
    /// storage nearest to the entry that holds something a raider may take, else the nearest field; <c>storage</c>: the storage whose most valuable
    /// load is worth the most to the raiders (<see cref="LootValue"/>: the posad first), ties to the nearer. Ties by entity order.
    /// </summary>
    public static int TargetTile(Simulation sim, GameWorld world, PartyRecord party, RaidObjective objective)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        if (objective == RaidObjective.Center || party.EntryTile < 0)
        {
            return -1;
        }

        RaidBalanceDef raids = sim.Content.Raids;
        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        int size = world.Size;
        int ex = party.EntryTile % size;
        int ey = party.EntryTile / size;
        WalledArea? walled = objective == RaidObjective.Storage && raids.PosadLootPermille != Permille ? Enclosure.Walled(sim) : null;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        int best = -1;
        (long Value, long Distance) bestKey = (long.MinValue, long.MaxValue);
        int field = -1;
        long fieldDistance = long.MaxValue;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            long load = 0;
            bool store = city.IsStorage(owners[i]) && MostValuable(sim, world, owners[i], Math.Max(1, raids.LootPerFighter), out load);
            long value = store && objective == RaidObjective.Storage ? LootValue(sim, walled, building, load) : 0;
            if ((store && value < bestKey.Value) || (!store && (objective != RaidObjective.Edge || best >= 0 || !city.IsField(owners[i]))))
            {
                continue;
            }

            // The distance is the one from the entry to where they would stand: the way in, not the building's middle.
            int tile = StandNextTo(world, RaidParty.ApproachTile(sim.Content, world, PathSide.Ai, building, ex, ey), party.EntryTile);
            if (tile < 0)
            {
                continue;
            }

            long distance = Squared((tile % size) - ex, (tile / size) - ey);
            if (store && (value > bestKey.Value || distance < bestKey.Distance))
            {
                (best, bestKey) = (tile, (value, distance));
            }
            else if (!store && distance < fieldDistance)
            {
                (field, fieldDistance) = (tile, distance);
            }
        }

        return best >= 0 ? best : objective == RaidObjective.Edge ? field : -1;
    }

    // The passable tile next to footprint tile `footprint` (8 neighbours) a walker from `from` can reach in the AI factions' path search, nearest to
    // `from` by squared distance, ties by tile index; -1 without one (or for footprint -1).
    private static int StandNextTo(GameWorld world, int footprint, int from)
    {
        if (footprint < 0)
        {
            return -1;
        }

        Pathfinder ai = world.PathfinderFor(PathSide.Ai);
        PassabilityGrid grid = ai.Grid;
        int size = world.Size;
        int fx = footprint % size;
        int fy = footprint / size;
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int y = fy - 1; y <= fy + 1; y++)
        {
            for (int x = fx - 1; x <= fx + 1; x++)
            {
                if ((x == fx && y == fy) || !grid.Contains(x, y) || !grid.IsPassable(x, y) || !ai.IsReachable(from, grid.Index(x, y)))
                {
                    continue;
                }

                long distance = Squared(x - (from % size), y - (from / size));
                if (distance < bestDistance)
                {
                    (best, bestDistance) = (grid.Index(x, y), distance);
                }
            }
        }

        return best;
    }

    // The meeting tiles next to the settlement center the party can get to from its entry tile (not one shut in next to the center), by
    // squared distance to the entry tile (ties by tile index): where the fighters go once a ladder stands, over the wall into the settlement.
    private static List<int> CenterTiles(Simulation sim, GameWorld world, PartyRecord party)
    {
        int size = world.Size;
        int ex = party.EntryTile % size;
        int ey = party.EntryTile / size;
        var tiles = new List<int>(Arrivals.MeetingTilesReachableFrom(sim, party.EntryTile));
        tiles.Sort((a, b) =>
        {
            long da = Squared((a % size) - ex, (a / size) - ey);
            long db = Squared((b % size) - ex, (b / size) - ey);
            return da != db ? da.CompareTo(db) : a.CompareTo(b);
        });
        return tiles;
    }

    // Wave 5b (Q2): a fighter at its objective (the center) with no defender of the player left on the map: the center falls.
    private static string? Undefended(Simulation sim, GameWorld world, List<EntityId> members, IReadOnlyList<int> center, ref int defenders)
    {
        int contact = sim.Content.Combat.ContactTiles;
        int size = world.Size;
        foreach (EntityId member in members)
        {
            if (!world.CombatOrders.TryGet(member, out CombatOrder order) || order.Kind != CombatOrderKind.Objective || order.Tile < 0 || !center.Contains(order.Tile)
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
        TrailRules.BeginRetreat(sim, world, party); // step 3b (A2-12): the way back starts in the town

        // Step 3b, wave 3б.7 (A2-26): thieves who saw a soldier make for the way out at once, past every storage.
        int tile = why == SpottedReason ? RaidParty.ExitTileOf(party) : -1;
        foreach (EntityId member in members)
        {
            Order(sim, world, member, new CombatOrder(CombatOrderKind.Retreat, tile, EntityId.None, CombatStance.Hold, sim.Tick), world.Movers.Get(member).Halt());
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

                // Step 3b, wave 3б.7 (A2-26): a thief with a soldier at its heels runs home without stopping for loot.
                bool chased = RaidTiers.ObjectiveOf(sim.Content, party.Tier) == RaidObjective.Edge && RaidTiers.SoldierNear(sim, world, [member]);
                if ((chased || !TrySendToLoot(sim, world, index, member)) && !SendHome(sim, world, party, member))
                {
                    Leave(sim, world, index, member);
                }
            }

            return;
        }

        Position p = sim.Positions.Get(member);
        int size = world.Size;
        int exit = RaidParty.ExitTileOf(party); // step 3b (VIS-25): out the way they came
        if (order.Tile != exit && order.Target != EntityId.None)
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

            world.CombatOrders.Set(member, order with { Tile = exit, Target = EntityId.None, IssuedTick = sim.Tick });
        }

        if (AgentMovement.Distance(p.TileX, p.TileY, exit % size, exit / size) <= 1)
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

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-26): what a load worth <paramref name="load"/> of storage <paramref name="storage"/> weighs in a raider's choice: in
    /// the posad (outside the walls of <paramref name="walled"/>) <see cref="RaidBalanceDef.PosadLootPermille"/> of it, else itself.
    /// </summary>
    internal static long LootValue(Simulation sim, WalledArea? walled, Building storage, long load) =>
        Enclosure.InPosad(sim, walled, storage) ? load * sim.Content.Raids.PosadLootPermille / Permille : load;

    // Orders the fighter to the target of the most value within the loot radius (a storage by the most valuable load it may
    // take, the settlement center by the gold the raid may still take; ties to the nearer, then entity order); false when
    // there is none or it cannot get there.
    private static bool TrySendToLoot(Simulation sim, GameWorld world, int index, EntityId member)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        if (raids.LootPerFighter <= 0 || !sim.Positions.TryGet(member, out Position p)
            || FirstRaidLesson.LoadsFull(sim, world, world.Factions.PartiesList[index])) // step 4, wave 4.3 (A2-28): the lesson takes one load at most
        {
            return false;
        }

        long radius = (long)raids.LootRadiusTiles * raids.LootRadiusTiles;
        EntityId center = Construction.FindCenter(sim);
        int goldLeft = GoldLeft(sim, world, world.Factions.PartiesList[index]);

        // Step 3a, wave 3а.5 (A1-26): the storages of the posad (outside the walls) are robbed first.
        WalledArea? walled = raids.PosadLootPermille != Permille ? Enclosure.Walled(sim) : null;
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
            else if (Storages.IsAvailableStorage(sim, owners[i]) && MostValuable(sim, world, owners[i], raids.LootPerFighter, out long load))
            {
                value = LootValue(sim, walled, buildings[i], load);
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

    // Orders the fighter to the tile it leaves the map at (the approach tile, else the entry tile); false when it cannot get there (it stands
    // within a tile of it: true).
    private static bool SendHome(Simulation sim, GameWorld world, PartyRecord party, EntityId member)
    {
        int exit = RaidParty.ExitTileOf(party);
        if (!AgentMovement.TryPlan(sim, world, member, exit, 1, sprint: false, out Mover planned))
        {
            return false;
        }

        Order(sim, world, member, new CombatOrder(CombatOrderKind.Retreat, exit, EntityId.None, CombatStance.Hold, sim.Tick), planned);
        if (planned.IsMoving)
        {
            return true;
        }

        Position p = sim.Positions.Get(member);
        return AgentMovement.Distance(p.TileX, p.TileY, exit % world.Size, exit / world.Size) <= 1;
    }

    private static void Order(Simulation sim, GameWorld world, EntityId member, CombatOrder order, Mover planned)
    {
        world.CombatOrders.Set(member, order);
        world.Movers.Get(member) = planned;
        ref Combatant c = ref world.Combatants.Get(member);
        c = c with { Target = EntityId.None };
    }

    // The worth of the most valuable load one raider may take out of the storage (step 2 wave 2.3г, the rule of
    // CityPort.TryTakeLoot): over its goods not reserved, min(available, `load`) × the item's value (RaidBalanceDef.Goods);
    // false when it holds nothing to take.
    private static bool MostValuable(Simulation sim, GameWorld world, EntityId storage, int load, out long value)
    {
        value = 0;
        foreach (ItemSlot slot in world.Inventories.Get(storage).Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int available = Math.Min(load, Math.Min(slot.Count, Storages.AvailableFrom(sim, storage, slot.Item)));
            long worth = (long)available * ValueOf(sim, slot.Item);
            if (available > 0 && worth > value)
            {
                value = worth;
            }
        }

        return value > 0;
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

    // The fighter takes one load out of the storage into its pack (step 2 wave 2.3г: at most LootPerFighter items of the good
    // whose load is worth the most), through the battle port (iteration 2, Б21: the theatre's ledger writes it).
    private static void TakeLoot(Simulation sim, GameWorld world, PartyRecord party, EntityId member, EntityId storage)
    {
        if (!Battle.BattleRules.City(sim).TryTakeLoot(member, storage, out ItemSlot taken))
        {
            return;
        }

        Building building = world.Buildings.Get(storage);
        string itemId = sim.Content.Get(taken.Item).Id;
        world.AddCombatEvent(sim.Tick, CombatEventKind.LootTaken, member, storage, itemId, string.Empty, building.X, building.Y);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{member} of raid {id} takes {count} {item} from storage {storage}",
            LogField.Of("member", member.ToString()), LogField.Of("id", party.Id), LogField.Of("count", taken.Count), LogField.Of("item", itemId),
            LogField.Of("storage", storage.ToString()));
    }

    // The fighter at the settlement center takes its share of the treasury into its pack (К5), within what the raid may still take, through
    // the battle port.
    private static void TakeGold(Simulation sim, GameWorld world, int index, EntityId member, EntityId center)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        int gold = Battle.BattleRules.City(sim).TakeGold(member, Math.Min(GoldLeft(sim, world, party), GoldPerRaider(sim, world)));
        if (gold <= 0)
        {
            return;
        }

        world.Factions.PartiesList[index] = party with { GoldTaken = party.GoldTaken + gold };
        Building building = world.Buildings.Get(center);
        world.AddCombatEvent(sim.Tick, CombatEventKind.LootTaken, member, center, GoldId(sim), string.Empty, building.X, building.Y);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{member} of raid {id} takes {count} gold from the treasury",
            LogField.Of("member", member.ToString()), LogField.Of("id", party.Id), LogField.Of("count", gold));
    }

    // Trophies of a broken raid (К18): per unit of TrophiesDef.PerUnit one item for every PerKilled of its fallen, at most
    // MaxPerRaid in all (in the data's order), into the main storages (what finds no room is lost); the count.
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

            Battle.BattleRules.City(sim).Deliver(item, count); // iteration 2 (Б21): booked as found by the battle port
            left -= count;
            total += count;
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Raid {id} leaves {count} {item} as trophies",
                LogField.Of("id", party.Id), LogField.Of("count", count), LogField.Of("item", trophy.Item));
        }

        return total;
    }

    // The item id of gold, for the loot's event.
    private static string GoldId(Simulation sim) => Treasury.TryGetGold(sim.Content, out DefId gold) ? sim.Content.Get(gold).Id : string.Empty;

    // The fighter leaves the map (through the buffer: the stores are being iterated): its loot is lost to the settlement (step 3b, wave 3б.13: the
    // raid's camp holds it a while, LootRules) and it counts among the survivors that walk home.
    private static void Leave(Simulation sim, GameWorld world, int index, EntityId member)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        PartyRecord party = parties[index];
        int carried = world.Inventories.TryGet(member, out Inventory pack) ? pack.UsedStacks : 0;
        LootRules.OnLeave(sim, world, party, member); // step 3b, wave 3б.13 (A2-18): the loads go with the raid to its camp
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
        AbductionRules.OnCarrierLeft(world, member); // step 3b, wave 3б.11 (A2-19): the resident he carries goes with the raid
        world.PartyMembers.Remove(member);
        sim.Buffer.Destroy(member);
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
