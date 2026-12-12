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
        foreach (string path in _economyFiles.Concat(WarFiles).Where(p => p is not ("balance/raids.json" or "balance/siege.json" or "professions/professions.json" or "balance/roads.json")))
        {
            source.Add(path, File.ReadAllText(Path.Combine(Data, path)));
        }

        // The roads (step 3a) without the prices of the built roads: these sources hold no stone or gold (the eras are there).
        System.Text.Json.Nodes.JsonObject roads = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/roads.json")))!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? built in roads["items"]![0]!["built"]!.AsArray())
        {
            built!["cost"] = new System.Text.Json.Nodes.JsonArray();
        }

        source.Add("balance/roads.json", roads.ToJsonString());

        // The professions without the specialists' schools (step 2 wave 2.4b: a school names the forge or the barracks): these sources
        // hold no buildings, so nobody learns a trade in them.
        System.Text.Json.Nodes.JsonObject professions = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "professions/professions.json")))!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? profession in professions["items"]!.AsArray())
        {
            profession!.AsObject().Remove("school");
            profession.AsObject().Remove("learnDays");
        }

        source.Add("professions/professions.json", professions.ToJsonString());

        // The siege balance (wave 5b-1) without the ladder's, the cauldron's and the engines' costs: these sources hold no wood, lumber
        // or barracks (the stones and the sortie name nothing).
        System.Text.Json.Nodes.JsonObject siege = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/siege.json")))!.AsObject();
        siege["items"]![0]!.AsObject().Remove("ladderCost");
        siege["items"]![0]!.AsObject().Remove("oil");
        siege["items"]![0]!.AsObject().Remove("engines");
        siege["items"]![0]!.AsObject().Remove("ballistaFit"); // wave 4a: it names a tower and ingots
        siege["items"]![0]!.AsObject().Remove("platform"); // step 4, wave 4.12: it names wood, lumber and stone
        source.Add("balance/siege.json", siege.ToJsonString());

        // The campaign (frame K-2, wave 5b-2) without its scouting (wave 4b: it names the scout lodge): these sources hold no buildings
        // (its estimate names the war files' units).
        System.Text.Json.Nodes.JsonObject campaign = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/campaign.json")))!.AsObject();
        campaign["items"]![0]!.AsObject().Remove("scouting");
        campaign["items"]![0]!.AsObject().Remove("musterBuilding"); // step 3a: it names the well
        campaign["items"]![0]!.AsObject().Remove("wagon"); // step 4, wave 4.10: its siege stock names stone, wood and lumber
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
        }

        // Wave 4: and without the places of power (their caches and guards name items and units of the full data).
        loot["items"]![0]!.AsObject().Remove("lairs");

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
        trade["items"]![0]!.AsObject().Remove("standBuilding"); // step 3a: it names the market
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
        // Wave 5b (step 2 wave 2.5: the arc): nor races, so the arc's milestones of the camps of a side go (the town and the deed of a
        // repelled raid stay), and an act left without a milestone goes with them (the war).
        System.Text.Json.Nodes.JsonArray arc = chief["items"]![0]!["arc"]!.AsArray();
        foreach (System.Text.Json.Nodes.JsonNode? act in arc)
        {
            System.Text.Json.Nodes.JsonArray milestones = act!["milestones"]!.AsArray();
            System.Text.Json.Nodes.JsonArray noSides = [.. milestones.Where(m => m!["side"] is null).Select(m => m!.DeepClone())];
            act["milestones"] = noSides;
        }

        chief["items"]![0]!["arc"] = new System.Text.Json.Nodes.JsonArray([.. arc.Where(a => a!["milestones"]!.AsArray().Count > 0).Select(a => a!.DeepClone())]);

        source.Add("balance/chief.json", chief.ToJsonString());

        // The captives (wave 6) as they are.
        source.Add("balance/captives.json", File.ReadAllText(Path.Combine(Data, "balance/captives.json")));

        // Iteration 2, step 3a-0: the assault commander and the battle theatre (required) as they are; they name no other content.
        source.Add("balance/assault.json", File.ReadAllText(Path.Combine(Data, "balance/assault.json")));
        source.Add("balance/battle.json", File.ReadAllText(Path.Combine(Data, "balance/battle.json")));

        // Step 3a, wave 3а.3 (required): prosperity without its lifts and the townsfolk's requests without those that name a building — these
        // sources hold no buildings.
        System.Text.Json.Nodes.JsonObject prosperity = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/prosperity.json")))!.AsObject();
        prosperity["items"]![0]!["lifts"] = new System.Text.Json.Nodes.JsonArray();
        source.Add("balance/prosperity.json", prosperity.ToJsonString());
        System.Text.Json.Nodes.JsonObject requests = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/city_requests.json")))!.AsObject();
        System.Text.Json.Nodes.JsonArray plain = [.. requests["items"]![0]!["requests"]!.AsArray().Where(r => r!["target"] is null).Select(r => r!.DeepClone())];
        requests["items"]![0]!["requests"] = plain;
        source.Add("balance/city_requests.json", requests.ToJsonString());

        // Step 3a, wave 3а.6 (required): the steward's four courses without holds and trades — these sources hold no stock limits and no wants.
        System.Text.Json.Nodes.JsonObject steward = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Data, "balance/steward.json")))!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? course in steward["items"]![0]!["courses"]!.AsArray())
        {
            course!["holds"] = new System.Text.Json.Nodes.JsonArray();
            course["trades"] = new System.Text.Json.Nodes.JsonArray();
        }

        source.Add("balance/steward.json", steward.ToJsonString());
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
