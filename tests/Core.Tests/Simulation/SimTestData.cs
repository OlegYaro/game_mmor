using Core.Content;
using Core.Tests.Content;

namespace Core.Tests.Sim;

/// <summary>Content for simulation tests.</summary>
internal static class SimTestData
{
    private static readonly Lazy<ContentCatalog> _real = new(() => ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog
        ?? throw new InvalidOperationException("data/ failed to load."));

    // The real data with night back on (GDD §14: a third of the day); data/ turned night off in MVP wave 3.
    private static readonly Lazy<ContentCatalog> _withNight = new(() => WithTime(json => json.Replace(
        "\"nightPermille\": 0,", $"\"nightPermille\": {GddNightPermille},", StringComparison.Ordinal)));

    /// <summary>Night share of the GDD (§14), in thousandths: the night mechanism is tested with it.</summary>
    public const int GddNightPermille = 333;

    /// <summary>The real data/ folder.</summary>
    public static ContentCatalog Real => _real.Value;

    /// <summary>
    /// The real data with <see cref="GddNightPermille"/> night (data/ has none since MVP wave 3): the night mechanism
    /// (the calendar, the fog radius, the log) stays covered while the game runs without it.
    /// </summary>
    public static ContentCatalog WithNight => _withNight.Value;

    /// <summary>The real data with <c>data/balance/time.json</c> edited by <paramref name="edit"/> (the edit must change it).</summary>
    public static ContentCatalog WithTime(Func<string, string> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Text;
            if (file.Path == "balance/time.json")
            {
                text = edit(text);
                Assert.NotEqual(file.Text, text);
            }

            source.Add(file.Path, text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);
        return result.Catalog ?? throw new InvalidOperationException(string.Join("\n", result.Errors));
    }

    /// <summary>A time balance with the GDD §14 values, independent of later tuning of data/.</summary>
    public static TimeBalanceDef GddTime { get; } = new("time", TicksPerSecond: 10, RealMinutesPerGameDay: 15,
        NightPermille: GddNightPermille, DaysPerWeek: 7, DaysPerSeason: 15, SeasonsPerYear: 4);
}
