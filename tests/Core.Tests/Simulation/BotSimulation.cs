using System.Globalization;
using System.Text;
using System.Text.Json;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Replay;
using Core.Tiles;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Sim;

/// <summary>The bot scenario file <c>tests/Core.Tests/Golden/bot_scenario.json</c> (docs/research/economy-six-chains.md).</summary>
/// <param name="Seed">World seed.</param>
/// <param name="MapSize">Side of the map.</param>
/// <param name="Days">Game days without orders; one CSV row each.</param>
/// <param name="Houses">Level-1 houses built at the start.</param>
/// <param name="Fields">Fields built at the start.</param>
/// <param name="Give">Items given to the hero at the start (building materials, a first food stock).</param>
/// <param name="Residents">Settlement sizes: residents spawned at the start, one run each.</param>
/// <param name="Build">The building demand variant (runs <c>bot_build_&lt;residents&gt;</c>), or null.</param>
/// <param name="Craft">The workshop variant (runs <c>bot_craft_&lt;residents&gt;</c>), or null.</param>
/// <param name="Chains">The chains variant (runs <c>bot_chains_&lt;residents&gt;</c>), or null.</param>
/// <param name="Center">
/// The center that replaces the campfire once the residents are there, upgraded while the population allows its next
/// level (the town hall: every run starts in its population's era, FR-TECH-03), or null to keep the campfire.
/// </param>
/// <param name="ResidentsPerField">
/// 27.10.2026 (about 6 residents per farmer, fields for farmers only): one field (two farmers) for every this many
/// residents, so a large settlement gets more than <paramref name="Fields"/> (<see cref="FieldsFor"/>); 0: always
/// <paramref name="Fields"/>.
/// </param>
/// <param name="FoodStorages">
/// 27.10.2026: more storages built at the start (their cost given) a few tiles from the center, so the harvest has room. They
/// took only food until step 2 wave 2.3г; every storage takes every item now, in units.
/// </param>
internal sealed record BotScenario(ulong Seed, int MapSize, int Days, int Houses, int Fields,
    IReadOnlyList<(string Item, int Count)> Give, IReadOnlyList<int> Residents, BotBuildDemand? Build = null, BotCraftDemand? Craft = null,
    BotChainsDemand? Chains = null, string? Center = null, Difficulty Difficulty = Difficulty.Normal, BotRaidDemand? Raid = null,
    int ResidentsPerField = 0, int FoodStorages = 0)
{
    public const string FileName = "bot_scenario.json";

    /// <summary>
    /// Fields the setup builds for <paramref name="residents"/> residents: <see cref="Fields"/>, or one per
    /// <see cref="ResidentsPerField"/> residents (rounded up) when that is more.
    /// </summary>
    public int FieldsFor(int residents) =>
        ResidentsPerField <= 0 ? Fields : Math.Max(Fields, (residents + ResidentsPerField - 1) / ResidentsPerField);

    public static BotScenario Load()
    {
        using JsonDocument doc = JsonDocument.Parse(GoldenFiles.ReadText(FileName));
        JsonElement root = doc.RootElement;
        return new BotScenario(
            root.GetProperty("seed").GetUInt64(),
            root.GetProperty("mapSize").GetInt32(),
            root.GetProperty("days").GetInt32(),
            root.GetProperty("houses").GetInt32(),
            root.GetProperty("fields").GetInt32(),
            [.. root.GetProperty("give").EnumerateArray().Select(g => (g.GetProperty("item").GetString()!, g.GetProperty("count").GetInt32()))],
            [.. root.GetProperty("residents").EnumerateArray().Select(r => r.GetInt32())],
            root.TryGetProperty("build", out JsonElement build)
                ? new BotBuildDemand(
                    build.GetProperty("building").GetString()!,
                    build.GetProperty("everyTicks").GetInt32(),
                    build.GetProperty("upgradeTo").GetInt32(),
                    build.GetProperty("keep").GetInt32(),
                    [.. build.GetProperty("residents").EnumerateArray().Select(r => r.GetInt32())])
                : null,
            root.TryGetProperty("craft", out JsonElement craft)
                ? new BotCraftDemand(
                    [.. craft.GetProperty("workshops").EnumerateArray().Select(w => w.GetString()!)],
                    craft.TryGetProperty("hold", out JsonElement craftHold) ? craftHold.GetInt32() : null,
                    craft.GetProperty("workersPerWorkshop").GetInt32(),
                    [.. craft.GetProperty("give").EnumerateArray().Select(g => (g.GetProperty("item").GetString()!, g.GetProperty("count").GetInt32()))],
                    [.. craft.GetProperty("residents").EnumerateArray().Select(r => r.GetInt32())])
                : null,
            root.TryGetProperty("chains", out JsonElement chains)
                ? new BotChainsDemand(
                    chains.GetProperty("seed").GetUInt64(),
                    [.. chains.GetProperty("farms").EnumerateArray().Select(w => w.GetString()!)],
                    chains.GetProperty("mine").GetString()!,
                    [.. chains.GetProperty("workshops").EnumerateArray().Select(w => w.GetString()!)],
                    chains.TryGetProperty("hold", out JsonElement chainsHold) ? chainsHold.GetInt32() : null,
                    [.. chains.GetProperty("storages").EnumerateArray().Select(c => c.GetString()!)],
                    [.. chains.GetProperty("roles").EnumerateArray().Select(r => new BotRole(
                        r.GetProperty("profession").GetString()!,
                        r.GetProperty("count").GetInt32()))],
                    [.. chains.GetProperty("give").EnumerateArray().Select(g => (g.GetProperty("item").GetString()!, g.GetProperty("count").GetInt32()))],
                    [.. chains.GetProperty("stock").EnumerateArray().Select(g => (g.GetProperty("item").GetString()!, g.GetProperty("count").GetInt32()))],
                    [.. chains.GetProperty("residents").EnumerateArray().Select(r => r.GetInt32())],
                    chains.TryGetProperty("outpost", out JsonElement outpost) ? outpost.GetString() : null)
                : null,
            root.TryGetProperty("center", out JsonElement center) ? center.GetString() : null,
            DifficultyOf(root),
            root.TryGetProperty("raid", out JsonElement raid)
                ? new BotRaidDemand(
                    raid.GetProperty("seed").GetUInt64(),
                    raid.GetProperty("mapSize").GetInt32(),
                    DifficultyOf(raid),
                    raid.GetProperty("guards").GetInt32(),
                    [.. raid.GetProperty("residents").EnumerateArray().Select(r => r.GetInt32())],
                    raid.TryGetProperty("barracks", out JsonElement barracks) ? barracks.GetString() : null,
                    raid.TryGetProperty("swords", out JsonElement swords) ? swords.GetInt32() : 0,
                    raid.TryGetProperty("extraResidents", out JsonElement extra) ? extra.GetInt32() : 0,
                    raid.TryGetProperty("extraFields", out JsonElement fields) ? fields.GetInt32() : 0,
                    raid.TryGetProperty("archers", out JsonElement archers) ? archers.GetInt32() : 0,
                    raid.TryGetProperty("bows", out JsonElement bows) ? bows.GetInt32() : 0)
                : null,
            root.TryGetProperty("residentsPerField", out JsonElement perField) ? perField.GetInt32() : 0,
            root.TryGetProperty("foodStorages", out JsonElement foodStorages) ? foodStorages.GetInt32() : 0);
    }

    // The "difficulty" of a section (normal when missing).
    private static Difficulty DifficultyOf(JsonElement section) =>
        section.TryGetProperty("difficulty", out JsonElement d) && DifficultyNames.TryParse(d.GetString(), out Difficulty difficulty)
            ? difficulty
            : Difficulty.Normal;

    /// <summary>File name of the golden CSV of the run with <paramref name="residents"/> residents of <paramref name="variant"/> (<c>build</c>, <c>craft</c>, <c>chains</c>; null for the plain run).</summary>
    public static string CsvName(int residents, string? variant = null) =>
        string.Create(CultureInfo.InvariantCulture, $"bot_{(variant is null ? string.Empty : variant + "_")}{residents}.csv");
}

