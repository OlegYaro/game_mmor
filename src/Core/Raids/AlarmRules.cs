using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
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
/// still hides them unless everyone is called to arms, <see cref="CallToArmsCommand"/>, which makes them defenders like the
/// soldiers) leaves its job and walks to its home, the center or a finished outpost (P-58), whichever is
/// nearest, and takes shelter there (<see cref="ResidentState.Sheltering"/>, then <see cref="ResidentState.Sheltered"/>
/// with <see cref="CombatantConditions.Sheltered"/>: off the map for the fight; without a way there it shelters where it
/// stands). A soldier leaves its job (<see cref="ResidentState.Defending"/>) and, while it has no order, gets a
/// <see cref="CombatOrderKind.Hold"/> order with the <see cref="CombatStance.Defend"/> stance at its post: the posts of
/// <see cref="Siege.ISiegeHooks.DefenderPosts"/> for the direction of the threat, or without walls the meeting tiles next
/// to the center nearest to the threat; the k-th soldier takes post k modulo their number. A soldier of an outpost's garrison
/// holds a post next to its outpost instead (P-58). The job board leaves residents
/// in these three states alone.</para>
/// <para><b>Off.</b> The alarm ends by itself once nothing threatens the settlement for
/// <see cref="CombatBalanceDef.AlarmQuietTicks"/>: no party against the player is on the map, none that was announced is
/// on its way, and no living hostile fighter stands within the territory radius plus
/// <see cref="RaidBalanceDef.EntryMarginTiles"/> of the center. The bell ends it at once. Then the sheltered and the
/// defenders become idle, the fighters of the player lose the orders the alarm gave them (their alarm posts) and the hero
/// leaves the shelter. The player's own orders stay (25.10.2026, owner's decision «пост держится»: a post lasts until the
/// player releases it, <see cref="CombatOrder.ByPlayer"/>; before, command-mode.md had the alarm's end take every order),
/// except those of villagers given during a call to arms: they end with the alarm (30.10.2026, P-125).</para>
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
        ShelterHero(sim, world, onlyInTerritory: true);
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

        bool armed = world.Combat.Alarm.CallToArms;
        world.Combat.Alarm = AlarmState.Off;
        if (armed)
        {
            ReportArms(sim, world, "off", "alarm_off");
        }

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

        var ordered = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            // A villager loses even the player's own order (correctness audit C-3, P-125): out of a call to arms it takes no
            // orders and could not be released, so it would hold the order and never work again.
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
        if (world.Combat.Alarm.On)
        {
            ShelterAndPost(sim, world);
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
        world.Combat.Alarm.On || (world.HeroEntity != EntityId.None && world.Heroes.Get(world.HeroEntity).Activity == HeroActivity.Sheltering);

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

    // Villagers to the shelters, soldiers to their posts.
    private static void ShelterAndPost(Simulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        IReadOnlyList<int>? posts = null;
        int soldier = 0;

        // Nothing below adds or removes residents, so the store can be walked in place.
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Resident resident = world.Residents.Get(entity);
            if (resident.State is ResidentState.Arriving or ResidentState.Leaving || !world.Combatants.TryGet(entity, out Combatant c))
            {
                continue;
            }

            // Villagers take shelter unless everyone is called to arms (24.10.2026); a unit that never fights always does.
            if (content.Get<UnitDef>(c.Unit).Flees || (!world.Combat.Alarm.CallToArms && Combatants.IsVillager(sim, entity)))
            {
                ShelterResident(sim, world, entity, resident);
                continue;
            }

            if (resident.State != ResidentState.Defending)
            {
                JobRules.HoldForCombat(sim, world, entity, sim.Tick);
                SetState(world, entity, ResidentState.Defending);
                SetSheltered(world, entity, false);
            }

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
                else if ((posts ??= Posts(sim, world)).Count > 0)
                {
                    CombatRules.SetOrder(sim, entity, new CombatOrder(CombatOrderKind.Hold, posts[soldier % posts.Count], EntityId.None,
                        CombatStance.Defend, sim.Tick));
                }
            }

            soldier++;
        }
    }

    // A villager walks to its shelter and is inside once it stands still.
    private static void ShelterResident(Simulation sim, GameWorld world, EntityId entity, Resident resident)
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

        JobRules.HoldForCombat(sim, world, entity, sim.Tick);
        world.CombatOrders.Remove(entity);
        Position p = sim.Positions.Get(entity);
        EntityId shelter = ShelterOf(sim, world, resident.Home, p.TileX, p.TileY);
        if (shelter != EntityId.None)
        {
            int door = RaidParty.ApproachTile(sim.Content, world, AgentMovement.SideOf(world, entity), world.Buildings.Get(shelter), p.TileX, p.TileY);
            if (door >= 0 && AgentMovement.Distance(p.TileX, p.TileY, door % world.Size, door / world.Size) > 1
                && AgentMovement.TryPlan(sim, world, entity, door, 1, sprint: false, out Mover planned) && planned.IsMoving)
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

    // The resident's home, the settlement center or a finished outpost of the player (P-58), whichever is nearest (squared
    // distance to the footprint; ties: the home, then the center, then the lower outpost).
    private static EntityId ShelterOf(Simulation sim, GameWorld world, EntityId home, int x, int y)
    {
        EntityId center = Construction.FindCenter(sim);
        bool hasHome = home != EntityId.None && world.Buildings.TryGet(home, out _);
        EntityId best = hasHome ? home : center;
        long bestDistance = best == EntityId.None ? long.MaxValue : Storages.DistanceSquared(sim.Content, world.Buildings.Get(best), x, y);
        if (hasHome && center != EntityId.None)
        {
            long toCenter = Storages.DistanceSquared(sim.Content, world.Buildings.Get(center), x, y);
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
                || !Outposts.IsOutpost(Construction.DefOf(sim.Content, building)))
            {
                continue;
            }

            long toOutpost = Storages.DistanceSquared(sim.Content, building, x, y);
            if (toOutpost < bestDistance)
            {
                (best, bestDistance) = (owners[i], toOutpost);
            }
        }

        return best;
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

    // The posts of the defenders: the siege hooks' for the threat's direction, or the meeting tiles nearest to the threat.
    private static IReadOnlyList<int> Posts(Simulation sim, GameWorld world)
    {
        int threat = ThreatTile(world);
        CompassDirection direction = threat >= 0 ? RaidParty.DirectionFromCenter(sim, world, threat) : CompassDirection.North;
        IReadOnlyList<int> posts = world.SiegeHooks.DefenderPosts(sim, Building.PlayerSettlement, direction);
        if (posts.Count > 0)
        {
            return posts;
        }

        int size = world.Size;
        var tiles = new List<int>(Arrivals.MeetingTiles(sim));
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

    // The entry tile of the first party (by number) against the player that has been announced or is on the map; -1 for none.
    private static int ThreatTile(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.EntryTile >= 0
                && party.State is PartyState.Gathering or PartyState.Marching or PartyState.Engaged or PartyState.Retreating)
            {
                return party.EntryTile;
            }
        }

        return -1;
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
                || Squared(p.TileX - territory.CenterX, p.TileY - territory.CenterY) > reach * reach)
            {
                continue;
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
