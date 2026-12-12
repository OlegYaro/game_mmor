using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Siege;

namespace Core.Raids;

/// <summary>
/// The player's own raid on a faction camp (FR-WAR-09, FR-WAR-10, ADR 0014 ж; slice C6): the party of the hero and up to
/// <see cref="FactionBalanceDef.PlayerRaidFighters"/> fighters, its aim (plunder or destroy) and its assault on the camp.
/// The plunder and the destruction themselves are <see cref="PlunderRules"/>; the camp on the map is
/// <see cref="SettlementMaterializer"/>.
/// </summary>
/// <remarks>
/// <para><b>Setting out.</b> <see cref="CampaignSetCommand"/> with <see cref="CampaignSetCommand.HeroRaid"/> (step 4, wave 4.13: the former
/// <c>set_raid_mode</c>) and <c>plunder</c> («Разорить»: a plundered camp still recovering is burnt, <see cref="PlunderRules.Burns"/>) or
/// <c>take</c> starts the raid on a faction settlement that has a camp layout and is neither destroyed nor taken:
/// a <see cref="PartyKind.Player"/> party of faction 0 from settlement 1 to the camp is added to the table, the hero and
/// every fighter that follows it (<c>unit_order</c> follow) join it, at most <see cref="FactionBalanceDef.PlayerRaidFighters"/>,
/// in entity order (a <see cref="PartyMember"/> each), and the camp's <see cref="SettlementRecord.AssaultMode"/> is the aim.
/// The same command on the same camp changes the aim; <c>none</c> calls the raid off. Only one raid of the player runs at a
/// time. Fighters that start following the hero later join while there is room.</para>
/// <para><b>March.</b> The party walks with the hero (<see cref="CombatOrderKind.Follow"/>; a member left without an order
/// gets it back, so the end of an alarm does not scatter the raid). The camp is on the map from the moment the raid sets
/// out. Once the hero stands within the layout's <see cref="SettlementTemplateDef.AssaultRadiusTiles"/> of the camp center
/// the party is <see cref="PartyState.Engaged"/> (its entry tile is where the hero stands): every fighter that follows the
/// hero turns to the assault.</para>
/// <para><b>Assault</b> (the same siege system both ways, ADR 0014 h3): a fighter without an order or with an assault order
/// that no longer fits gets an <see cref="CombatOrderKind.Objective"/> order (aggressive): while a gate of the camp is whole,
/// the gate that <see cref="ISiegeHooks.PlanAssault"/> names (fighters stopped at it strike it); then a free tile next to the
/// camp's hall, shared out in member order, with the hall as the target in the <c>destroy</c> aim (fighters next to it
/// strike it). The objective order fights every enemy within contact range on the way. At most
/// <see cref="OrdersPerTick"/> orders a tick. A fighter with an order of the player (move, hold, attack, follow) keeps
/// it; <c>unit_order</c> release sends it back to the assault. The hero takes no automatic order: the player moves it and it
/// fights what comes within reach, or commands from afar (A11, variant 3: the game's input mode switches, the Core needs
/// no flag).</para>
/// <para><b>End.</b> The raid ends when its aim is reached (<see cref="PlunderRules"/>), when it is called off, when no
/// member is left on the map, or when its camp is gone: the party record is removed, the members leave the party, and the
/// fighters follow the hero again (or stand, without one). No random numbers.</para>
/// <para><b>It never hangs</b> (AE1, correctness audit C-4, P-126, 30.10.2026): it cannot set out without a fighter that
/// follows the hero (<see cref="NoFighters"/>); engaged with only the hero left, it ends as <see cref="Beaten"/> once the
/// hero has kept beyond the layout's <see cref="SettlementTemplateDef.PlunderRadiusTiles"/> of the camp center for
/// <see cref="FactionBalanceDef.PlayerRaidAloneHours"/> (the start of that wait is the party's
/// <see cref="PartyRecord.WarnTick"/>, which a player's raid does not use otherwise; <see cref="FactionTable.Never"/> while
/// it does not wait); engaged for <see cref="FactionBalanceDef.PlayerRaidMaxEngagedHours"/> without a running plunder it
/// ends as <see cref="TimedOut"/>; aiming to destroy a camp on the map that has no hall it ends as <see cref="NoHall"/>.</para>
/// </remarks>
public static class PlayerRaidRules
{
    /// <summary>Orders of the assault per tick (an engine budget: path searches, not balance).</summary>
    public const int OrdersPerTick = 4;

