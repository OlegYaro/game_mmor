using Core.Buildings;
using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Places a new building of type <paramref name="BuildingId"/> with its footprint's top-left tile at
/// (<paramref name="X"/>, <paramref name="Y"/>) (FR-BUILD-01, FR-BUILD-02). Checked by
/// <see cref="Construction.CheckOrder"/> when it executes; on success level 1 is paid at once and construction
/// starts, or (step 3a) the site waits in the queue of <see cref="Blueprints"/> for its materials and for the trees and rocks under
/// it to be cleared. The outcome, a refusal included, is a <see cref="GameWorld.BuildingEvents"/> entry.
/// </summary>
/// <param name="BuildingId">Building type id, e.g. <c>campfire</c>.</param>
/// <param name="X">Column of the footprint's top-left tile.</param>
/// <param name="Y">Row of the footprint's top-left tile.</param>
/// <param name="Rotation">Quarter turns, 0 to 3 (0 for a type that cannot be rotated).</param>
public sealed record PlaceBuildingCommand(string BuildingId, int X, int Y, int Rotation = 0) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "place_building";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuildingRules.OrderPlace(sim, BuildingId, X, Y, Rotation);
    }

    /// <summary>Writes the building id, X, Y and the rotation.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(BuildingId);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        writer.WriteInt32(Rotation);
    }
}

/// <summary>
/// Cancels what <paramref name="Building"/> is doing (FR-BUILD-12): a construction is removed with a refund of
/// <see cref="Content.ConstructionBalanceDef.CancelRefundPermille"/> (a site still waiting to start gives back all it holds, step 3a),
/// an upgrade goes back to the previous level with the same refund of its cost, a move stays at the old place. Refused for an
/// active building.
/// </summary>
/// <param name="Building">The building.</param>
public sealed record CancelBuildingCommand(EntityId Building) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "cancel_building";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuildingRules.OrderCancel(sim, Building);
    }

    /// <summary>Writes the entity id.</summary>
    public void WriteState(StateWriter writer) => Building.WriteState(writer);
}

/// <summary>
/// Upgrades an active <paramref name="Building"/> to the next level (FR-BUILD-09): the same entity, the level's cost paid
/// at once, not working for the level's build ticks.
/// </summary>
/// <param name="Building">The building.</param>
public sealed record UpgradeBuildingCommand(EntityId Building) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "upgrade_building";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuildingRules.OrderUpgrade(sim, Building);
    }

    /// <summary>Writes the entity id.</summary>
    public void WriteState(StateWriter writer) => Building.WriteState(writer);
}

/// <summary>
/// Upgrades the wall line of the wall segment <paramref name="Building"/> at once (FR-BUILD-09): the joined active walls of
/// the same type and level, the chosen one first and the nearest next, up to
/// <see cref="Content.ConstructionBalanceDef.WallLineMaxSegments"/> (<see cref="WallLines"/>). Every segment is upgraded
/// like <see cref="UpgradeBuildingCommand"/> (same check, same payment); when the materials run out the rest stays. Towers
/// and gates carry the line on but are not upgraded. One <see cref="GameWorld.BuildingEvents"/> entry tells how many were
/// upgraded and how many were missing materials.
/// </summary>
/// <param name="Building">The chosen wall segment.</param>
public sealed record UpgradeWallLineCommand(EntityId Building) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "upgrade_wall_line";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuildingRules.OrderUpgradeWallLine(sim, Building);
    }

    /// <summary>Writes the entity id.</summary>
    public void WriteState(StateWriter writer) => Building.WriteState(writer);
}

/// <summary>
/// Moves an active <paramref name="Building"/> so its footprint's top-left tile is (<paramref name="X"/>,
/// <paramref name="Y"/>) (FR-BUILD-13): the same entity, level and stock; it takes the level's move ticks, during which
/// both places stay occupied and the building does not work (E2, E3).
/// </summary>
/// <param name="Building">The building.</param>
/// <param name="X">Column of the new top-left tile.</param>
/// <param name="Y">Row of the new top-left tile.</param>
/// <param name="Rotation">Quarter turns at the new place.</param>
public sealed record MoveBuildingCommand(EntityId Building, int X, int Y, int Rotation = 0) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "move_building";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuildingRules.OrderMove(sim, Building, X, Y, Rotation);
    }

    /// <summary>Writes the entity id, X, Y and the rotation.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        writer.WriteInt32(Rotation);
    }
}

/// <summary>
/// Demolishes an active <paramref name="Building"/> (FR-BUILD-12): <see cref="Content.ConstructionBalanceDef.DemolishRefundPermille"/>
/// of all paid levels comes back (E5) together with a storage's stock; the center and the last storage cannot be
/// demolished (E4).
/// </summary>
/// <param name="Building">The building.</param>
public sealed record DemolishBuildingCommand(EntityId Building) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "demolish_building";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuildingRules.OrderDemolish(sim, Building);
    }

    /// <summary>Writes the entity id.</summary>
    public void WriteState(StateWriter writer) => Building.WriteState(writer);
}

