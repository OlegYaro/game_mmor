using Core.Buildings;
using Core.Sim;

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
}
