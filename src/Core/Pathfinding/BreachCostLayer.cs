using Core.Siege;

namespace Core.Pathfinding;

/// <summary>
/// The cost layer of one path side (ADR 0014 b, <c>docs/research/siege-walls.md</c>, «Ворота и пролом»): the tile costs of
/// <paramref name="inner"/> (trails, roads, rivers), except that a whole gate of the other side is a breach tile costing
/// <c>breachBaseCost + hp / breachHpDivisor</c> (at most <c>breachMaxCost</c>; 110 for a wooden gate of 500 hp, 310 for a
/// banded one of 1500), and the foot of a standing assault ladder costs <c>climbStepPermille</c> of its normal cost (×4).
/// The side's own gates and a broken gate (hp 0) cost like the ground under them.
/// </summary>
/// <remarks>
/// Costs change only the price of a path, never its connectivity (both sides walk through every finished gate), so a
/// gate taking damage needs no connectivity update. The gate's health is read live from <see cref="SiegeHooks"/>, which
/// only changes between searches.
/// </remarks>
internal sealed class BreachCostLayer(PathSide side, ITileCost inner, SiegeHooks hooks) : ITileCost
{
    /// <inheritdoc />
    public int MinCost
    {
        get
        {
            int min = inner.MinCost;
            return hooks.LayerRaw.GateTiles != 0 && hooks.BreachBaseCost < min ? hooks.BreachBaseCost : min;
        }
    }

    /// <inheritdoc />
    public bool IsUniform => inner.IsUniform && hooks.LayerRaw.GateTiles == 0 && hooks.LayerRaw.LadderTiles == 0;

    /// <inheritdoc />
    public TileArea CheapArea => hooks.LayerRaw.GateTiles != 0 && hooks.BreachBaseCost < PathCosts.Straight ? TileArea.All : inner.CheapArea;

    /// <summary>The side whose costs these are.</summary>
    public PathSide Side => side;

    /// <inheritdoc />
    public int GetCost(int x, int y)
    {
        int cost = inner.GetCost(x, y);
        return hooks.LayerRaw.HasCost(x, y) ? hooks.SiegeCost(side, x, y, cost) : cost;
    }
}
