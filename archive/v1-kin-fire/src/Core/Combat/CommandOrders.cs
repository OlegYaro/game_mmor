using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Raids;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>What a fighter is, for the command panel (<see cref="SquadMember.Role"/>).</summary>
public enum SquadRole : byte
{
    /// <summary>The hero.</summary>
    Hero = 0,

    /// <summary>A melee fighter (a guard, a soldier of a barracks).</summary>
    Melee = 1,

    /// <summary>A ranged fighter (an archer).</summary>
    Ranged = 2,

    /// <summary>Wave 5b-1: a siege engine (a ram): it walks, follows the hero, storms a gate, and strikes only structures.</summary>
    Engine = 3,
}

/// <summary>
/// One fighter the player can order, as the command mode shows it (<see cref="CommandOrders.CollectSquad"/>): read-only
/// data copied out of the simulation.
/// </summary>
/// <param name="Entity">The fighter (put it into the next order's <see cref="UnitSelection"/>).</param>
/// <param name="Position">Where it stands (fixed point; changes every tick while it walks).</param>
/// <param name="Hp">Current health.</param>
/// <param name="MaxHp">Highest health (<see cref="Combatants.MaxHp"/>).</param>
/// <param name="Unit">The unit it fights as.</param>
/// <param name="Role">Hero, melee or ranged.</param>
/// <param name="HasOrder">True when it carries out an order of the player; <paramref name="Order"/> is meaningful then.</param>
/// <param name="Order">Its order (default without one).</param>
/// <param name="Target">The enemy it fights right now, or <see cref="EntityId.None"/>.</param>
/// <param name="IsMoving">True while it walks.</param>
/// <param name="Goal">Tile index it walks to while <paramref name="IsMoving"/>; -1 otherwise.</param>
public readonly record struct SquadMember(
    EntityId Entity,
    Position Position,
    int Hp,
    int MaxHp,
    DefId Unit,
    SquadRole Role,
    bool HasOrder,
    CombatOrder Order,
    EntityId Target,
    bool IsMoving,
    int Goal);

/// <summary>
/// The player's orders in command mode (FR-WAR-02, FR-WAR-14, <c>docs/research/command-mode.md</c>, ADR 0014 г; slice C5):
/// <c>unit_order</c> (move, attack, hold, release, follow; step 4 wave 4.1, the five <c>command_*</c> kinds before), and the
/// read-only squad snapshot for the game.
/// </summary>
/// <remarks>
/// <para>An order names at most <see cref="CombatBalanceDef.MaxCommandUnits"/> fighters; more, none, a target that is no
/// enemy or a tile off the map turn the whole order down (<see cref="CombatEventKind.CommandRejected"/>). Each named fighter
/// that cannot take orders now — a stale id, dead, down, of another faction, a villager, sheltered, named twice — is
/// skipped with a <see cref="CombatEventKind.OrderSkipped"/> event, and the others carry the order out: an order given on an
/// outdated selection (e.g. while the game is paused) never fails as a whole.</para>
/// <para>The player commands its fighters: the hero (unless it is down or sheltered) and every combatant of the player's
/// faction whose unit fights (a resident guard or archer, a garrison soldier, a fighter spawned for the player), whether
/// it works or stands at its post. Villagers (<see cref="Combatants.IsVillager"/>) only while they stand in the militia
/// (<see cref="Sim.CallMilitiaCommand"/>, wave 2b), and
/// residents arriving or leaving never, cannot be ordered.</para>
/// <para>A move gives every fighter its own cell: the free passable tiles around the goal that it can reach, nearest first
/// (<see cref="FormationOffsets"/>), in the order of the selection; a tile another fighter of the player holds or walks to
/// under an order is not free. The orders go through <see cref="CombatRules.SetOrder"/> and
/// <see cref="CombatRules.ClearOrder"/> (slice C2), which plan the walk at once, so the fighters set off on the tick the
/// order is carried out. Nothing here rolls.</para>
/// </remarks>
public static partial class CommandOrders
{
    /// <summary>Log category of the orders.</summary>
    public const string LogCategory = "command";

    /// <summary>Skip reason: the id names no living entity (it died and its index may be reused).</summary>
    public const string Stale = "stale";

    /// <summary>Skip reason: the entity fights for another faction.</summary>
    public const string Foreign = "foreign";

    /// <summary>Skip reason: the entity is not a fighter (no combatant, a villager, a resident arriving or leaving, off the map).</summary>
    public const string NotAFighter = "not_a_fighter";

    /// <summary>Skip reason: the fighter is dead (its removal is still pending).</summary>
    public const string Dead = "dead";

    /// <summary>Skip reason: the hero is down (FR-HERO-09).</summary>
    public const string Down = "down";

    /// <summary>Skip reason: the fighter sits in a shelter.</summary>
    public const string Sheltered = "sheltered";

    /// <summary>Skip reason: the selection names the fighter twice (the later one is skipped).</summary>
    public const string Duplicate = "duplicate";

    /// <summary>Skip reason (wave 5b-1): a siege engine strikes only structures — it takes no attack, no post and no ladder.</summary>
    public const string Engine = "engine";

    /// <summary>Skip reason of a move: no free passable tile around the goal that the fighter can reach.</summary>
    public const string NoCell = "no_cell";

    /// <summary>Skip reason of a follow: the hero cannot follow itself.</summary>
    public const string IsHero = "is_hero";

    /// <summary>Rejection: the order names no fighter.</summary>
    public const string NoUnits = "no_units";

