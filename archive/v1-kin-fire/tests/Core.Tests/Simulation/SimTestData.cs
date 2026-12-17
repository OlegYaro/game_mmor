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

    // Wave 2: the real data without the first raid's floor (raids.json firstRaid.minDay 0): the raid tests of a small town end the
    // grace with RaidTestWorld.EndGrace and expect the anger at once; the floor itself is tested with the real data.
    private static readonly Lazy<ContentCatalog> _noFirstRaidFloor = new(() => WithFile("balance/raids.json", json => json.Replace(
        "\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal)));

    /// <summary>The real data without the first raid's floor of a small settlement (wave 2, <c>raids.json firstRaid.minDay</c> 0).</summary>
    public static ContentCatalog NoFirstRaidFloor => _noFirstRaidFloor.Value;

    // Step 4, wave 4.3 (A2-28): the same without the first raid's lesson either (no force of its own): the first raid the camps decide climbs the
    // ladder like every other one, for the tests of the ladder itself.
    private static readonly Lazy<ContentCatalog> _noFirstRaidLesson = new(() => WithFile("balance/raids.json", json => json
        .Replace("\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal)
        .Replace("\"composition\": [ { \"unit\": \"orc_warrior\", \"count\": 2 }, { \"unit\": \"orc_archer\", \"count\": 1 } ], ", string.Empty, StringComparison.Ordinal)));

    /// <summary><see cref="NoFirstRaidFloor"/> without the first raid's lesson (step 4, wave 4.3: <c>raids.json firstRaid.composition</c> left out).</summary>
    public static ContentCatalog NoFirstRaidLesson => _noFirstRaidLesson.Value;

    // Step 4, wave 4.3 (AX66): the real data with the lesson's clock hour (firstRaid.arrivalHour 10, left out of the real data), for its tests.
    private static readonly Lazy<ContentCatalog> _firstRaidAtTen = new(() => WithFile("balance/raids.json", json => json
        .Replace("\"maxStacks\": 1, \"rumourHours\": 24,", "\"arrivalHour\": 10, \"maxStacks\": 1, \"rumourHours\": 24,", StringComparison.Ordinal)));

    /// <summary>The real data with the first raid's lesson arriving at 10:00 (<c>raids.json firstRaid.arrivalHour</c> 10).</summary>
    public static ContentCatalog FirstRaidAtTen => _firstRaidAtTen.Value;

    // Step 4, wave 4.3 (CUT-20): the same floor without small raids (battle.json smallRaidMaxFighters 0): every defence opens the battle mode, as the
    // tests of the full mode with a raid of a few want.
    private static readonly Lazy<ContentCatalog> _noSmallRaid = new(() => WithFiles(
        ("balance/raids.json", json => json.Replace("\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal)),
        ("balance/battle.json", json => json.Replace("\"smallRaidMaxFighters\": 10", "\"smallRaidMaxFighters\": 0", StringComparison.Ordinal))));

    /// <summary><see cref="NoFirstRaidFloor"/> without small raids (step 4, wave 4.3: <c>battle.json smallRaidMaxFighters</c> 0).</summary>
    public static ContentCatalog NoSmallRaid => _noSmallRaid.Value;

    // Step 4, wave 4.4 (A3-01, CUT-22): the real data without the readiness for war (raids.json warReadiness) and without the readiness and era of the
    // player in the camps' levels and technologies (races.json minReadiness, minPlayerEra): the camps grow by their points and the raids' plan buys
    // the engines as before the wave, for the tests of the points, the craft and the plan themselves; the gates are tested with the real data.
    private static readonly Lazy<ContentCatalog> _warReady = new(() => WithFiles(("balance/raids.json", WithoutReadiness), ("races/races.json", WithoutWarGates)));

    private static readonly Lazy<ContentCatalog> _warReadyNoFloor = new(() => WithFiles(
        ("balance/raids.json", json => WithoutReadiness(json).Replace("\"firstRaid\":{\"minDay\":14,", "\"firstRaid\":{\"minDay\":0,", StringComparison.Ordinal)),
        ("races/races.json", WithoutWarGates)));

    private static readonly Lazy<ContentCatalog> _warReadyNoLesson = new(() => WithFiles(
        ("balance/raids.json", json => WithoutReadiness(json
            .Replace("\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal)
            .Replace("\"composition\": [ { \"unit\": \"orc_warrior\", \"count\": 2 }, { \"unit\": \"orc_archer\", \"count\": 1 } ], ", string.Empty, StringComparison.Ordinal))),
        ("races/races.json", WithoutWarGates)));

    /// <summary><see cref="WarReady"/> without the first raid's floor and lesson (<see cref="NoFirstRaidLesson"/>).</summary>
    public static ContentCatalog WarReadyNoFirstRaidLesson => _warReadyNoLesson.Value;

    /// <summary>The real data without the readiness for war and the gates of the camps' levels and technologies (step 4, wave 4.4).</summary>
    public static ContentCatalog WarReady => _warReady.Value;

    /// <summary><see cref="WarReady"/> without the first raid's floor of a small settlement (<see cref="NoFirstRaidFloor"/>).</summary>
    public static ContentCatalog WarReadyNoFirstRaidFloor => _warReadyNoFloor.Value;

    private static string WithoutReadiness(string json)
    {
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        Assert.True(root["items"]![0]!.AsObject().Remove("warReadiness"));
        return root.ToJsonString();
    }

    private static string WithoutWarGates(string json)
    {
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        foreach (System.Text.Json.Nodes.JsonNode? race in root["items"]!.AsArray())
        {
            foreach (string list in new[] { "settlementLevels", "techOrder" })
            {
                foreach (System.Text.Json.Nodes.JsonNode? entry in race![list]?.AsArray() ?? [])
                {
                    entry!.AsObject().Remove("minReadiness");
                    entry.AsObject().Remove("minPlayerEra");
                }
            }
        }

        return root.ToJsonString();
    }

    // Wave 3: the real seasons turned so that the year begins with the winter (days 0-6), so a test meets it at once.
    private static readonly Lazy<ContentCatalog> _winterFirst = new(() => WithTime(WinterFirstEdit));

    // Wave 3: the same, without the first raid's floor (the winter's raid tests).
    private static readonly Lazy<ContentCatalog> _winterFirstNoFloor = new(() => WithFiles(("balance/time.json", WinterFirstEdit),
        ("balance/raids.json", json => json.Replace("\"firstRaid\": { \"minDay\": 14,", "\"firstRaid\": { \"minDay\": 0,", StringComparison.Ordinal))));

    /// <summary>The real data with the winter as the first season of the year (wave 3): days 0-6 are winter, then spring.</summary>
    public static ContentCatalog WinterFirst => _winterFirst.Value;

    /// <summary><see cref="WinterFirst"/> without the first raid's floor (<see cref="NoFirstRaidFloor"/>).</summary>
    public static ContentCatalog WinterFirstNoFirstRaidFloor => _winterFirstNoFloor.Value;

    private static string WinterFirstEdit(string json)
    {
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        System.Text.Json.Nodes.JsonArray seasons = root["items"]![0]!["seasons"]!.AsArray();
        System.Text.Json.Nodes.JsonNode winter = seasons[^1]!;
        seasons.RemoveAt(seasons.Count - 1);
        seasons.Insert(0, winter);
        return root.ToJsonString();
    }

    /// <summary>The real data with <c>data/balance/time.json</c> edited by <paramref name="edit"/> (the edit must change it).</summary>
    public static ContentCatalog WithTime(Func<string, string> edit) => WithFile("balance/time.json", edit);

    /// <summary>The real data with several files (below data/) edited (each edit must change its file).</summary>
    public static ContentCatalog WithFiles(params (string Path, Func<string, string> Edit)[] edits)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Text;
            foreach ((string path, Func<string, string> edit) in edits)
            {
                if (file.Path == path)
                {
                    text = edit(text);
                    Assert.NotEqual(file.Text, text);
                }
            }

            source.Add(file.Path, text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);
        return result.Catalog ?? throw new InvalidOperationException(string.Join("\n", result.Errors));
    }

    /// <summary>The real data with the file <paramref name="path"/> (below data/) edited by <paramref name="edit"/> (the edit must change it).</summary>
    public static ContentCatalog WithFile(string path, Func<string, string> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Text;
            if (file.Path == path)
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
