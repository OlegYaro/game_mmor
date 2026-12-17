namespace Core.Pathfinding;

/// <summary>
/// How a path search may jump down off raised tiles (iteration 2, Б5, 03_combat_design §7.3, ADR 0033): at most
/// <see cref="MaxDrop"/> height steps (<c>siege.json maxDropTiles</c>), a jump costing <see cref="StepPermille"/> thousandths of a
/// straight step (<c>siege.json dropStepPermille</c>). The default rule allows none: a search without it walks as before.
/// </summary>
/// <param name="MaxDrop">Most height steps of one jump; <see cref="PassabilityGrid.MaxClimb"/> or less: no jumps.</param>
/// <param name="StepPermille">Path cost of a jump in thousandths of the straight step onto the tile below (at least 1000).</param>
public readonly record struct DropRule(int MaxDrop, int StepPermille)
{
    /// <summary>No jumps at all.</summary>
    public static DropRule None => default;

    /// <summary>True when the rule allows a jump of more than <see cref="PassabilityGrid.MaxClimb"/> steps.</summary>
    public bool Enabled => MaxDrop > PassabilityGrid.MaxClimb;

    /// <summary>Highest path cost of one jump: ten of the dearest tiles, so a path of jumps stays inside <see cref="int"/> like any other.</summary>
    public const int MaxCost = PathCosts.MaxTileCost * 10;

    /// <summary>The path cost of a jump onto a tile whose straight step costs <paramref name="straight"/>: at least the step itself, at most <see cref="MaxCost"/>.</summary>
    public int Cost(int straight) => (int)Math.Clamp((long)straight * Math.Max(1000, StepPermille) / 1000, straight, Math.Max(straight, MaxCost));
}