    /// <summary>Rejection: the order names more than <see cref="CombatBalanceDef.MaxCommandUnits"/> fighters.</summary>
    public const string TooManyUnits = "too_many_units";

    /// <summary>Rejection: the simulation has no world.</summary>
    public const string NoWorld = "no_world";

    /// <summary>Rejection of <c>command_station</c>: the building is not a standing tower or wall of the player (25.10.2026).</summary>
    public const string NotAStation = "not_a_station";

    /// <summary>
    /// Note of <c>command_station</c> (an <see cref="CombatEventKind.OrderSkipped"/> event, 25.10.2026): no tile up there is free
    /// for the fighter (the tower and the walls joined to it are taken), so it stands as near as it can at the foot.
    /// </summary>
    public const string StationFull = "station_full";

    /// <summary>Most tiles of walls and towers a station order looks at (25.10.2026; a search bound, not a balance number).</summary>
    public const int MaxStationTiles = 96;

    /// <summary>Rejection of a move: the goal is off the map.</summary>
    public const string OffMap = "off_map";

    /// <summary>Rejection (step 4 wave 4.1): the order of a <see cref="UnitOrderCommand"/> is none of <see cref="UnitOrder"/>.</summary>
    public const string UnknownOrder = "unknown_order";

    /// <summary>Rejection of an attack: the target is not an enemy fighter that can be fought.</summary>
    public const string NotAnEnemy = "not_an_enemy";

    /// <summary>
    /// Rejection of a follow: there is no hero to follow (none in the game, or it is down and the settlement has
    /// no center to gather at).
    /// </summary>
    public const string NoHero = "no_hero";

    /// <summary>
    /// Note of <c>command_follow</c> (an <see cref="CombatEventKind.OrderSkipped"/> event about the hero, 24.10.2026): the hero
    /// sits in a shelter or walks to one, so the fighters gather by it there (at the settlement center). The order is carried out.
    /// </summary>
    public const string HeroSheltered = "hero_sheltered";

    /// <summary>
    /// Note of <c>command_follow</c> (an <see cref="CombatEventKind.OrderSkipped"/> event about the hero, 24.10.2026): the hero
    /// is down, so the fighters walk to the settlement center instead and hold there (a <see cref="CombatOrderKind.Move"/>).
    /// </summary>
    public const string HeroDown = "hero_down";

    /// <summary>
    /// How far (in tiles, Euclidean) the cells of a move are looked for around its goal: room for far more than
    /// <see cref="CombatBalanceDef.MaxCommandUnits"/> fighters with walls and water around. An engine bound of the search,
    /// not a balance number.
    /// </summary>
    public const int FormationRadius = 12;

    [ThreadStatic]
    private static HashSet<int>? _taken;

    /// <summary>
    /// Offsets (dx, dy) of the cells of a move around its goal, nearest first: by squared distance, then by row, then by
    /// column. Rings grow outwards like a spiral, so the formation is a compact blob around the goal.
    /// </summary>
    public static IReadOnlyList<(int Dx, int Dy)> FormationOffsets { get; } = BuildOffsets(FormationRadius);

    /// <summary>
    /// True when the player can give <paramref name="entity"/> an order now (see the class remarks). The game uses it to
    /// pick fighters from its snapshot; the orders check it again when they are carried out.
    /// </summary>
    public static bool IsCommandable(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && WhyNot(sim, world, entity) is null;
    }

    /// <summary>
    /// Fills <paramref name="into"/> (cleared first) with every fighter the player can order, in ascending entity order, and
    /// returns how many. Read only; it allocates nothing once the list has the capacity, so the game can call it every frame.
    /// </summary>
    public static int CollectSquad(Simulation sim, List<SquadMember> into)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (sim.World is not { } world)
        {
            return 0;
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if (WhyNot(sim, world, owners[i]) is null)
            {
                into.Add(MemberOf(sim, world, owners[i]));
            }
        }

