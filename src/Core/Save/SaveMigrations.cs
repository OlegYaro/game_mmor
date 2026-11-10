using System.Text.Json.Nodes;

namespace Core.Save;

/// <summary>
/// One step of the linear migration chain (ADR 0007): turns a save of <see cref="FromVersion"/> into
/// <c>FromVersion + 1</c> by editing the JSON tree, before it is bound to the (current-version-only) DTOs.
/// </summary>
/// <remarks>
/// Rules: a migration only ever edits JSON, never references DTO or simulation types (they change later); it is
/// never edited after release; and it comes with a sample file of <see cref="FromVersion"/> in
/// <c>tests/Core.Tests/Golden/</c> that must keep loading.
/// </remarks>
public interface ISaveMigration
{
    /// <summary>Version this migration reads; it produces <c>FromVersion + 1</c>.</summary>
    int FromVersion { get; }

    /// <summary>Edits the parsed header and body in place. <c>formatVersion</c> in the header is updated by the caller.</summary>
    void Migrate(JsonObject header, JsonObject body);
}

/// <summary>The migrations shipped with the game.</summary>
public static class SaveMigrations
{
    /// <summary>All shipped migrations, one per format step (order does not matter; the chain is resolved by version).</summary>
    public static IReadOnlyList<ISaveMigration> All { get; } = [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4(), new SaveMigrationV4ToV5(),
        new SaveMigrationV5ToV6(), new SaveMigrationV6ToV7(), new SaveMigrationV7ToV8(), new SaveMigrationV8ToV9(), new SaveMigrationV9ToV10(),
        new SaveMigrationV10ToV11(), new SaveMigrationV11ToV12(), new SaveMigrationV12ToV13(), new SaveMigrationV13ToV14(), new SaveMigrationV14ToV15(),
        new SaveMigrationV15ToV16(), new SaveMigrationV16ToV17(), new SaveMigrationV17ToV18(), new SaveMigrationV18ToV19(),
        new SaveMigrationV19ToV20(), new SaveMigrationV20ToV21(), new SaveMigrationV21ToV22(), new SaveMigrationV22ToV23(),
        new SaveMigrationV23ToV24(), new SaveMigrationV24ToV25()];
}

/// <summary>
/// v1 → v2 (M1, FR-SAVE-05, FR-WORLD-06). v1 saves hold only the simulation core, so they become games without a
/// world: <c>game = {difficulty: "normal", mapSize: 0, mapHash: 0}</c>, <c>fog = {exploredRuns: []}</c> and an empty
/// <c>components.revealer</c> store. The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV1ToV2 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 1;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components)
        {
            throw new InvalidOperationException("v1 body has no 'components' object.");
        }

        if (body.ContainsKey("game") || body.ContainsKey("fog") || components.ContainsKey("revealer"))
        {
            throw new InvalidOperationException("v1 body already has v2 members ('game', 'fog' or 'components.revealer').");
        }

        components["revealer"] = new JsonArray();
        body["game"] = new JsonObject
        {
            ["difficulty"] = "normal",
            ["mapSize"] = 0,
            ["mapHash"] = 0,
        };
        body["fog"] = new JsonObject
        {
            ["exploredRuns"] = new JsonArray(),
        };
    }
}

/// <summary>
/// v2 → v3 (M2, FR-WORLD-05, FR-HERO-01, FR-BUILD-02). Adds empty <c>components.hero</c>, <c>components.inventory</c>,
/// <c>components.mover</c> and <c>components.building</c> stores and an empty <c>tiles = {resources: [], occupancy: []}</c>:
/// v2 games had no hero, no buildings and no tile changes. The hero itself needs the content's balance, so it is not created here: on load, the entity with
/// the hero revealer (the start marker of v2) becomes the hero with default data and an empty inventory
/// (<c>Simulation.Restore</c>). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV2ToV3 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 2;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components)
        {
            throw new InvalidOperationException("v2 body has no 'components' object.");
        }

        if (body.ContainsKey("tiles") || components.ContainsKey("hero") || components.ContainsKey("inventory") || components.ContainsKey("mover")
            || components.ContainsKey("building"))
        {
            throw new InvalidOperationException("v2 body already has v3 members ('tiles' or 'components.hero', 'inventory', 'mover', 'building').");
        }

        components["hero"] = new JsonArray();
        components["inventory"] = new JsonArray();
        components["mover"] = new JsonArray();
        components["building"] = new JsonArray();
        body["tiles"] = new JsonObject
        {
            ["resources"] = new JsonArray(),
            ["occupancy"] = new JsonArray(),
        };
    }
}

/// <summary>
/// v3 → v4 (M3a, FR-NPC-01, FR-NPC-02, FR-NPC-06, FR-NPC-07, FR-ECO-01, FR-ECO-10, FR-WORLD-04, FR-WORLD-15). Adds empty
/// <c>components.resident</c>, <c>components.job</c>, <c>components.workOutput</c> and <c>components.storageFilter</c>
/// stores, empty <c>tiles.flora</c> and <c>tiles.walks</c>, empty <c>jobs = {reservations: [], bans: []}</c> and
/// <c>settlement = {reachedEra, daysWithoutFood: 0, lastLeaveDay: -1}</c>: v3 games had no residents, no fields, no
/// filters, no stumps (a tree felled in v3 stays gone) and no walk counters, so a game with a world has reached the first
/// era (<c>camp</c>), and a simulation without a world (<c>game.mapSize</c> 0) has none (empty string). A field cannot
/// be in a v3 save (it came with M3a). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV3ToV4 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 3;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || body["game"] is not JsonObject game || body["tiles"] is not JsonObject tiles)
        {
            throw new InvalidOperationException("v3 body has no 'components', 'game' or 'tiles' object.");
        }

        if (body.ContainsKey("settlement") || body.ContainsKey("jobs") || components.ContainsKey("resident") || components.ContainsKey("job")
            || components.ContainsKey("workOutput") || components.ContainsKey("storageFilter") || tiles.ContainsKey("flora") || tiles.ContainsKey("walks"))
        {
            throw new InvalidOperationException(
                "v3 body already has v4 members ('settlement', 'jobs', 'tiles.flora', 'tiles.walks' or 'components.resident', 'job', 'workOutput', 'storageFilter').");
        }

        bool hasWorld = game["mapSize"] is JsonValue size && size.TryGetValue(out int mapSize) && mapSize != 0;
        components["resident"] = new JsonArray();
        components["job"] = new JsonArray();
        components["workOutput"] = new JsonArray();
        components["storageFilter"] = new JsonArray();
        tiles["flora"] = new JsonArray();
        tiles["walks"] = new JsonArray();
        body["settlement"] = new JsonObject
        {
            ["reachedEra"] = hasWorld ? "camp" : string.Empty,
            ["daysWithoutFood"] = 0,
            ["lastLeaveDay"] = -1,
        };
        body["jobs"] = new JsonObject
        {
            ["reservations"] = new JsonArray(),
            ["bans"] = new JsonArray(),
        };
    }
}

/// <summary>
/// v4 → v5 (MVP wave 3, FR-NPC-05, FR-ECO-01): farmers carry their own harvest, so the field output, the carrier
/// profession and the <c>haul</c> job are gone. Rules: <c>components.workOutput</c> is dropped (what waited in a field is
/// lost); every <c>output</c> reservation and ban in <c>jobs</c> is dropped; <c>haul</c> priority entries are dropped;
/// a job of kind <c>haul</c> walking to a field (<c>to_target</c>) is cleared (no job, thinking at the save's tick, its
/// load kept) together with all its reservations, and one carrying a load (<c>to_storage</c>) becomes a <c>deliver</c>
/// job without a building; a resident of profession <c>carrier</c> becomes a <c>lumberjack</c> with <c>chop</c> and
/// <c>plant</c> at priority 1 (its other priorities kept). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV4ToV5 : ISaveMigration
{
    // Job type order of the saved priorities in v5 (job kind values 2..6); "haul" (value 1) is gone.
    private static readonly string[] _priorityOrder = ["chop", "plant", "quarry", "forage", "farm"];

    /// <inheritdoc />
    public int FromVersion => 4;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["resident"] is not JsonArray residents
            || components["job"] is not JsonArray jobs || body["jobs"] is not JsonObject board
            || board["reservations"] is not JsonArray reservations || board["bans"] is not JsonArray bans
            || body["tick"] is not JsonValue tickValue || !tickValue.TryGetValue(out long tick))
        {
            throw new InvalidOperationException("v4 body has no 'tick', 'components.resident', 'components.job', 'jobs.reservations' or 'jobs.bans'.");
        }

        if (!components.Remove("workOutput"))
        {
            throw new InvalidOperationException("v4 body has no 'components.workOutput' store.");
        }

        var cleared = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject job in jobs.OfType<JsonObject>())
        {
            if ((string?)job["kind"] != "haul")
            {
                continue;
            }

            if ((string?)job["phase"] == "to_storage")
            {
                job["kind"] = "deliver";
                job["buildingIndex"] = 0;
                job["buildingGeneration"] = 0;
            }
            else
            {
                cleared.Add(((int)job["index"]!, (int)job["generation"]!));
                job["kind"] = "none";
                job["phase"] = "none";
                job["buildingIndex"] = 0;
                job["buildingGeneration"] = 0;
                job["targetTile"] = -1;
                job["storageIndex"] = 0;
                job["storageGeneration"] = 0;
                job["goalTile"] = -1;
                job["workLeft"] = 0;
                job["nextThinkTick"] = tick;
                job["idleLooks"] = 0;
            }
        }

        RemoveWhere(reservations, r => (string?)r["layer"] == "output" || cleared.Contains(((int)r["holderIndex"]!, (int)r["holderGeneration"]!)));
        RemoveWhere(bans, b => (string?)b["layer"] == "output");

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            if (resident["priorities"] is not JsonArray priorities)
            {
                throw new InvalidOperationException("A v4 resident has no 'priorities' list.");
            }

            var byJob = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            foreach (JsonObject entry in priorities.OfType<JsonObject>())
            {
                byJob[(string?)entry["job"] ?? string.Empty] = entry["priority"]?.DeepClone();
            }

            byJob.Remove("haul");
            if ((string?)resident["profession"] == "carrier")
            {
                resident["profession"] = "lumberjack";
                byJob["chop"] = 1;
                byJob["plant"] = 1;
            }

            var migrated = new JsonArray();
            foreach (string job in _priorityOrder)
            {
                if (byJob.Remove(job, out JsonNode? priority))
                {
                    migrated.Add(new JsonObject { ["job"] = job, ["priority"] = priority });
                }
            }

            // Anything else (an unknown job type) is kept at the end, so loading reports it as before.
            foreach ((string job, JsonNode? priority) in byJob.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                migrated.Add(new JsonObject { ["job"] = job, ["priority"] = priority });
            }

            resident["priorities"] = migrated;
        }
    }

    private static void RemoveWhere(JsonArray array, Func<JsonObject, bool> drop)
    {
        for (int i = array.Count - 1; i >= 0; i--)
        {
            if (array[i] is JsonObject item && drop(item))
            {
                array.RemoveAt(i);
            }
        }
    }
}