/// <summary>
/// The workshop variant of the scenario (section <c>craft</c>, M3b): after the setup the bot is given
/// <paramref name="Give"/>, builds one of each of <paramref name="Workshops"/> and a second storage (room for the products;
/// it took only their category until step 2 wave 2.3г), assigns
/// <paramref name="WorkersPerWorkshop"/> residents to each workshop with <see cref="AssignResidentCommand"/> (the first residents
/// in entity order; they become craftsmen, who craft only), and sets the stock limit of each workshop's product to
/// <paramref name="Hold"/> (step 2 wave 2.3в: the one production knob).
/// </summary>
/// <param name="Workshops">Workshop building ids.</param>
/// <param name="Hold">The hold of the workshops' products; -1 for no limit, null for the data's.</param>
/// <param name="WorkersPerWorkshop">Residents pinned to each workshop.</param>
/// <param name="Give">Materials for the workshops and the storage, given after the setup.</param>
/// <param name="Residents">Settlement sizes of this variant, one run each.</param>
internal sealed record BotCraftDemand(IReadOnlyList<string> Workshops, int? Hold, int WorkersPerWorkshop,
    IReadOnlyList<(string Item, int Count)> Give, IReadOnlyList<int> Residents);

/// <summary>
/// The chains variant of the scenario (section <c>chains</c>, M3b): on the map of <paramref name="Seed"/> (an ore vein
/// next to the start; the smelter burns wood since coal left on 24.10.2026) the bot, after the usual setup, is given
/// <paramref name="Give"/>, builds <paramref name="Farms"/>, one <paramref name="Mine"/> on the vein nearest to the
/// center, one of each of <paramref name="Workshops"/> and one storage per entry of <paramref name="Storages"/> away from the
/// center (step 2 wave 2.3г: every storage takes every item, in units), hands <paramref name="Stock"/> (if any) in at the first of those
/// storages (what the map lacks near the start; nothing since coal left), gives
/// the residents of the <paramref name="Roles"/> in order to the workplaces of their trade, and sets the stock limit of each
/// workshop's product to <paramref name="Hold"/> (but the food limit: the bakery bakes up to the data's food days).
/// </summary>
/// <param name="Seed">World seed of this variant.</param>
/// <param name="Farms">Farm buildings (the wheat field).</param>
/// <param name="Mine">The mine building, placed on the vein nearest to the center.</param>
/// <param name="Workshops">Workshop building ids.</param>
/// <param name="Hold">The hold of the workshops' products; -1 for no limit, null for the data's.</param>
/// <param name="Storages">One storage per entry (the entries named the item category each took before step 2 wave 2.3г).</param>
/// <param name="Roles">Trades of the residents, in resident order; the counts add up to the residents.</param>
/// <param name="Give">Materials for the buildings, given after the setup.</param>
/// <param name="Stock">Items handed in at the first chain storage after the buildings are done.</param>
/// <param name="Residents">Settlement sizes of this variant, one run each.</param>
/// <param name="Outpost">
/// P-58: the outpost building placed next to the vein first (its cost given just before) when the vein's centre lies outside
/// the center's territory, so the mine stands on the outpost's land; null: never. The seed's vein is inside, so the golden
/// run places none.
/// </param>
internal sealed record BotChainsDemand(ulong Seed, IReadOnlyList<string> Farms, string Mine, IReadOnlyList<string> Workshops, int? Hold,
    IReadOnlyList<string> Storages, IReadOnlyList<BotRole> Roles, IReadOnlyList<(string Item, int Count)> Give,
    IReadOnlyList<(string Item, int Count)> Stock, IReadOnlyList<int> Residents, string? Outpost = null);

/// <summary>
/// The raid variant of the scenario (section <c>raid</c>, M4 slice C3): the plain run on the map of <paramref name="Seed"/>
/// (<paramref name="MapSize"/>², with an orc camp) on <paramref name="Difficulty"/>, with <paramref name="Guards"/> of the
/// residents made guards; orcs raid on their own (raid-decision.md "Как проверить").
/// </summary>
/// <param name="Seed">World seed of this variant.</param>
/// <param name="MapSize">Side of the map.</param>
/// <param name="Difficulty">Difficulty of the run.</param>
/// <param name="Guards">Swordsmen the bot recruits by choice into the barracks after the setup (and again for the fallen).</param>
/// <param name="Residents">Settlement sizes of this variant, one run each.</param>
/// <param name="Barracks">
/// 24.10.2026 (P-64, S8): the barracks built next to the center after the setup (its cost given). 25.10.2026 (recruiting by
/// choice): the bot recruits <paramref name="Guards"/> swordsmen (a sword each) and <paramref name="Archers"/> archers (a bow
/// each) out of the free residents (<see cref="JobBoard.RecruitCandidates"/>, the first ones), and once an hour replaces the
/// fallen while the weapons last. Null: the old way, the first residents made guards by hand (refused since 24.10.2026).
/// </param>
/// <param name="Swords">Swords given and handed in at the storage for the recruits (and the replacements of the fallen).</param>
/// <param name="ExtraResidents">Residents spawned on top of the settlement size before the recruiting (the guards' share of the work).</param>
/// <param name="ExtraFields">Fields placed on top of the scenario's (their cost given): food for the guards, who do not work.</param>
/// <param name="Archers">Archers the bot recruits by choice into the barracks (25.10.2026; the barracks holds both).</param>
/// <param name="Bows">Bows given and handed in at the storage for the archers (and the replacements of the fallen).</param>
internal sealed record BotRaidDemand(ulong Seed, int MapSize, Difficulty Difficulty, int Guards, IReadOnlyList<int> Residents, string? Barracks = null,
    int Swords = 0, int ExtraResidents = 0, int ExtraFields = 0, int Archers = 0, int Bows = 0);

