using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Travel;

/// <summary>
/// What a travel would be (M5 slice C5; <see cref="TravelRules.Plan"/>): the refusal, or the target tile, the travel time, the
/// route and the members.
/// </summary>
/// <param name="Refusal"><see cref="TravelRefusal.None"/> when the travel can start.</param>
/// <param name="TargetTile">The tile the party would go to (the nearest reachable tile to the point picked); -1 when refused.</param>
/// <param name="Ticks">Travel time in ticks; 0 when refused.</param>
/// <param name="Route">The route's tiles; empty when refused.</param>
/// <param name="Members">The hero, then the companions; empty when refused.</param>
public readonly record struct TravelPlan(TravelRefusal Refusal, int TargetTile, long Ticks, IReadOnlyList<int> Route, IReadOnlyList<EntityId> Members)
{
    /// <summary>True when the travel can start.</summary>
    public bool CanStart => Refusal == TravelRefusal.None;

    internal static TravelPlan Refused(TravelRefusal refusal) => new(refusal, -1, 0, [], []);
}

/// <summary>
/// Travel across the world map (M5 slice C5, FR-WORLD-16, FR-WORLD-12, MVP «Как герой перемещается»;
/// <c>docs/research/world-map-travel.md</c>, ADR 0015 «С5»): the hero and the companions the player picked go to an explored
/// point, and the trip costs game time.
/// </summary>
/// <remarks>
/// <para><b>Start</b> (<see cref="TravelCommand"/>, <see cref="Plan"/>). Refused while the party travels, the hero is down or in a
/// shelter, the alarm is on or a raid on the settlement is announced or on the map, the player's own raid is under way, or a
/// living hostile fighter stands within <see cref="TravelBalanceDef.CombatRadiusTiles"/> of the hero; for a companion that is
/// not a living resident of the player's within <see cref="TravelBalanceDef.CompanionRadiusTiles"/> of the hero (or busy:
/// arriving, leaving, in an alarm), for more than <see cref="TravelBalanceDef.MaxCompanions"/>; for a target outside the map,
/// still unknown in the fog (unexplored land is reached only on foot), nearer than
/// <see cref="TravelBalanceDef.MinDistanceTiles"/> or with no reachable tile within <see cref="TravelBalanceDef.PlaceRadiusTiles"/>.
/// The route is <see cref="TravelRoute"/>; the time is
/// <c>max(minTicks, ceil(cost × slowest step ticks × timePermille / (10 × season travel permille)))</c> (the season's
/// <see cref="SeasonDef.TravelPermille"/>, 1000 outside winter, wave 3), where the slowest member is the one with
/// the most ticks per tile (the hero <see cref="HeroBalanceDef.StepTicks"/>, a resident
/// <see cref="EconomyBalanceDef.ResidentStepTicks"/>): walking plain ground at that pace takes the same time.</para>
/// <para><b>On the way</b> the record lives in the factions' table (<see cref="FactionTable.Travel"/>, saved, hashed). The members
/// keep the position they left from but are off the map: the hero's activity and the companions' state are
/// <c>travelling</c> (no orders, no work, nobody leaves from hunger), their movers are idle, and they carry the
/// <see cref="CombatantConditions.Sheltered"/> flag, which takes them out of the fight as a shelter does. Fighters who follow
/// the hero wait where they stand. The settlement goes on in the full simulation.</para>
/// <para><b>End</b> (the <c>travel</c> system, after <c>factions</c>, so a raid warning of the same tick counts): at
/// <see cref="TravelRecord.ArriveTick"/> the members stand on the free tiles around the target, nearest first; the fog opens
/// around them by the usual sight rules. When the alarm goes on or a raid against the settlement is announced or on the map, the
/// travel stops: the party stands at the point of the route it has reached (share of the route's length = share of the time
/// gone, <see cref="TravelRoute.TileAt"/>), on the nearest free tiles of the target's component. <see cref="TravelCancelCommand"/>
/// stops it the same way. Events: <see cref="TravelEventKind"/>.</para>
/// </remarks>
public static class TravelRules
{
    /// <summary>Log category.</summary>
    public const string LogCategory = "travel";

    /// <summary><see cref="TravelEvent.Reason"/> of an interruption by the alarm.</summary>
    public const string AlarmReason = "alarm";

