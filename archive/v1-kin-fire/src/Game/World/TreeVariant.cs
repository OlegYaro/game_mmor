using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>Look of a tree on the map (presentation only: Core knows a tree node, not its species).</summary>
public enum TreeSpecies : byte
{
    /// <summary>Broadleaf tree (<c>tree_sway</c>).</summary>
    Broadleaf = 0,

    /// <summary>Lighter broadleaf tree (<c>tree_sway_b</c>).</summary>
    Light = 1,

    /// <summary>Fir (<c>tree_fir_sway</c>).</summary>
    Fir = 2,
}

/// <summary>
/// How a tree tile is drawn (ADR 0010): its species, the phase copy of the sway loop (so neighbouring trees do not sway in
/// step) and a small screen offset (jitter) that breaks the grid. Picked per tile by a salted coordinate hash, so the same
/// tile always looks the same and nothing is stored. The chunk layer and the felling effects use the same values, so an
/// effect sprite sits exactly over the tile sprite.
/// </summary>
/// <param name="Species">Species of the tree.</param>
/// <param name="Phase">Sway phase copy, 0 or 1.</param>
/// <param name="Jitter">Index into <see cref="JitterOffsets"/>.</param>
public readonly record struct TreeVariant(TreeSpecies Species, int Phase, int Jitter)
{
    /// <summary>Number of sway phase copies per species.</summary>
    public const int Phases = 2;

    /// <summary>Number of species.</summary>
    public const int SpeciesCount = 3;

    // Percent of firs among the trees of a biome, and of light trees among the broadleaf ones.
    private const uint FirPercentForest = 50;
    private const uint FirPercentMeadow = 15;
    private const uint LightPercent = 30;

    /// <summary>Screen offsets in pixels of the jitter indices (trees and rocks).</summary>
    public static IReadOnlyList<Vector2I> JitterOffsets { get; } = [new(0, 0), new(-2, -1), new(2, 0)];

    /// <summary>The look of a tree on tile (<paramref name="x"/>, <paramref name="y"/>) of <paramref name="biome"/>.</summary>
    /// <remarks>Firs: half of the forest trees, 15 % on meadows, none elsewhere; 30 % of the other trees are light.</remarks>
    public static TreeVariant Of(Biome biome, int x, int y)
    {
        uint hash = Hash(x, y);
        uint firPercent = biome switch
        {
            Biome.Forest => FirPercentForest,
            Biome.Meadow => FirPercentMeadow,
            _ => 0,
        };
        TreeSpecies species = hash % 100 < firPercent ? TreeSpecies.Fir
            : (hash >> 8) % 100 < LightPercent ? TreeSpecies.Light
            : TreeSpecies.Broadleaf;
        return new TreeVariant(species, (int)((hash >> 16) & 1), JitterOf(hash));
    }

    /// <summary>The art variant (0..<paramref name="variants"/>-1) and jitter index of a rock on tile (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static (int Variant, int Jitter) RockOf(int x, int y, int variants)
    {
        uint hash = Hash(x, y);
        return ((int)((hash >> 4) % (uint)Math.Max(variants, 1)), JitterOf(hash));
    }

    // Salted: independent of the ground variant (plain coordinate hash) and the decor roll (another salt).
    private static uint Hash(int x, int y) => WorldArt.CoordinateHash(x ^ 0x2545F491, y ^ 0x68E31DA5);

    private static int JitterOf(uint hash) => (int)((hash >> 20) % 3);
}
