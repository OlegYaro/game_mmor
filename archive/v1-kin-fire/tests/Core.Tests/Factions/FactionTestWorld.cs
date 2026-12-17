using Core.Content;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Factions;

/// <summary>
/// Helpers for the faction tests (M4 C1): a small map whose settlement sites are set by hand (fast, but it cannot be saved:
/// a load regenerates the map without them) and a real 512² map that has a site of both races (for the save tests).
/// </summary>
internal static class FactionTestWorld
{
    /// <summary>Side of the small map.</summary>
    public const int SmallSize = 64;

    /// <summary>Side of the real map with sites.</summary>
    public const int RealSize = 512;

    /// <summary>Seed of the small map.</summary>
    public const ulong SmallSeed = 0xFAC1;

    // The first seed from 0xFAC1 up whose 512² map has a site of each race, generated once.
    private static readonly Lazy<WorldMap> _real = new(() =>
    {
        for (ulong seed = 0xFAC1; seed < 0xFAC1 + 64; seed++)
        {
            WorldMap map = WorldGenerator.Generate(new WorldGenRequest(seed, RealSize, SimTestData.Real.WorldGen));
            if (WorldNames.Factions.All(f => map.SettlementSites.Any(s => s.Faction == f)))
            {
                return map;
            }
        }

        throw new InvalidOperationException("No 512² seed with a site of each race.");
    });

    /// <summary>Shorthand for the content.</summary>
    public static ContentCatalog Data => SimTestData.Real;

    /// <summary>The human faction.</summary>
    public static byte Human => FactionIds.TryOfRace(Data, "human", out byte f) ? f : throw new InvalidOperationException("no human race");

    /// <summary>The orc faction.</summary>
    public static byte Orc => FactionIds.TryOfRace(Data, "orc", out byte f) ? f : throw new InvalidOperationException("no orc race");

    /// <summary>The shared 512² map with a site of each race.</summary>
    public static WorldMap RealMap => _real.Value;

    /// <summary>Ticks per game day.</summary>
    public static int TicksPerDay => Data.Time.TicksPerSecond * 60 * Data.Time.RealMinutesPerGameDay;

    /// <summary>Ticks per game hour (the data's day splits into whole hours).</summary>
    public static int TicksPerHour => TicksPerDay / Calendar.HoursPerDay;

    /// <summary>A new game on the shared 512² map.</summary>
    public static Simulation NewRealGame(SimLog? log = null) =>
        Simulation.CreateNewGame(Buildings.BuildingTestWorld.WithoutAutoWants(Data), new NewGameOptions(RealMap.Seed, RealSize, Difficulty.Normal), log, RealMap);

    /// <summary>
    /// A new game on a fresh small map whose settlement sites are <paramref name="sites"/> (default: three orc and three
    /// human sites around the start).
    /// </summary>
    public static Simulation NewSmallGame(IReadOnlyList<SettlementSite>? sites = null, SimLog? log = null, ContentCatalog? content = null)
    {
        content ??= Data;
        WorldMap map = WorldGenerator.Generate(new WorldGenRequest(SmallSeed, SmallSize, content.WorldGen));
        map.SettlementSites = sites ?? DefaultSites(map.Start);
        return Simulation.CreateNewGame(content, new NewGameOptions(SmallSeed, SmallSize, Difficulty.Normal), log, map);
    }

    /// <summary>Three orc and three human sites at different distances from <paramref name="start"/>, all on a 64² map.</summary>
    public static SettlementSite[] DefaultSites(StartPoint start) =>
    [
        new(Faction.Orc, Clamp(start.X + 20), Clamp(start.Y)),
        new(Faction.Human, Clamp(start.X - 10), Clamp(start.Y)),
        new(Faction.Orc, Clamp(start.X), Clamp(start.Y + 25)),
        new(Faction.Human, Clamp(start.X), Clamp(start.Y - 15)),
        new(Faction.Orc, Clamp(start.X - 28), Clamp(start.Y - 28)),
        new(Faction.Human, Clamp(start.X + 18), Clamp(start.Y + 18)),
    ];

    /// <summary>Steps <paramref name="sim"/> until tick <paramref name="tick"/> has run.</summary>
    public static void StepTo(Simulation sim, long tick)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tick, sim.Tick);
        while (sim.Tick < tick)
        {
            sim.Step((int)Math.Min(100_000, tick - sim.Tick));
        }
    }

    /// <summary>The id of definition <paramref name="id"/>.</summary>
    public static DefId Id(string id) => Data.TryGetId(id, out DefId def) ? def : throw new KeyNotFoundException(id);

    private static int Clamp(int v) => Math.Clamp(v, 0, SmallSize - 1);
}