    /// <summary>Refusal: there is no such faction settlement.</summary>
    public const string NoSettlement = "no_settlement";

    /// <summary>Refusal: the settlement cannot be raided (destroyed, or its race has no camp layout).</summary>
    public const string NotAttackable = "not_attackable";

    /// <summary>Refusal (step 3b, wave 3б.9): the settlement is a raid's stand its clan left, or one plundered or burnt already.</summary>
    public const string StandLeft = "stand_left";

    /// <summary>Refusal: the mode is not <c>plunder</c>, <c>take</c> or (the hero's raid) <c>none</c>.</summary>
    public const string UnknownMode = "unknown_mode";

    /// <summary>Refusal: there is no hero standing to lead the raid.</summary>
    public const string NoHero = "no_hero";

    /// <summary>Refusal: the player's raid goes for another settlement.</summary>
    public const string Busy = "busy";

    /// <summary>Refusal of <c>none</c>: no raid goes for that settlement.</summary>
    public const string NoRaid = "no_raid";

    /// <summary>Refusal (wave 6; step 4, wave 4.13: taken): the settlement is the player's — it pays and is no target; release it first.</summary>
    public const string SubjugatedTarget = "taken";

    /// <summary>Refusal: no fighter follows the hero, a raid of the hero alone does not set out (P-126).</summary>
    public const string NoFighters = "no_fighters";

    /// <summary>End reason: the raid stayed at its camp too long without reaching its aim (P-126).</summary>
    public const string TimedOut = "timed_out";

    /// <summary>End reason: the aim is to destroy, but the camp on the map has no hall to strike (P-126).</summary>
    public const string NoHall = "no_hall";

    /// <summary>End reason: the player called the raid off.</summary>
    public const string CalledOff = "called_off";

    /// <summary>End reason: no member of the party is left on the map.</summary>
    public const string Beaten = "beaten";

    /// <summary>End reason: the camp is gone (destroyed by someone else or missing).</summary>
    public const string Gone = "gone";

    /// <summary>The player's raid party (the only <see cref="PartyKind.Player"/> record), or false.</summary>
    public static bool TryGetParty(GameWorld world, out PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOfParty(world);
        party = index >= 0 ? world.Factions.PartiesList[index] : null!;
        return index >= 0;
    }

    /// <summary>True while the player's raid goes for settlement <paramref name="settlement"/>.</summary>
    public static bool IsTargeted(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return TryGetParty(world, out PartyRecord party) && party.Target == settlement;
    }

    /// <summary>True while the player has a raid out.</summary>
    public static bool HasParty(GameWorld world) => IndexOfParty(world) >= 0;

    /// <summary>The members of the player's raid on the map (the hero included), in entity order; empty without a raid.</summary>
    public static List<EntityId> Members(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return TryGetParty(world, out PartyRecord party) ? RaidTactics.MembersOf(world, party.Id) : [];
    }

