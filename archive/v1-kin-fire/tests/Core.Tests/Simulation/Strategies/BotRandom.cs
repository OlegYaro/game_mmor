namespace Core.Tests.Sim.Strategies;

/// <summary>
/// The bots' own deterministic generator (SplitMix64): a strategy that rolls dice (the random player) gets the same rolls
/// for the same seed on every machine, and never touches the simulation's RNG streams.
/// </summary>
internal sealed class BotRandom(ulong seed)
{
    private ulong _state = seed;

    /// <summary>The next 64 random bits.</summary>
    public ulong NextBits()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>A number in [0, <paramref name="max"/>); 0 when <paramref name="max"/> is not positive.</summary>
    public int Next(int max) => max <= 0 ? 0 : (int)(NextBits() % (ulong)max);

    /// <summary>A number in [<paramref name="min"/>, <paramref name="maxInclusive"/>].</summary>
    public int Range(int min, int maxInclusive) => min + Next(maxInclusive - min + 1);

    /// <summary>True with the chance <paramref name="permille"/>/1000.</summary>
    public bool Chance(int permille) => Next(1000) < permille;

    /// <summary>One element of <paramref name="items"/> (which must not be empty).</summary>
    public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];
}
