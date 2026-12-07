using Core.Buildings;
using Core.Sim;
using Core.Tiles;

namespace Game.Gameplay;

/// <summary>
/// Step 3a (A1-16, A1-03): the build mode's rules for the sites that wait and for the clearing tool, without Godot (tested in
/// <c>Core.Tests</c>): the area between the drag's corners, what a release would mark, and the hint lines of an order that will wait.
/// </summary>
public static class SiteRules
{
    /// <summary>
    /// The clearing area between the corners (<paramref name="x0"/>, <paramref name="y0"/>) and (<paramref name="x1"/>,
    /// <paramref name="y1"/>), in any order, both included: its top-left tile and size, each side cut to <see cref="Clearing.MaxAreaSide"/>
    /// from the top-left corner, as Core cuts it.
    /// </summary>
    public static (int X, int Y, int Width, int Height) AreaOf(int x0, int y0, int x1, int y1) =>
        (Math.Min(x0, x1), Math.Min(y0, y1), Math.Min(Math.Abs(x1 - x0) + 1, Clearing.MaxAreaSide), Math.Min(Math.Abs(y1 - y0) + 1, Clearing.MaxAreaSide));

    /// <summary>How many tiles a clearing order over the area would mark now: Core's <see cref="Clearing.Markable"/> within the orders' limit.</summary>
    public static int MarkableNow(Simulation sim, (int X, int Y, int Width, int Height) area)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int room = Math.Max(0, sim.Content.Construction.ClearOrderLimit - world.ClearOrders.Count);
        return Math.Min(Clearing.Markable(sim, area.X, area.Y, area.Width, area.Height).Count, room);
    }

    /// <summary>
    /// The hint lines over an accepted order that will wait (translation key and its arguments, in order): «Расчистка: N» when it has
    /// trees and rocks to clear, «Чертёж K из L» when it waits for its materials (K: its place among the blueprints short of materials,
    /// <paramref name="waitingForMaterials"/> + 1; L: <paramref name="limit"/>). Empty for a ready or a refused place.
    /// </summary>
    public static IReadOnlyList<(string Key, object[] Args)> WaitHints(PlacementResult placement, int waitingForMaterials, int limit)
    {
        var hints = new List<(string Key, object[] Args)>(2);
        if (!placement.IsOk)
        {
            return hints;
        }

        if (placement.Clearing > 0)
        {
            hints.Add(("build.hint.clearing", [placement.Clearing]));
        }

        if (placement.Waits)
        {
            hints.Add(("build.hint.blueprint", [waitingForMaterials + 1, limit]));
        }

        return hints;
    }

    /// <summary>
    /// Step 3a (A1-18, A1-19): the class the road tool starts with — for a square (<paramref name="area"/>) the best class the settlement may
    /// build now, for a line the road when it may, else the best it may (a trail is always there when the data has it).
    /// </summary>
    public static RoadClass FirstRoad(Simulation sim, bool area)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!area && BuiltRoads.IsAvailable(sim, RoadClass.Road))
        {
            return RoadClass.Road;
        }

        foreach (RoadClass kind in new[] { RoadClass.Paved, RoadClass.Road, RoadClass.Trail })
        {
            if (BuiltRoads.IsAvailable(sim, kind))
            {
                return kind;
            }
        }

        return RoadClass.Trail;
    }

    /// <summary>
    /// Step 3a: what R turns the road tool to: trail → road → paved road → «take away» → trail (a class the era does not allow yet is shown
    /// too, Core refuses it with its reason).
    /// </summary>
    public static (RoadClass Class, bool Remove) NextRoad(RoadClass kind, bool remove) => remove ? (RoadClass.Trail, false)
        : kind switch
        {
            RoadClass.Trail => (RoadClass.Road, false),
            RoadClass.Road => (RoadClass.Paved, false),
            _ => (kind, true),
        };

    /// <summary>Step 3a: the name key of the road tool's choice: <c>ui.build.road.{class}</c> or <c>ui.build.road.remove</c>.</summary>
    public static string RoadNameKey(RoadClass kind, bool remove) =>
        remove ? "ui.build.road.remove" : "ui.build.road." + Core.Tiles.TileStateNames.RoadClasses[(int)kind];

    /// <summary>
    /// Step 3a: the hint line over a road order (key and arguments): how many tiles it lays (or takes away) and how many the materials do not
    /// reach; the refusal when it changes nothing.
    /// </summary>
    public static IReadOnlyList<(string Key, object[] Args)> RoadHints(RoadPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var hints = new List<(string Key, object[] Args)>(2);
        if (plan.Reason != BuildResult.Ok)
        {
            hints.Add(("build.hint.refused", ["build.reason." + Construction.NameOf(plan.Reason)]));
            return hints;
        }

        hints.Add((plan.Remove ? "build.hint.road_remove" : "build.hint.road", [plan.Laid]));
        if (plan.Clearing > 0)
        {
            hints.Add(("build.hint.clearing", [plan.Clearing]));
        }

        if (plan.OverBudget > 0)
        {
            hints.Add(("build.line.over", [plan.OverBudget]));
        }

        return hints;
    }

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): the hint lines over a ring (key and arguments, in order): «Стен W, башен T, ворот G» with the side lengths,
    /// the gaps where a piece cannot stand, the trees and rocks to clear, and «Чертёж K из L: материалы придут в очередь» while the stores do
    /// not hold the whole price (K: <paramref name="waitingForMaterials"/> + 1, the ring counts as one); the refusal when nothing goes up.
    /// </summary>
    public static IReadOnlyList<(string Key, object[] Args)> RingHints(RingPlan plan, int waitingForMaterials, int limit)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var hints = new List<(string Key, object[] Args)>(4);
        if (plan.Reason != BuildResult.Ok)
        {
            hints.Add(("build.hint.refused", ["build.reason." + Construction.NameOf(plan.Reason)]));
            return hints;
        }

        hints.Add(("build.hint.ring", [plan.Walls, plan.Towers, plan.Gates, plan.Right - plan.Left + 1, plan.Bottom - plan.Top + 1]));
        if (plan.Refused > 0)
        {
            hints.Add(("build.hint.ring_gaps", [plan.Refused]));
        }

        if (plan.Clearing > 0)
        {
            hints.Add(("build.hint.clearing", [plan.Clearing]));
        }

        hints.Add(plan.Affordable ? ("build.hint.ring_paid", []) : ("build.hint.ring_waits", [waitingForMaterials + 1, limit]));
        return hints;
    }
}