/// <summary>One raid of a bot run.</summary>
/// <param name="Warned">Tick of the warning.</param>
/// <param name="Arrived">Tick it entered the map; -1 if it never did.</param>
/// <param name="Fighters">Fighters announced.</param>
/// <param name="Points">Raid points of the party.</param>
/// <param name="Ended">Tick it ended (retreated or beaten); -1 while it lasts.</param>
/// <param name="Stacks">Stacks carried off.</param>
/// <param name="Beaten">True when no fighter got away.</param>
/// <param name="SoldiersAtEnd">The player's soldiers (guards and archers) alive when it ended; -1 while it lasts.</param>
/// <param name="Looted">Times a raider took loot (a stack or gold), whether it got away with it or the loot came back (wave 2).</param>
internal sealed record BotRaid(long Warned, long Arrived, int Fighters, int Points, long Ended, int Stacks, bool Beaten, int SoldiersAtEnd = -1, int Looted = 0,
    string Tier = "", int SoldiersAtWarning = -1, string Why = "");

/// <summary>
/// Residents the bot pins to the chain's workplaces of a trade (step 2 wave 2.3в: no order sets a profession or a priority; a
/// pin gives the workplace's trade and its default priorities).
/// </summary>
/// <param name="Profession">Profession id: the trade of the workplaces they are pinned to.</param>
/// <param name="Count">How many residents, as far as those workplaces have slots.</param>
internal sealed record BotRole(string Profession, int Count);

/// <summary>
/// The building demand of the scenario (section <c>build</c>): M3a has no consumers of wood and stone yet, so without it
/// the stocks fill up in a few days and the residents stand idle. Every <paramref name="EveryTicks"/> ticks the bot gives
/// orders from the state alone (deterministic): every finished building of its own below <paramref name="UpgradeTo"/> is
/// upgraded, one new <paramref name="Building"/> is placed near the center while fewer than <paramref name="Keep"/> of its
/// own would stand, and every finished one at <paramref name="UpgradeTo"/> is demolished (spending first, so the refund
/// finds room in the storages). A demolition refunds only part of the cost, so every building passing through costs wood
/// and stone; orders spread over the day let the residents refill the stock in between. An order that cannot be paid or
/// placed is simply refused.
/// </summary>
/// <param name="Building">Building the bot places, upgrades and demolishes.</param>
/// <param name="EveryTicks">Ticks between two rounds of orders.</param>
/// <param name="UpgradeTo">Level a building is upgraded to before it is demolished.</param>
/// <param name="Keep">Buildings of the bot standing at once at most.</param>
/// <param name="Residents">Settlement sizes of this variant, one run each.</param>
internal sealed record BotBuildDemand(string Building, int EveryTicks, int UpgradeTo, int Keep, IReadOnlyList<int> Residents);