        return into.Count;
    }

    /// <summary>The snapshot of <paramref name="entity"/> when the player can order it now; false otherwise.</summary>
    public static bool TryGetSquadMember(Simulation sim, EntityId entity, out SquadMember member)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is { } world && WhyNot(sim, world, entity) is null)
        {
            member = MemberOf(sim, world, entity);
            return true;
        }

        member = default;
        return false;
    }

    /// <summary>
    /// Executes <see cref="UnitOrderCommand"/> with <see cref="UnitOrder.Move"/>: every fighter walks to its own cell around tile index
    /// <paramref name="tile"/> and holds there. Returns how many fighters took the order.
    /// </summary>
    internal static int Move(Simulation sim, UnitSelection units, int tile)
    {
        const string Kind = UnitOrderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        int size = world.Size;
        if (tile < 0 || tile >= size * size)
        {
            Reject(sim, world, Kind, OffMap);
            return 0;
        }

        return Done(sim, Kind, units, MoveTo(sim, world, Kind, units, tile % size, tile / size, EntityId.None));
    }

    /// <summary>Refuses a <see cref="UnitOrderCommand"/> whose order is none of <see cref="UnitOrder"/> (a hand-made replay): a warning and the event.</summary>
    internal static void RefuseUnknown(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is { } world)
        {
            Reject(sim, world, UnitOrderCommand.KindName, UnknownOrder);
        }
    }

    /// <summary>
    /// Wave 5b-2: the campaign forms <paramref name="units"/> up at cells around (<paramref name="x"/>, <paramref name="y"/>) as a move
    /// does (the field camp when the hero is down); returns how many took the order.
    /// </summary>
    internal static int FormUp(Simulation sim, UnitSelection units, int x, int y) =>
        sim.World is { } world && (uint)x < (uint)world.Size && (uint)y < (uint)world.Size ? MoveTo(sim, world, CampaignOrderCommand.KindName, units, x, y, EntityId.None) : 0;

    // Every fighter of the selection (but `except`, skipped as the hero) walks to its own free cell around (x, y) and holds
    // there; returns how many took the order. Wave 2b: the cells follow the move's formation (FormationsDef.Move) facing from
    // the fighters towards the goal — melee in front when the shooters go behind, squad by squad, then in selection order; a slot
    // that is blocked or taken gives the nearest free cell around it. The blob keeps the ring around the goal of before.
    private static int MoveTo(Simulation sim, GameWorld world, string kind, UnitSelection units, int x, int y, EntityId except)
    {
        HashSet<int> taken = _taken ??= [];
        taken.Clear();
        ReserveHeldTiles(world, units, taken);
        var moving = new List<EntityId>(units.Count);
        for (int i = 0; i < units.Count; i++)
        {
            EntityId unit = units[i];
            if (unit == except && except != EntityId.None)
            {
                Skip(sim, world, kind, unit, IsHero);
                continue;
            }

            if (Check(sim, world, kind, units, i))
            {
                moving.Add(unit);
            }
        }

        FormationsDef rules = sim.Content.Combat.FormationRules;
        IReadOnlyList<(int Dx, int Dy)> slots = [];
        FormationKind shape = Formations.Parse(rules.Move);
        if (shape != FormationKind.Blob && moving.Count > 1)
        {
            int melee = OrderForFormation(sim, world, moving, rules.RangedBehind, byIndex: false);
            (int cx, int cy) = Centroid(sim, moving);
            (int fx, int fy) = Formations.Facing(cx, cy, x, y);
            slots = Formations.Layout(shape, melee, moving.Count - melee, fx, fy, rules);
        }

        int given = 0;
        for (int i = 0; i < moving.Count; i++)
        {
            EntityId unit = moving[i];
            int cell = i < slots.Count ? FindCell(sim, world, unit, x + slots[i].Dx, y + slots[i].Dy, taken) : -1;
            if (cell < 0)
            {
                cell = FindCell(sim, world, unit, x, y, taken);
            }

            if (cell < 0)
            {
                Skip(sim, world, kind, unit, NoCell);
                continue;
            }

            taken.Add(cell);
            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Move, cell, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)))
            {
                given++;
            }
        }

        taken.Clear();
        return given;
    }

    /// <summary>Executes <see cref="UnitOrder.Attack"/>: every fighter goes for <paramref name="target"/>. Returns how many took the order.</summary>
    internal static int Attack(Simulation sim, UnitSelection units, EntityId target)
    {
        const string Kind = UnitOrderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        if (!sim.Entities.IsAlive(target) || !TargetIndex.CanFight(world.Combatants, target) || !sim.Positions.Has(target)
            || !FactionRules.IsHostile(sim, FactionIds.Player, world.Combatants.Get(target).Faction))
        {
            Reject(sim, world, Kind, NotAnEnemy);
            return 0;
        }

        int given = 0;
        for (int i = 0; i < units.Count; i++)
        {
            if (!Check(sim, world, Kind, units, i))
            {
                continue;
            }

            // Wave 4a (Б14): a shooting engine (the ballista, the catapult) takes its target; a ram or a mantlet does not.
            if (IsEngineUnit(sim, world, units[i]) && sim.Content.Get(world.Combatants.Get(units[i]).Unit) is not UnitDef { IsRanged: true, StructuresOnly: false })
            {
                Skip(sim, world, Kind, units[i], Engine);
                continue;
            }

            if (CombatRules.SetOrder(sim, units[i], new CombatOrder(CombatOrderKind.Attack, -1, target, CombatStance.Aggressive, sim.Tick, ByPlayer: true)))
            {
                given++;
            }
        }

        return Done(sim, Kind, units, given);
    }

    /// <summary>
    /// Executes <see cref="UnitOrder.Hold"/>: every fighter stops (finishing the step it is in) and fights whatever comes
    /// within its reach there. Returns how many took the order.
    /// </summary>
    internal static int Hold(Simulation sim, UnitSelection units)
    {
        const string Kind = UnitOrderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        int given = 0;
        for (int i = 0; i < units.Count; i++)
        {
            EntityId unit = units[i];
            if (!Check(sim, world, Kind, units, i))
            {
                continue;
            }

            Mover halted = world.Movers.Get(unit).Halt();
            Position p = sim.Positions.Get(unit);
            int tile = halted.IsMoving ? halted.Goal : (p.TileY * world.Size) + p.TileX;
            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Hold, tile, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)))
            {
                world.Movers.Get(unit) = halted;
                given++;
            }
        }

        return Done(sim, Kind, units, given);
    }

    /// <summary>
    /// Executes <see cref="UnitOrder.Release"/>: every fighter loses its order and goes back to its behaviour without one
    /// (its post, its work); one that walked under the order stops first, a resident standing on a top of the player's walls
    /// or towers is put down at its foot (it may have been put up there, 25.10.2026), unless it is an archer of that tower's
    /// crew. A fighter without an order is left as it is. Returns how many lost an order.
    /// </summary>
    internal static int Release(Simulation sim, UnitSelection units)
    {
        const string Kind = UnitOrderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        int given = 0;
        for (int i = 0; i < units.Count; i++)
        {
            EntityId unit = units[i];
            if ((IsStrandedVillager(sim, world, unit) || Check(sim, world, Kind, units, i)) && CombatRules.ClearOrder(sim, unit))
            {
                world.Movers.Get(unit) = world.Movers.Get(unit).Halt();
                if (world.Residents.Has(unit) && !Jobs.JobRules.IsOnOwnTower(sim, world, unit))
                {
                    Posts.StepDown(sim, world, unit);
                }

                given++;
            }
        }

        return Done(sim, Kind, units, given);
    }

    // A villager of the player that holds an order out of the militia: release takes it, though the villager takes no other orders
    // now.
    private static bool IsStrandedVillager(Simulation sim, GameWorld world, EntityId unit) =>
        !AlarmRules.IsMilitia(sim, unit) && sim.Entities.IsAlive(unit) && world.CombatOrders.Has(unit)
        && world.Combatants.TryGet(unit, out Combatant c) && c.Faction == FactionIds.Player && Combatants.IsVillager(sim, unit);

    /// <summary>
    /// Executes <see cref="UnitOrder.Follow"/>: every fighter keeps near the hero (<see cref="CombatBalanceDef.FollowTiles"/>)
    /// and fights enemies close to it; the hero itself is skipped. It never fails silently because of the hero (24.10.2026,
    /// the owner's check of command mode): a hero in a shelter (or on its way there) is followed all the same — the fighters
    /// gather by it at the settlement center — with a <see cref="HeroSheltered"/> note; a hero that is down cannot lead, so the
    /// fighters walk to the settlement center and hold there (cells as in <see cref="Move"/>) with a <see cref="HeroDown"/>
    /// note. Turned down only without a hero in the game, or with the hero down and no center. Each follower keeps its own cell
    /// around the hero (<see cref="FollowCell"/>, 27.10.2026) and walks at least at the hero's sprint
    /// (<see cref="AgentMovement.ApplyFollowPace"/>). Returns how many took the order.
    /// </summary>
    internal static int Follow(Simulation sim, UnitSelection units)
    {
        const string Kind = UnitOrderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !sim.Entities.IsAlive(hero) || !sim.Positions.Has(hero) || !world.Combatants.Has(hero))
        {
            Reject(sim, world, Kind, NoHero);
            return 0;
        }

        if (!CombatRules.IsAlive(sim, hero))
        {
            if (!TryRallyPoint(sim, world, out int rx, out int ry))
            {
                Reject(sim, world, Kind, NoHero);
                return 0;
            }

            Skip(sim, world, Kind, hero, HeroDown);
            return Done(sim, Kind, units, MoveTo(sim, world, Kind, units, rx, ry, hero));
        }

        if (AlarmRules.IsHeroSheltered(world, hero) || (world.Combatants.Get(hero).Flags & CombatantConditions.Sheltered) != 0)
        {
            Skip(sim, world, Kind, hero, HeroSheltered);
        }

        int given = 0;
        for (int i = 0; i < units.Count; i++)
        {
            EntityId unit = units[i];
            if (!Check(sim, world, Kind, units, i))
            {
                continue;
            }

            if (unit == hero)
            {
                Skip(sim, world, Kind, unit, IsHero);
                continue;
            }

            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick, ByPlayer: true)))
            {
                given++;
            }
        }

        return Done(sim, Kind, units, given);
    }

    /// <summary>
    /// Executes <see cref="CommandStationCommand"/>: the fighters take the tiles of <see cref="PlanStation"/> on the tower or
    /// wall <paramref name="building"/> (a <see cref="CombatOrderKind.Move"/> of the player to the tile; one that cannot walk up
    /// there walks to the tile's foot and is put on it, <see cref="Posts"/>); those left without a tile walk to cells around
    /// the building's middle as in <see cref="Move"/>, each with a <see cref="StationFull"/> note. Turned down with
    /// <see cref="NotAStation"/> for anything but a standing tower or wall of the player. Returns how many took the order.
    /// </summary>
    internal static int Station(Simulation sim, UnitSelection units, EntityId building)
    {
        const string Kind = CommandStationCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        if (!TryStationTiles(sim, world, building, out List<int> tiles, out int mx, out int my))
        {
            Reject(sim, world, Kind, NotAStation);
            return 0;
        }

        var valid = new List<EntityId>(units.Count);
        for (int i = 0; i < units.Count; i++)
        {
            if (Check(sim, world, Kind, units, i))
            {
                if (IsEngineUnit(sim, world, units[i]))
                {
                    Skip(sim, world, Kind, units[i], Engine);
                    continue;
                }

                valid.Add(units[i]);
            }
        }

        List<(EntityId Unit, int Tile)> places = Assign(sim, world, new UnitSelection(valid), tiles, out List<EntityId> rest);
        int given = 0;
        foreach ((EntityId unit, int tile) in places)
        {
            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Move, tile, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)))
            {
                world.Movers.Get(unit) = Posts.TryPlanTo(sim, world, unit, tile, out Mover planned) ? planned : Mover.Idle;
                given++;
            }
        }

        if (rest.Count > 0)
        {
            foreach (EntityId unit in rest)
            {
                Skip(sim, world, Kind, unit, StationFull);
            }

            given += MoveTo(sim, world, Kind, new UnitSelection(rest), mx, my, EntityId.None);
        }

        return Done(sim, Kind, units, given);
    }

    /// <summary>
    /// What <see cref="CommandStationCommand"/> would do now (read-only, for the game's hint and toasts): which of
    /// <paramref name="units"/> (those the player can order, in order) gets which tile of the tower or wall
    /// <paramref name="building"/> — the tower's footprint first (row by row), then the tops of the player's walls and towers
    /// joined to it (4-neighbours, nearest first along the wall, at most <see cref="MaxStationTiles"/>); a wall: its own tiles
    /// first — and who gets none (the tops are taken: a tile another fighter of the player stands on, holds or is sent to stays
    /// its own). A tile counts when the fighter can walk there or to its foot. False for anything but a standing tower or wall
    /// of the player.
    /// </summary>
    public static bool PlanStation(Simulation sim, UnitSelection units, EntityId building, out List<(EntityId Unit, int Tile)> places, out List<EntityId> rest)
    {
        ArgumentNullException.ThrowIfNull(sim);
        places = [];
        rest = [];
        if (sim.World is not { } world || !TryStationTiles(sim, world, building, out List<int> tiles, out _, out _))
        {
            return false;
        }

        var valid = new List<EntityId>(units.Count);
        foreach (EntityId unit in units)
        {
            if (WhyNot(sim, world, unit) is null && !valid.Contains(unit) && !IsEngineUnit(sim, world, unit))
            {
                valid.Add(unit);
            }
        }

        places = Assign(sim, world, new UnitSelection(valid), tiles, out rest);
        return true;
    }

    // Every fighter of `units` in order takes the first free tile of `tiles` it can get onto; the others are `rest`.
    private static List<(EntityId Unit, int Tile)> Assign(Simulation sim, GameWorld world, UnitSelection units, List<int> tiles, out List<EntityId> rest)
    {
        var taken = new HashSet<int>();
        ReserveHeldTiles(world, units, taken);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction == FactionIds.Player && !Contains(units, owners[i]) && sim.Positions.TryGet(owners[i], out Position at)
                && (uint)at.TileX < (uint)world.Size && (uint)at.TileY < (uint)world.Size)
            {
                taken.Add((at.TileY * world.Size) + at.TileX);
            }
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        var places = new List<(EntityId Unit, int Tile)>();
        rest = [];
        foreach (EntityId unit in units)
        {
            Position p = sim.Positions.Get(unit);
            int from = grid.Contains(p.TileX, p.TileY) ? Posts.StandingTile(grid, p.TileX, p.TileY) : -1;
            int found = -1;
            foreach (int tile in tiles)
            {
                if (from >= 0 && !taken.Contains(tile) && Posts.CanReach(sim, world, unit, from, tile))
                {
                    found = tile;
                    break;
                }
            }

            if (found < 0)
            {
                rest.Add(unit);
                continue;
            }

            taken.Add(found);
            places.Add((unit, found));
        }

        return places;
    }

    // The tiles a station order on `building` fills, in order, and its middle tile; false for anything but a standing tower
    // or wall of the player.
    private static bool TryStationTiles(Simulation sim, GameWorld world, EntityId building, out List<int> tiles, out int mx, out int my)
    {
        tiles = [];
        mx = my = -1;
        if (!world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement
            || b.State is not (BuildingState.Active or BuildingState.Upgrading)
            || Siege.SiegeHooks.WorkingLevel(sim.Content, b)?.Defense?.Kind is not ("tower" or "wall"))
        {
            return false;
        }

        int size = world.Size;
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        (mx, my) = (b.X + (width / 2), b.Y + (height / 2));
        var seen = new HashSet<int>();
        var queue = new Queue<int>();
        for (int y = b.Y; y < b.Y + height; y++)
        {
            for (int x = b.X; x < b.X + width; x++)
            {
                int index = (y * size) + x;
                if ((uint)x < (uint)size && (uint)y < (uint)size && Posts.IsPlayerTop(world, index) && seen.Add(index))
                {
                    tiles.Add(index);
                    queue.Enqueue(index);
                }
            }
        }

        while (queue.Count > 0 && tiles.Count < MaxStationTiles)
        {
            int at = queue.Dequeue();
            foreach ((int dx, int dy) in _sides)
            {
                int nx = (at % size) + dx;
                int ny = (at / size) + dy;
                int next = (ny * size) + nx;
                if ((uint)nx < (uint)size && (uint)ny < (uint)size && Posts.IsPlayerTop(world, next) && seen.Add(next))
                {
                    tiles.Add(next);
                    queue.Enqueue(next);
                }
            }
        }

        return tiles.Count > 0;
    }

    private static readonly (int Dx, int Dy)[] _sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // The middle tile of the settlement center (the fighters of a follow gather around it while the hero is down).
    private static bool TryRallyPoint(Simulation sim, GameWorld world, out int x, out int y)
    {
        x = y = -1;
        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None || !world.Buildings.TryGet(center, out Building building))
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        x = building.X + (width / 2);
        y = building.Y + (height / 2);
        return (uint)x < (uint)world.Size && (uint)y < (uint)world.Size;
    }

    /// <summary>Why the player cannot order <paramref name="entity"/> now (a skip reason), or null when it can.</summary>
    internal static string? WhyNot(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!sim.Entities.IsAlive(entity))
        {
            return Stale;
        }

        if (!world.Combatants.TryGet(entity, out Combatant c))
        {
            return NotAFighter;
        }

        if (c.Faction != FactionIds.Player)
        {
            return Foreign;
        }

        if (c.Hp <= 0)
        {
            return Dead;
        }

        if ((c.Flags & CombatantConditions.Downed) != 0)
        {
            return Down;
        }

        if ((c.Flags & CombatantConditions.Sheltered) != 0)
        {
            return Sheltered;
        }

        // Iteration 2 (Б8): a fighter of a broken squad takes no order until its squad rallied.
        if (Squads.IsFleeing(c))
        {
            return Squads.Routing;
        }

        // Wave 5b-1: a siege engine of the player (a ram) takes orders, though it strikes only structures.
        if (sim.Content.Get(c.Unit) is not UnitDef { Flees: false } fighter || (fighter.StructuresOnly && fighter.Engine is null) || !sim.Positions.Has(entity)
            || !world.Movers.Has(entity)
            || (Combatants.IsVillager(sim, entity) && !AlarmRules.IsMilitia(sim, entity)))
        {
            // Villagers fight with a club since 24.10.2026, but the player orders them only while they stand in the militia (wave
            // 2b), at home or on a campaign (iteration 2, Б11).
            return NotAFighter;
        }

        if (world.Heroes.TryGet(entity, out Hero hero))
        {
            return hero.Activity switch
            {
                HeroActivity.Sheltering or HeroActivity.Sheltered => Sheltered,
                HeroActivity.Downed => Down,
                _ => null,
            };
        }

        if (world.Residents.TryGet(entity, out Resident resident))
        {
            return resident.State switch
            {
                ResidentState.Arriving or ResidentState.Leaving => NotAFighter,
                ResidentState.Sheltering or ResidentState.Sheltered or ResidentState.Travelling => Sheltered,
                _ => null,
            };
        }

        return null;
    }

    // The order may be carried out: there is a world and the selection is neither empty nor too long.
    private static bool TryBegin(Simulation sim, string kind, UnitSelection units, out GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } w)
        {
            world = null!;
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: {reason}", LogField.Of("kind", kind), LogField.Of("reason", NoWorld));
            return false;
        }

        world = w;
        if (units.Count == 0)
        {
            Reject(sim, world, kind, NoUnits);
            return false;
        }

        if (units.Count > sim.Content.Combat.MaxCommandUnits)
        {
            Reject(sim, world, kind, TooManyUnits);
            return false;
        }

        SquadOrders.Forget(world, units); // iteration 2 (Б7): an order to fighters of their own drops the order of their squads
        return true;
    }

    // True when the fighter at `index` of the selection may take the order; otherwise reports the skip.
    private static bool Check(Simulation sim, GameWorld world, string kind, UnitSelection units, int index)
    {
        EntityId unit = units[index];
        string? reason = WhyNot(sim, world, unit);
        if (reason is null)
        {
            for (int j = 0; j < index; j++)
            {
                if (units[j] == unit)
                {
                    reason = Duplicate;
                    break;
                }
            }
        }

        if (reason is null)
        {
            return true;
        }

        Skip(sim, world, kind, unit, reason);
        return false;
    }

    // Tiles fighters of the player hold or walk to under an order, except those of the selection (they get new cells).
    private static void ReserveHeldTiles(GameWorld world, UnitSelection units, HashSet<int> taken)
    {
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            CombatOrder order = orders[i];
            if (order.Tile >= 0 && order.Kind is CombatOrderKind.Move or CombatOrderKind.Hold
                && world.Combatants.TryGet(owners[i], out Combatant c) && c.Faction == FactionIds.Player && !Contains(units, owners[i]))
            {
                taken.Add(order.Tile);
            }
        }
    }

    private static bool Contains(UnitSelection units, EntityId entity)
    {
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] == entity)
            {
                return true;
            }
        }

        return false;
    }

    // The first free passable cell around (x, y), nearest first, that `unit` can reach on its side's grid; -1 when none.
    private static int FindCell(Simulation sim, GameWorld world, EntityId unit, int x, int y, HashSet<int> taken)
    {
        Pathfinder pathfinder = world.PathfinderFor(AgentMovement.SideOf(world, unit));
        PassabilityGrid grid = pathfinder.Grid;
        Position p = sim.Positions.Get(unit);
        if (!grid.Contains(p.TileX, p.TileY))
        {
            return -1;
        }

        int from = StandingTile(grid, p.TileX, p.TileY);
        if (from < 0)
        {
            return -1;
        }

        IReadOnlyList<(int Dx, int Dy)> offsets = FormationOffsets;
        for (int k = 0; k < offsets.Count; k++)
        {
            int tx = x + offsets[k].Dx;
            int ty = y + offsets[k].Dy;
            if (!grid.Contains(tx, ty))
            {
                continue;
            }

            int cell = grid.Index(tx, ty);
            if (!taken.Contains(cell) && grid.IsPassable(tx, ty) && pathfinder.IsReachable(from, cell))
            {
                return cell;
            }
        }

        return -1;
    }

    /// <summary>
    /// The cell around the hero's tile <paramref name="heroTile"/> that <paramref name="unit"/> keeps while it follows the hero
    /// (27.10.2026): the followers of its faction that can fight, ranked by entity index, the n-th takes the n-th of the
    /// passable tiles around the hero that can be reached from where the hero stands (<see cref="FormationOffsets"/>, nearest
    /// first, the hero's own tile left out). So followers counted around the same hero tile get different cells, and a
    /// follower keeps its place in the formation while the others do. Wave 2b: with a follow formation
    /// (<see cref="FormationsDef.Follow"/>, a column by default) the followers march behind the hero instead — the formation
    /// faces from their middle towards the hero and starts one rank behind it; melee first when the shooters go behind, then by
    /// entity index; a blocked slot gives the nearest free cell around it. -1 when there is none.
    /// </summary>
    internal static int FollowCell(Simulation sim, GameWorld world, EntityId unit, int heroTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        Pathfinder pathfinder = world.PathfinderFor(AgentMovement.SideOf(world, unit));
        PassabilityGrid grid = pathfinder.Grid;
        int hx = heroTile % world.Size;
        int hy = heroTile / world.Size;
        if (heroTile < 0 || !grid.Contains(hx, hy))
        {
            return -1;
        }

        int from = StandingTile(grid, hx, hy);
        if (from < 0)
        {
            return -1;
        }

        FormationsDef rules = sim.Content.Combat.FormationRules;
        FormationKind march = Formations.Parse(rules.Follow);
        if (march != FormationKind.Blob)
        {
            return MarchCell(sim, world, unit, heroTile, march, rules);
        }

        int rank = FollowRank(world, unit);
        IReadOnlyList<(int Dx, int Dy)> offsets = FormationOffsets;
        for (int k = 0; k < offsets.Count; k++)
        {
            (int dx, int dy) = offsets[k];
            int tx = hx + dx;
            int ty = hy + dy;
            if ((dx == 0 && dy == 0) || !grid.Contains(tx, ty) || !grid.IsPassable(tx, ty))
            {
                continue;
            }

            int cell = grid.Index(tx, ty);
            if (pathfinder.IsReachable(from, cell) && rank-- == 0)
            {
                return cell;
            }
        }

        return -1;
    }

    // Wave 2b: the cell of `unit` in the march behind the hero. The whole march is laid out at once (one pass over the
    // followers, in rank order, each slot to its nearest free reachable cell) and kept for the tick, the hero tile and the
    // followers, so every follower asking in one tick gets a cell of the same plan and no two share one.
    private static int MarchCell(Simulation sim, GameWorld world, EntityId unit, int heroTile, FormationKind shape, FormationsDef rules)
    {
        List<EntityId> followers = _march ??= [];
        followers.Clear();
        byte faction = world.Combatants.TryGet(unit, out Combatant own) ? own.Faction : FactionIds.Player;
        EntityId hero = world.HeroEntity;
        long key = 17;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId other = owners[i];
            if (orders[i].Kind == CombatOrderKind.Follow && other != hero && world.Combatants.TryGet(other, out Combatant c) && c.Faction == faction && c.Hp > 0
                && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && sim.Positions.Has(other))
            {
                followers.Add(other);
                key = (key * 1_000_003) + other.Index;
            }
        }

        if (!followers.Contains(unit))
        {
            followers.Add(unit);
            key = (key * 1_000_003) + unit.Index;
        }

        if (_marchPlan is { } plan && plan.World.TryGetTarget(out GameWorld? planWorld) && ReferenceEquals(planWorld, world) && plan.Tick == sim.Tick
            && plan.HeroTile == heroTile && plan.Key == key && plan.Followers.SequenceEqual(followers) && plan.Cells.TryGetValue(unit, out int planned))
        {
            return planned;
        }

        EntityId[] asked = [.. followers];

        int melee = OrderForFormation(sim, world, followers, rules.RangedBehind, byIndex: true);
        int size = world.Size;
        int hx = heroTile % size;
        int hy = heroTile / size;
        (int cx, int cy) = Centroid(sim, followers);
        (int fx, int fy) = Formations.Facing(cx, cy, hx, hy);
        IReadOnlyList<(int Dx, int Dy)> slots = Formations.Layout(shape, melee, followers.Count - melee, fx, fy, rules, firstRank: 1);
        var cells = new Dictionary<EntityId, int>(followers.Count);
        var taken = new HashSet<int> { heroTile };
        foreach (EntityId follower in followers)
        {
            (int dx, int dy) = slots[cells.Count];
            int cell = MarchSlot(world, follower, heroTile, hx + dx, hy + dy, taken);
            cells[follower] = cell;
            if (cell >= 0)
            {
                taken.Add(cell);
            }
        }

        _marchPlan = new MarchPlan(new WeakReference<GameWorld>(world), sim.Tick, heroTile, key, asked, cells);
        return cells[unit];
    }

    // The nearest free passable cell around (x, y) that can be reached from where the hero stands; -1 when none.
    private static int MarchSlot(GameWorld world, EntityId unit, int heroTile, int x, int y, HashSet<int> taken)
    {
        Pathfinder pathfinder = world.PathfinderFor(AgentMovement.SideOf(world, unit));
        PassabilityGrid grid = pathfinder.Grid;
        int from = StandingTile(grid, heroTile % world.Size, heroTile / world.Size);
        IReadOnlyList<(int Dx, int Dy)> offsets = FormationOffsets;
        for (int k = 0; k < offsets.Count; k++)
        {
            int tx = x + offsets[k].Dx;
            int ty = y + offsets[k].Dy;
            if (!grid.Contains(tx, ty) || !grid.IsPassable(tx, ty))
            {
                continue;
            }

            int cell = grid.Index(tx, ty);
            if (!taken.Contains(cell) && pathfinder.IsReachable(from, cell))
            {
                return cell;
            }
        }

        return -1;
    }

    // Wave 2b: the order fighters take the slots of a formation in — melee before shooters when the shooters go behind, then
    // squad by squad (a fighter in no squad last) and in the given order (or by entity index with `byIndex`). Stable. Returns
    // how many come before the shooters (all of them when the shooters do not go behind).
    private static int OrderForFormation(Simulation sim, GameWorld world, List<EntityId> fighters, bool rangedBehind, bool byIndex)
    {
        var keyed = new List<(EntityId Unit, int Ranged, int Squad, int Index, int Position)>(fighters.Count);
        for (int i = 0; i < fighters.Count; i++)
        {
            EntityId unit = fighters[i];
            bool ranged = world.Combatants.TryGet(unit, out Combatant c) && sim.Content.Get<UnitDef>(c.Unit).IsRanged;
            int squad = Squads.NumberOf(sim, unit);
            keyed.Add((unit, rangedBehind && ranged ? 1 : 0, squad == 0 ? int.MaxValue : squad, unit.Index, i));
        }

        keyed.Sort((a, b) => a.Ranged != b.Ranged ? a.Ranged.CompareTo(b.Ranged)
            : a.Squad != b.Squad ? a.Squad.CompareTo(b.Squad)
            : byIndex ? a.Index.CompareTo(b.Index) : a.Position.CompareTo(b.Position));
        int front = 0;
        for (int i = 0; i < keyed.Count; i++)
        {
            fighters[i] = keyed[i].Unit;
            front += keyed[i].Ranged == 0 ? 1 : 0;
        }

        return front;
    }

    // The middle of the fighters' tiles (integer mean, rounded towards zero).
    private static (int X, int Y) Centroid(Simulation sim, List<EntityId> fighters)
    {
        long sx = 0;
        long sy = 0;
        int n = 0;
        foreach (EntityId unit in fighters)
        {
            if (sim.Positions.TryGet(unit, out Position p))
            {
                sx += p.TileX;
                sy += p.TileY;
                n++;
            }
        }

        return n == 0 ? (0, 0) : ((int)(sx / n), (int)(sy / n));
    }

    // The march laid out for one tick (see MarchCell).
    // The world is held weakly: the cache must not keep a finished game alive.
    private sealed record MarchPlan(WeakReference<GameWorld> World, long Tick, int HeroTile, long Key, EntityId[] Followers, Dictionary<EntityId, int> Cells);

    [ThreadStatic]
    private static List<EntityId>? _march;

    [ThreadStatic]
    private static MarchPlan? _marchPlan;

    // How many followers of the hero of `unit`'s faction that can fight come before it in entity index order.
    private static int FollowRank(GameWorld world, EntityId unit)
    {
        byte faction = world.Combatants.TryGet(unit, out Combatant own) ? own.Faction : FactionIds.Player;
        EntityId hero = world.HeroEntity;
        int rank = 0;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId other = owners[i];
            if (orders[i].Kind == CombatOrderKind.Follow && other.Index < unit.Index && other != hero
                && world.Combatants.TryGet(other, out Combatant c) && c.Faction == faction && c.Hp > 0
                && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0)
            {
                rank++;
            }
        }

        return rank;
    }

    // The fighter's tile when passable, else the first passable neighbour (one standing in a doorway); -1 when none.
    private static int StandingTile(PassabilityGrid grid, int x, int y)
    {
        if (grid.IsPassable(x, y))
        {
            return grid.Index(x, y);
        }

        for (int direction = 0; direction < 8; direction++)
        {
            int nx = x + PassabilityGrid.DirectionX(direction);
            int ny = y + PassabilityGrid.DirectionY(direction);
            if (grid.IsPassable(nx, ny))
            {
                return grid.Index(nx, ny);
            }
        }

        return -1;
    }

    private static SquadMember MemberOf(Simulation sim, GameWorld world, EntityId entity)
    {
        Combatant c = world.Combatants.Get(entity);
        UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
        SquadRole role = world.Heroes.Has(entity) ? SquadRole.Hero : unit.Engine is not null ? SquadRole.Engine : unit.IsRanged ? SquadRole.Ranged : SquadRole.Melee;
        bool hasOrder = world.CombatOrders.TryGet(entity, out CombatOrder order);
        Mover mover = world.Movers.Get(entity);
        return new SquadMember(entity, sim.Positions.Get(entity), c.Hp, Combatants.MaxHp(sim, entity), c.Unit, role, hasOrder, order, c.Target,
            mover.IsMoving, mover.IsMoving ? mover.Goal : -1);
    }

    // Wave 5b-1: the fighter is a siege engine (its unit has an engine kind).
    private static bool IsEngineUnit(Simulation sim, GameWorld world, EntityId unit) =>
        world.Combatants.TryGet(unit, out Combatant c) && sim.Content.Get(c.Unit) is UnitDef { Engine: not null };

    private static int Done(Simulation sim, string kind, UnitSelection units, int given)
    {
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{kind}: {given} of {count} fighters took the order", LogField.Of("kind", kind),
            LogField.Of("given", given), LogField.Of("count", units.Count));
        return given;
    }

    private static void Reject(Simulation sim, GameWorld world, string kind, string reason)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} turned down: {reason}", LogField.Of("kind", kind), LogField.Of("reason", reason));
        world.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, reason, -1, -1);
    }

    private static void Skip(Simulation sim, GameWorld world, string kind, EntityId unit, string reason)
    {
        Position p = default;
        bool placed = sim.Entities.IsAlive(unit) && sim.Positions.TryGet(unit, out p);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{kind} skips {unit}: {reason}", LogField.Of("kind", kind), LogField.Of("unit", unit.ToString()),
            LogField.Of("reason", reason));
        world.AddCombatEvent(sim.Tick, CombatEventKind.OrderSkipped, unit, EntityId.None, kind, reason, placed ? p.TileX : -1, placed ? p.TileY : -1);
    }

    private static (int Dx, int Dy)[] BuildOffsets(int radius)
    {
        var offsets = new List<(int Dx, int Dy)>();
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if ((dx * dx) + (dy * dy) <= radius * radius)
                {
                    offsets.Add((dx, dy));
                }
            }
        }

        return [.. offsets.OrderBy(o => (o.Dx * o.Dx) + (o.Dy * o.Dy)).ThenBy(o => o.Dy).ThenBy(o => o.Dx)];
    }
}