    /// <summary><see cref="TravelEvent.Reason"/> of an interruption by an announced raid.</summary>
    public const string RaidReason = "raid";

    /// <summary>True while the player's party travels.</summary>
    public static bool IsTravelling(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Factions.Travel is not null;
    }

    /// <summary>True when <paramref name="entity"/> is a member of the travelling party (off the map).</summary>
    public static bool IsAway(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Factions.Travel is { } travel && travel.Members.Contains(entity);
    }

    /// <summary>
    /// What a travel of the hero and <paramref name="companions"/> to tile (<paramref name="x"/>, <paramref name="y"/>) would be
    /// now (see the class remarks). Changes nothing; the game shows the time before the player confirms.
    /// </summary>
    public static TravelPlan Plan(Simulation sim, int x, int y, IReadOnlyList<EntityId> companions)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(companions);
        if (sim.World is not { } world || world.HeroEntity == EntityId.None || !sim.Positions.TryGet(world.HeroEntity, out Position heroAt))
        {
            return TravelPlan.Refused(TravelRefusal.NoHero);
        }

        if (world.Factions.Travel is not null)
        {
            return TravelPlan.Refused(TravelRefusal.AlreadyTravelling);
        }

        if (ThreatAtHome(sim, world) is not null)
        {
            return TravelPlan.Refused(TravelRefusal.Threat);
        }

        EntityId hero = world.HeroEntity;
        if (!CombatRules.IsAlive(sim, hero) || world.Heroes.Get(hero).Activity is HeroActivity.Downed or HeroActivity.Sheltering or HeroActivity.Sheltered)
        {
            return TravelPlan.Refused(TravelRefusal.HeroBusy);
        }

        if (world.Factions.Parties.Any(p => p.Kind == PartyKind.Player))
        {
            return TravelPlan.Refused(TravelRefusal.OwnRaid);
        }

        TravelBalanceDef balance = sim.Content.Travel;
        if (EnemyNear(sim, world, heroAt.TileX, heroAt.TileY, balance.CombatRadiusTiles))
        {
            return TravelPlan.Refused(TravelRefusal.InCombat);
        }

        TravelRefusal companionRefusal = CheckCompanions(sim, world, hero, heroAt, companions, balance);
        if (companionRefusal != TravelRefusal.None)
        {
            return TravelPlan.Refused(companionRefusal);
        }

        if (!world.Pathfinder.Grid.Contains(x, y))
        {
            return TravelPlan.Refused(TravelRefusal.OutsideMap);
        }

        if (world.Fog.GetState(x, y) == FogState.Unknown)
        {
            return TravelPlan.Refused(TravelRefusal.Unexplored);
        }

        if (AgentMovement.Distance(heroAt.TileX, heroAt.TileY, x, y) < balance.MinDistanceTiles)
        {
            return TravelPlan.Refused(TravelRefusal.TooNear);
        }

        int size = world.Size;
        int start = (heroAt.TileY * size) + heroAt.TileX;
        int component = world.Pathfinder.Connectivity.GetComponent(start);
        List<int> near = component == ConnectivityMap.NoComponent ? [] : TravelRoute.FreeTilesAround(world, (y * size) + x, component, 1, balance.PlaceRadiusTiles);
        if (near.Count == 0 || !TravelRoute.TryPlan(world, start, near[0], balance.CellTiles, out int[] route, out long cost))
        {
            return TravelPlan.Refused(TravelRefusal.Unreachable);
        }