/// <summary>
/// v5 → v6 (M3b, FR-ECO-02): workshops run recipes, pastures yield a bonus, mines work veins. Adds the
/// <c>components.workshop</c> store: one entry without an order and with an empty buffer for every built sawmill
/// (<c>recipe_lumber</c>) and stonecutter (<c>recipe_stone_block</c>), the two workshops of v5's data, which had no work
/// in v5 (any state but <c>constructing</c>; a workshop component is created when a construction completes). Adds an
/// empty <c>components.workBonus</c> store (v5's data had no building with a bonus). Every resident with at least one
/// priority gets the new job types <c>craft</c> and <c>mine</c> (appended in job type order: they are the last two) at
/// the default of its v6 profession: 1 for the job types the profession lists (a miner's <c>mine</c>; v5's miner listed
/// none), 4 for the others; a resident told to do nothing (no priority at all) keeps doing nothing. Jobs, reservations
/// and bans are unchanged (no <c>craft</c> or <c>mine</c> job, <c>to_source</c> phase or <c>stock</c> reservation
/// existed). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV5ToV6 : ISaveMigration
{
    // The workshops of the v5 data and their recipes.
    private static readonly Dictionary<string, string> _recipes = new(StringComparer.Ordinal)
    {
        ["sawmill"] = "recipe_lumber",
        ["stonecutter"] = "recipe_stone_block",
    };

    // The v6 profession that lists the new mine job type (v6 data; no v6 profession lists craft but the new craftsman).
    private const string Miner = "miner";

    /// <inheritdoc />
    public int FromVersion => 5;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["building"] is not JsonArray buildings
            || components["resident"] is not JsonArray residents)
        {
            throw new InvalidOperationException("v5 body has no 'components.building' or 'components.resident'.");
        }

        if (components.ContainsKey("workshop") || components.ContainsKey("workBonus"))
        {
            throw new InvalidOperationException("v5 body already has a v6 member 'components.workshop' or 'components.workBonus'.");
        }

        var workshops = new JsonArray();
        foreach (JsonObject building in buildings.OfType<JsonObject>())
        {
            if ((string?)building["state"] != "constructing" && _recipes.TryGetValue((string?)building["building"] ?? string.Empty, out string? recipe))
            {
                workshops.Add(new JsonObject
                {
                    ["index"] = building["index"]?.DeepClone(),
                    ["generation"] = building["generation"]?.DeepClone(),
                    ["recipe"] = recipe,
                    ["ordered"] = 0,
                    ["remaining"] = 0,
                    ["buffer"] = new JsonArray(),
                });
            }
        }

        components["workshop"] = workshops;
        components["workBonus"] = new JsonArray();
        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            if (resident["priorities"] is not JsonArray priorities)
            {
                throw new InvalidOperationException("A v5 resident has no 'priorities' list.");
            }

            if (priorities.Count > 0)
            {
                priorities.Add(new JsonObject { ["job"] = "craft", ["priority"] = 4 });
                priorities.Add(new JsonObject { ["job"] = "mine", ["priority"] = (string?)resident["profession"] == Miner ? 1 : 4 });
            }
        }
    }
}

/// <summary>
/// v6 → v7 (M3b, FR-NPC-06, FR-ECO-02): residents can be assigned to a building, and a workshop order can be unlimited.
/// Adds an empty <c>components.workCrew</c> store: nobody was assigned in v6, every resident keeps its profession,
/// priorities and job. Workshop orders keep their values (v6 knew no unlimited order, so <c>-1</c> does not occur in it).
/// The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV6ToV7 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 6;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components)
        {
            throw new InvalidOperationException("v6 body has no 'components' object.");
        }

        if (components.ContainsKey("workCrew"))
        {
            throw new InvalidOperationException("v6 body already has the v7 member 'components.workCrew'.");
        }

        components["workCrew"] = new JsonArray();
    }
}