/// <summary>The metrics of one game day of a bot run (one CSV row): the state at the first tick of the next day, after the meal.</summary>
internal sealed record BotDay(
    long Day,
    int Population,
    int Arrivals,
    int Departures,
    int Wood,
    int Stone,
    int Berries,
    int Vegetables,
    int Gold,
    long Food,
    long FoodNet,
    int IdlePermille,
    int ZeroFoodDays,
    int Busy,
    int FreeFieldSlots,
    long GatheredWood,
    long GatheredStone,
    long GatheredBerries,
    long Harvested,
    long Eaten,
    long Lost,
    long SpentWood,
    long SpentStone,
    int Trails,
    int Roads,
    int Stumps,
    int Saplings,
    int GrownTrees,
    int GrownSaplings,
    long MadeLumber,
    long MadeStoneBlocks,
    long HarvestedWheat,
    long MinedOre,
    long MadeFlour,
    long MadeBread,
    long MadeIngot,
    long MadeSword,
    int TerritoryTrees)
{
    // saplings counts both stages (sprout and young tree); grown_trees counts the trees standing on tiles without a
    // generated tree (flora); a sapling on a map tree's tile grows back into the map's tree and leaves the flora, so
    // grown_saplings counts the saplings that became trees that day (P-70: stumps no longer grow back, they disappear);
    // territory_trees counts every living tree inside the territory (the forest the residents fell and replant).
    public const string Header =
        "day,population,arrivals,departures,wood,stone,berries,vegetables,gold,food,food_net,idle_permille,zero_food_days,busy,free_field_slots,"
        + "gathered_wood,gathered_stone,gathered_berries,harvested,eaten,lost,spent_wood,spent_stone,trails,roads,stumps,saplings,"
        + "grown_trees,grown_saplings,made_lumber,made_stone_block,harvested_wheat,mined_ore,"
        + "made_flour,made_bread,made_ingot,made_sword,territory_trees";

    public string ToCsv() => string.Join(',', new object[]
    {
        Day, Population, Arrivals, Departures, Wood, Stone, Berries, Vegetables, Gold, Food, FoodNet, IdlePermille, ZeroFoodDays, Busy,
        FreeFieldSlots, GatheredWood, GatheredStone, GatheredBerries, Harvested, Eaten, Lost, SpentWood, SpentStone, Trails, Roads,
        Stumps, Saplings, GrownTrees, GrownSaplings, MadeLumber, MadeStoneBlocks, HarvestedWheat, MinedOre,
        MadeFlour, MadeBread, MadeIngot, MadeSword, TerritoryTrees,
    }.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
}

/// <summary>The outcome of a bot run: one row per day, the CSV text and the settlement's era at the end (not a CSV column).</summary>
internal sealed record BotRun(IReadOnlyList<BotDay> Days, string Csv, long SetupTicks, double Seconds, EraDef? Era = null, IReadOnlyList<BotRaid>? Raids = null);

/// <summary>
/// The bot simulation of docs/research/economy-six-chains.md: a new game, a settlement set up by orders at the start
/// (materials and food given, campfire, houses, storage, fields, the leftovers handed in at the storage, residents
/// spawned), then no order at all for the given days, or only the building orders of <see cref="BotBuildDemand"/>.
/// Every day the metrics go into a CSV row and the invariants are checked: no negative or overfull stock, every item
/// accounted for (held = gathered + harvested + taxed + given + refunded + produced − eaten − spent − lost − consumed,
/// <see cref="EconomyLedger"/>), the population never 0.
/// </summary>
internal static class BotSimulation
{
    // Step 3a, wave 3а.3 (A1-09): a scenario that sets its center up by the population (SetupCenter) plays without the prosperity of the
    // town hall II and III, as it plays without the chief's fame — the settlement is put down grown, not grown up to it.
    private static readonly Lazy<ContentCatalog> _noProsperityGate = new(() => SimTestData.WithFile("buildings/buildings.json", json =>
    {
        System.Text.Json.Nodes.JsonObject root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        foreach (System.Text.Json.Nodes.JsonNode? building in root["items"]!.AsArray())
        {
            foreach (System.Text.Json.Nodes.JsonNode? level in building!["levels"]!.AsArray())
            {
                System.Text.Json.Nodes.JsonArray requirements = level!["requirements"]!.AsArray();
                foreach (System.Text.Json.Nodes.JsonNode? gate in requirements.Where(r => r!["kind"]!.GetValue<string>() == Construction.ProsperityRequirement).ToArray())
                {
                    requirements.Remove(gate);
                }
            }
        }

        return root.ToJsonString();
    }));

    /// <summary>
    /// Plays the scenario with <paramref name="residents"/> residents for <paramref name="days"/> days, with the building
    /// orders of <paramref name="build"/>, the workshops of <paramref name="craft"/> or the chains of <paramref name="chains"/> when given.
    /// </summary>
    public static BotRun Run(BotScenario scenario, int residents, int days, BotBuildDemand? build = null, BotCraftDemand? craft = null,
        BotChainsDemand? chains = null, BotRaidDemand? raid = null)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var options = new NewGameOptions(raid?.Seed ?? chains?.Seed ?? scenario.Seed, raid?.MapSize ?? scenario.MapSize, raid?.Difficulty ?? scenario.Difficulty);
        Simulation sim = Simulation.CreateNewGame(scenario.Center is null ? SimTestData.Real : _noProsperityGate.Value, options);
        Setup(sim, scenario, residents);
        IReadOnlyList<EntityId> workshops = craft is not null ? SetupWorkshops(sim, craft) : chains is not null ? SetupChains(sim, chains) : [];
        EntityId barracks = raid is not null ? SetupGuards(sim, raid) : EntityId.None;

        var raids = new List<BotRaid>();
        var retreats = new List<string>();
        using IDisposable? retreatWatch = raid is null ? null : sim.Log.Subscribe(e =>
        {
            if (e.Category == Core.Raids.RaidDecision.LogCategory && e.Find("why") is { } why)
            {
                retreats.Add(why.ValueText);
            }
        });
        long setupTicks = sim.Tick;
        GameWorld world = sim.World!;
        int ticksPerDay = sim.Calendar.TicksPerDay;
        var rows = new List<BotDay>();
        var ledger = new long[_ledgerColumns.Length];
        long food = FoodSupply.Stored(sim);
        int zeroFoodDays = 0;
        int arrivals = 0;
        int departures = 0;
        long residentTicks = 0;
        long idleTicks = 0;
        var saplings = new List<int>();
        int grownSaplings = 0;
        var built = new List<EntityId>();
        Assert.True(sim.Tick < ticksPerDay, $"The setup took {sim.Tick} ticks, more than the first day.");
        while (sim.Tick < (long)days * ticksPerDay)
        {
            // Flora grows only in the first tick of a day (TileSystem), before any resident or the hero works: the saplings
            // standing before that tick that are trees after it grew up.
            bool dayStarts = (sim.Tick + 1) % ticksPerDay == 0;
            if (dayStarts)
            {
                saplings.Clear();
                world.Tiles.CollectFlora(FloraState.Sapling, saplings);
                world.Tiles.CollectFlora(FloraState.Young, saplings);
            }

            sim.Step();
            if (dayStarts)
            {
                grownSaplings += saplings.Count(t => world.Tiles.GetEffectiveResource(t % world.Size, t / world.Size) == Core.WorldGen.ResourceKind.Tree);
            }

            TrackRaids(sim, sim.Tick, raids, retreats);
            if (raid is not null && barracks != EntityId.None && sim.Tick % (ticksPerDay / 24) == 0)
            {
                Recruit(sim, barracks, raid); // the fallen are replaced once an hour while the weapons last
            }

            foreach (ResidentEvent e in world.ResidentEvents)
            {
                if (e.Tick == sim.Tick)
                {
                    arrivals += e.Kind == ResidentEventKind.Arrived ? 1 : 0;
                    departures += e.Kind == ResidentEventKind.LeftHungry ? 1 : 0;
                }
            }

            ReadOnlySpan<EntityId> owners = world.Residents.Entities;
            for (int i = 0; i < owners.Length; i++)
            {
                if (world.Residents.Values[i].State is not (ResidentState.Arriving or ResidentState.Leaving))
                {
                    residentTicks++;
                    idleTicks += world.Jobs.Get(owners[i]).Kind == JobKind.None ? 1 : 0;
                }
            }

            if (build is not null)
            {
                OrderBuildings(sim, build, built);
            }

            if (sim.Now.TickOfDay != 0)
            {
                continue;
            }

            CheckInvariants(sim);
            long stored = FoodSupply.Stored(sim);
            zeroFoodDays += world.DaysWithoutFood > 0 ? 1 : 0;
            long[] now = LedgerTotals(sim);
            rows.Add(new BotDay(
                sim.Now.Day,
                world.Residents.Count,
                arrivals,
                departures,
                Stored(sim, "wood"),
                Stored(sim, "stone"),
                Stored(sim, "berries"),
                Stored(sim, "vegetable"),
                Stored(sim, FoodSupply.TaxItem),
                stored,
                stored - food,
                residentTicks == 0 ? 0 : (int)(idleTicks * 1000 / residentTicks),
                zeroFoodDays,
                world.Jobs.Values.ToArray().Count(j => j.Kind != JobKind.None),
                FreeFieldSlots(sim),
                now[0] - ledger[0],
                now[1] - ledger[1],
                now[2] - ledger[2],
                now[3] - ledger[3],
                now[4] - ledger[4],
                now[5] - ledger[5],
                now[6] - ledger[6],
                now[7] - ledger[7],
                world.Tiles.TrailTiles,
                world.Tiles.RoadTiles,
                CountFlora(world, FloraState.Stump),
                CountFlora(world, FloraState.Sapling) + CountFlora(world, FloraState.Young),
                CountFlora(world, FloraState.Tree),
                grownSaplings,
                now[8] - ledger[8],
                now[9] - ledger[9],
                now[10] - ledger[10],
                now[11] - ledger[11],
                now[12] - ledger[12],
                now[13] - ledger[13],
                now[14] - ledger[14],
                now[15] - ledger[15],
                TerritoryTrees(sim)));
            (ledger, food, arrivals, departures, residentTicks, idleTicks, grownSaplings) = (now, stored, 0, 0, 0, 0, 0);
            Assert.True(world.Residents.Count > 0, $"Day {sim.Now.Day}: the settlement is empty.");
        }

        var csv = new StringBuilder();
        csv.Append(BotDay.Header).Append('\n');
        foreach (BotDay row in rows)
        {
            csv.Append(row.ToCsv()).Append('\n');
        }

        return new BotRun(rows, csv.ToString(), setupTicks, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds, Construction.CurrentEra(sim),
            raids);
    }

    // The raid variant's garrison (24.10.2026, S8; recruiting by choice 25.10.2026): extra residents and fields (their cost
    // given), then the barracks next to the center (its cost given), swords and bows handed in at the storage, and the bot
    // recruits `guards` swordsmen and `archers` archers. Without a barracks: the first residents are made guards by hand, as
    // before (refused since 24.10.2026). Returns the barracks (None without one).
    // Gold and boards the raid scenarios start with (wave 3): 100 days of wages for a garrison of six, and arrows.
    private const int RaidWagesGold = 1500;
    private const int RaidArrowBoards = 40;

    private static EntityId SetupGuards(Simulation sim, BotRaidDemand raid)
    {
        GameWorld world = sim.World!;
        if (raid.Barracks is not { } barracksId)
        {
            // Nobody becomes a guard by hand (24.10.2026): without a barracks the settlement meets the raid as it is.
            sim.Step();
            return EntityId.None;
        }

        for (int i = 0; i < raid.ExtraResidents; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        BuildingDef field = sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "field"));
        var fields = new List<EntityId>();
        for (int i = 0; i < raid.ExtraFields; i++)
        {
            GiveLevel(sim, field, 1);
            Place(sim, "field", (center.X, center.Y));
            fields.Add(world.BuildingEvents[^1].Building);
        }

        GiveLevel(sim, sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, barracksId)), 1);
        Place(sim, barracksId, (center.X, center.Y), WorkshopDistance);
        EntityId barracks = world.BuildingEvents[^1].Building;
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active), limit: 3000);

        // Wave 3: a farmer more for each extra field — the soldiers eat twice (К8) and the winter grows nothing (К15). Step 2 wave
        // 2.3в: no want to raise any more; the bot pins a free laborer to each extra field with its "+".
        foreach (EntityId extra in fields)
        {
            sim.Enqueue(new AssignWorkerCommand(extra, 1));
        }

        // Wave 3: the soldiers' wages for the run (К8: a soldier costs economy.json army.wagePerCenterLevel per center level a day;
        // unpaid, the army is in debt and its squads start a fight with lower morale, step 2 wave 2.4a) — the savings a player's trade
        // would bring — and the archers' arrows, boards in the storage (К10).
        sim.Enqueue(new GiveItemCommand("gold", RaidWagesGold));
        sim.Enqueue(new GiveItemCommand("lumber", RaidArrowBoards));
        if (raid.Swords > 0)
        {
            sim.Enqueue(new GiveItemCommand(sim.Content.Combat.SoldierRules.WeaponFor("guard")!, raid.Swords));
        }

        if (raid.Bows > 0)
        {
            sim.Enqueue(new GiveItemCommand(sim.Content.Combat.SoldierRules.WeaponFor("archer")!, raid.Bows));
        }

        EntityId storage = M3aScenario.Find(sim, "storage");
        sim.Enqueue(M3aScenario.WalkNextTo(sim, storage));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving, limit: 2000);
        sim.Enqueue(new DepositHeroItemsCommand(storage));
        sim.Step();

        Recruit(sim, barracks, raid);
        sim.Step();
        Assert.Equal(Math.Min(raid.Guards, raid.Swords) + Math.Min(raid.Archers, raid.Bows), WorkCrews.Of(world, barracks).Count);
        return barracks;
    }

    // The bot as the player at the barracks' "+" (25.10.2026): while the barracks holds fewer swordsmen than `guards` (archers
    // than `archers`) and there is a sword (a bow), the first free resident of the picker is recruited for that role; the
    // commands run in the next tick.
    private static void Recruit(Simulation sim, EntityId barracks, BotRaidDemand raid)
    {
        GameWorld world = sim.World!;
        if (!world.Buildings.Has(barracks))
        {
            return;
        }

        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, barracks);
        int guards = crew.Count(s => sim.Content.Get(world.Residents.Get(s).Profession).Id == "guard");
        var wanted = new List<string>();
        wanted.AddRange(Enumerable.Repeat("guard", Math.Max(0, raid.Guards - guards)));
        wanted.AddRange(Enumerable.Repeat("archer", Math.Max(0, raid.Archers - (crew.Count - guards))));
        int weaponsLeft(string role) => Jobs.JobTestWorld.StoredEverywhere(sim, sim.Content.Combat.SoldierRules.WeaponFor(role)!);
        var used = new Dictionary<string, int>();
        IReadOnlyList<RecruitCandidate> candidates = JobBoard.RecruitCandidates(sim, barracks);
        int next = 0;
        foreach (string role in wanted)
        {
            used[role] = used.GetValueOrDefault(role) + 1;
            while (next < candidates.Count && candidates[next].IsSoldier)
            {
                next++; // the bot never has free soldiers; skip them all the same
            }

            if (next >= candidates.Count || used[role] > weaponsLeft(role))
            {
                continue;
            }

            sim.Enqueue(new RecruitSoldierCommand(barracks, candidates[next++].Resident, role));
        }
    }

    // The raid events of this tick: a warning opens a raid, the arrival, the retreat or the defeat fill it in (with the
    // soldiers alive at its end).
    private static void TrackRaids(Simulation sim, long tick, List<BotRaid> raids, List<string> retreats)
    {
        GameWorld world = sim.World!;
        foreach (Core.Factions.FactionEvent e in world.FactionEvents)
        {
            if (e.Tick != tick)
            {
                continue;
            }

            switch (e.Kind)
            {
                case Core.Factions.FactionEventKind.RaidWarning or Core.Factions.FactionEventKind.RetaliationWarning:
                    int points = world.Factions.Parties.FirstOrDefault(p => p.Id == e.Shift)?.Points ?? 0;
                    // Step 3b (A2-26): the step of the ladder and the soldiers who meet it.
                    raids.Add(new BotRaid(e.Tick, -1, e.Total, points, -1, 0, false, Tier: e.Tier, SoldiersAtWarning: Soldiers(sim)));
                    break;
                case Core.Factions.FactionEventKind.RaidArrived when raids.Count > 0:
                    raids[^1] = raids[^1] with { Arrived = e.Tick };
                    break;
                case Core.Factions.FactionEventKind.RaidRetreated or Core.Factions.FactionEventKind.RaidDefeated when raids.Count > 0:
                    raids[^1] = raids[^1] with
                    {
                        Ended = e.Tick, Stacks = e.Total, Beaten = e.Kind == Core.Factions.FactionEventKind.RaidDefeated, SoldiersAtEnd = Soldiers(sim),
                    };
                    break;
            }
        }

        // Why the raid turned back (its retreat line in the raid log).
        if (raids.Count > 0 && raids[^1].Why.Length == 0 && retreats.Count > 0)
        {
            raids[^1] = raids[^1] with { Why = retreats[^1] };
        }

        retreats.Clear();

        foreach (Core.Combat.CombatEvent e in world.CombatEvents)
        {
            if (e.Tick == tick && e.Kind == Core.Combat.CombatEventKind.LootTaken && raids.Count > 0)
            {
                raids[^1] = raids[^1] with { Looted = raids[^1].Looted + 1 };
            }
        }
    }

    // The paid soldiers among the residents.
    private static int Soldiers(Simulation sim) =>
        sim.World!.Residents.Values.ToArray().Count(r => WorkPriorities.IsSoldier(sim.Content.Get<Core.Content.ProfessionDef>(r.Profession)));

    /// <summary>
    /// Every item held anywhere: storages and the hero's backpack and equipment, workshop buffers, residents' loads; by
    /// item id value.
    /// </summary>
    public static long[] Census(Simulation sim)
    {
        GameWorld world = sim.World!;
        var held = new long[sim.Content.Count + 1];
        foreach (Inventory inventory in world.Inventories.Values.ToArray().Concat(world.Workshops.Values.ToArray().Select(w => w.Buffer)))
        {
            // Wave 5a: the equipment holds the hero's gear, which is no good of the ledger (it is never stored, sold or spent).
            foreach (ItemSlot slot in inventory.Backpack)
            {
                held[slot.Item.Value] += slot.IsEmpty ? 0 : slot.Count;
            }
        }

        foreach (ResidentJob job in world.Jobs.Values)
        {
            held[job.CarryItem.Value] += job.CarryCount;
        }

        // Wave 1b: the gold of the treasury (step 2 wave 2.3г: no yards any more).
        if (sim.Content.TryGetId(Core.Economy.FoodSupply.TaxItem, out DefId gold))
        {
            held[gold.Value] += world.Treasury;
        }

        // Wave 5b-2: the food the player's campaign carries (07_critic_siege С28: a field of its party record, still the settlement's).
        foreach (Core.Factions.PartyRecord party in world.Factions.Parties.Where(p => p.Kind == Core.Factions.PartyKind.Player))
        {
            foreach (Core.Trade.CaravanGoods supply in party.SupplyList)
            {
                held[supply.Item.Value] += supply.Count;
            }
        }

        return held;
    }

    /// <summary>
    /// The daily checks: no slot negative or above its stack (a raider's pack: above its load), no inventory with more stacks
    /// than it has, every building's stock within its capacity in units with one pile per item (step 2 wave 2.3г), no load
    /// above the carry capacity, and every item accounted for by the ledger.
    /// </summary>
    public static void CheckInvariants(Simulation sim)
    {
        GameWorld world = sim.World!;
        ReadOnlySpan<EntityId> owners = world.Inventories.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            Inventory inventory = world.Inventories.Values[i];
            bool building = world.Buildings.Has(owners[i]);
            bool raider = world.PartyMembers.Has(owners[i]);
            foreach (ItemSlot slot in inventory.Backpack)
            {
                int bound = slot.IsEmpty || building ? int.MaxValue
                    : raider ? Math.Max(sim.Content.Get<ItemDef>(slot.Item).StackSize, sim.Content.Raids.LootPerFighter)
                    : sim.Content.Get<ItemDef>(slot.Item).StackSize;
                Assert.True(slot.IsEmpty || (slot.Count > 0 && slot.Count <= bound), $"Day {sim.Now.Day}: slot {slot} of {owners[i]} is negative or above its bound.");
            }

            // Wave 5a: an equipment slot holds one piece of gear.
            foreach (ItemSlot slot in inventory.Equipment)
            {
                Assert.True(slot.IsEmpty || (slot.Count == 1 && sim.Content.Get(slot.Item) is GearDef), $"Day {sim.Now.Day}: equipment slot {slot} is not one piece of gear.");
            }

            Assert.InRange(inventory.UsedStacks, 0, inventory.Backpack.Count);
        }

        // No stock grows without a bound: a building holds at most its capacity in units, one pile per item, no gold.
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            Assert.Null(Storages.CheckStock(sim, world, buildings[i], world.Buildings.Values[i]));
        }

        foreach (ResidentJob job in world.Jobs.Values)
        {
            Assert.InRange(job.CarryCount, 0, sim.Content.Economy.CarryCapacity);
        }

        // 27.10.2026: fields are worked by farmers only; wave 1b: and by laborers as hands work (helping while food is short;
        // a helper finishes its cycle, so the food may just have reached its limit).
        ReadOnlySpan<EntityId> workers = world.Jobs.Entities;
        for (int i = 0; i < workers.Length; i++)
        {
            if (world.Jobs.Values[i].Kind == JobKind.Farm)
            {
                Resident worker = world.Residents.Get(workers[i]);
                ProfessionDef profession = sim.Content.Get<ProfessionDef>(worker.Profession);
                Assert.True(WorkPriorities.IsFarmer(profession) || Core.Residents.Wants.IsLaborer(sim.Content, worker.Profession),
                    $"Day {sim.Now.Day}: {workers[i]}, a {profession.Id}, works a field.");
            }
        }

        long[] held = Census(sim);
        for (int value = 1; value < held.Length; value++)
        {
            var item = new DefId(value);
            long expected = world.Ledger.Inflow(item) - world.Ledger.Outflow(item);
            Assert.True(held[value] == expected,
                $"Day {sim.Now.Day}: {sim.Content.Get(item).Id} held {held[value]}, but the ledger says {expected} (in {world.Ledger.Inflow(item)}, out {world.Ledger.Outflow(item)}).");
        }
    }

    private static readonly (LedgerFlow Flow, string Item)[] _ledgerColumns =
    [
        (LedgerFlow.Gathered, "wood"), (LedgerFlow.Gathered, "stone"), (LedgerFlow.Gathered, "berries"), (LedgerFlow.Harvested, "vegetable"),
        (LedgerFlow.Eaten, string.Empty), (LedgerFlow.Lost, string.Empty), (LedgerFlow.Spent, "wood"), (LedgerFlow.Spent, "stone"),
        (LedgerFlow.Produced, "lumber"), (LedgerFlow.Produced, "stone_block"), (LedgerFlow.Harvested, "wheat"),
        (LedgerFlow.Gathered, "ore"), (LedgerFlow.Produced, "flour"), (LedgerFlow.Produced, "bread"),
        (LedgerFlow.Produced, "ingot"), (LedgerFlow.Produced, "sword"),
    ];

    // Cumulative ledger values of the CSV columns (an empty item sums the flow over every item).
    private static long[] LedgerTotals(Simulation sim)
    {
        EconomyLedger ledger = sim.World!.Ledger;
        var totals = new long[_ledgerColumns.Length];
        for (int c = 0; c < _ledgerColumns.Length; c++)
        {
            (LedgerFlow flow, string item) = _ledgerColumns[c];
            totals[c] = item.Length == 0
                ? Enumerable.Range(1, sim.Content.Count).Sum(v => ledger.Get(flow, new DefId(v)))
                : ledger.Get(flow, Jobs.JobTestWorld.Item(sim, item));
        }

        return totals;
    }

    private static int Stored(Simulation sim, string item) => Jobs.JobTestWorld.StoredEverywhere(sim, item) - HeroCount(sim, item);

    private static int HeroCount(Simulation sim, string item) =>
        sim.World!.Inventories.TryGet(sim.World.HeroEntity, out Inventory backpack) ? backpack.Count(Jobs.JobTestWorld.Item(sim, item)) : 0;

    private static int FreeFieldSlots(Simulation sim)
    {
        GameWorld world = sim.World!;
        int free = 0;
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building building = world.Buildings.Values[i];
            if (building.State == BuildingState.Active && Construction.LevelOf(sim.Content, building).Work is { } work)
            {
                free += work.Slots - world.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, buildings[i]));
            }
        }

        return free;
    }

    /// <summary>Living trees (map trees with stock left and grown ones) inside the settlement's territory; 0 without one.</summary>
    public static int TerritoryTrees(Simulation sim)
    {
        if (Construction.GetTerritory(sim) is not { } territory)
        {
            return 0;
        }

        GameWorld world = sim.World!;
        int count = 0;
        for (int y = Math.Max(0, territory.CenterY - territory.Radius); y <= Math.Min(world.Size - 1, territory.CenterY + territory.Radius); y++)
        {
            for (int x = Math.Max(0, territory.CenterX - territory.Radius); x <= Math.Min(world.Size - 1, territory.CenterX + territory.Radius); x++)
            {
                count += territory.Contains(x, y) && world.Tiles.GetEffectiveResource(x, y) == Core.WorldGen.ResourceKind.Tree ? 1 : 0;
            }
        }

        return count;
    }

    private static int CountFlora(GameWorld world, FloraState state)
    {
        int count = 0;
        foreach (FloraChunkState chunk in world.Tiles.CaptureState().Flora)
        {
            count += chunk.States.Count(s => s == state);
        }

        return count;
    }

    // The bot's building orders after a tick (see BotBuildDemand); `built` holds its own buildings, oldest first. The
    // orders execute in the next tick, in the order given.
    private static void OrderBuildings(Simulation sim, BotBuildDemand build, List<EntityId> built)
    {
        GameWorld world = sim.World!;
        for (int i = world.BuildingEvents.Count - 1; i >= 0 && world.BuildingEvents[i].Tick == sim.Tick; i--)
        {
            BuildingEvent e = world.BuildingEvents[i];
            if (e.Command == PlaceBuildingCommand.KindName && e.Result == BuildResult.Ok)
            {
                built.Add(e.Building);
            }
        }

        built.RemoveAll(b => !world.Buildings.Has(b));
        if (sim.Tick % build.EveryTicks != 0)
        {
            return;
        }

        List<EntityId> demolish = [];
        foreach (EntityId b in built.Where(b => world.Buildings.Get(b).State == BuildingState.Active))
        {
            if (world.Buildings.Get(b).Level < build.UpgradeTo)
            {
                sim.Enqueue(new UpgradeBuildingCommand(b));
            }
            else
            {
                demolish.Add(b);
            }
        }

        if (built.Count - demolish.Count < build.Keep && TryFindSpot(sim, build.Building, Construction.FindCenter(sim)) is { } spot)
        {
            sim.Enqueue(new PlaceBuildingCommand(build.Building, spot.X, spot.Y));
        }

        foreach (EntityId b in demolish)
        {
            sim.Enqueue(new DemolishBuildingCommand(b));
        }
    }

    private static (int X, int Y)? TryFindSpot(Simulation sim, string id, EntityId center)
    {
        Building building = sim.World!.Buildings.Get(center);
        try
        {
            return FindSpot(sim, id, minDistance: 2, near: (building.X, building.Y));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // The workshop variant's start: the materials are given, one of each workshop and the products' storage are built at
    // least WorkshopDistance tiles from the center (all finished before the first order), the workshops their assigned workers (who do nothing else), and each workshop its first order. Placed right next to the
    // cluster of the setup, the two buildings closed the last gaps around the campfire and walled the residents in.
    private static List<EntityId> SetupWorkshops(Simulation sim, BotCraftDemand craft)
    {
        GameWorld world = sim.World!;
        foreach ((string item, int count) in craft.Give)
        {
            sim.Enqueue(new GiveItemCommand(item, count));
        }

        sim.Step();
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        var workshops = new List<EntityId>();
        foreach (string id in craft.Workshops)
        {
            Place(sim, id, (center.X, center.Y), WorkshopDistance);
            workshops.Add(world.BuildingEvents[^1].Building);
        }

        Place(sim, "storage", (center.X, center.Y), WorkshopDistance);
        EntityId products = world.BuildingEvents[^1].Building;
        Heroes.HeroTestWorld.StepUntil(sim, () => workshops.All(w => world.Workshops.Has(w)) && world.Buildings.Get(products).State == BuildingState.Active,
            limit: 2000);
        // Wave 1b: "+" takes laborers only, and every resident here has a trade; the player picks the workers (the first free
        // residents in entity order), who become craftsmen.
        EntityId[] free = [.. world.Residents.Entities.ToArray()];
        int next = 0;
        foreach (EntityId workshop in workshops)
        {
            for (int i = 0; i < craft.WorkersPerWorkshop; i++)
            {
                sim.Enqueue(new AssignResidentCommand(workshop, free[next++]));
            }
        }

        sim.Step();
        foreach (EntityId workshop in workshops)
        {
            Assert.Equal(craft.WorkersPerWorkshop, WorkCrews.Of(world, workshop).Count);
        }

        HoldProducts(sim, workshops, craft.Hold);
        return workshops;
    }

    // The chains variant's start (see BotChainsDemand): materials, farms, the mine on the vein nearest to the center,
    // workshops and the chain storages at least WorkshopDistance tiles from the center, all finished before the first
    // order; the stock goes into the first of the storages, the residents their roles.
    private static List<EntityId> SetupChains(Simulation sim, BotChainsDemand chains)
    {
        GameWorld world = sim.World!;
        foreach ((string item, int count) in chains.Give)
        {
            sim.Enqueue(new GiveItemCommand(item, count));
        }

        sim.Step();
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        Assert.NotEmpty(world.Map.Veins); // the variant's seed is chosen for its vein
        Core.WorldGen.Vein vein = world.Map.Veins.MinBy(v => Math.Max(Math.Abs(v.X - center.X), Math.Abs(v.Y - center.Y)));
        if (chains.Outpost is { } outpost && !Construction.IsInTerritory(sim, vein.X, vein.Y, 1, 1))
        {
            PlaceOutpost(sim, outpost, (vein.X, vein.Y));
        }

        Place(sim, chains.Mine, (vein.X, vein.Y), minDistance: 0);
        var workplaces = new List<EntityId> { world.BuildingEvents[^1].Building };

        foreach (string id in chains.Farms)
        {
            Place(sim, id, (center.X, center.Y), WorkshopDistance);
            workplaces.Add(world.BuildingEvents[^1].Building);
        }

        var workshops = new List<EntityId>();
        foreach (string id in chains.Workshops)
        {
            Place(sim, id, (center.X, center.Y), WorkshopDistance);
            workshops.Add(world.BuildingEvents[^1].Building);
        }

        var storages = new List<EntityId>();
        for (int i = 0; i < chains.Storages.Count; i++)
        {
            Place(sim, "storage", (center.X, center.Y), WorkshopDistance);
            storages.Add(world.BuildingEvents[^1].Building);
        }

        Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active), limit: 2000);
        if (chains.Stock.Count > 0)
        {
            foreach ((string item, int count) in chains.Stock)
            {
                sim.Enqueue(new GiveItemCommand(item, count));
            }

            sim.Enqueue(M3aScenario.WalkNextTo(sim, storages[0]));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving, limit: 2000);
            sim.Enqueue(new DepositHeroItemsCommand(storages[0]));
        }

        // Step 2 wave 2.3в: no order sets a profession; the residents of each role, in order, are pinned to the workplaces of its
        // trade as far as their slots go (the rest of a role keeps the trade the settlement gave it).
        EntityId[] residents = world.Residents.Entities.ToArray();
        Assert.Equal(residents.Length, chains.Roles.Sum(r => r.Count));
        workplaces.AddRange(workshops);
        int next = 0;
        foreach (BotRole role in chains.Roles)
        {
            int left = role.Count;
            foreach (EntityId place in workplaces)
            {
                Building building = world.Buildings.Get(place);
                if (!WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out int slots) || TradeOf(sim, building, kind) != role.Profession)
                {
                    continue;
                }

                for (int slot = 0; slot < slots && left > 0; slot++, left--)
                {
                    sim.Enqueue(new AssignResidentCommand(place, residents[next++]));
                }
            }

            next += left;
        }

        sim.Step();
        Assert.All(chains.Stock, s => Assert.True(Jobs.JobTestWorld.Stored(sim, storages[0], s.Item) == s.Count, $"{s.Item} was not handed in."));
        HoldProducts(sim, workshops, chains.Hold);
        return workshops;
    }

    // The trade a workplace makes of a resident pinned there: its specialist, or the profession of its job type.
    private static string TradeOf(Simulation sim, Building building, JobKind kind)
    {
        DefId specialist = WorkCrews.SpecialistOf(sim.Content, Construction.DefOf(sim.Content, building));
        return specialist != default ? sim.Content.Get(specialist).Id
            : WorkCrews.TryGetProfessionFor(sim.Content, kind, out DefId profession) ? sim.Content.Get(profession).Id
            : string.Empty;
    }

    // P-58: an outpost next to a far vein, its cost given first (the chain materials are counted for the chain buildings).
    private static void PlaceOutpost(Simulation sim, string outpost, (int X, int Y) vein)
    {
        Assert.True(sim.Content.TryGet(outpost, out Core.Content.BuildingDef def));
        foreach (Core.Content.ItemAmountDef cost in def.Levels[0].Cost)
        {
            sim.Enqueue(new GiveItemCommand(cost.Item, cost.Count));
        }

        sim.Step();
        Place(sim, outpost, vein, minDistance: 0);
    }

    // The stock limit of each workshop's product gets `hold` (executed in the next tick), once: a hold is a stock the workshops keep
    // by themselves. The food limit keeps the data's (food days, not items); null keeps the data's for all.
    private static void HoldProducts(Simulation sim, IReadOnlyList<EntityId> workshops, int? hold)
    {
        if (hold is not { } value)
        {
            return;
        }

        var limits = new SortedSet<int>();
        foreach (EntityId workshop in workshops)
        {
            Core.Content.RecipeDef recipe = sim.Content.Get<Core.Content.RecipeDef>(sim.World!.Workshops.Get(workshop).Recipe);
            int index = StockLimits.IndexOf(sim.Content, WorkshopRules.OutputOf(sim.Content, recipe));
            if (index >= 0 && !sim.Content.Labor.StockLimits[index].IsFoodDays)
            {
                limits.Add(index);
            }
        }

        foreach (int index in limits)
        {
            sim.Enqueue(new SetStockLimitCommand(sim.Content.Labor.StockLimits[index].Id, value));
        }
    }

    /// <summary>The orders of the start: give, build, hand in, spawn; each waits for the previous to take effect.</summary>
    public static void Setup(Simulation sim, BotScenario scenario, int residents)
    {
        GameWorld world = sim.World!;
        foreach ((string item, int count) in scenario.Give)
        {
            sim.Enqueue(new GiveItemCommand(item, count));
        }

        sim.Step();
        Place(sim, "campfire", Heroes.HeroTestWorld.HeroTile(sim));
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        Place(sim, "storage", (center.X, center.Y));
        for (int i = 0; i < scenario.Houses; i++)
        {
            Place(sim, "house", (center.X, center.Y));
        }

        BuildingDef field = sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "field"));
        for (int i = 0; i < scenario.FieldsFor(residents); i++)
        {
            if (i < scenario.Fields)
            {
                Place(sim, "field", (center.X, center.Y));
                continue;
            }

            // The fields beyond the scenario's come with their cost and go further out, like the workshops: right next to
            // the cluster they closed the last gaps around the campfire and walled the residents in.
            GiveLevel(sim, field, 1);
            Place(sim, "field", (center.X, center.Y), WorkshopDistance);
        }

        BuildingDef storageDef = sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "storage"));
        for (int i = 0; i < scenario.FoodStorages; i++)
        {
            GiveLevel(sim, storageDef, 1);
            Place(sim, "storage", (center.X, center.Y), WorkshopDistance);
        }

        Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active), limit: 2000);
        EntityId storage = M3aScenario.Find(sim, "storage");
        sim.Enqueue(M3aScenario.WalkNextTo(sim, storage));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving, limit: 2000);
        sim.Enqueue(new DepositHeroItemsCommand(storage));

        // Step 2 wave 2.3в: no wants to set; the newcomers take the trades the settlement asks for by itself (the automatic
        // wants of the data), and the stock limits are the data's.
        for (int i = 0; i < residents; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        Assert.Equal(residents, world.Residents.Count);
        if (scenario.Center is { } replacement)
        {
            SetupCenter(sim, replacement);
        }
    }

    // The new center goes a few tiles from the campfire, clear of the residents waiting around it, and is upgraded while
    // the population allows its next level; each level's cost is given just before it is ordered. A level the population
    // does not allow yet stays for later (the run gives no more orders). Wave 5a: a level the population allows also gets the
    // chief's fame it asks for (the fame gate of the era, ADR 0026), as a settlement that grew to it would have.
    private static void SetupCenter(Simulation sim, string id)
    {
        GameWorld world = sim.World!;
        BuildingDef def = sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, id));
        if (!Allows(sim, def.Levels[0]))
        {
            return;
        }

        Building campfire = world.Buildings.Get(Construction.FindCenter(sim));
        GiveLevel(sim, def, 1);
        Place(sim, id, (campfire.X, campfire.Y), minDistance: CenterDistance);
        EntityId center = world.BuildingEvents[^1].Building;
        Assert.Equal(center, Construction.FindCenter(sim));
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Get(center).State == BuildingState.Active, limit: 2000);
        for (int level = 2; level <= def.Levels.Count && Allows(sim, def.Levels[level - 1]); level++)
        {
            GiveLevel(sim, def, level);
            sim.Enqueue(new UpgradeBuildingCommand(center));
            sim.Step();
            Assert.Equal(BuildResult.Ok, world.BuildingEvents[^1].Result);
            Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Get(center).State == BuildingState.Active, limit: 2000);
        }

        Assert.Equal(Construction.EraFor(sim.Content, Construction.SettlementPopulation(sim)).Id, Construction.CurrentEra(sim).Id);
    }

    // True when the settlement may build the level: its requirements hold once the chief has the fame it asks for (given
    // then); without the other requirements (the population) the fame stays as it was.
    private static bool Allows(Simulation sim, BuildingLevelDef level)
    {
        GameWorld world = sim.World!;
        int fame = world.Chief.Fame;
        GrantHeroLevelOf(sim, level);
        if (Construction.MeetsRequirements(sim, level))
        {
            return true;
        }

        world.Chief.Fame = fame;
        return false;
    }

    private static void GiveLevel(Simulation sim, BuildingDef def, int level)
    {
        foreach (ItemAmountDef cost in def.Levels[level - 1].Cost)
        {
            sim.Enqueue(new GiveItemCommand(cost.Item, cost.Count));
        }

        sim.Step();
    }

    // Chebyshev distance of the workshops from the center (see SetupWorkshops).
    private const int WorkshopDistance = 8;

    // Chebyshev distance of a replacing center from the campfire: beyond the rings where the residents wait (SetupCenter).
    private const int CenterDistance = 4;

    private static void Place(Simulation sim, string id, (int X, int Y) near, int minDistance = 2)
    {
        (int x, int y) = FindSpot(sim, id, minDistance: minDistance, near: near);
        sim.Enqueue(new PlaceBuildingCommand(id, x, y));
        sim.Step();
        Assert.Equal(BuildResult.Ok, sim.World!.BuildingEvents[^1].Result);
    }
}
