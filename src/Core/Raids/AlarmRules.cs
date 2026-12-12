using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The settlement's alarm (FR-NPC-10, FR-HERO-12, ADR 0014, <c>docs/research/command-mode.md</c>; slice C3).
/// </summary>
/// <remarks>
/// <para><b>On.</b> A raid warning raises it (<see cref="AlarmReason.Raid"/>), the bell rings it
/// (<see cref="SetAlarmCommand"/>, <see cref="AlarmReason.Manual"/>). When it goes on the hero, if it stands in the
/// territory, walks to the settlement center and takes shelter there (<see cref="HeroActivity.Sheltering"/>, then
/// <see cref="HeroActivity.Sheltered"/>); it takes no order but <see cref="HeroShelterCommand"/> while it does, and one
/// that leaves the shelter is not sent back for this alarm.</para>
/// <para><b>While on</b> (every tick of the <c>raid</c> system, residents in entity order; newcomers and leavers are left
/// alone): a villager (<see cref="Combatants.IsVillager"/>; since 24.10.2026 villagers fight with a club, but the alarm
/// still hides them unless they stand in the militia, <see cref="CallMilitiaCommand"/>) leaves its job and walks to its home, the center or a finished outpost (P-58), whichever is
/// nearest, and takes shelter there (<see cref="ResidentState.Sheltering"/>, then <see cref="ResidentState.Sheltered"/>
/// with <see cref="CombatantConditions.Sheltered"/>: off the map for the fight; without a way there it shelters where it
/// stands). A soldier leaves its job (<see cref="ResidentState.Defending"/>) and, while it has no order, gets a
/// <see cref="CombatOrderKind.Hold"/> order with the <see cref="CombatStance.Defend"/> stance at its post: the posts of
/// <see cref="Siege.ISiegeHooks.DefenderPosts"/> for the direction of the threat and, with a gate, nearest to the gate the
/// threat would storm (wave 2), or without walls the meeting tiles next to the center the threat can get to, nearest to it; once an enemy
/// ladder stands (wave 2, the habit «weak wall»), the soldiers on the alarm's wall posts run to the posts nearest to it, and
/// once a raid turns back with its loot, the guards on the alarm's posts chase its raiders within the territory (wave 2: the
/// loot of a killed thief goes back); the k-th soldier takes post k modulo their number. A soldier of an outpost's garrison
/// holds a post next to its outpost instead (P-58). The job board leaves residents
/// in these three states alone. Iteration 2 (Б21, ADR 0038): the villagers' shelter and the militia go through the battle port
/// (<see cref="Battle.IBattleCity"/>), and while a battle theatre's defence of the city is in its threat the villagers keep working:
/// they take shelter from its deployment on (<see cref="Battle.BattleRules.DelaysShelter"/>).</para>
/// <para><b>Off.</b> The alarm ends by itself once nothing threatens the settlement for
/// <see cref="CombatBalanceDef.AlarmQuietTicks"/>: no party against the player is on the map, none that was announced is
/// on its way, and no living hostile fighter stands within the territory radius plus
/// <see cref="RaidBalanceDef.EntryMarginTiles"/> of the center. The bell ends it at once. Then the sheltered and the
/// defenders become idle, the fighters of the player lose the orders the alarm gave them (their alarm posts) and the hero
/// leaves the shelter. The player's own orders stay (25.10.2026, owner's decision «пост держится»: a post lasts until the
/// player releases it, <see cref="CombatOrder.ByPlayer"/>; before, command-mode.md had the alarm's end take every order),
/// except those of villagers: they end with the alarm (30.10.2026, P-125).</para>
/// </remarks>
public static partial class AlarmRules
{
    /// <summary><see cref="CombatEvent.Reason"/> of a rejected alarm or shelter command.</summary>
    public const string RefusedReason = "refused";

    /// <summary>True while the alarm is on.</summary>
    public static bool IsOn(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Combat.Alarm.On;
    }