/// <summary>
/// v7 → v8 (MVP, decision of 22.10.2026, P-42): the leather and cloth chains leave the MVP. The tannery, the weaver and
/// the pasture are gone, and with them the items hide, wool, leather and cloth and the work bonus. Rules:
/// <list type="bullet">
/// <item>Every building of those types (any state) is removed: its entry in every component store (building, position,
/// inventory, workshop, crew and the rest), its tiles in <c>tiles.occupancy</c> (a chunk left without a tile goes), and
/// its entity slot is freed with the next generation, as a demolition would; what it held (buffer, waiting bonus) and
/// its cost are lost. Its crew members simply lose the assignment.</item>
/// <item>A job at such a building, and a job carrying one of those items, is cleared: no job, thinking at the save's
/// tick, with all its reservations; a resident shown as working becomes idle (the job system sets its state again in
/// the next tick). A load of one of those items is dropped (also from an idle resident); any other load is kept.</item>
/// <item>Those items leave every inventory (storages, the hero) and every workshop buffer; reservations of them and
/// reservations and bans of a removed building are dropped.</item>
/// <item><c>components.workBonus</c> is dropped.</item>
/// </list>
/// Pending commands are kept: one that names a removed type or item is ignored with a warning when it runs, one that
/// names a removed building finds no building. The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV7ToV8 : ISaveMigration
{
    // The building types and items of the v7 data that v8 no longer has.
    private static readonly HashSet<string> _removedBuildings = new(StringComparer.Ordinal) { "tannery", "weaver", "pasture" };
    private static readonly HashSet<string> _removedItems = new(StringComparer.Ordinal) { "hide", "wool", "leather", "cloth" };

    // Reservation layers whose target is a building (tile targets are tile indices).
    private static readonly HashSet<string> _buildingLayers = new(StringComparer.Ordinal) { "work_slot", "storage", "stock" };

    /// <inheritdoc />
    public int FromVersion => 7;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["building"] is not JsonArray buildings
            || components["job"] is not JsonArray jobs || components["resident"] is not JsonArray residents
            || body["entities"] is not JsonObject entities || entities["generations"] is not JsonArray generations
            || entities["alive"] is not JsonArray alive || body["tiles"] is not JsonObject tiles || tiles["occupancy"] is not JsonArray occupancy
            || body["jobs"] is not JsonObject board || board["reservations"] is not JsonArray reservations || board["bans"] is not JsonArray bans
            || body["tick"] is not JsonValue tickValue || !tickValue.TryGetValue(out long tick))
        {
            throw new InvalidOperationException(
                "v7 body has no 'tick', 'entities', 'tiles.occupancy', 'jobs' or 'components.building', 'job', 'resident'.");
        }

        if (!components.Remove("workBonus"))
        {
            throw new InvalidOperationException("v7 body has no 'components.workBonus' store.");
        }

        var removed = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject building in buildings.OfType<JsonObject>())
        {
            if (_removedBuildings.Contains((string?)building["building"] ?? string.Empty))
            {
                removed.Add(KeyOf(building, "index", "generation"));
            }
        }

        // The removed buildings' components, entity slots and tiles.
        foreach (JsonArray store in components.Select(p => p.Value).OfType<JsonArray>())
        {
            RemoveWhere(store, entry => removed.Contains(KeyOf(entry, "index", "generation")));
        }

        foreach ((int index, int generation) in removed)
        {
            alive[index] = false;
            generations[index] = generation == int.MaxValue ? 1 : generation + 1;
        }

        RemoveOwners(occupancy, removed);

        // Jobs at a removed building or with a removed item; the residents' loads of removed items.
        var cleared = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject job in jobs.OfType<JsonObject>())
        {
            bool removedLoad = _removedItems.Contains((string?)job["carryItem"] ?? string.Empty);
            if (removedLoad)
            {
                job["carryItem"] = string.Empty;
                job["carryCount"] = 0;
            }

            if ((string?)job["kind"] != "none" && (removedLoad || removed.Contains(KeyOf(job, "buildingIndex", "buildingGeneration"))))
            {
                cleared.Add(KeyOf(job, "index", "generation"));
                job["kind"] = "none";
                job["phase"] = "none";
                job["buildingIndex"] = 0;
                job["buildingGeneration"] = 0;
                job["targetTile"] = -1;
                job["storageIndex"] = 0;
                job["storageGeneration"] = 0;
                job["goalTile"] = -1;
                job["workLeft"] = 0;
                job["nextThinkTick"] = tick;
                job["idleLooks"] = 0;
            }
        }

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            if (cleared.Contains(KeyOf(resident, "index", "generation")) && (string?)resident["state"] == "working")
            {
                resident["state"] = "idle";
            }
        }

        RemoveWhere(reservations, r => cleared.Contains(KeyOf(r, "holderIndex", "holderGeneration"))
            || _removedItems.Contains((string?)r["item"] ?? string.Empty)
            || (_buildingLayers.Contains((string?)r["layer"] ?? string.Empty) && removed.Contains(KeyOf(r, "index", "generation"))));
        RemoveWhere(bans, b => _buildingLayers.Contains((string?)b["layer"] ?? string.Empty) && removed.Contains(KeyOf(b, "index", "generation")));

        // The removed items leave the inventories and the workshop buffers.
        foreach (JsonObject inventory in (components["inventory"] as JsonArray ?? []).OfType<JsonObject>())
        {
            RemoveItems(inventory["backpack"] as JsonArray);
            RemoveItems(inventory["equipment"] as JsonArray);
        }

        foreach (JsonObject workshop in (components["workshop"] as JsonArray ?? []).OfType<JsonObject>())
        {
            RemoveItems(workshop["buffer"] as JsonArray);
        }
    }

    private static (int Index, int Generation) KeyOf(JsonObject entry, string index, string generation) =>
        ((int?)entry[index] ?? -1, (int?)entry[generation] ?? -1);

    private static void RemoveItems(JsonArray? slots)
    {
        if (slots is not null)
        {
            RemoveWhere(slots, slot => _removedItems.Contains((string?)slot["item"] ?? string.Empty));
        }
    }

    // Drops the tiles of the removed owners from the occupancy chunks: the mask bits and the owners (in mask order) go
    // together; a chunk without any tile left goes.
    private static void RemoveOwners(JsonArray occupancy, HashSet<(int Index, int Generation)> removed)
    {
        for (int c = occupancy.Count - 1; c >= 0; c--)
        {
            if (occupancy[c] is not JsonObject chunk || chunk["mask"] is not JsonArray mask || chunk["ownerIndices"] is not JsonArray indices
                || chunk["ownerGenerations"] is not JsonArray generations)
            {
                throw new InvalidOperationException("A v7 occupancy chunk has no 'mask', 'ownerIndices' or 'ownerGenerations'.");
            }

            ulong[] words = mask.Select(w => (ulong)w!).ToArray();
            var keptIndices = new JsonArray();
            var keptGenerations = new JsonArray();
            int next = 0;
            for (int w = 0; w < words.Length; w++)
            {
                ulong word = words[w];
                for (int bit = 0; bit < 64; bit++)
                {
                    ulong flag = 1UL << bit;
                    if ((word & flag) == 0)
                    {
                        continue;
                    }

                    if (next >= indices.Count || next >= generations.Count)
                    {
                        throw new InvalidOperationException("A v7 occupancy chunk has more mask bits than owners.");
                    }

                    int index = (int)indices[next]!;
                    int generation = (int)generations[next]!;
                    next++;
                    if (removed.Contains((index, generation)))
                    {
                        words[w] &= ~flag;
                    }
                    else
                    {
                        keptIndices.Add(index);
                        keptGenerations.Add(generation);
                    }
                }
            }

            if (keptIndices.Count == 0)
            {
                occupancy.RemoveAt(c);
                continue;
            }

            chunk["mask"] = new JsonArray(words.Select(w => (JsonNode?)JsonValue.Create(w)).ToArray());
            chunk["ownerIndices"] = keptIndices;
            chunk["ownerGenerations"] = keptGenerations;
        }
    }

    private static void RemoveWhere(JsonArray array, Func<JsonObject, bool> drop)
    {
        for (int i = array.Count - 1; i >= 0; i--)
        {
            if (array[i] is JsonObject item && drop(item))
            {
                array.RemoveAt(i);
            }
        }
    }
}

/// <summary>
/// v8 → v9 (chests and ruins, K1, 23.10.2026). Adds <c>pois = {opened: []}</c>: before v9 nothing could be opened. Adds the
/// <c>loot</c> RNG stream after the others, in the state a new game of the header's seed starts it with: xoshiro256**
/// seeded through SplitMix64 with <c>Mix(seed ^ Mix(7 * Gamma))</c> (ADR 0005; the stream derivation is frozen like the
/// stream numbers, so the values are written out here rather than taken from <c>RngStreams</c>). The header is unchanged.
/// Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV8ToV9 : ISaveMigration
{
    // Stream number 6 (RngStreamId.Loot) plus one, times the SplitMix64 increment (ADR 0005).
    private const ulong LootSalt = unchecked(7UL * 0x9E3779B97F4A7C15UL);
    private const ulong Gamma = 0x9E3779B97F4A7C15UL;

    /// <inheritdoc />
    public int FromVersion => 8;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(body);
        if (body["rng"] is not JsonArray rng || header["seed"] is not JsonValue seedValue || !seedValue.TryGetValue(out ulong seed))
        {
            throw new InvalidOperationException("v8 save has no 'rng' array or no header 'seed'.");
        }

        if (body.ContainsKey("pois") || rng.OfType<JsonObject>().Any(s => (string?)s["stream"] == "loot"))
        {
            throw new InvalidOperationException("v8 body already has v9 members ('pois' or the 'loot' RNG stream).");
        }

        body["pois"] = new JsonObject { ["opened"] = new JsonArray() };
        ulong state = Mix(seed ^ Mix(LootSalt));
        var words = new ulong[4];
        for (int i = 0; i < words.Length; i++)
        {
            state += Gamma;
            words[i] = Mix(state);
        }

        rng.Add(new JsonObject
        {
            ["stream"] = "loot",
            ["s0"] = words[0],
            ["s1"] = words[1],
            ["s2"] = words[2],
            ["s3"] = words[3],
        });
    }

    // The SplitMix64 finalizer (ADR 0005).
    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}

/// <summary>
/// v9 → v10 (M4 framework, slice C0, ADR 0014 е, 23.10.2026). Adds the empty stores <c>components.combatant</c>,
/// <c>combatOrder</c>, <c>partyMember</c>, <c>durability</c> and <c>ladder</c>; the factions' table that is not set up,
/// <c>factions = {graceUntilTick: -1, states: [], relations: [], settlements: [], parties: [], nextPartyId: 1}</c>; the
/// alarm off with nothing in flight, <c>combat = {alarm: {on: false, reason: "none", sinceTick: -1, quietSinceTick: -1},
/// projectiles: [], nextProjectileId: 1}</c>; and the <c>raid</c> RNG stream after the others, in the state a new game of
/// the header's seed starts it with: xoshiro256** seeded through SplitMix64 with <c>Mix(seed ^ Mix(8 * Gamma))</c>
/// (ADR 0005; written out here like the <c>loot</c> stream of v9). The data-dependent part is filled on load
/// (<c>Simulation.Restore</c>): the hero and the residents get a combatant at full health, and the table is set up as at a
/// new game once slice C1 is in. The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV9ToV10 : ISaveMigration
{
    // Stream number 7 (RngStreamId.Raid) plus one, times the SplitMix64 increment (ADR 0005).
    private const ulong RaidSalt = unchecked(8UL * 0x9E3779B97F4A7C15UL);
    private const ulong Gamma = 0x9E3779B97F4A7C15UL;

    // The stores v10 adds after workCrew, in registration order.
    private static readonly string[] _stores = ["combatant", "combatOrder", "partyMember", "durability", "ladder"];

    /// <inheritdoc />
    public int FromVersion => 9;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(body);
        if (body["rng"] is not JsonArray rng || body["components"] is not JsonObject components || header["seed"] is not JsonValue seedValue
            || !seedValue.TryGetValue(out ulong seed))
        {
            throw new InvalidOperationException("v9 save has no 'rng' array, no 'components' object or no header 'seed'.");
        }

        if (body.ContainsKey("factions") || body.ContainsKey("combat") || _stores.Any(components.ContainsKey)
            || rng.OfType<JsonObject>().Any(s => (string?)s["stream"] == "raid"))
        {
            throw new InvalidOperationException("v9 body already has v10 members ('factions', 'combat', the M4 stores or the 'raid' RNG stream).");
        }

        foreach (string store in _stores)
        {
            components[store] = new JsonArray();
        }

        body["factions"] = new JsonObject
        {
            ["graceUntilTick"] = -1,
            ["states"] = new JsonArray(),
            ["relations"] = new JsonArray(),
            ["settlements"] = new JsonArray(),
            ["parties"] = new JsonArray(),
            ["nextPartyId"] = 1,
        };
        body["combat"] = new JsonObject
        {
            ["alarm"] = new JsonObject
            {
                ["on"] = false,
                ["reason"] = "none",
                ["sinceTick"] = -1,
                ["quietSinceTick"] = -1,
            },
            ["projectiles"] = new JsonArray(),
            ["nextProjectileId"] = 1,
        };

        ulong state = Mix(seed ^ Mix(RaidSalt));
        var words = new ulong[4];
        for (int i = 0; i < words.Length; i++)
        {
            state += Gamma;
            words[i] = Mix(state);
        }

        rng.Add(new JsonObject
        {
            ["stream"] = "raid",
            ["s0"] = words[0],
            ["s1"] = words[1],
            ["s2"] = words[2],
            ["s3"] = words[3],
        });
    }

    // The SplitMix64 finalizer (ADR 0005).
    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}

