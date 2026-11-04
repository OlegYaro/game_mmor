using Core.Entities;
using Core.Pathfinding;
using Core.Raids;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// Where an AI party attacks a fortified settlement (<see cref="ISiegeHooks.PlanAssault"/>). <see cref="None"/> means "no
/// fortification to plan for": the raid rules fall back to the gate or the settlement center.
/// </summary>
/// <param name="ObjectiveTile">Tile index the party heads for; -1 for the default.</param>
/// <param name="ObjectiveBuilding">Building to break (a gate), or <see cref="EntityId.None"/>.</param>
/// <param name="LadderWallTiles">Wall tiles to set ladders against, in the order they are taken; empty without walls.</param>
public sealed record AssaultPlan(int ObjectiveTile, EntityId ObjectiveBuilding, IReadOnlyList<int> LadderWallTiles)
{
    /// <summary>No plan: attack the default objective.</summary>
    public static AssaultPlan None { get; } = new(-1, EntityId.None, []);
}

/// <summary>
/// What walls, gates, towers and ladders change in movement and fighting (ADR 0014, interfaces between slices). The
/// combat (C2) and raid (C3, C6) rules ask the world's hooks (<see cref="GameWorld.SiegeHooks"/>); until slice C4 puts
/// its implementation in, <see cref="NoWallsSiegeHooks"/> answers as if there were no fortification anywhere.
/// </summary>
public interface ISiegeHooks
{
    /// <summary>
    /// True when a fighter of <paramref name="side"/> may step from tile <paramref name="fromTile"/> to <paramref name="toTile"/> (a whole
    /// enemy gate stops it; wave 5b-1: so does a fighter of the other side standing on the wall tile a ladder leans on, for whoever
    /// climbs that ladder).
    /// </summary>
    bool CanEnter(PathSide side, int fromTile, int toTile);

    /// <summary>True when nothing raised between the two tiles stops a shot from <paramref name="fromTile"/> at <paramref name="toTile"/>.</summary>
    bool LineOfFire(int fromTile, int toTile);

    /// <summary>Chance in thousandths that a shot of <paramref name="shooter"/> hits the battlements in front of <paramref name="target"/>.</summary>
    int CoverPermille(EntityId shooter, EntityId target);

    /// <summary>Defense <paramref name="target"/> gains against the melee blow of <paramref name="attacker"/> for standing higher.</summary>
    int HeightDefenseBonus(EntityId attacker, EntityId target);

    /// <summary>True while <paramref name="entity"/> is on an assault ladder.</summary>
    bool IsClimbing(EntityId entity);

    /// <summary>Height steps tile index <paramref name="tile"/> is raised by a fortification or a ladder (0: the ground).</summary>
    int RaiseAt(int tile);

    /// <summary>Tiles of range a shooter <paramref name="shooter"/> gains from where it stands (a tower).</summary>
    int RangeBonus(EntityId shooter);

    /// <summary>
    /// Tiles where the defenders of <paramref name="settlement"/> stand against a threat from <paramref name="direction"/>
    /// entering at <paramref name="threatTile"/> (-1: unknown), or gathering at a breach — an enemy ladder standing at
    /// <paramref name="breachTile"/> (-1: none); empty: the settlement center.
    /// </summary>
    IReadOnlyList<int> DefenderPosts(Simulation sim, int settlement, CompassDirection direction, int threatTile = -1, int breachTile = -1);

    /// <summary>Where party <paramref name="party"/>, entering at tile <paramref name="entryTile"/>, attacks its target.</summary>
    AssaultPlan PlanAssault(Simulation sim, int party, int entryTile);

    /// <summary>
    /// The wall tile of <paramref name="settlement"/> defended least, as a raid entering at <paramref name="entryTile"/> rates it
    /// (wave 2, the habit «weak wall», <see cref="Content.WeakWallDef"/>); -1 without a wall a ladder can stand at.
    /// </summary>
    int WeakestWall(Simulation sim, int settlement, int entryTile);
}

/// <summary>
/// The hooks of a world without fortifications (the default until slice C4): every step is allowed, every shot has a
/// line of fire, there is no cover, no height and no ladder, defenders gather at the center and raids take the default
/// objective.
/// </summary>
public sealed class NoWallsSiegeHooks : ISiegeHooks
{
    private NoWallsSiegeHooks()
    {
    }

    /// <summary>The single instance (the hooks have no state).</summary>
    public static NoWallsSiegeHooks Instance { get; } = new();

    /// <inheritdoc />
    public bool CanEnter(PathSide side, int fromTile, int toTile) => true;

    /// <inheritdoc />
    public bool LineOfFire(int fromTile, int toTile) => true;

    /// <inheritdoc />
    public int CoverPermille(EntityId shooter, EntityId target) => 0;

    /// <inheritdoc />
    public int HeightDefenseBonus(EntityId attacker, EntityId target) => 0;

    /// <inheritdoc />
    public bool IsClimbing(EntityId entity) => false;

    /// <inheritdoc />
    public int RaiseAt(int tile) => 0;

    /// <inheritdoc />
    public int RangeBonus(EntityId shooter) => 0;

    /// <inheritdoc />
    public IReadOnlyList<int> DefenderPosts(Simulation sim, int settlement, CompassDirection direction, int threatTile = -1, int breachTile = -1) => [];

    /// <inheritdoc />
    public AssaultPlan PlanAssault(Simulation sim, int party, int entryTile) => AssaultPlan.None;

    /// <inheritdoc />
    public int WeakestWall(Simulation sim, int settlement, int entryTile) => -1;
}