    /// <summary>Raises the alarm for <paramref name="reason"/>; true when it went on (false when it already was, or without a world).</summary>
    public static bool Raise(Simulation sim, AlarmReason reason)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || reason == AlarmReason.None || world.Combat.Alarm.On)
        {
            return false;
        }

        world.Combat.Alarm = new AlarmState(true, reason, sim.Tick, -1);
        Report(sim, world, "on", CombatNames.AlarmReasons[(int)reason]);

        // Wave 5a: a chief who fights in the front ranks stays where he stands (the player leads him into the fight).
        if (!Heroes.ChiefRules.HasEffect(sim, TalentEffects.StandInAlarm))
        {
            ShelterHero(sim, world, onlyInTerritory: true);
        }
        return true;
    }

    /// <summary>
    /// Ends the alarm (<paramref name="why"/> for the event and the log): the sheltered and the defenders become idle, the
    /// player's fighters lose the orders the alarm gave them (not the player's own, <see cref="CombatOrder.ByPlayer"/>, but a
    /// villager loses those too, P-125), the hero leaves the shelter. False when it was off.
    /// </summary>
    public static bool End(Simulation sim, string why)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combat.Alarm.On)
        {
            return false;
        }

        world.Combat.Alarm = AlarmState.Off;

        // Wave 2b: the militia goes home with the alarm (with the alarm off its members return to work).
        DismissMilitia(sim, world, "alarm_off");

        // Iteration 2 (Б21): the sheltered and the defenders go back to their work through the battle port.
        Battle.BattleRules.City(sim).Shelter(false);

        var ordered = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            // A villager loses even the player's own order (correctness audit C-3, P-125): out of the militia it takes no orders and
            // could not be released, so it would hold the order and never work again.
            if (world.Combatants.TryGet(owners[i], out Combatant c) && c.Faction == FactionIds.Player
                && (!orders[i].ByPlayer || Combatants.IsVillager(sim, owners[i])))
            {
                ordered.Add(owners[i]);
            }
        }

        foreach (EntityId entity in ordered)
        {
            world.CombatOrders.Remove(entity);
        }

        Unshelter(world, world.HeroEntity);
        Report(sim, world, "off", why);
        return true;
    }

    /// <summary>
    /// True when the hero is in a shelter or on its way there (<see cref="HeroActivity.Sheltering"/>,
    /// <see cref="HeroActivity.Sheltered"/>): it takes no orders but <see cref="HeroShelterCommand"/>.
    /// </summary>
    public static bool IsHeroSheltered(GameWorld world, EntityId hero)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Heroes.TryGet(hero, out Hero h) && h.Activity is HeroActivity.Sheltering or HeroActivity.Sheltered;
    }

    /// <summary>The alarm's part of the <c>raid</c> system (see the class remarks).</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        UpdateMilitia(sim, world);
        if (world.Combat.Alarm.On)
        {
            ShelterAndPost(sim, world, militiaOnly: false);
            ChaseThieves(sim, world);
            KeepOrEnd(sim, world);
        }

        // The hero that walked to the shelter is inside once it stands still (also when the player sent it without an alarm).
        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && world.Heroes.Get(hero).Activity == HeroActivity.Sheltering && !world.Movers.Get(hero).IsMoving)
        {
            ref Hero h = ref world.Heroes.Get(hero);
            h = h with { Activity = HeroActivity.Sheltered };
            SetSheltered(world, hero, true);
        }
    }

    /// <summary>True when the <c>raid</c> system has alarm work: the alarm is on, or the hero walks to a shelter.</summary>
    internal static bool HasWork(GameWorld world) =>
        world.Combat.Alarm.On || world.Combat.Militia is not null || (world.HeroEntity != EntityId.None && world.Heroes.Get(world.HeroEntity).Activity == HeroActivity.Sheltering);

    /// <summary>Executes <see cref="SetAlarmCommand"/>: the bell raises the alarm, or ends it at once.</summary>
    internal static void SetManual(Simulation sim, bool on)
    {
        bool changed = on ? Raise(sim, AlarmReason.Manual) : End(sim, CombatNames.AlarmReasons[(int)AlarmReason.Manual]);
        if (!changed)
        {
            Refuse(sim, SetAlarmCommand.KindName, on ? "the alarm is already on" : "the alarm is already off");
        }
    }

    /// <summary>
    /// Executes <see cref="HeroShelterCommand"/>: the hero walks to the settlement center and takes shelter (with or without
    /// an alarm, wherever it is), or leaves the shelter and stays out for the rest of this alarm.
    /// </summary>
    internal static void HeroShelter(Simulation sim, bool on)
    {
        if (sim.World is not { } world || world.HeroEntity == EntityId.None)
        {
            Refuse(sim, HeroShelterCommand.KindName, "there is no hero");
            return;
        }

        EntityId hero = world.HeroEntity;
        if (on)
        {
            if (!ShelterHero(sim, world, onlyInTerritory: false))
            {
                Refuse(sim, HeroShelterCommand.KindName, "the hero is down, there is no center or it cannot be reached");
            }

            return;
        }

        if (!IsHeroSheltered(world, hero))
        {
            Refuse(sim, HeroShelterCommand.KindName, "the hero is not in a shelter");
            return;
        }

        Unshelter(world, hero);
        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "The hero leaves the shelter");
    }

    // Villagers to the shelters, soldiers and the militia to their posts; with `militiaOnly` (the alarm is off) only the militia.
    // Iteration 2 (Б21, 03 §17.15 Q3 (б)): the villagers go through the battle port, and while the city's defence is in its threat
    // (a battle theatre follows the raid) they keep working: they take shelter from its deployment on. Without a theatre, at once.
    private static void ShelterAndPost(Simulation sim, GameWorld world, bool militiaOnly)
    {
        if (!militiaOnly && !Battle.BattleRules.DelaysShelter(world))
        {
            Battle.BattleRules.City(sim).Shelter(true);
        }

        ContentCatalog content = sim.Content;
        IReadOnlyList<int>? posts = null;
        int soldier = 0;
        int breach = BreachTile(world);
        MilitiaState? militia = world.Combat.Militia;

        // Nothing below adds or removes residents, so the store can be walked in place.
        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Resident resident = world.Residents.Get(entity);

            // Step 3b, wave 3б.11 (A2-19): one off the map (with the hero's travel, or carried off by a raid) is no defender here.
            if (resident.State is ResidentState.Arriving or ResidentState.Leaving || city.IsAway(entity) || !world.Combatants.TryGet(entity, out Combatant c))
            {
                continue;
            }

            // Villagers take shelter unless they stand in the militia (wave 2b); a unit that never fights always does.
            bool member = militia is not null && militia.Contains(entity);
            if (militiaOnly && !member)
            {
                continue;
            }

            if (content.Get<UnitDef>(c.Unit).Flees || (!member && Combatants.IsVillager(sim, entity)))
            {
                continue; // sheltered by the port above (or still at work in the defence's threat)
            }

            if (resident.State != ResidentState.Defending)
            {
                JobRules.HoldForCombat(sim, world, entity, sim.Tick);
                SetState(world, entity, ResidentState.Defending);
                SetSheltered(world, entity, false);
            }

            // Wave 2: an enemy ladder stands — the defenders on the alarm's wall posts (not the player's posts, not a tower's
            // archers, not an outpost's garrison) run to the posts nearest to it; the k-th takes post k as before.
            CombatStance stance = CombatStance.Defend;
            if (breach >= 0 && world.CombatOrders.TryGet(entity, out CombatOrder held) && held is { ByPlayer: false, Kind: CombatOrderKind.Hold } && held.Stance == stance
                && CombatRules.IsAlive(sim, entity) && OutpostPost(sim, world, entity) < 0 && (posts ??= Posts(sim, world, breach)).Count > 0
                && held.Tile != posts[soldier % posts.Count])
            {
                CombatRules.SetOrder(sim, entity, held with { Tile = posts[soldier % posts.Count], IssuedTick = sim.Tick });
            }

            // Step 2 wave 2.4a (CUT-15): a soldier takes its post in debt too (the debt only lowers its squad's start morale).
            if (!world.CombatOrders.Has(entity) && CombatRules.IsAlive(sim, entity))
            {
                // An archer of a tower holds on top of it, shooting what comes within reach (P-65, 24.10.2026); a soldier
                // of an outpost's garrison holds its post at the outpost (P-58).
                int towerPost = JobRules.TakeTowerPost(sim, world, entity);
                int outpostPost = towerPost >= 0 ? -1 : OutpostPost(sim, world, entity);
                if (towerPost >= 0)
                {
                    CombatRules.SetOrder(sim, entity, new CombatOrder(CombatOrderKind.Hold, towerPost, EntityId.None, CombatStance.Hold, sim.Tick));
                }
                else if (outpostPost >= 0)
                {
                    CombatRules.SetOrder(sim, entity, new CombatOrder(CombatOrderKind.Hold, outpostPost, EntityId.None, CombatStance.Defend, sim.Tick));
                }
                else if ((posts ??= Posts(sim, world, breach)).Count > 0)
                {
                    CombatRules.SetOrder(sim, entity, new CombatOrder(CombatOrderKind.Hold, posts[soldier % posts.Count], EntityId.None, stance, sim.Tick));
                }
            }

            soldier++;
        }
    }

    // Wave 2 (MOT-021, К5: the loot of a killed thief goes back): a raider of a retreating party within the territory that carries
    // loot is chased
    // by the nearest guard on an alarm post (a melee defender holding a post the alarm gave, not the player's, not on a tower,
    // not of an outpost) that chases nobody yet: an attack order, which ends at the raider's death in holding where the guard
    // stands. Raiders in entity order, guards by distance then entity order; retreating raiders do not fight back.
    private static void ChaseThieves(Simulation sim, GameWorld world)
    {
        if (Construction.GetTerritory(sim) is not { } territory || !world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.State == PartyState.Retreating))
        {
            return;
        }

        var hunted = new HashSet<EntityId>();
        var hunters = new List<(EntityId Guard, int X, int Y)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            if (!world.CombatOrders.TryGet(entity, out CombatOrder order) || order.ByPlayer || !CombatRules.IsAlive(sim, entity)
                || world.Residents.Get(entity).State != ResidentState.Defending || !sim.Positions.TryGet(entity, out Position at))
            {
                continue;
            }

            if (order.Kind == CombatOrderKind.Attack)
            {
                hunted.Add(order.Target);
            }
            else if (order is { Kind: CombatOrderKind.Hold, Stance: CombatStance.Defend or CombatStance.Aggressive } && !sim.Content.Get<UnitDef>(world.Combatants.Get(entity).Unit).IsRanged
                && OutpostPost(sim, world, entity) < 0 && !Combat.Morale.Waits(world, entity, order))
            {
                hunters.Add((entity, at.TileX, at.TileY));
            }
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Building.PlayerSettlement || party.State != PartyState.Retreating)
            {
                continue;
            }

            foreach (EntityId raider in RaidTactics.MembersOf(world, party.Id))
            {
                if (hunters.Count == 0)
                {
                    return;
                }

                if (hunted.Contains(raider) || !CombatRules.IsAlive(sim, raider) || !world.Inventories.TryGet(raider, out Inventory pack) || pack.UsedStacks == 0
                    || !sim.Positions.TryGet(raider, out Position p) || !territory.Contains(p.TileX, p.TileY))
                {
                    continue;
                }

                int best = 0;
                for (int k = 1; k < hunters.Count; k++)
                {
                    int d = AgentMovement.Distance(hunters[k].X, hunters[k].Y, p.TileX, p.TileY);
                    int b = AgentMovement.Distance(hunters[best].X, hunters[best].Y, p.TileX, p.TileY);
                    if (d < b || (d == b && hunters[k].Guard.Index < hunters[best].Guard.Index))
                    {
                        best = k;
                    }
                }

                CombatRules.SetOrder(sim, hunters[best].Guard, new CombatOrder(CombatOrderKind.Attack, -1, raider, CombatStance.Aggressive, sim.Tick));
                hunters.RemoveAt(best);
            }
        }
    }

    // The post of a soldier assigned to an outpost's garrison (P-58): the passable tile around the outpost nearest to the
    // soldier (squared distance, ties to the lower index); -1 for any other resident or when no tile around it is passable.
    private static int OutpostPost(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId workplace = WorkCrews.WorkplaceOf(world, entity);
        if (workplace == EntityId.None || !world.Buildings.TryGet(workplace, out Building building)
            || !Outposts.IsOutpost(Construction.DefOf(sim.Content, building)) || !sim.Positions.TryGet(entity, out Position p))
        {
            return -1;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int y = building.Y - 1; y <= building.Y + height; y++)
        {
            for (int x = building.X - 1; x <= building.X + width; x++)
            {
                bool ring = x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height;
                long distance = Squared(x - p.TileX, y - p.TileY);
                if (ring && grid.Contains(x, y) && grid.IsPassable(x, y) && distance < bestDistance)
                {
                    (best, bestDistance) = (grid.Index(x, y), distance);
                }
            }
        }

        return best;
    }

    // The posts of the defenders: the siege hooks' for the threat's direction (at the breach of a standing enemy ladder, wave
    // 2), or the meeting tiles the threat can get to, nearest to it. Step 3b, wave 3б.7 (A2-26): the warning names the step, so against
    // thieves or a foray (no ladder standing) the guards take posts around what they go for instead.
    private static IReadOnlyList<int> Posts(Simulation sim, GameWorld world, int breach)
    {
        if (breach < 0 && TargetPosts(sim, world) is { Count: > 0 } guarded)
        {
            return guarded;
        }

        int threat = ThreatTile(world);
        CompassDirection direction = threat >= 0 ? RaidParty.DirectionFromCenter(sim, world, threat) : CompassDirection.North;
        IReadOnlyList<int> posts = world.SiegeHooks.DefenderPosts(sim, Building.PlayerSettlement, direction, threat, breach);
        if (posts.Count > 0)
        {
            return posts;
        }

        int size = world.Size;
        var tiles = new List<int>(Arrivals.MeetingTilesReachableFrom(sim, threat)); // not a tile shut in next to the center
        if (threat >= 0)
        {
            int tx = threat % size;
            int ty = threat / size;
            tiles.Sort((a, b) =>
            {
                long da = Squared((a % size) - tx, (a / size) - ty);
                long db = Squared((b % size) - tx, (b / size) - ty);
                return da != db ? da.CompareTo(db) : a.CompareTo(b);
            });
        }

        return tiles;
    }

    // The wall tile of the first standing ladder (entity order) of a party on the player's map against the player's settlement;
    // -1 for none (wave 2: the defenders answer a breach).
    private static int BreachTile(GameWorld world)
    {
        if (world.Ladders.Count == 0)
        {
            return -1;
        }

        ReadOnlySpan<EntityId> owners = world.Ladders.Entities;
        Span<Siege.Ladder> values = world.Ladders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Siege.Ladder ladder = values[i];
            if (ladder.State == Siege.LadderState.Up && world.Factions.Parties.Any(p => p.Id == ladder.Party && p.Target == Building.PlayerSettlement
                && p.State is PartyState.Engaged or PartyState.Retreating))
            {
                return ladder.WallTile;
            }
        }

        return -1;
    }

    // Step 3b, wave 3б.7 (A2-26): the passable tiles (the player's path search) within CombatBalanceDef.ContactTiles of the target of the
    // threat's party (RaidTactics.TargetTile: where a raider stands «at» it) when that party is on a step of the ladder that goes for the edge
    // or a storage, nearest to the target first, then nearest to the party's entry, then by tile index; empty for a party that goes for the
    // center, has no target or took a commander.
    private static List<int> TargetPosts(Simulation sim, GameWorld world)
    {
        var posts = new List<int>();
        PartyRecord? party = ThreatParty(world);
        RaidObjective objective = party is null ? RaidObjective.Center : RaidTiers.ObjectiveOf(sim.Content, party.Tier);
        int target = party is null || party.Assault is not null || objective == RaidObjective.Center ? -1 : RaidTactics.TargetTile(sim, world, party, objective);
        if (target < 0)
        {
            return posts;
        }

        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        int size = world.Size;
        int tx = target % size;
        int ty = target / size;
        int reach = sim.Content.Combat.ContactTiles;
        for (int y = ty - reach; y <= ty + reach; y++)
        {
            for (int x = tx - reach; x <= tx + reach; x++)
            {
                if (grid.Contains(x, y) && grid.IsPassable(x, y) && world.Pathfinder.IsReachable(target, grid.Index(x, y)))
                {
                    posts.Add(grid.Index(x, y));
                }
            }
        }

        int ex = party!.EntryTile % size;
        int ey = party.EntryTile / size;
        posts.Sort((a, b) =>
        {
            int da = AgentMovement.Distance(a % size, a / size, tx, ty);
            int db = AgentMovement.Distance(b % size, b / size, tx, ty);
            long sa = Squared((a % size) - ex, (a / size) - ey);
            long sb = Squared((b % size) - ex, (b / size) - ey);
            return da != db ? da.CompareTo(db) : sa != sb ? sa.CompareTo(sb) : a.CompareTo(b);
        });
        return posts;
    }

    // The entry tile of the first party (by number) against the player that has been announced or is on the map; -1 for none.
    private static int ThreatTile(GameWorld world) => ThreatParty(world)?.EntryTile ?? -1;

    // That first party, or null.
    private static PartyRecord? ThreatParty(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.EntryTile >= 0
                && party.State is PartyState.Gathering or PartyState.Marching or PartyState.Engaged or PartyState.Retreating)
            {
                return party;
            }
        }

        return null;
    }

    // Counts the quiet ticks and ends the alarm after enough of them.
    private static void KeepOrEnd(Simulation sim, GameWorld world)
    {
        AlarmState alarm = world.Combat.Alarm;
        if (Threatened(sim, world))
        {
            if (alarm.QuietSinceTick != -1)
            {
                world.Combat.Alarm = alarm with { QuietSinceTick = -1 };
            }

            return;
        }

        if (alarm.QuietSinceTick == -1)
        {
            world.Combat.Alarm = alarm with { QuietSinceTick = sim.Tick };
        }
        else if (sim.Tick - alarm.QuietSinceTick >= sim.Content.Combat.AlarmQuietTicks)
        {
            End(sim, "quiet");
        }
    }

    // A party against the player is on the map or announced and on its way, or a hostile fighter stands in the zone.
    private static bool Threatened(Simulation sim, GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Building.PlayerSettlement)
            {
                continue;
            }

            if (party.State is PartyState.Engaged or PartyState.Retreating
                || (party.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= party.WarnTick))
            {
                return true;
            }
        }

        if (Construction.GetTerritory(sim) is not { } territory)
        {
            return false;
        }

        long reach = territory.Radius + (long)sim.Content.Raids.EntryMarginTiles;
        Span<sbyte> hostile = stackalloc sbyte[Math.Min(32, FactionIds.Count(sim.Content))];
        hostile.Fill(-1);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction == FactionIds.Player || c.Faction >= hostile.Length || c.Hp <= 0 || (c.Flags & CombatantConditions.Downed) != 0
                || !sim.Positions.TryGet(owners[i], out Position p)
                || Squared(p.TileX - territory.CenterX, p.TileY - territory.CenterY) > reach * reach
                || Loot.LairSites.IsOccupant(sim, owners[i], out _))
            {
                continue; // wave 4: a place of power's guard or band keeps to its place and raises no alarm
            }

            if (hostile[c.Faction] < 0)
            {
                hostile[c.Faction] = FactionRules.IsHostile(sim, FactionIds.Player, c.Faction) ? (sbyte)1 : (sbyte)0;
            }

            if (hostile[c.Faction] == 1)
            {
                return true;
            }
        }

        return false;
    }

    // The hero walks to the center and takes shelter; false when it is down, there is no center, it stands outside the
    // territory (when asked) or the center cannot be reached.
    private static bool ShelterHero(Simulation sim, GameWorld world, bool onlyInTerritory)
    {
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !sim.Positions.TryGet(hero, out Position p))
        {
            return false;
        }

        Hero h = world.Heroes.Get(hero);
        if (h.Activity is HeroActivity.Sheltering or HeroActivity.Sheltered)
        {
            return true;
        }

        EntityId center = Construction.FindCenter(sim);
        // M5 slice C5: a travelling hero is off the map; the alarm stops the travel (Travel.TravelRules) and the hero walks home.
        if (h.Activity is HeroActivity.Downed or HeroActivity.Travelling || center == EntityId.None
            || (onlyInTerritory && Construction.GetTerritory(sim) is { } territory && !territory.Contains(p.TileX, p.TileY)))
        {
            return false;
        }

        int door = RaidParty.ApproachTile(sim.Content, world, AgentMovement.SideOf(world, hero), world.Buildings.Get(center), p.TileX, p.TileY);
        Mover planned = Mover.Idle;
        if (door < 0 || (AgentMovement.Distance(p.TileX, p.TileY, door % world.Size, door / world.Size) > 1
            && !AgentMovement.TryPlan(sim, world, hero, door, 1, sprint: false, out planned)))
        {
            return false;
        }

        world.Movers.Get(hero) = planned.IsMoving ? planned : world.Movers.Get(hero).Halt();
        world.CombatOrders.Remove(hero);
        ref Hero stored = ref world.Heroes.Get(hero);
        stored = stored.Stop(stored.LastStop) with { Activity = HeroActivity.Sheltering };
        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "The hero goes to the shelter");
        return true;
    }

    private static void Unshelter(GameWorld world, EntityId hero)
    {
        if (!IsHeroSheltered(world, hero))
        {
            return;
        }

        ref Mover mover = ref world.Movers.Get(hero);
        mover = mover.Halt();
        ref Hero h = ref world.Heroes.Get(hero);
        h = h.Stop(h.LastStop);
        SetSheltered(world, hero, false);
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

    private static void Report(Simulation sim, GameWorld world, string state, string why)
    {
        world.AddCombatEvent(sim.Tick, CombatEventKind.AlarmChanged, EntityId.None, EntityId.None, state, why, -1, -1);
        sim.Log.Write(sim.Tick, LogLevel.Warning, CombatRules.LogCategory, "The alarm is {state} ({why})", LogField.Of("state", state), LogField.Of("why", why));
    }

    private static void Refuse(Simulation sim, string kind, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Info, "commands", "{kind} ignored: {why}", LogField.Of("kind", kind), LogField.Of("why", why));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, RefusedReason, -1, -1);
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