/// <summary>
/// v10 → v11 (soldiers, villagers fight, healing; 24.10.2026, ADR 0014 «Стражники, бой жителей, лечение»): adds an empty
/// <c>components.garrisonOrder</c> store (every garrison wants as many soldiers as places and recruits nobody by itself, as in
/// v10), <c>formerProfession = ""</c> and <c>trainCycles = 0</c> to every resident (nobody trained, and v10 did not remember
/// the profession a garrison took), and <c>callToArms = false</c> to the alarm. The soldiers of the v10 data (professions
/// <c>guard</c> and <c>archer</c>, written out here like the carrier of v5) take no other work in v11: their priorities
/// become <c>train</c> 1 alone. Their jobs are left: a running job ends by the job board's own rules (a soldier with
/// priority 0 for it no longer takes it; the job in hand finishes). The header is unchanged. Frozen: never edit after
/// release.
/// </summary>
internal sealed class SaveMigrationV10ToV11 : ISaveMigration
{
    // The soldiers' professions of the v10 data (the professions a unit names).
    private static readonly string[] _soldiers = ["guard", "archer"];

    /// <inheritdoc />
    public int FromVersion => 10;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["resident"] is not JsonArray residents
            || body["combat"] is not JsonObject combat || combat["alarm"] is not JsonObject alarm)
        {
            throw new InvalidOperationException("v10 body has no 'components.resident' or no 'combat.alarm'.");
        }

        if (components.ContainsKey("garrisonOrder") || alarm.ContainsKey("callToArms")
            || residents.OfType<JsonObject>().Any(r => r.ContainsKey("formerProfession") || r.ContainsKey("trainCycles")))
        {
            throw new InvalidOperationException("v10 body already has v11 members ('components.garrisonOrder', 'callToArms', 'formerProfession' or 'trainCycles').");
        }

        components["garrisonOrder"] = new JsonArray();
        alarm["callToArms"] = false;
        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            resident["formerProfession"] = string.Empty;
            resident["trainCycles"] = 0;
            if (_soldiers.Contains((string?)resident["profession"], StringComparer.Ordinal))
            {
                resident["priorities"] = new JsonArray(new JsonObject { ["job"] = "train", ["priority"] = 1 });
            }
        }
    }
}

/// <summary>
/// v11 → v12 (stumps and planting, P-70, 24.10.2026): every job gets <c>felledTrees</c> 0 and <c>replantTile</c> -1
/// (nobody owes a sapling), and every stump of <c>tiles.flora</c> is stamped with the save's tick: in v11 a stump grew
/// back after 10 to 30 days, in v12 it disappears a day after its felling tick, so an old stump would vanish at the first
/// tick after the load; this way it stands one more day from the load. Saplings keep their planting tick (their stage
/// <c>young</c> is set by the next daily pass). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV11ToV12 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 11;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["job"] is not JsonArray jobs
            || body["tiles"] is not JsonObject tiles || tiles["flora"] is not JsonArray flora
            || body["tick"] is not JsonValue tickValue || !tickValue.TryGetValue(out long tick))
        {
            throw new InvalidOperationException("v11 body has no 'components.job', no 'tiles.flora' or no 'tick'.");
        }

        if (jobs.OfType<JsonObject>().Any(j => j.ContainsKey("felledTrees") || j.ContainsKey("replantTile")))
        {
            throw new InvalidOperationException("v11 body already has v12 members ('felledTrees' or 'replantTile').");
        }

        foreach (JsonObject job in jobs.OfType<JsonObject>())
        {
            job["felledTrees"] = 0;
            job["replantTile"] = -1;
        }

        foreach (JsonObject chunk in flora.OfType<JsonObject>())
        {
            if (chunk["states"] is not JsonArray states || chunk["ticks"] is not JsonArray ticks || states.Count != ticks.Count)
            {
                throw new InvalidOperationException("v11 flora chunk has no 'states' and 'ticks' of the same length.");
            }

            for (int i = 0; i < states.Count; i++)
            {
                if ((string?)states[i] == "stump")
                {
                    ticks[i] = tick;
                }
            }
        }
    }
}

/// <summary>
/// v12 → v13 (economy wave A, owner's decision of 24.10.2026, P-74, P-77): coal leaves the game (the smelter burns wood)
/// and the settlement gets its gathering toggles. Rules:
/// <list type="bullet">
/// <item>Coal leaves every inventory (storages, the hero: backpack and equipment) and every workshop buffer; reservations of
/// coal are dropped.</item>
/// <item>A job carrying coal loses the load; such a job, a job holding a reservation of coal and a craft job at a workshop
/// whose recipe took coal (<c>recipe_ingot</c>, whose buffer lost its coal) are cleared like in
/// <see cref="SaveMigrationV7ToV8"/>: no job, thinking at the save's tick, with all its reservations; a resident shown as
/// working becomes idle. Any other load is kept.</item>
/// <item><c>settlement.disabledGather</c> is added empty: everything is gathered, as before.</item>
/// </list>
/// Pending commands are kept: a <c>give_item</c> of coal is ignored with a warning when it runs. The header is unchanged
/// (a v12 save of a world also names world generator v5, which this build rejects at the header, so in practice the
/// migration runs for saves without a world and in the tests). Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV12ToV13 : ISaveMigration
{
    // The item of the v12 data that v13 no longer has, and the v12 recipes that took it.
    private const string RemovedItem = "coal";
    private static readonly HashSet<string> _coalRecipes = new(StringComparer.Ordinal) { "recipe_ingot" };

    /// <inheritdoc />
    public int FromVersion => 12;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["job"] is not JsonArray jobs || components["resident"] is not JsonArray residents
            || body["settlement"] is not JsonObject settlement || body["jobs"] is not JsonObject board || board["reservations"] is not JsonArray reservations
            || body["tick"] is not JsonValue tickValue || !tickValue.TryGetValue(out long tick))
        {
            throw new InvalidOperationException("v12 body has no 'tick', 'settlement', 'jobs.reservations' or 'components.job', 'resident'.");
        }

        if (settlement.ContainsKey("disabledGather"))
        {
            throw new InvalidOperationException("v12 body already has the v13 member 'settlement.disabledGather'.");
        }

        settlement["disabledGather"] = new JsonArray();

        // The workshops whose buffer loses coal: their craft jobs end.
        var coalShops = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject workshop in (components["workshop"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (_coalRecipes.Contains((string?)workshop["recipe"] ?? string.Empty))
            {
                coalShops.Add(KeyOf(workshop, "index", "generation"));
            }

            RemoveItems(workshop["buffer"] as JsonArray);
        }

        var holders = new HashSet<(int Index, int Generation)>(reservations.OfType<JsonObject>()
            .Where(r => (string?)r["item"] == RemovedItem).Select(r => KeyOf(r, "holderIndex", "holderGeneration")));
        var cleared = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject job in jobs.OfType<JsonObject>())
        {
            bool coalLoad = (string?)job["carryItem"] == RemovedItem;
            if (coalLoad)
            {
                job["carryItem"] = string.Empty;
                job["carryCount"] = 0;
            }

            (int Index, int Generation) key = KeyOf(job, "index", "generation");
            bool atCoalShop = (string?)job["kind"] == "craft" && coalShops.Contains(KeyOf(job, "buildingIndex", "buildingGeneration"));
            if ((string?)job["kind"] != "none" && (coalLoad || holders.Contains(key) || atCoalShop))
            {
                cleared.Add(key);
                job["kind"] = "none";
                job["phase"] = "none";
                job["buildingIndex"] = 0;
                job["buildingGeneration"] = 0;
                job["targetTile"] = -1;
                job["storageIndex"] = 0;
                job["storageGeneration"] = 0;
                job["goalTile"] = -1;
                job["workLeft"] = 0;
                job["nextThinkTick"] = tick;
                job["idleLooks"] = 0;
            }
        }

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            if (cleared.Contains(KeyOf(resident, "index", "generation")) && (string?)resident["state"] == "working")
            {
                resident["state"] = "idle";
            }
        }

        RemoveWhere(reservations, r => cleared.Contains(KeyOf(r, "holderIndex", "holderGeneration")) || (string?)r["item"] == RemovedItem);
        foreach (JsonObject inventory in (components["inventory"] as JsonArray ?? []).OfType<JsonObject>())
        {
            RemoveItems(inventory["backpack"] as JsonArray);
            RemoveItems(inventory["equipment"] as JsonArray);
        }
    }

    private static (int Index, int Generation) KeyOf(JsonObject entry, string index, string generation) =>
        ((int?)entry[index] ?? -1, (int?)entry[generation] ?? -1);

    private static void RemoveItems(JsonArray? slots)
    {
        if (slots is not null)
        {
            RemoveWhere(slots, slot => (string?)slot["item"] == RemovedItem);
        }
    }

    private static void RemoveWhere(JsonArray array, Func<JsonObject, bool> drop)
    {
        for (int i = array.Count - 1; i >= 0; i--)
        {
            if (array[i] is JsonObject item && drop(item))
            {
                array.RemoveAt(i);
            }
        }
    }
}