        EntityId[] members = [hero, .. companions];
        return new TravelPlan(TravelRefusal.None, near[0], TicksOf(sim, world, cost, members), route, members);
    }

    /// <summary>
    /// A trip of <paramref name="members"/> off the map from tile <paramref name="start"/> to the free tile nearest
    /// <paramref name="target"/> in the start's component (wave 5b-2: the campaign's march and its way home): the tile reached and
    /// the time, by the rules of a travel (see the class remarks). False when no tile near the target can be reached.
    /// </summary>
    internal static bool TryTrip(Simulation sim, GameWorld world, int start, int target, IReadOnlyList<EntityId> members, out int arrival, out long ticks)
    {
        arrival = -1;
        ticks = 0;
        TravelBalanceDef balance = sim.Content.Travel;
        int component = world.Pathfinder.Connectivity.GetComponent(start);
        List<int> near = component == ConnectivityMap.NoComponent ? [] : TravelRoute.FreeTilesAround(world, target, component, 1, balance.PlaceRadiusTiles);
        if (near.Count == 0 || members.Count == 0 || !TravelRoute.TryPlan(world, start, near[0], balance.CellTiles, out _, out long cost))
        {
            return false;
        }

        arrival = near[0];
        ticks = TicksOf(sim, world, cost, members);
        return true;
    }

    // The time of a trip of route cost `cost` at the pace of the slowest member (see the class remarks).
    private static long TicksOf(Simulation sim, GameWorld world, long cost, IReadOnlyList<EntityId> members)
    {
        TravelBalanceDef balance = sim.Content.Travel;
        int stepTicks = members.Max(m => StepTicksOf(sim, world, m));
        // Wave 3 (К15): the season slows the way across the map (winter: snow on the roads).
        long denominator = (long)PathCosts.Straight * Economy.Seasons.TravelPermille(sim);
        long ticks = Math.Max(balance.MinTicks, ((cost * stepTicks * balance.TimePermille) + denominator - 1) / denominator);
        return Math.Max(balance.MinTicks, Heroes.ChiefRules.Scale(sim, TalentEffects.TravelPermille, ticks, up: true)); // wave 5a: the strider
    }

    /// <summary>
    /// The residents who could come along now (alive, the player's, not busy, within
    /// <see cref="TravelBalanceDef.CompanionRadiusTiles"/> of the hero), soldiers first, each group in entity order; empty without a
    /// hero or while the party travels. The game lists them for the player to pick.
    /// </summary>
    public static IReadOnlyList<EntityId> Candidates(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Factions.Travel is not null || world.HeroEntity == EntityId.None
            || !sim.Positions.TryGet(world.HeroEntity, out Position heroAt))
        {
            return [];
        }

        var soldiers = new List<EntityId>();
        var others = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId resident = owners[i];
            if (CheckCompanions(sim, world, world.HeroEntity, heroAt, [resident], sim.Content.Travel) == TravelRefusal.None)
            {
                (Combatants.IsVillager(sim, resident) ? others : soldiers).Add(resident);
            }
        }

        // Wave 5b-1 (07_critic_siege С30): the player's siege engines near the hero come along too, after the soldiers.
        var engines = new List<EntityId>();
        ReadOnlySpan<EntityId> fighters = world.Combatants.Entities;
        for (int i = 0; i < fighters.Length; i++)
        {
            if (!world.Residents.Has(fighters[i]) && Siege.SiegeWorks.IsEngine(sim, fighters[i])
                && CheckCompanions(sim, world, world.HeroEntity, heroAt, [fighters[i]], sim.Content.Travel) == TravelRefusal.None)
            {
                engines.Add(fighters[i]);
            }
        }

        return [.. soldiers, .. engines, .. others];
    }

    /// <summary>Executes <see cref="TravelCommand"/>: the party sets out, or the command is refused with an event.</summary>
    public static void Begin(Simulation sim, int x, int y, IReadOnlyList<EntityId> companions)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TravelPlan plan = Plan(sim, x, y, companions);
        if (!plan.CanStart)
        {
            Refuse(sim, TravelCommand.KindName, plan.Refusal);
            return;
        }

        GameWorld world = sim.World!;
        Position heroAt = sim.Positions.Get(world.HeroEntity);
        int start = (heroAt.TileY * world.Size) + heroAt.TileX;
        var record = new TravelRecord(sim.Tick, sim.Tick + plan.Ticks, start, plan.TargetTile, plan.Members, plan.Route);
        world.Factions.Travel = record;
        foreach (EntityId member in record.Members)
        {
            TakeOff(sim, world, member);
        }

        world.AddTravelEvent(sim.Tick, TravelEventKind.Started, string.Empty, record.TargetTile, plan.Ticks);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The hero sets out with {companions} companions for {x},{y}: {ticks} ticks",
            LogField.Of("companions", record.Members.Count - 1), LogField.Of("x", record.TargetTile % world.Size), LogField.Of("y", record.TargetTile / world.Size),
            LogField.Of("ticks", plan.Ticks));
    }

    /// <summary>Executes <see cref="TravelCancelCommand"/>: the party stops where it has got to, or the command is refused.</summary>
    public static void Cancel(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World?.Factions.Travel is null)
        {
            Refuse(sim, TravelCancelCommand.KindName, TravelRefusal.NotTravelling);
            return;
        }

        Stop(sim, sim.World, TravelEventKind.Cancelled, string.Empty);
    }

    /// <summary>The <c>travel</c> system: the party arrives, or a threat at home stops it (see the class remarks).</summary>
    public static void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Factions.Travel is not { } travel)
        {
            return;
        }

        if (ThreatAtHome(sim, world) is { } why)
        {
            Stop(sim, world, TravelEventKind.Interrupted, why);
            return;
        }

        if (sim.Tick >= travel.ArriveTick)
        {
            PutDown(sim, world, travel, travel.TargetTile, HeroStopReason.Arrived);
            world.AddTravelEvent(sim.Tick, TravelEventKind.Arrived, string.Empty, travel.TargetTile, 0);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The hero arrives at {x},{y}", LogField.Of("x", travel.TargetTile % world.Size),
                LogField.Of("y", travel.TargetTile / world.Size));
        }
    }

    /// <summary>
    /// The tile of the route the travelling party has reached by now (share of the route = share of the time gone); -1 when nobody
    /// travels.
    /// </summary>
    public static int CurrentTile(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Factions.Travel is not { } travel)
        {
            return -1;
        }

        return TravelRoute.TileAt(travel.Route, world.Size, sim.Tick - travel.StartTick, travel.ArriveTick - travel.StartTick);
    }

    /// <summary>
    /// Why the settlement is threatened (<see cref="AlarmReason"/> or <see cref="RaidReason"/>), or null: the alarm is on, or a
    /// party against the player is on the map or has been announced and is on its way (the alarm's own rule).
    /// </summary>
    public static string? ThreatAtHome(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (world.Combat.Alarm.On)
        {
            return AlarmReason;
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement
                && (party.State is PartyState.Engaged or PartyState.Retreating
                    || (party.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= party.WarnTick)))
            {
                return RaidReason;
            }
        }

        return null;
    }

    /// <summary>
    /// Checks the members of a loaded travel against the restored entities: alive, the hero first and travelling, the others
    /// residents in the travelling state or (wave 5b-1) siege engines off the map. The first problem, or null.
    /// </summary>
    internal static string? CheckMembers(Simulation sim, TravelRecord? travel)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (travel is null)
        {
            return null;
        }

        GameWorld world = sim.World!;
        if (travel.ArriveTick <= sim.Tick)
        {
            return $"it arrives at {travel.ArriveTick}, not after tick {sim.Tick}";
        }

        for (int i = 0; i < travel.Members.Count; i++)
        {
            EntityId member = travel.Members[i];
            bool ok = sim.Entities.IsAlive(member) && sim.Positions.Has(member) && world.Movers.Has(member)
                && (i == 0
                    ? world.Heroes.TryGet(member, out Hero hero) && hero.Activity == HeroActivity.Travelling
                    : world.Residents.TryGet(member, out Resident resident) ? resident.State == ResidentState.Travelling
                    : Siege.SiegeWorks.IsEngine(sim, member) && (world.Combatants.Get(member).Flags & CombatantConditions.Sheltered) != 0);
            if (!ok)
            {
                return $"member {member} is not alive, not the hero or not travelling";
            }
        }

        return null;
    }

    /// <summary>
    /// A loaded travel without the companions that are no longer alive entities (audit C-6, 30.10.2026): before that date an
    /// arrow could kill a companion on the way and leave it in the party, and every save until the arrival was refused. The
    /// hero is never dropped (it cannot die); the record itself when nothing is dropped.
    /// </summary>
    internal static TravelRecord? WithoutDeadCompanions(Simulation sim, TravelRecord? travel)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (travel is null || travel.Members.Count < 2 || travel.Members.Skip(1).All(sim.Entities.IsAlive))
        {
            return travel;
        }

        return travel with { Members = [travel.Members[0], .. travel.Members.Skip(1).Where(sim.Entities.IsAlive)] };
    }

    /// <summary>
    /// <paramref name="resident"/> died (<see cref="ResidentRules.Die"/>): a companion on the way leaves the travelling party,
    /// so the party and every save until the arrival stay valid (audit C-6, 30.10.2026). Nothing when it is not a member.
    /// </summary>
    internal static void LeaveParty(GameWorld world, EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Factions.Travel is { } travel && travel.Members.Skip(1).Contains(resident))
        {
            world.Factions.Travel = travel with { Members = travel.Members.Where(m => m != resident).ToArray() };
        }
    }

    /// <summary>
    /// The member leaves the map (a travel, wave 5b-2: the campaign's trips): an idle mover, the travelling activity or state, out
    /// of the fight; a resident's job ends.
    /// </summary>
    internal static void TakeOff(Simulation sim, GameWorld world, EntityId member)
    {
        if (world.Heroes.Has(member))
        {
            ref Hero hero = ref world.Heroes.Get(member);
            hero = hero with { Activity = HeroActivity.Travelling, TargetX = -1, TargetY = -1, ActionTicks = 0 };
        }
        else if (world.Residents.Has(member))
        {
            JobRules.HoldForCombat(sim, world, member, sim.Tick);
            ref Resident resident = ref world.Residents.Get(member);
            resident = resident with { State = ResidentState.Travelling };
        }

        world.Movers.Get(member) = Mover.Idle;
        SetOffMap(world, member, true);
        // An arrow shot at it before it left falls with nobody to hit (audit C-6, 30.10.2026).
        Projectiles.DropAimedAt(world, member);
    }

    // The party stops at the point of the route it has reached.
    private static void Stop(Simulation sim, GameWorld world, TravelEventKind kind, string why)
    {
        TravelRecord travel = world.Factions.Travel!;
        int at = TravelRoute.TileAt(travel.Route, world.Size, sim.Tick - travel.StartTick, travel.ArriveTick - travel.StartTick);
        int stood = PutDown(sim, world, travel, at, HeroStopReason.Stopped);
        world.AddTravelEvent(sim.Tick, kind, why, stood, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The travel is {how} at {x},{y}", LogField.Of("how", kind == TravelEventKind.Cancelled ? "cancelled" : $"interrupted ({why})"),
            LogField.Of("x", stood % world.Size), LogField.Of("y", stood / world.Size));
    }

    // The living members stand on the free tiles around `center` (of the target's component, else the start's), nearest first;
    // they share the last one when there are too few; with none at all they stand where they left from. The record goes.
    // Returns the hero's tile.
    private static int PutDown(Simulation sim, GameWorld world, TravelRecord travel, int center, HeroStopReason reason)
    {
        world.Factions.Travel = null;
        return PutDownAround(sim, world, travel.Members, center, travel.TargetTile, travel.StartTile, reason);
    }

    /// <summary>
    /// The living <paramref name="members"/> come back onto the map on the free tiles around <paramref name="center"/> (of the
    /// component of <paramref name="targetTile"/>, else of <paramref name="startTile"/>), nearest first; they share the last one
    /// when there are too few; with none at all they stand on the start tile. Returns the hero's tile (the first tile without a
    /// hero among them).
    /// </summary>
    internal static int PutDownAround(Simulation sim, GameWorld world, IReadOnlyList<EntityId> members, int center, int targetTile, int startTile,
        HeroStopReason reason)
    {
        ConnectivityMap connectivity = world.Pathfinder.Connectivity;
        int component = connectivity.GetComponent(targetTile);
        if (component == ConnectivityMap.NoComponent)
        {
            component = connectivity.GetComponent(startTile);
        }

        TravelBalanceDef balance = sim.Content.Travel;
        List<EntityId> living = [.. members.Where(m => sim.Entities.IsAlive(m) && sim.Positions.Has(m))];
        List<int> tiles = component == ConnectivityMap.NoComponent ? [] : TravelRoute.FreeTilesAround(world, center, component, living.Count, balance.PlaceRadiusTiles);
        if (tiles.Count == 0 && component != ConnectivityMap.NoComponent)
        {
            // Nothing free near the point (a lake under the route): the nearest free tiles around the target, then the start.
            tiles = TravelRoute.FreeTilesAround(world, targetTile, component, living.Count, balance.PlaceRadiusTiles);
        }

        if (tiles.Count == 0)
        {
            tiles = [startTile];
        }

        int size = world.Size;
        int heroTile = tiles[0];
        for (int i = 0; i < living.Count; i++)
        {
            EntityId member = living[i];
            int tile = tiles[Math.Min(i, tiles.Count - 1)];
            sim.Positions.Get(member) = Simulation.TileCenter(tile % size, tile / size);
            world.Movers.Get(member) = Mover.Idle;
            SetOffMap(world, member, false);
            if (world.Heroes.Has(member))
            {
                ref Hero hero = ref world.Heroes.Get(member);
                hero = hero.Stop(reason);
                heroTile = tile;
            }
            else if (world.Residents.Has(member))
            {
                ref Resident resident = ref world.Residents.Get(member);
                resident = resident with { State = ResidentState.Idle };
            }
        }

        return heroTile;
    }

    private static void SetOffMap(GameWorld world, EntityId member, bool on)
    {
        if (!world.Combatants.Has(member))
        {
            return;
        }

        ref Combatant c = ref world.Combatants.Get(member);
        CombatantConditions flags = on ? c.Flags | CombatantConditions.Sheltered : c.Flags & ~CombatantConditions.Sheltered;
        c = c with { Flags = flags, Target = on ? EntityId.None : c.Target };
    }

    private static TravelRefusal CheckCompanions(Simulation sim, GameWorld world, EntityId hero, Position heroAt, IReadOnlyList<EntityId> companions,
        TravelBalanceDef balance)
    {
        if (companions.Count > balance.MaxCompanions)
        {
            return TravelRefusal.TooManyCompanions;
        }

        for (int i = 0; i < companions.Count; i++)
        {
            EntityId companion = companions[i];
            bool person = world.Residents.TryGet(companion, out Resident resident)
                && resident.State is not (ResidentState.Arriving or ResidentState.Leaving or ResidentState.Sheltering or ResidentState.Sheltered
                    or ResidentState.Defending or ResidentState.Travelling);

            // Wave 5b-1 (07_critic_siege С30): a siege engine of the player (no resident) travels with the hero like a companion.
            bool engine = !world.Residents.Has(companion) && Siege.SiegeWorks.IsEngine(sim, companion)
                && (world.Combatants.Get(companion).Flags & CombatantConditions.Sheltered) == 0;
            bool ok = companion != hero && sim.Entities.IsAlive(companion) && (person || engine)
                && CombatRules.IsAlive(sim, companion) && world.Combatants.Get(companion).Faction == FactionIds.Player && sim.Positions.Has(companion)
                && world.Movers.Has(companion);
            for (int j = 0; ok && j < i; j++)
            {
                ok = companions[j] != companion;
            }

            if (!ok)
            {
                return TravelRefusal.BadCompanion;
            }

            Position at = sim.Positions.Get(companion);
            if (AgentMovement.Distance(at.TileX, at.TileY, heroAt.TileX, heroAt.TileY) > balance.CompanionRadiusTiles)
            {
                return TravelRefusal.CompanionTooFar;
            }
        }

        return TravelRefusal.None;
    }

    // A living, standing hostile fighter (not in a shelter) within `radius` of the tile.
    private static bool EnemyNear(Simulation sim, GameWorld world, int x, int y, int radius)
    {
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction == FactionIds.Player || c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
                || !sim.Positions.TryGet(owners[i], out Position p) || AgentMovement.Distance(p.TileX, p.TileY, x, y) > radius)
            {
                continue;
            }

            if (FactionRules.IsHostile(sim, FactionIds.Player, c.Faction))
            {
                return true;
            }
        }

        return false;
    }

    // Ticks per plain tile of a member: the hero's, a resident's, a fighter's unit's.
    private static int StepTicksOf(Simulation sim, GameWorld world, EntityId member) =>
        world.Heroes.Has(member) ? sim.Content.Hero.StepTicks
        : world.Residents.Has(member) ? sim.Content.Economy.ResidentStepTicks
        : AgentMovement.StepTicksOf(sim, world, member, sim.Content.Hero.StepTicks);

    private static void Refuse(Simulation sim, string kind, TravelRefusal refusal)
    {
        string why = TravelRefusals.NameOf(refusal);
        sim.Log.Write(sim.Tick, LogLevel.Info, "commands", "{kind} ignored: {why}", LogField.Of("kind", kind), LogField.Of("why", why));
        sim.World?.AddTravelEvent(sim.Tick, TravelEventKind.Refused, why, -1, 0);
    }
}
