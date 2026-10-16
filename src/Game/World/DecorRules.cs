using Core.WorldGen;

namespace Game.World;

/// <summary>
/// Ground decor of explored free tiles (ADR 0010, "Анимация и декор"): tufts, flowers, pebbles, mushrooms, logs, bushes and dirt
/// patches picked per tile by a coordinate hash, so the same tile always gets the same decor and nothing is stored. Pure
/// presentation: decor never blocks anything and Core does not know it.
/// </summary>
public static class DecorRules
{
    // Draws per tile are counted out of this many.
    private const uint Scale = 720_720;

    // TEMPORARY densities until the art pass: "1 of N tiles" per decor kind and biome. A tile gets at most one decor; the
    // shares are cumulative, so their sum must stay below 1. Each entry: first WorldObject of the kind, its variant count, N.
    private static readonly Rule[] _meadow =
    [
        new(WorldObject.DecorTuft0, 3, 9),
        new(WorldObject.DecorFlower0, 3, 16),
        new(WorldObject.DecorPebbles0, 2, 40),
        new(WorldObject.DecorDirt0, 2, 30),
    ];

    private static readonly Rule[] _forest =
    [
        new(WorldObject.DecorMushroom, 1, 25),
        new(WorldObject.DecorLog, 1, 40),
        new(WorldObject.DecorBush, 1, 14),
        new(WorldObject.DecorTuft0, 3, 12),
    ];

    // The wasteland tuft stands for dry grass until it gets art of its own.
    private static readonly Rule[] _wasteland =
    [
        new(WorldObject.DecorPebbles0, 2, 10),
        new(WorldObject.DecorDirt0, 2, 12),
        new(WorldObject.DecorTuft0, 3, 30),
    ];

    /// <summary>
    /// The decor of tile (<paramref name="x"/>, <paramref name="y"/>) for its biome, or null for none. The caller checks that
    /// the tile is explored, dry land and free (no object, building or road).
    /// </summary>
    public static WorldObject? DecorAt(Biome biome, int x, int y)
    {
        Rule[]? rules = biome switch
        {
            Biome.Meadow => _meadow,
            Biome.Forest => _forest,
            Biome.Wasteland => _wasteland,
            _ => null,
        };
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

    private readonly record struct Rule(WorldObject First, int Variants, uint OneIn);
}