/// <summary>
/// v13 → v14 (the army, wave 2; owner's decisions of 24.10.2026, ADR 0014 «Найм по выбору, без роспуска, пост»): the
/// player's squads move into the save and a post of the player outlasts the alarm. Rules:
/// <list type="bullet">
/// <item><c>combat.squads</c> is added empty: v13 kept the squads in the game only.</item>
/// <item>Every <c>components.combatOrder</c> entry gets <c>byPlayer</c>: true for an order (<c>move</c>, <c>attack</c>,
/// <c>hold</c>, <c>follow</c>) of a fighter of the faction <c>player</c> while the alarm is off (only the player gives those
/// then), false otherwise (the raids' orders, and the alarm's posts, which the alarm's end takes away as in v13).</item>
/// <item>Waiting <c>promote_archer</c> commands (the kind is gone: archers are recruited with a bow) are dropped from
/// <c>commands.pending</c>; the queue's next number is kept.</item>
/// </list>
/// Guards and archers stay as they are (a promoted archer without a tower is a free archer, which "+" on a tower or a
/// recruit into a barracks takes). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV13ToV14 : ISaveMigration
{
    // The command kind of v13 that v14 no longer has, the faction name of the player and the kinds of the player's orders.
    private const string RemovedCommand = "promote_archer";
    private const string PlayerFaction = "player";
    private static readonly HashSet<string> _playerKinds = new(StringComparer.Ordinal) { "move", "attack", "hold", "follow" };

    /// <inheritdoc />
    public int FromVersion => 13;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["combatOrder"] is not JsonArray orders
            || components["combatant"] is not JsonArray combatants || body["combat"] is not JsonObject combat
            || combat["alarm"] is not JsonObject alarm || body["commands"] is not JsonObject commands || commands["pending"] is not JsonArray pending)
        {
            throw new InvalidOperationException("v13 body has no 'components.combatOrder', 'components.combatant', 'combat.alarm' or 'commands.pending'.");
        }

        if (combat.ContainsKey("squads") || orders.OfType<JsonObject>().Any(o => o.ContainsKey("byPlayer")))
        {
            throw new InvalidOperationException("v13 body already has the v14 members 'combat.squads' or 'byPlayer'.");
        }

        combat["squads"] = new JsonArray();
        bool alarmOn = (bool?)alarm["on"] ?? false;
        var players = new HashSet<(int Index, int Generation)>(combatants.OfType<JsonObject>()
            .Where(c => (string?)c["faction"] == PlayerFaction).Select(c => ((int?)c["index"] ?? -1, (int?)c["generation"] ?? -1)));
        foreach (JsonObject order in orders.OfType<JsonObject>())
        {
            bool own = players.Contains(((int?)order["index"] ?? -1, (int?)order["generation"] ?? -1));
            order["byPlayer"] = !alarmOn && own && _playerKinds.Contains((string?)order["kind"] ?? string.Empty);
        }

        for (int i = pending.Count - 1; i >= 0; i--)
        {
            if (pending[i] is JsonObject entry && entry["command"] is JsonObject command && (string?)command[CommandDto.KindProperty] == RemovedCommand)
            {
                pending.RemoveAt(i);
            }
        }
    }
}

/// <summary>
/// v14 → v15 (workshops and craftsmen, owner's decision of 25.10.2026, ADR 0009 «Мастерские: один работник, улучшение
/// ускоряет»): every workshop has exactly one worker at every level (an upgrade makes it faster instead), and a craftsman
/// works in workshops only. The format of the body does not change; what a v14 save holds that v15 no longer allows is
/// brought into line:
/// <list type="bullet">
/// <item>The crew of every workshop (a building with a <c>components.workshop</c> entry) keeps its first assigned worker
/// only.</item>
/// <item>At every workshop at most one craft job stays: the job of its first crew member when that one has a craft job
/// there, otherwise the first such job in entity order. The others are cleared like in <see cref="SaveMigrationV12ToV13"/>:
/// no job, thinking at the save's tick, without any of its holder's reservations, a resident shown as working becomes
/// idle; a load stays with the resident (it delivers it). A cancelled cycle loses nothing: its inputs stay in the buffer.</item>
/// <item>A resident of the v14 profession <c>craftsman</c> (written out here like the soldiers of
/// <see cref="SaveMigrationV10ToV11"/>) keeps only its <c>craft</c> priority, and a job of another type that it holds is
/// cleared the same way (a delivery of its load goes on).</item>
/// </list>
/// The header is unchanged. A v15 body passes unchanged (every rule holds already). Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV14ToV15 : ISaveMigration
{
    // The craftsman's profession and its one job type in the v14 data; the job kinds a craftsman may still hold.
    private const string Craftsman = "craftsman";
    private const string Craft = "craft";
    private static readonly HashSet<string> _keptKinds = new(StringComparer.Ordinal) { "none", "deliver", Craft };

    /// <inheritdoc />
    public int FromVersion => 14;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["job"] is not JsonArray jobs || components["resident"] is not JsonArray residents
            || components["workshop"] is not JsonArray workshops || components["workCrew"] is not JsonArray crews
            || body["jobs"] is not JsonObject board || board["reservations"] is not JsonArray reservations
            || body["tick"] is not JsonValue tickValue || !tickValue.TryGetValue(out long tick))
        {
            throw new InvalidOperationException("v14 body has no 'tick', 'jobs.reservations' or 'components.job', 'resident', 'workshop', 'workCrew'.");
        }

        var shops = new HashSet<(int Index, int Generation)>(workshops.OfType<JsonObject>().Select(w => KeyOf(w, "index", "generation")));

        // One worker per workshop: the first assigned stays.
        var firstOfCrew = new Dictionary<(int Index, int Generation), (int Index, int Generation)>();
        foreach (JsonObject crew in crews.OfType<JsonObject>())
        {
            (int Index, int Generation) building = KeyOf(crew, "index", "generation");
            if (!shops.Contains(building) || crew["workerIndices"] is not JsonArray indices || crew["workerGenerations"] is not JsonArray generations
                || indices.Count == 0 || indices.Count != generations.Count)
            {
                continue;
            }

            firstOfCrew[building] = ((int?)indices[0] ?? -1, (int?)generations[0] ?? -1);
            while (indices.Count > 1)
            {
                indices.RemoveAt(indices.Count - 1);
                generations.RemoveAt(generations.Count - 1);
            }
        }

        // The craft job that stays at each workshop.
        var keptAt = new Dictionary<(int Index, int Generation), (int Index, int Generation)>();
        foreach (JsonObject job in jobs.OfType<JsonObject>().Where(j => (string?)j["kind"] == Craft))
        {
            (int Index, int Generation) building = KeyOf(job, "buildingIndex", "buildingGeneration");
            (int Index, int Generation) holder = KeyOf(job, "index", "generation");
            if (firstOfCrew.TryGetValue(building, out (int Index, int Generation) first) && first == holder)
            {
                keptAt[building] = holder;
            }
        }

        foreach (JsonObject job in jobs.OfType<JsonObject>().Where(j => (string?)j["kind"] == Craft))
        {
            keptAt.TryAdd(KeyOf(job, "buildingIndex", "buildingGeneration"), KeyOf(job, "index", "generation"));
        }

        // Craftsmen: the craft priority alone.
        var craftsmen = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject resident in residents.OfType<JsonObject>().Where(r => (string?)r["profession"] == Craftsman))
        {
            craftsmen.Add(KeyOf(resident, "index", "generation"));
            if (resident["priorities"] is JsonArray priorities)
            {
                for (int i = priorities.Count - 1; i >= 0; i--)
                {
                    if (priorities[i] is JsonObject entry && (string?)entry["job"] != Craft)
                    {
                        priorities.RemoveAt(i);
                    }
                }
            }
        }

        var cleared = new HashSet<(int Index, int Generation)>();
        foreach (JsonObject job in jobs.OfType<JsonObject>())
        {
            string kind = (string?)job["kind"] ?? string.Empty;
            (int Index, int Generation) holder = KeyOf(job, "index", "generation");
            bool extraCraft = kind == Craft && keptAt.TryGetValue(KeyOf(job, "buildingIndex", "buildingGeneration"), out (int Index, int Generation) kept) && kept != holder;
            bool foreignWork = craftsmen.Contains(holder) && !_keptKinds.Contains(kind) && (string?)job["phase"] != "to_storage";
            if (extraCraft || foreignWork)
            {
                cleared.Add(holder);
                job["kind"] = "none";
                job["phase"] = "none";
                job["buildingIndex"] = 0;
                job["buildingGeneration"] = 0;
                job["targetTile"] = -1;
                job["storageIndex"] = 0;
                job["storageGeneration"] = 0;
                job["goalTile"] = -1;
                job["workLeft"] = 0;
                job["nextThinkTick"] = tick;
                job["idleLooks"] = 0;
            }
        }

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            if (cleared.Contains(KeyOf(resident, "index", "generation")) && (string?)resident["state"] == "working")
            {
                resident["state"] = "idle";
            }
        }

        for (int i = reservations.Count - 1; i >= 0; i--)
        {
            if (reservations[i] is JsonObject reservation && cleared.Contains(KeyOf(reservation, "holderIndex", "holderGeneration")))
            {
                reservations.RemoveAt(i);
            }
        }
    }

    private static (int Index, int Generation) KeyOf(JsonObject entry, string index, string generation) =>
        ((int?)entry[index] ?? -1, (int?)entry[generation] ?? -1);
}