/// <summary>
/// Step 3a «Дороги» (A1-18, A1-19): lays a road of <paramref name="Class"/> (a trail, a road, a paved road) on the line from
/// (<paramref name="X0"/>, <paramref name="Y0"/>) to (<paramref name="X1"/>, <paramref name="Y1"/>), or with <paramref name="Area"/> on the
/// rectangle between them (a square), paid at once while the materials last (<see cref="BuiltRoads"/>); with <paramref name="Remove"/> the
/// built roads there go instead (the class is not read). The outcome is a <see cref="GameWorld.BuildingEvents"/> entry with the number of tiles.
/// </summary>
/// <param name="X0">Column of the first tile.</param>
/// <param name="Y0">Row of the first tile.</param>
/// <param name="X1">Column of the last tile (the rectangle's other corner).</param>
/// <param name="Y1">Row of the last tile.</param>
/// <param name="Class">The road class to lay.</param>
/// <param name="Area">True for the rectangle (a square or a paved block) instead of the line.</param>
/// <param name="Remove">True to take the built roads away.</param>
public sealed record BuildRoadCommand(int X0, int Y0, int X1, int Y1, Tiles.RoadClass Class, bool Area = false, bool Remove = false) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "build_road";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BuiltRoads.Order(sim, X0, Y0, X1, Y1, Area, Class, Remove);
    }

    /// <summary>Writes both corners, the class and the two flags.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(X0);
        writer.WriteInt32(Y0);
        writer.WriteInt32(X1);
        writer.WriteInt32(Y1);
        writer.WriteByte((byte)Class);
        writer.WriteBool(Area);
        writer.WriteBool(Remove);
    }
}

/// <summary>
/// Step 3a, wave 3а.5 «Обвести кольцо» (A1-27): sets out a wall ring on the border of the rectangle with corners (<paramref name="X0"/>,
/// <paramref name="Y0"/>) and (<paramref name="X1"/>, <paramref name="Y1"/>) in one order (<see cref="Rings"/>): towers at the corners (and along
/// the sides by the data), gates where the ring crosses a road the player built (one gate on the side nearest the center when none does), walls
/// on the rest. Every site waits in the queue of <see cref="Blueprints"/> as one ring (one blueprint against the limit) and is paid as the
/// materials come; cancelling a site that waits gives back all it holds. The outcome is a <see cref="GameWorld.BuildingEvents"/> entry with the
/// number of sites (<see cref="BuildingEvent.Upgraded"/>) and of the pieces refused (<see cref="BuildingEvent.Missing"/>).
/// </summary>
/// <param name="X0">Column of the first corner.</param>
/// <param name="Y0">Row of the first corner.</param>
/// <param name="X1">Column of the opposite corner.</param>
/// <param name="Y1">Row of the opposite corner.</param>
public sealed record PlaceRingCommand(int X0, int Y0, int X1, int Y1) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "place_ring";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Rings.Order(sim, X0, Y0, X1, Y1);
    }

    /// <summary>Writes both corners.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(X0);
        writer.WriteInt32(Y0);
        writer.WriteInt32(X1);
        writer.WriteInt32(Y1);
    }
}

/// <summary>
/// Step 3a «Расчистить участок» (A1-16): marks the trees, rocks and berry bushes on the <paramref name="Width"/> × <paramref name="Height"/>
/// area whose top-left tile is (<paramref name="X"/>, <paramref name="Y"/>) for the residents to clear (<see cref="Clearing"/>): inside the
/// territory, explored, off any building, up to <see cref="Content.ConstructionBalanceDef.ClearOrderLimit"/> marks; an area larger than
/// <see cref="Clearing.MaxAreaSide"/> is cut. With <paramref name="Cancel"/> the marks in the area go instead. The outcome is a
/// <see cref="GameWorld.BuildingEvents"/> entry with the number of tiles.
/// </summary>
/// <param name="X">Column of the area's top-left tile.</param>
/// <param name="Y">Row of the area's top-left tile.</param>
/// <param name="Width">Columns of the area.</param>
/// <param name="Height">Rows of the area.</param>
/// <param name="Cancel">True to take the marks in the area away.</param>
public sealed record ClearAreaCommand(int X, int Y, int Width, int Height, bool Cancel = false) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "clear_area";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Clearing.OrderArea(sim, X, Y, Width, Height, Cancel);
    }

    /// <summary>Writes X, Y, the width, the height and the cancel flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        writer.WriteInt32(Width);
        writer.WriteInt32(Height);
        writer.WriteBool(Cancel);
    }
}