    /// <summary>
    /// Why settlement <paramref name="settlement"/> cannot be raided with <paramref name="mode"/> now (a refusal reason), or
    /// null when it can. The game asks it to grey out its buttons; the command checks it again.
    /// </summary>
    public static string? WhyNot(Simulation sim, int settlement, AssaultMode mode)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return NoSettlement;
        }

        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord record))
        {
            return NoSettlement;
        }

        if (record.State == SettlementState.Destroyed || SettlementMaterializer.TemplateOf(sim.Content, record) is null)
        {
            return record.IsStand ? StandLeft : NotAttackable;
        }

        if (record.IsSubjugated)
        {
            return SubjugatedTarget;
        }

        if (mode == AssaultMode.Take && TakeRules.WhyNotTake(record) is { } never)
        {
            return never; // step 3b, wave 3б.8: a stand is never taken
        }

        // Step 4, wave 4.13 (A3-21): «Разорить» a camp still recovering from the last plunder burns it (PlunderRules.Burns), no refusal.
        EntityId hero = world.HeroEntity;
        // M5 slice C5: a travelling hero is off the map and leads no raid.
        if (hero == EntityId.None || !CombatRules.IsAlive(sim, hero) || !sim.Positions.Has(hero) || world.Factions.Travel is not null)
        {
            return NoHero;
        }

        if (TryGetParty(world, out PartyRecord party))
        {
            return party.Target != settlement ? Busy : null;
        }

        return CountFollowers(sim, world) == 0 ? NoFighters : null;
    }

    /// <summary>
    /// The fighters of the player that follow the hero now (<c>unit_order</c> follow) and are in no party: those a new raid
    /// takes along (at most <see cref="FactionBalanceDef.PlayerRaidFighters"/> of them join).
    /// </summary>
    public static int CountFollowers(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        EntityId hero = world.HeroEntity;
        int count = 0;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsFollower(sim, world, hero, owners[i], orders[i]))
            {
                count++;
            }
        }

        return count;
    }

    // Wave 2b: a member of the militia follows the hero at home but never joins the own raid (the militia defends; whether a
    // campaign takes it is the owner's question, 07_critic_siege С18, open-questions AN1).
    private static bool IsFollower(Simulation sim, GameWorld world, EntityId hero, EntityId owner, CombatOrder order) =>
        order.Kind == CombatOrderKind.Follow && owner != hero && !world.PartyMembers.Has(owner) && !AlarmRules.IsMilitia(world, owner)
        && world.Combatants.TryGet(owner, out Combatant c) && c.Faction == FactionIds.Player && CombatRules.IsAlive(sim, owner);

    /// <summary>Executes <see cref="CampaignSetCommand"/> with <see cref="CampaignSetCommand.HeroRaid"/> (see the class remarks).</summary>
    internal static void SetMode(Simulation sim, int settlement, string mode)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int value = -1;
        for (int i = 0; i < FactionNames.AssaultModes.Count; i++)
        {
            value = string.Equals(FactionNames.AssaultModes[i], mode, StringComparison.Ordinal) ? i : value;
        }

        if (sim.World is not { } world || value < 0)
        {
            Refuse(sim, value < 0 ? UnknownMode : NoSettlement, settlement, mode);
            return;
        }

        var aim = (AssaultMode)value;
        if (aim == AssaultMode.None)
        {
            int index = IndexOfParty(world);
            if (index < 0 || world.Factions.PartiesList[index].Target != settlement)
            {
                Refuse(sim, NoRaid, settlement, mode);
                return;
            }

            End(sim, world, CalledOff);
            return;
        }

        if (WhyNot(sim, settlement, aim) is { } why)
        {
            Refuse(sim, why, settlement, mode);
            return;
        }

        if (!TryGetParty(world, out PartyRecord party))
        {
            FactionTable table = world.Factions;
            party = new PartyRecord(table.NextPartyId, FactionIds.Player, PartyKind.Player, Building.PlayerSettlement, settlement, 0, [],
                PartyState.Marching, sim.Tick, sim.Tick, FactionTable.Never, FactionTable.Never, -1, 0, FactionTable.Never);
            table.NextPartyId++;
            table.PartiesList.Add(party);
            world.PartyMembers.Set(world.HeroEntity, new PartyMember(party.Id, PartyRole.Fighter));
        }

        if (!party.IsCampaign)
        {
            Admit(sim, world); // a campaign takes the fighters it set out with, nobody joins on the way
        }

        int s = IndexOfSettlement(world, settlement);
        SettlementRecord record = world.Factions.SettlementsList[s];

        // A running plunder goes on when the aim stays plunder, a running hold when it stays subjugate (wave 6); one aim's timer never
        // runs on for the other.
        bool keep = aim == AssaultMode.Plunder ? record.AssaultMode != AssaultMode.Take
            : aim == AssaultMode.Take && record.AssaultMode == AssaultMode.Take;
        world.Factions.SettlementsList[s] = record with
        {
            AssaultMode = aim,
            PlunderEndTick = keep ? record.PlunderEndTick : FactionTable.Never,
        };
        TryGetParty(world, out party);
        int fighters = RaidTactics.MembersOf(world, party.Id).Count - 1;
        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidStarted, record.Faction, settlement, mode, 0, fighters, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The hero's raid ({id}) goes for settlement {settlement} to {mode} with {fighters} fighters",
            LogField.Of("id", party.Id), LogField.Of("settlement", settlement), LogField.Of("mode", mode), LogField.Of("fighters", fighters));
    }

    /// <summary>
    /// The player's raid's part of the <c>raid</c> system (see the class remarks): new followers join, the march, the
    /// assault and the plunder or destruction (<see cref="PlunderRules"/>).
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        int index = IndexOfParty(world);
        if (index < 0)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        if (party.IsCampaign)
        {
            CampaignRules.Update(sim, world, index); // wave 5b-2: the campaign has its own phases around the same storm
            return;
        }

        int s = IndexOfSettlement(world, party.Target);
        if (s < 0 || world.Factions.SettlementsList[s].State == SettlementState.Destroyed)
        {
            End(sim, world, Gone);
            return;
        }

        Admit(sim, world);
        List<EntityId> members = RaidTactics.MembersOf(world, party.Id);
        if (members.TrueForAll(m => !CombatRules.IsAlive(sim, m)))
        {
            End(sim, world, Beaten);
            return;
        }

        SettlementRecord camp = world.Factions.SettlementsList[s];
        SettlementTemplateDef? template = SettlementMaterializer.TemplateOf(sim.Content, camp);
        if (template is null || camp.State != SettlementState.Active)
        {
            // Not on the map yet (it comes in the next factions tick): keep together.
            Regroup(sim, world, members);
            return;
        }

        if (PlunderRules.Burns(sim, camp) && PlunderRules.HallOf(sim, world, camp.Id) == EntityId.None)
        {
            // The camp on the map has no hall (its tent did not stand): nothing to destroy (P-126).
            End(sim, world, NoHall);
            return;
        }

        if (party.State == PartyState.Marching)
        {
            if (!HeroWithin(sim, world, camp, template.AssaultRadiusTiles, out int heroTile))
            {
                Regroup(sim, world, members);
                return;
            }

            party = party with { State = PartyState.Engaged, ArriveTick = sim.Tick, EntryTile = heroTile, InitialCount = members.Count - 1 };
            world.Factions.PartiesList[index] = party;
            foreach (EntityId member in members)
            {
                if (world.CombatOrders.TryGet(member, out CombatOrder order) && order.Kind == CombatOrderKind.Follow)
                {
                    CombatRules.ClearOrder(sim, member);
                }
            }

            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The hero's raid ({id}) reaches settlement {settlement}: the assault begins",
                LogField.Of("id", party.Id), LogField.Of("settlement", camp.Id));

            // The hero's raid has no battle theatre: its fight begins here (step 2 wave 2.4a, the army's debt on the squads' morale).
            Morale.OnFightBegins(sim, world, party.Id);
        }

        if (HangsOn(sim, world, index, party, camp, template, members) is { } why)
        {
            End(sim, world, why);
            return;
        }

        Assault(sim, world, party, camp, members);
        PlunderRules.Update(sim, world, party, s, members);
    }

    // The engaged raid that gets nowhere (P-126): the end reason, or null while it goes on. Keeps the start of the hero's
    // lonely wait in the party's WarnTick (Never while it does not wait).
    private static string? HangsOn(Simulation sim, GameWorld world, int index, PartyRecord party, SettlementRecord camp,
        SettlementTemplateDef template, List<EntityId> members)
    {
        FactionBalanceDef balance = sim.Content.Factions;
        long hour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (camp.PlunderEndTick == FactionTable.Never && sim.Tick - party.ArriveTick >= balance.PlayerRaidMaxEngagedHours * hour)
        {
            return TimedOut;
        }

        EntityId hero = world.HeroEntity;
        bool alone = members.TrueForAll(m => m == hero || !CombatRules.IsAlive(sim, m));
        bool waits = alone && !HeroWithin(sim, world, camp, template.PlunderRadiusTiles, out _);
        long since = waits ? (party.WarnTick == FactionTable.Never ? sim.Tick : party.WarnTick) : FactionTable.Never;
        if (since != party.WarnTick)
        {
            world.Factions.PartiesList[index] = party with { WarnTick = since };
        }

        return waits && sim.Tick - since >= balance.PlayerRaidAloneHours * hour ? Beaten : null;
    }

    /// <summary>
    /// Ends the player's raid (see the class remarks) for <paramref name="why"/>; nothing without one. The camp keeps
    /// whatever <see cref="PlunderRules"/> wrote; an unfinished aim is dropped.
    /// </summary>
    internal static void End(Simulation sim, GameWorld world, string why)
    {
        int index = IndexOfParty(world);
        if (index < 0)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        if (party.IsCampaign)
        {
            // Wave 5b-2: a campaign does not end where it stands — the horn sounds and it goes home (plundered, burnt, called off...).
            CampaignRules.Withdraw(sim, world, index, CampaignRules.OutcomeOf(why));
            return;
        }

        List<EntityId> members = RaidTactics.MembersOf(world, party.Id);
        EntityId hero = world.HeroEntity;
        bool follow = hero != EntityId.None && CombatRules.IsAlive(sim, hero) && sim.Positions.Has(hero);
        foreach (EntityId member in members)
        {
            world.PartyMembers.Remove(member);
            if (member == hero || !CombatRules.IsAlive(sim, member))
            {
                continue;
            }

            if (follow)
            {
                CombatRules.SetOrder(sim, member, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick));
            }
            else
            {
                CombatRules.ClearOrder(sim, member);
            }
        }

        world.Factions.PartiesList.RemoveAt(index);
        int s = IndexOfSettlement(world, party.Target);
        byte faction = 0;
        if (s >= 0)
        {
            SettlementRecord camp = world.Factions.SettlementsList[s];
            faction = camp.Faction;
            world.Factions.SettlementsList[s] = camp with { AssaultMode = AssaultMode.None, PlunderEndTick = FactionTable.Never };
        }

        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidEnded, faction, party.Target, why, 0, members.Count, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The hero's raid ({id}) on settlement {settlement} ends: {why}",
            LogField.Of("id", party.Id), LogField.Of("settlement", party.Target), LogField.Of("why", why));
    }

    /// <summary>
    /// The objective a fighter of the player's raid on <paramref name="camp"/> heads for now: the gate to break while one is
    /// whole (its tile and the gate), else the free tiles next to the hall (the hall as the target when the aim is to
    /// destroy). Empty tiles without a gate and a hall.
    /// </summary>
    public static (IReadOnlyList<int> Tiles, EntityId Target) ObjectiveOf(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        AssaultPlan plan = world.SiegeHooks.PlanAssault(sim, party.Id, party.EntryTile);
        if (plan.ObjectiveBuilding != EntityId.None && plan.ObjectiveTile >= 0 && world.Walls.IsWhole(plan.ObjectiveBuilding))
        {
            return ([plan.ObjectiveTile], plan.ObjectiveBuilding);
        }

        EntityId hall = PlunderRules.HallOf(sim, world, camp.Id);
        if (hall == EntityId.None)
        {
            return ([], EntityId.None);
        }

        return (PlunderRules.TilesAround(sim, world, hall, party.EntryTile), PlunderRules.Burns(sim, camp) ? hall : EntityId.None);
    }

    // New followers of the hero join while there is room.
    private static void Admit(Simulation sim, GameWorld world)
    {
        int index = IndexOfParty(world);
        if (index < 0)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        // Iteration 2 (Б18): the ceiling by era; step 3b, wave 3б.9: on a stand at most standCampaignCap, and no engine joins.
        int room = CampaignRules.FighterCap(sim, party.Target) - (RaidTactics.MembersOf(world, party.Id).Count - 1);
        if (room <= 0)
        {
            return;
        }

        bool stand = CampaignRules.IsStand(world, party.Target);
        EntityId hero = world.HeroEntity;
        var joining = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length && joining.Count < room; i++)
        {
            if (IsFollower(sim, world, hero, owners[i], orders[i]) && !(stand && Siege.SiegeWorks.IsEngine(sim, owners[i])))
            {
                joining.Add(owners[i]);
            }
        }

        foreach (EntityId fighter in joining)
        {
            world.PartyMembers.Add(fighter, new PartyMember(party.Id, PartyRole.Fighter));
        }
    }

    // Members without an order follow the hero again.
    private static void Regroup(Simulation sim, GameWorld world, List<EntityId> members)
    {
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !CombatRules.IsAlive(sim, hero))
        {
            return;
        }

        foreach (EntityId member in members)
        {
            if (member != hero && !world.CombatOrders.Has(member) && CommandOrders.IsCommandable(sim, member))
            {
                CombatRules.SetOrder(sim, member, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick));
            }
        }
    }

    // Fighters without an order or with an assault order that no longer fits get the current objective (within the budget).
    internal static void Assault(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord camp, List<EntityId> members)
    {
        // Iteration 2 (Б4, 03 §7.4): against a fortified camp «Штурм!» is led by the commander of the assault with the player's personality
        // (fronts, ram and escort, ladders paid out of the storages, the reserve); the player's own orders stand. An open camp as before.
        EntityId hall = PlunderRules.HallOf(sim, world, camp.Id);
        var fighters = members.Where(m => m != world.HeroEntity && CombatRules.IsAlive(sim, m)).ToList();
        Hunt(sim, world, camp, fighters);
        int index = IndexOfParty(world);
        if (index >= 0)
        {
            IReadOnlyList<int> inside = hall == EntityId.None ? [] : PlunderRules.TilesAround(sim, world, hall, party.EntryTile);
            var context = new Siege.Assault.AssaultContext(index, fighters, camp.Id, camp.Faction, inside, PlunderRules.Burns(sim, camp) ? hall : EntityId.None,
                Siege.Assault.AssaultCommander.PersonalityOf(sim, Building.PlayerSettlement), Player: true);
            int orders = OrdersPerTick;
            Siege.Assault.AssaultCommander.Command(sim, context, ref orders, out bool commanded);
            if (commanded)
            {
                return;
            }
        }

        (IReadOnlyList<int> tiles, EntityId target) = ObjectiveOf(sim, world, party, camp);
        if (tiles.Count == 0)
        {
            return;
        }

        int budget = OrdersPerTick;
        int k = 0;
        foreach (EntityId member in members)
        {
            if (member == world.HeroEntity || !CombatRules.IsAlive(sim, member))
            {
                continue;
            }

            int tile = tiles[k++ % tiles.Count];
            if (world.CombatOrders.TryGet(member, out CombatOrder order)
                && (order.Kind != CombatOrderKind.Objective || (order.Target == target && Contains(tiles, order.Tile))))
            {
                continue;
            }

            if (budget-- <= 0)
            {
                return;
            }

            CombatRules.SetOrder(sim, member, new CombatOrder(CombatOrderKind.Objective, tile, target, CombatStance.Aggressive, sim.Tick));
        }
    }

    // Within this many tiles of its objective's tile a fighter stands at it (the one-in-a-tile rule spreads them): an engine bound, not balance.
    private const int AtObjectiveTiles = 3;

    // Iteration 2 (3b-4): before the plunder begins, a melee fighter of the raid that stands idle at its objective inside the camp (no
    // target, not on the move, not routed) goes for the nearest fighter of the garrison within the plunder radius that it can get next
    // to (up the stairs of a wall or a tower too), at most maxMeleePerTarget at one, by an attack order of the commander (not the
    // player's: the commander's next objective takes over once the target fell). The objective's contact radius left the last orcs on
    // a wall a few tiles off the hall: a melee one held the plunder (PlunderRules.GarrisonHolds) until the raid timed out, and an archer
    // shot the idle fighters one by one. Looked at once in thinkIntervalTicks per fighter (shifted by its entity index); no rolls.
    private static void Hunt(Simulation sim, GameWorld world, SettlementRecord camp, List<EntityId> fighters)
    {
        if (camp.PlunderEndTick != FactionTable.Never || SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return;
        }

        CombatBalanceDef balance = sim.Content.Combat;
        int interval = Math.Max(1, balance.ThinkIntervalTicks);
        int size = world.Size;
        List<EntityId>? garrison = null;
        foreach (EntityId fighter in fighters)
        {
            if ((sim.Tick + fighter.Index) % interval != 0 || !world.CombatOrders.TryGet(fighter, out CombatOrder order) || order.ByPlayer
                || order.Kind != CombatOrderKind.Objective || order.Tile < 0 || !world.Combatants.TryGet(fighter, out Combatant c) || c.Target != EntityId.None
                || Squads.IsFleeing(c) || sim.Content.Get<UnitDef>(c.Unit) is not { IsRanged: false, StructuresOnly: false, Engine: null }
                || (world.Movers.TryGet(fighter, out Heroes.Mover mover) && mover.IsMoving) || !sim.Positions.TryGet(fighter, out Position p)
                || AgentMovement.Distance(p.TileX, p.TileY, order.Tile % size, order.Tile / size) > AtObjectiveTiles)
            {
                continue;
            }

            garrison ??= SettlementMaterializer.GarrisonOf(sim, world, camp).Where(g => PlunderRules.AnyWithin(sim, [g], camp, template.PlunderRadiusTiles)).ToList();
            if (garrison.Count == 0)
            {
                return;
            }

            AgentMovement.Route route = AgentMovement.RouteOf(sim, world, fighter);
            int from = Posts.StandingTile(route.Pathfinder.Grid, p.TileX, p.TileY);
            EntityId best = EntityId.None;
            int bestDistance = int.MaxValue;
            foreach (EntityId enemy in garrison)
            {
                if (!sim.Positions.TryGet(enemy, out Position e) || HuntersOf(world, enemy) >= balance.MaxMeleePerTarget)
                {
                    continue;
                }

                int distance = AgentMovement.Distance(p.TileX, p.TileY, e.TileX, e.TileY);
                if ((distance < bestDistance || (distance == bestDistance && enemy.Index < best.Index)) && from >= 0
                    && CombatRules.CanGetNextTo(world, route, from, (e.TileY * size) + e.TileX))
                {
                    (best, bestDistance) = (enemy, distance);
                }
            }

            if (best != EntityId.None)
            {
                CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Attack, -1, best, CombatStance.Aggressive, sim.Tick));
            }
        }
    }

    // Fighters with an attack order on `enemy`.
    private static int HuntersOf(GameWorld world, EntityId enemy)
    {
        int count = 0;
        foreach (CombatOrder order in world.CombatOrders.Values)
        {
            count += order.Kind == CombatOrderKind.Attack && order.Target == enemy ? 1 : 0;
        }

        return count;
    }

    private static bool HeroWithin(Simulation sim, GameWorld world, SettlementRecord camp, int tiles, out int heroTile)
    {
        heroTile = -1;
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !sim.Positions.TryGet(hero, out Position p))
        {
            return false;
        }

        heroTile = (p.TileY * world.Size) + p.TileX;
        long dx = p.TileX - camp.X;
        long dy = p.TileY - camp.Y;
        return (dx * dx) + (dy * dy) <= (long)tiles * tiles;
    }

    private static bool Contains(IReadOnlyList<int> tiles, int tile)
    {
        for (int i = 0; i < tiles.Count; i++)
        {
            if (tiles[i] == tile)
            {
                return true;
            }
        }

        return false;
    }

    private static int IndexOfParty(GameWorld world)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        for (int i = 0; i < parties.Count; i++)
        {
            if (parties[i].Kind == PartyKind.Player)
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOfSettlement(GameWorld world, int id)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            if (settlements[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private static void Refuse(Simulation sim, string why, int settlement, string mode)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{kind} ({settlement} {mode}) ignored: {why}",
            LogField.Of("kind", CampaignSetCommand.KindName), LogField.Of("settlement", settlement), LogField.Of("mode", mode), LogField.Of("why", why));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, CampaignSetCommand.KindName, why, -1, -1);
    }
}