/// <summary>
/// v15 → v16 (the barracks keeps a place, the outpost's haul; owner's decisions of 27.10.2026, ADR 0014 «Казарма держит
/// место», «Аванпост: вывоз»): every resident gets a home barracks and a haul outpost. Rules:
/// <list type="bullet">
/// <item>Every resident gets <c>haulForIndex</c>/<c>haulForGeneration</c> 0/0: nobody was sent to haul in v15.</item>
/// <item>A soldier (the v15 soldiers' professions <c>guard</c> and <c>archer</c>, written out like in
/// <see cref="SaveMigrationV10ToV11"/>) in the crew of a barracks (a building of the v15 type <c>barracks</c>) gets that
/// barracks as its home: in v16 a barracks' crew member always belongs to it.</item>
/// <item>A soldier in the crew of any other garrison (a tower, an outpost) gets the first barracks (in the order of
/// <c>components.building</c>) that still has a free place after the crews and the soldiers given a home before it: in v15
/// such a soldier belonged to no barracks, and the first barracks with room is what recruiting it anew would give; the
/// barracks' places are the v15 data's (level 1: 6, level 2: 12, written out here). Without such a barracks it gets none
/// (a free soldier, which a barracks takes in again without a weapon).</item>
/// <item>A soldier in no crew, and everybody else, gets none (0/0).</item>
/// </list>
/// The header is unchanged. A v15 body that already has a home or a haul member is refused. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV15ToV16 : ISaveMigration
{
    // The soldiers' professions, the barracks type and its places per level of the v15 data.
    private static readonly string[] _soldiers = ["guard", "archer"];
    private const string Barracks = "barracks";
    private static readonly int[] _barracksSlots = [6, 12];

    /// <inheritdoc />
    public int FromVersion => 15;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["resident"] is not JsonArray residents
            || components["building"] is not JsonArray buildings || components["workCrew"] is not JsonArray crews)
        {
            throw new InvalidOperationException("v15 body has no 'components.resident', 'components.building' or 'components.workCrew'.");
        }

        if (residents.OfType<JsonObject>().Any(r => r.ContainsKey("homeBarracksIndex") || r.ContainsKey("haulForIndex")))
        {
            throw new InvalidOperationException("v15 body already has v16 members ('homeBarracksIndex' or 'haulForIndex').");
        }

        // The barracks in entity order with their places, and the crew of every building.
        var barracks = new List<((int Index, int Generation) Key, int Slots, int Taken)>();
        foreach (JsonObject building in buildings.OfType<JsonObject>())
        {
            if ((string?)building["building"] == Barracks)
            {
                int level = Math.Clamp((int?)building["level"] ?? 1, 1, _barracksSlots.Length);
                barracks.Add((KeyOf(building, "index", "generation"), _barracksSlots[level - 1], 0));
            }
        }

        var crewOf = new Dictionary<(int Index, int Generation), (int Index, int Generation)>();
        foreach (JsonObject crew in crews.OfType<JsonObject>())
        {
            if (crew["workerIndices"] is not JsonArray indices || crew["workerGenerations"] is not JsonArray generations || indices.Count != generations.Count)
            {
                throw new InvalidOperationException("A v15 work crew has no 'workerIndices' and 'workerGenerations' of the same length.");
            }

            (int Index, int Generation) building = KeyOf(crew, "index", "generation");
            for (int i = 0; i < indices.Count; i++)
            {
                crewOf[((int?)indices[i] ?? -1, (int?)generations[i] ?? -1)] = building;
            }
        }

        // The barracks' own crews first: they hold their places whatever the order of the residents.
        var home = new Dictionary<(int Index, int Generation), (int Index, int Generation)>();
        var posted = new List<(int Index, int Generation)>();
        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            (int Index, int Generation) key = KeyOf(resident, "index", "generation");
            if (!_soldiers.Contains((string?)resident["profession"], StringComparer.Ordinal) || !crewOf.TryGetValue(key, out (int Index, int Generation) crew))
            {
                continue;
            }

            int at = barracks.FindIndex(b => b.Key == crew);
            if (at >= 0)
            {
                home[key] = crew;
                barracks[at] = barracks[at] with { Taken = barracks[at].Taken + 1 };
            }
            else
            {
                posted.Add(key);
            }
        }

        foreach ((int Index, int Generation) key in posted)
        {
            int at = barracks.FindIndex(b => b.Taken < b.Slots);
            if (at >= 0)
            {
                home[key] = barracks[at].Key;
                barracks[at] = barracks[at] with { Taken = barracks[at].Taken + 1 };
            }
        }

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            (int Index, int Generation) given = home.GetValueOrDefault(KeyOf(resident, "index", "generation"), (0, 0));
            resident["homeBarracksIndex"] = given.Index;
            resident["homeBarracksGeneration"] = given.Generation;
            resident["haulForIndex"] = 0;
            resident["haulForGeneration"] = 0;
        }
    }

    private static (int Index, int Generation) KeyOf(JsonObject entry, string index, string generation) =>
        ((int?)entry[index] ?? -1, (int?)entry[generation] ?? -1);
}

/// <summary>
/// v16 → v17 (the outpost's convoy, owner's decision of 28.10.2026, ADR 0014 «Аванпост: вывоз»): the player no longer
/// sends barracks soldiers to haul an outpost's stock. Rules:
/// <list type="bullet">
/// <item>Every resident loses <c>haulForIndex</c>/<c>haulForGeneration</c>.</item>
/// <item>Waiting <c>send_haulers</c> commands (the kind is gone) are dropped from <c>commands.pending</c>; the queue's next
/// number is kept.</item>
/// </list>
/// Nothing else changes: a sent soldier's <c>haul</c> job stays as saved (a load in its hands is delivered; one still on its
/// way to the outpost it no longer serves ends on the first tick). The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV16ToV17 : ISaveMigration
{
    // The command kind of v16 that v17 no longer has.
    private const string RemovedCommand = "send_haulers";

    /// <inheritdoc />
    public int FromVersion => 16;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["components"] is not JsonObject components || components["resident"] is not JsonArray residents
            || body["commands"] is not JsonObject commands || commands["pending"] is not JsonArray pending)
        {
            throw new InvalidOperationException("v16 body has no 'components.resident' or 'commands.pending'.");
        }

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            resident.Remove("haulForIndex");
            resident.Remove("haulForGeneration");
        }

        for (int i = pending.Count - 1; i >= 0; i--)
        {
            if (pending[i] is JsonObject entry && entry["command"] is JsonObject command && (string?)command[CommandDto.KindProperty] == RemovedCommand)
            {
                pending.RemoveAt(i);
            }
        }
    }
}

/// <summary>
/// v17 → v18 (M5 slice C2, caravans and trade, 29.10.2026). The factions' table gets what v18 adds, in the form of a table
/// without caravans: <c>caravans = []</c>, <c>nextCaravanId = 1</c>, <c>nextCaravanTick = -1</c> (the first caravan sets out on
/// the first caravan day of the trade data, or at the first tick after the load when that day is past), <c>tradeBonusDay = -1</c>,
/// <c>tradeBonusCount = 0</c>. Nothing else changes; the new commands <c>trade_buy</c>, <c>trade_sell</c>,
/// <c>hire_specialist</c> and <c>dev_caravan</c> appear in v18 files only. A body without <c>factions</c> or whose table already
/// has a member of v18 is rejected. The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV17ToV18 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 17;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["factions"] is not JsonObject factions)
        {
            throw new InvalidOperationException("v17 body has no 'factions'.");
        }

        string[] added = ["caravans", "nextCaravanId", "nextCaravanTick", "tradeBonusDay", "tradeBonusCount"];
        if (added.Any(factions.ContainsKey))
        {
            throw new InvalidOperationException("v17 body already has a member of v18 in 'factions'.");
        }

        factions["caravans"] = new JsonArray();
        factions["nextCaravanId"] = 1;
        factions["nextCaravanTick"] = -1;
        factions["tradeBonusDay"] = -1;
        factions["tradeBonusCount"] = 0;
    }
}

/// <summary>
/// v18 → v19 (M5 slice C3, human towns on the map and trade in town, 29.10.2026). The factions' table gets
/// <c>markets = []</c>: no town's market has a record of the day, so every town has its full stock. Nothing else changes: a
/// human town is not on the map in a v18 game (it had no layout), and its buildings, garrison and peaceful figures are
/// ordinary entities of v19. A body without <c>factions</c> or whose table already has <c>markets</c> is rejected. The header
/// is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV18ToV19 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 18;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["factions"] is not JsonObject factions)
        {
            throw new InvalidOperationException("v18 body has no 'factions'.");
        }

        if (factions.ContainsKey("markets"))
        {
            throw new InvalidOperationException("v18 body already has 'markets' in 'factions'.");
        }

        factions["markets"] = new JsonArray();
    }
}

