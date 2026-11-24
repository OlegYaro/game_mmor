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
        foreach (string path in _economyFiles.Concat(WarFiles).Where(p => p is not ("balance/raids.json" or "balance/siege.json" or "balance/combat.json")))
        {
            source.Add(path, File.ReadAllText(Path.Combine(Data, path)));
        }

        // The combat balance (wave 4b) without the stable's riders: these sources hold no buildings for them to name.
        System.Text.Json.Nodes.JsonObject combatBalance = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/combat.json")))!.AsObject();
        combatBalance["items"]![0]!.AsObject().Remove("riders");
        source.Add("balance/combat.json", combatBalance.ToJsonString());

        // The siege balance (wave 5b-1) without the ladder's, the cauldron's and the engines' costs: these sources hold no wood, lumber
        // or barracks (the stones and the sortie name nothing).
        System.Text.Json.Nodes.JsonObject siege = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/siege.json")))!.AsObject();
        siege["items"]![0]!.AsObject().Remove("ladderCost");
        siege["items"]![0]!.AsObject().Remove("oil");
        siege["items"]![0]!.AsObject().Remove("engines");
        siege["items"]![0]!.AsObject().Remove("ballistaFit"); // wave 4a: it names a tower and ingots
        source.Add("balance/siege.json", siege.ToJsonString());

        // The campaign (frame K-2, wave 5b-2) without the huts it razes: these sources hold no buildings (its estimate names the war
        // files' units).
        System.Text.Json.Nodes.JsonObject campaign = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/campaign.json")))!.AsObject();
        campaign["items"]![0]!["razeBuildings"] = new System.Text.Json.Nodes.JsonArray();
        campaign["items"]![0]!.AsObject().Remove("scouting"); // wave 4b: it names the scout lodge
        source.Add("balance/campaign.json", campaign.ToJsonString());

        // The raid balance (wave 2) without its goods: these sources hold only the soldiers' weapons as items.
        System.Text.Json.Nodes.JsonObject raids = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/raids.json")))!.AsObject();
        raids["items"]![0]!["goods"] = new System.Text.Json.Nodes.JsonArray();
        source.Add("balance/raids.json", raids.ToJsonString());

        // The loot tables without their items: these sources hold no item files the entries could refer to.
        System.Text.Json.Nodes.JsonObject loot = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/loot.json")))!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? table in loot["items"]![0]!["tables"]!.AsArray())
        {
            table!["itemChancePermille"] = 0;
            table["items"] = new System.Text.Json.Nodes.JsonArray();
            table.AsObject().Remove("blueprints"); // wave 5a: they name gear
            table.AsObject().Remove("blueprintChancePermille");
        }

        // Wave 4: and without the places of power (their caches and guards name items and units of the full data).
        loot["items"]![0]!.AsObject().Remove("lairs");

        source.Add("balance/loot.json", loot.ToJsonString());

        // The items the war files name: the soldiers' weapons (combat.json: a sword and a bow, 25.10.2026), as in the real items file.
        System.Text.Json.Nodes.JsonNode combat = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/combat.json")))!;
        HashSet<string> weapons = [.. combat["items"]![0]!["soldiers"]!["recruits"]!.AsArray().Select(r => r!["weapon"]!.GetValue<string>())];

        // Wave 3 (К10): and the archers' arrows (units.json ammoItem).
        System.Text.Json.Nodes.JsonNode units = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "combat/units.json")))!;
        weapons.UnionWith(units["items"]!.AsArray().Select(u => u!["ammoItem"]?.GetValue<string>()).OfType<string>());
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
        trade["items"]![0]!.AsObject().Remove("market"); // its cheap and wanted goods are items these sources do not hold (wave 3)
        source.Add("balance/trade.json", trade.ToJsonString());

        // The labor balance (wave 1b) without its stock limits: these sources hold no gathered items for them to name.
        System.Text.Json.Nodes.JsonObject labor = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/labor.json")))!.AsObject();
        labor["items"]![0]!["stockLimits"] = new System.Text.Json.Nodes.JsonArray();
        foreach (System.Text.Json.Nodes.JsonNode? want in labor["items"]![0]!["wants"]!.AsArray())
        {
            want!["limit"] = string.Empty;
        }

        source.Add("balance/labor.json", labor.ToJsonString());

        // The chief (wave 5a, frame K-3: required) without its trophies: these sources hold no gear.
        System.Text.Json.Nodes.JsonObject chief = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/chief.json")))!.AsObject();
        chief["items"]![0]!["trophies"] = new System.Text.Json.Nodes.JsonArray();
        // Wave 5b: nor races, so the goal's milestones of the camps of a side go (the deed of a repelled raid stays).
        foreach (System.Text.Json.Nodes.JsonNode? goal in chief["items"]![0]!["goals"]!.AsArray())
        {
            System.Text.Json.Nodes.JsonArray milestones = goal!["milestones"]!.AsArray();
            System.Text.Json.Nodes.JsonArray noSides = [.. milestones.Where(m => m!["side"] is null).Select(m => m!.DeepClone())];
            goal["milestones"] = noSides;
        }

        source.Add("balance/chief.json", chief.ToJsonString());

        // The captives (wave 6) as they are; the orders without their goods (these sources hold no such items): every order is then a lair order.
        source.Add("balance/captives.json", File.ReadAllText(Path.Combine(Data, "balance/captives.json")));
        System.Text.Json.Nodes.JsonObject orders = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/orders.json")))!.AsObject();
        orders["items"]![0]!["goods"] = new System.Text.Json.Nodes.JsonArray();
        orders["items"]![0]!["clearLair"]!["chancePermille"] = 1000;
        source.Add("balance/orders.json", orders.ToJsonString());

        // Iteration 2, step 3a-0: the assault commander and the battle theatre (required) as they are; they name no other content.
        source.Add("balance/assault.json", File.ReadAllText(Path.Combine(Data, "balance/assault.json")));
        source.Add("balance/battle.json", File.ReadAllText(Path.Combine(Data, "balance/battle.json")));

        // Wave 4b-1: the charters (required) as they are; they name an era.
        source.Add("balance/charters.json", File.ReadAllText(Path.Combine(Data, "balance/charters.json")));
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
