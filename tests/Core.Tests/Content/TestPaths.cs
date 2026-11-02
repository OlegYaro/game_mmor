using Core.Content;

namespace Core.Tests.Content;

/// <summary>Locates the repository and exposes the real data/ folder as a content source (filesystem lives in tests, not Core).</summary>
internal static class TestPaths
{
    public static string Root { get; } = FindRoot();

    public static string Data => Path.Combine(Root, "data");

    public static string Locale => Path.Combine(Root, "locale");

    private static string FindRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Game.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Game.sln not found above " + AppContext.BaseDirectory);
    }

    private static readonly string[] _economyFiles =
    [
        "balance/economy.json", "balance/roads.json", "balance/regrowth.json", "names/names.json", "eras/eras.json", "professions/professions.json",
        "balance/travel.json", // M5 slice C5: required, names nothing
    ];

    /// <summary>The M4 files every catalog needs (ADR 0014): the combat, faction, raid and siege balances with the units and weapons they name and the relation reasons.</summary>
    public static IReadOnlyList<string> WarFiles { get; } =
    [
        "balance/combat.json", "balance/factions.json", "balance/raids.json", "balance/siege.json", "balance/relations.json",
        "combat/units.json", "combat/weapons.json",
    ];

    /// <summary>
    /// Adds the real economy, roads, regrowth, name, era and profession files (M3a): the economy balance references
    /// professions and counts eras, so these files only make sense together. The loot tables come along without items,
    /// and the M4 war files (<see cref="WarFiles"/>: their units name professions).
    /// </summary>
    public static InMemoryContentSource AddEconomyData(this InMemoryContentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        foreach (string path in _economyFiles.Concat(WarFiles))
        {
            source.Add(path, File.ReadAllText(Path.Combine(Data, path)));
        }

        // The loot tables without their items: these sources hold no item files the entries could refer to.
        System.Text.Json.Nodes.JsonObject loot = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/loot.json")))!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? table in loot["items"]![0]!["tables"]!.AsArray())
        {
            table!["itemChancePermille"] = 0;
            table["items"] = new System.Text.Json.Nodes.JsonArray();
        }

        source.Add("balance/loot.json", loot.ToJsonString());

        // The items the war files name: the soldiers' weapons (combat.json: a sword and a bow, 25.10.2026), as in the real items file.
        System.Text.Json.Nodes.JsonNode combat = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/combat.json")))!;
        HashSet<string> weapons = [.. combat["items"]![0]!["soldiers"]!["recruits"]!.AsArray().Select(r => r!["weapon"]!.GetValue<string>())];
        System.Text.Json.Nodes.JsonObject items = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "items/basic.json")))!.AsObject();
        System.Text.Json.Nodes.JsonArray kept = [.. items["items"]!.AsArray().Where(i => weapons.Contains(i!["id"]!.GetValue<string>())).Select(i => i!.DeepClone())];
        items["items"] = kept;
        source.Add("items/soldiers.json", items.ToJsonString());

        // The trade balance (M5 slice C2) without its goods and trading races: these sources hold only the soldiers' weapons as
        // items and no races.
        System.Text.Json.Nodes.JsonObject trade = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/trade.json")))!.AsObject();
        trade["items"]![0]!["goods"] = new System.Text.Json.Nodes.JsonArray();
        trade["items"]![0]!["races"] = new System.Text.Json.Nodes.JsonArray();
        trade["items"]![0]!.AsObject().Remove("marketBuilding"); // no buildings in these sources (M5 slice C3)
        source.Add("balance/trade.json", trade.ToJsonString());
        return source;
    }

    /// <summary>Reads every data/**/*.json except data/schema into an in-memory source with forward-slash relative paths.</summary>
    public static InMemoryContentSource LoadDataSource()
    {
        InMemoryContentSource source = new();
        foreach (string path in Directory.GetFiles(Data, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(Data, path).Replace('\\', '/');
            // Schemas, the sound data (ADR 0017) and the cinema data (ADR 0019) are not content.
            if (!relative.StartsWith("schema/", StringComparison.Ordinal) && !relative.StartsWith("audio/", StringComparison.Ordinal)
                && !relative.StartsWith("ui/", StringComparison.Ordinal))
            {
                source.Add(relative, File.ReadAllText(path));
            }
        }

        return source;
    }
}