/// <summary>
/// v19 → v20 (M5 slice C4, poaching specialists, 29.10.2026). The factions' table gets <c>specialists = []</c>: no settlement
/// has lost a specialist or been poached from, so each has the full stock of its level from the trade data (the numbers follow
/// from the level and the data on load, deterministically, and need not be written). Hires at a caravan or a town in a v19
/// game did not count against any settlement (v19 had no counts). The command <c>poach</c> appears in v20 files only. A body
/// without <c>factions</c> or whose table already has <c>specialists</c> is rejected. The header is unchanged. Frozen: never
/// edit after release.
/// </summary>
internal sealed class SaveMigrationV19ToV20 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 19;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["factions"] is not JsonObject factions)
        {
            throw new InvalidOperationException("v19 body has no 'factions'.");
        }

        if (factions.ContainsKey("specialists"))
        {
            throw new InvalidOperationException("v19 body already has 'specialists' in 'factions'.");
        }

        factions["specialists"] = new JsonArray();
    }
}

/// <summary>
/// v20 → v21 (M5 slice C5, travel across the world map, 29.10.2026). The factions' table gets <c>travels = []</c>: nobody
/// travelled in a v20 game, so no hero activity or resident state is <c>travelling</c> and the commands <c>travel</c> and
/// <c>travel_cancel</c> appear in v21 files only. A body without <c>factions</c> or whose table already has <c>travels</c> is
/// rejected. The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV20ToV21 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 20;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["factions"] is not JsonObject factions)
        {
            throw new InvalidOperationException("v20 body has no 'factions'.");
        }

        if (factions.ContainsKey("travels"))
        {
            throw new InvalidOperationException("v20 body already has 'travels' in 'factions'.");
        }

        factions["travels"] = new JsonArray();
    }
}

/// <summary>
/// v21 → v22 (wave 1b, frame K-1, 02.11.2026, ADR 0021). Changes:
/// <list type="bullet">
/// <item>The settlement gets <c>treasury</c>: every gold stack of every inventory (the storages and the hero's backpack) moves
/// into it (gold is no stored item any more, ECO-012), and the stacks are removed.</item>
/// <item>The gathering toggles <c>disabledGather</c> become the stock limits <c>stockLimits</c>: a switched-off wood, stone,
/// wheat or ore gets hold 0; food gets hold 0 only when both berries and vegetables were off; every other limit keeps the
/// data's default (written as nothing).</item>
/// <item><c>wants</c>: each trade (farmer, lumberjack, stonemason, miner) wants the residents it has, leaving ones not counted,
/// so loading changes nobody's trade (the farmers' automatic want of a new game is the player's to choose again); <c>yard</c> is empty.</item>
/// <item>Each resident loses the priority 4 of the job types that are not its profession's own (the old default for "foreign
/// work"; v22's default is 0 and a resident without work of its own does hands work, CTRL-005).</item>
/// <item>A waiting <c>set_gather_enabled</c> becomes <c>set_stock_limit</c> of the item's limit (off: hold 0; on: no limit, -1).</item>
/// </list>
/// The world generator also went from v7 to v8 with this format (a vein near the start): a v21 save of a v7 world is still
/// rejected at the header (<see cref="SaveErrorKind.UnsupportedWorldGenVersion"/>), which is the one break of the old saves
/// the plan allows (K-1). A body without <c>settlement</c>, <c>components.inventory</c>, <c>components.resident</c> or
/// <c>commands.pending</c>, or whose settlement already has <c>treasury</c>, is rejected. The header is unchanged. Frozen:
/// never edit after release.
/// </summary>
internal sealed class SaveMigrationV21ToV22 : ISaveMigration
{
    private const string Gold = "gold";

    // The gathered item -> its v22 stock limit; food is one limit for berries and vegetables.
    private static readonly Dictionary<string, string> _limits = new(StringComparer.Ordinal)
    {
        ["wood"] = "wood", ["stone"] = "stone", ["wheat"] = "wheat", ["ore"] = "ore", ["berries"] = "food", ["vegetable"] = "food",
    };

    private static readonly string[] _trades = ["farmer", "lumberjack", "stonemason", "miner"];

    // The own job types of the ordinary professions in v21 (data/professions/professions.json of 02.11.2026).
    private static readonly Dictionary<string, string[]> _own = new(StringComparer.Ordinal)
    {
        ["builder"] = [], ["lumberjack"] = ["chop", "plant"], ["stonemason"] = ["quarry"], ["miner"] = ["mine"],
        ["farmer"] = ["farm", "forage"], ["hunter"] = [],
    };

    /// <inheritdoc />
    public int FromVersion => 21;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["settlement"] is not JsonObject settlement || body["components"] is not JsonObject components
            || components["inventory"] is not JsonArray inventories || components["resident"] is not JsonArray residents
            || body["commands"] is not JsonObject commands || commands["pending"] is not JsonArray pending)
        {
            throw new InvalidOperationException("v21 body has no 'settlement', 'components.inventory', 'components.resident' or 'commands.pending'.");
        }

        if (settlement.ContainsKey("treasury"))
        {
            throw new InvalidOperationException("v21 body already has the v22 member 'settlement.treasury'.");
        }

        long treasury = 0;
        foreach (JsonObject inventory in inventories.OfType<JsonObject>())
        {
            if (inventory["backpack"] is JsonArray backpack)
            {
                for (int i = backpack.Count - 1; i >= 0; i--)
                {
                    if (backpack[i] is JsonObject slot && (string?)slot["item"] == Gold)
                    {
                        treasury += (long?)slot["count"] ?? 0;
                        backpack.RemoveAt(i);
                    }
                }
            }
        }

        var off = new HashSet<string>(((settlement["disabledGather"] as JsonArray) ?? []).Select(n => (string?)n ?? string.Empty), StringComparer.Ordinal);
        var limits = new JsonArray();
        foreach (string limit in new[] { "wood", "stone", "food", "wheat", "ore" })
        {
            bool allOff = _limits.Where(p => p.Value == limit).All(p => off.Contains(p.Key));
            if (allOff)
            {
                limits.Add(new JsonObject { ["limit"] = limit, ["hold"] = 0 });
            }
        }

        // A game without a world (mapSize 0) has no settlement state: no wants.
        var wants = new JsonArray();
        bool hasWorld = body["game"] is JsonObject game && (int?)game["mapSize"] is > 0;
        foreach (string trade in hasWorld ? _trades : [])
        {
            int count = residents.OfType<JsonObject>().Count(r => (string?)r["profession"] == trade && (string?)r["state"] != "leaving");
            wants.Add(new JsonObject { ["profession"] = trade, ["count"] = count });
        }

        settlement.Remove("disabledGather");
        settlement["treasury"] = (int)Math.Min(treasury, 1_000_000_000);
        settlement["stockLimits"] = limits;
        settlement["wants"] = wants;
        settlement["yard"] = new JsonArray();

        foreach (JsonObject resident in residents.OfType<JsonObject>())
        {
            if (_own.TryGetValue((string?)resident["profession"] ?? string.Empty, out string[]? own) && resident["priorities"] is JsonArray priorities)
            {
                for (int i = priorities.Count - 1; i >= 0; i--)
                {
                    if (priorities[i] is JsonObject entry && (int?)entry["priority"] == 4 && !own.Contains((string?)entry["job"] ?? string.Empty))
                    {
                        priorities.RemoveAt(i);
                    }
                }
            }
        }

        foreach (JsonObject entry in pending.OfType<JsonObject>())
        {
            if (entry["command"] is JsonObject command && (string?)command[CommandDto.KindProperty] == "set_gather_enabled")
            {
                string item = (string?)command["item"] ?? string.Empty;
                bool enabled = (bool?)command["enabled"] ?? true;
                entry["command"] = new JsonObject
                {
                    [CommandDto.KindProperty] = "set_stock_limit",
                    ["limit"] = _limits.TryGetValue(item, out string? limit) ? limit : item,
                    ["hold"] = enabled ? -1 : 0,
                };
            }
        }
    }
}

