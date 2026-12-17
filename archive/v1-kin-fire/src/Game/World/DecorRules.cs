using Core.WorldGen;

namespace Game.World;

/// <summary>
/// Ground decor of explored free tiles (ADR 0010, "Анимация и декор"): tufts, flowers, pebbles, ferns, mushrooms, logs, bushes,
/// dirt patches, dry grass, sand drifts and butterflies picked per tile by a coordinate hash, so the same tile always gets the same decor
/// and nothing is stored. Pure presentation: decor never blocks anything and Core does not know it.
/// </summary>
public static class DecorRules
{
    // Draws per tile are counted out of this many.
    private const uint Scale = 720_720;

    // Densities, "1 of N tiles" per decor kind and biome (ADR 0010). A tile gets at most one decor; the shares are cumulative,
    // so their sum must stay below 1. Each entry: first WorldObject of the kind, its variant count (or phase copies), N.
    private static readonly Rule[] _meadow =
    [
        new(WorldObject.DecorTuft0, 3, 5),
        new(WorldObject.DecorFlower0, 5, 10),
        new(WorldObject.DecorPebbles0, 2, 40),
        new(WorldObject.DecorDirt0, 2, 30),
        new(WorldObject.DecorButterfly0, 2, 60),
    ];

    private static readonly Rule[] _forest =
    [
        new(WorldObject.DecorFern, 1, 10),
        new(WorldObject.DecorTuft0, 3, 8),
        new(WorldObject.DecorMushroom, 1, 25),
        new(WorldObject.DecorLog, 1, 40),
        new(WorldObject.DecorBush, 1, 14),
    ];

    // The three sand drift cells are phase copies of one loop, picked like variants so neighbouring drifts move out of step.
    private static readonly Rule[] _wasteland =
    [
        new(WorldObject.DecorSandDrift0, 3, 8),
        new(WorldObject.DecorDryGrass0, 2, 12),
        new(WorldObject.DecorPebbles0, 2, 10),
        new(WorldObject.DecorDirt0, 2, 12),
    ];

    /// <summary>Share of tiles of <paramref name="biome"/> that get decor, in 1/720720 (the sum of its "1 of N" shares; 0 without rules).</summary>
    public static uint ShareOf(Biome biome)
    {
        uint share = 0;
        foreach (Rule rule in RulesOf(biome) ?? [])
        {
            share += Scale / rule.OneIn;
        }

        return share;
    }

    /// <summary>The denominator of <see cref="ShareOf"/>.</summary>
    public static uint ShareScale => Scale;

    /// <summary>
    /// The decor of tile (<paramref name="x"/>, <paramref name="y"/>) for its biome, or null for none. The caller checks that
    /// the tile is explored, dry land and free (no object, building or road).
    /// </summary>
    public static WorldObject? DecorAt(Biome biome, int x, int y)
    {
        Rule[]? rules = RulesOf(biome);
        if (rules is null)
        {
            return null;
        }

        // A salted hash: independent of the ground variant and edge choice, which use the plain coordinate hash.
        uint hash = WorldArt.CoordinateHash(x ^ 0x5BD1E995, y ^ 0x1B873593);
        uint roll = hash % Scale;
        uint threshold = 0;
        foreach (Rule rule in rules)
        {
            threshold += Scale / rule.OneIn;
            if (roll < threshold)
            {
                int variant = (int)((hash / Scale) % (uint)rule.Variants);
                return (WorldObject)((int)rule.First + variant);
            }
        }

        return null;
    }

    private static Rule[]? RulesOf(Biome biome) => biome switch
    {
        Biome.Meadow => _meadow,
        Biome.Forest => _forest,
        Biome.Wasteland => _wasteland,
        _ => null,
    };

    private readonly record struct Rule(WorldObject First, int Variants, uint OneIn);
}
