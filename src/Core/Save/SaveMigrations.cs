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
        new SaveMigrationV5ToV6(), new SaveMigrationV6ToV7()];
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