/// <summary>
/// v22 → v23 (wave 2, frame K-2 «война и мир», 03.11.2026, ADR 0022). The whole shape of the war records at once, so the
/// waves up to K-3 add no format of their own (07_critic_siege С9):
/// <list type="bullet">
/// <item>every faction state gets <c>adaptPermille = 1000</c> (no adaptation yet), <c>tributePerDay = 0</c> and
/// <c>tributeSinceTick = -1</c> (no tribute);</item>
/// <item>every settlement gets <c>might = 0</c> (no event has made it grow) and <c>razedUntilTick = -1</c> (its huts stand);</item>
/// <item>every party gets <c>habit = "none"</c> (it storms as before: straight at the nearest gate), <c>assaultTile = -1</c>,
/// <c>soldiersLost = 0</c>, <c>residentsLost = 0</c>, <c>goldTaken = 0</c>, <c>stacksTaken = 0</c>, <c>fallen = []</c> (what it did before the load is not known, so
/// its adaptation counts only what follows), <c>phase = "none"</c>, <c>phaseTick = -1</c>, <c>campTile = -1</c>,
/// <c>supplies = []</c>, <c>wagonIndex = -1</c>, <c>wagonGeneration = 0</c> (no campaign);</item>
/// <item>the table gets <c>captives = []</c> and <c>nextCaptiveId = 1</c>;</item>
/// <item>every projectile gets <c>targetTile = -1</c> and <c>splash = 0</c> (an arrow at its target); the combat state gets
/// <c>burning = []</c>.</item>
/// </list>
/// Nothing else changes. A body without <c>factions</c> or <c>combat</c>, or whose table already has <c>captives</c>, is
/// rejected. The header is unchanged. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV22ToV23 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 22;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["factions"] is not JsonObject factions || body["combat"] is not JsonObject combat)
        {
            throw new InvalidOperationException("v22 body has no 'factions' or 'combat'.");
        }

        if (factions.ContainsKey("captives"))
        {
            throw new InvalidOperationException("v22 body already has the v23 member 'factions.captives'.");
        }

        foreach (JsonObject state in Objects(factions["states"]))
        {
            state["adaptPermille"] = 1000;
            state["tributePerDay"] = 0;
            state["tributeSinceTick"] = -1;
        }

        foreach (JsonObject settlement in Objects(factions["settlements"]))
        {
            settlement["might"] = 0;
            settlement["razedUntilTick"] = -1;
        }

        foreach (JsonObject party in Objects(factions["parties"]))
        {
            party["habit"] = "none";
            party["assaultTile"] = -1;
            party["soldiersLost"] = 0;
            party["residentsLost"] = 0;
            party["goldTaken"] = 0;
            party["stacksTaken"] = 0;
            party["fallen"] = new JsonArray();
            party["phase"] = "none";
            party["phaseTick"] = -1;
            party["campTile"] = -1;
            party["supplies"] = new JsonArray();
            party["wagonIndex"] = -1;
            party["wagonGeneration"] = 0;
        }

        factions["captives"] = new JsonArray();
        factions["nextCaptiveId"] = 1;
        foreach (JsonObject projectile in Objects(combat["projectiles"]))
        {
            projectile["targetTile"] = -1;
            projectile["splash"] = 0;
        }

        combat["burning"] = new JsonArray();
    }

    private static IEnumerable<JsonObject> Objects(JsonNode? node) => (node as JsonArray ?? []).OfType<JsonObject>();
}

/// <summary>
/// v23 → v24 (wave 5a, frame K-3 «вождь», 03.11.2026, ADR 0026): the body gets <c>chief</c> with nothing earned — <c>fame = 0</c>,
/// <c>talents = []</c>, <c>armory = []</c>, <c>blueprints = []</c>, <c>forge = []</c>, <c>captives = []</c>, <c>wounds = []</c>,
/// <c>bigDealDay = -1</c>, <c>bigDeals = 0</c>, <c>trophies = 0</c>, <c>edicts = []</c>, <c>goal = ""</c>, <c>mode = "soft"</c>,
/// <c>milestone = 0</c>, <c>outcome = "none"</c>, <c>outcomeTick = -1</c>. The deeds before the load are not known, so the chief
/// starts at level 1 (whatever the settlement did before, it earns fame from the load on). A v23 save holds no gear (its
/// equipment slots were always empty). Nothing else changes; the header is unchanged. A body that already has <c>chief</c> is
/// rejected. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV23ToV24 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 23;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body.ContainsKey("chief"))
        {
            throw new InvalidOperationException("v23 body already has the v24 member 'chief'.");
        }

        body["chief"] = new JsonObject
        {
            ["fame"] = 0,
            ["talents"] = new JsonArray(),
            ["armory"] = new JsonArray(),
            ["blueprints"] = new JsonArray(),
            ["forge"] = new JsonArray(),
            ["captives"] = new JsonArray(),
            ["wounds"] = new JsonArray(),
            ["bigDealDay"] = -1,
            ["bigDeals"] = 0,
            ["trophies"] = 0,
            ["edicts"] = new JsonArray(),
            ["goal"] = string.Empty,
            ["mode"] = "soft",
            ["milestone"] = 0,
            ["outcome"] = "none",
            ["outcomeTick"] = -1,
        };
    }
}

/// <summary>
/// v24 → v25 (iteration 2, wave 3b-1, 10.11.2026, ADR 0034, 06_plan §1.7 and R4): the squad becomes an entity of every faction. A v24
/// squad was the player's hotkey group <c>{number, unitIndices, unitGenerations}</c>, by ascending number; each becomes the squad of id
/// <c>k + 1</c> in that order — <c>faction = "player"</c>, <c>party = -1</c>, its number and fighters, <c>role = "melee"</c>,
/// <c>formation = "line"</c>, <c>facing = turnFacing = 1</c> (south), no order (<c>order.kind = "none"</c>) and an empty queue,
/// <c>morale = 0</c>, <c>state = "steady"</c>, <c>startCount</c> its size, <c>stateTick = turnTick = chargedTick = struckTick = chargeTick = -1</c> — and
/// <c>combat.nextSquadId</c> is one past the last. The JSON tree knows no content, so <c>stateTick = -1</c> marks the squads the load
/// still has to judge (<c>Core.Combat.Squads.Restore</c>): it keeps their members that fight in a line (the hero and the villagers a
/// v24 group could hold leave it), at most <c>squadMax</c>, and gives them their leader's role and start morale. The other fighters
/// — the soldiers by barracks and unit, the raiders and the campaign by the party record they march with — form their squads at the
/// next think, as in a new game. Nothing else changes; the header is unchanged. A body without <c>combat.squads</c>, or whose squads
/// already have ids, is rejected. Frozen: never edit after release.
/// </summary>
internal sealed class SaveMigrationV24ToV25 : ISaveMigration
{
    /// <inheritdoc />
    public int FromVersion => 24;

    /// <inheritdoc />
    public void Migrate(JsonObject header, JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["combat"] is not JsonObject combat || combat["squads"] is not JsonArray squads)
        {
            throw new InvalidOperationException("v24 body has no 'combat.squads'.");
        }

        if (combat.ContainsKey("nextSquadId") || squads.OfType<JsonObject>().Any(s => s.ContainsKey("id")))
        {
            throw new InvalidOperationException("v24 body already has the v25 squads.");
        }

        var migrated = new JsonArray();
        int id = 0;
        foreach (JsonObject squad in squads.OfType<JsonObject>())
        {
            id++;
            int count = (squad["unitIndices"] as JsonArray)?.Count ?? 0;
            migrated.Add(new JsonObject
            {
                ["id"] = id,
                ["faction"] = "player",
                ["party"] = -1,
                ["number"] = squad["number"]?.DeepClone(),
                ["role"] = "melee",
                ["formation"] = "line",
                ["facing"] = 1,
                ["unitIndices"] = squad["unitIndices"]?.DeepClone(),
                ["unitGenerations"] = squad["unitGenerations"]?.DeepClone(),
                ["order"] = NoOrder(),
                ["morale"] = 0,
                ["state"] = "steady",
                ["startCount"] = Math.Max(1, count),
                ["stateTick"] = -1,
                ["turnFacing"] = 1,
                ["turnTick"] = -1,
                ["chargedTick"] = -1,
                ["struckTick"] = -1,
                ["chargeTick"] = -1,
                ["queue"] = new JsonArray(),
            });
        }

        // The members of `combat` keep their order: the squads, then their next id, then the rest.
        var rebuilt = new JsonObject();
        foreach ((string name, JsonNode? value) in combat.ToArray())
        {
            combat.Remove(name);
            rebuilt[name] = name == "squads" ? migrated : value;
            if (name == "squads")
            {
                rebuilt["nextSquadId"] = id + 1;
            }
        }

        body["combat"] = rebuilt;
    }

    private static JsonObject NoOrder() => new()
    {
        ["kind"] = "none",
        ["tile"] = -1,
        ["targetSquad"] = 0,
        ["buildingIndex"] = Core.Entities.EntityId.None.Index,
        ["buildingGeneration"] = Core.Entities.EntityId.None.Generation,
        ["waypoint"] = -1,
        ["issuedTick"] = -1,
    };
}

/// <summary>A missing link in the migration chain.</summary>
internal sealed class MissingMigrationException(string message) : Exception(message);

/// <summary>Runs the migration chain from a file's version up to a target version.</summary>
internal static class SaveMigrator
{
    /// <summary>Header property holding the format version.</summary>
    public const string VersionProperty = "formatVersion";

    /// <summary>
    /// Applies <c>from → from+1 → … → to</c>, setting <c>formatVersion</c> after each step. Nothing happens when
    /// <paramref name="from"/> equals <paramref name="to"/>.
    /// </summary>
    /// <exception cref="MissingMigrationException">A step has no migration, or two migrations claim the same step.</exception>
    public static void Run(JsonObject header, JsonObject body, int from, int to, IReadOnlyList<ISaveMigration> migrations)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(migrations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from, to);

        for (int version = from; version < to; version++)
        {
            ISaveMigration? step = null;
            foreach (ISaveMigration migration in migrations)
            {
                if (migration.FromVersion != version)
                {
                    continue;
                }

                if (step is not null)
                {
                    throw new MissingMigrationException($"Two migrations are registered for format v{version} → v{version + 1}.");
                }

                step = migration;
            }

            if (step is null)
            {
                throw new MissingMigrationException(
                    $"No migration from save format v{version} to v{version + 1}; this build cannot load saves older than v{FirstLoadableVersion(migrations, to)}.");
            }

            step.Migrate(header, body);
            header[VersionProperty] = version + 1;
        }
    }

    // Oldest version from which an unbroken chain reaches `to`.
    private static int FirstLoadableVersion(IReadOnlyList<ISaveMigration> migrations, int to)
    {
        int version = to;
        while (migrations.Any(m => m.FromVersion == version - 1))
        {
            version--;
        }

        return version;
    }
}
