using System.Diagnostics;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Siege;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.Sim.Strategies;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Step 4, wave 4.2 (Р12, «стенд волны 0 D»; ADR 0043, P-328): before any army of the levy, does the tick hold the big war? Three stands
/// of today's units and squads (<c>squadMax</c> 8) on the biggest map: 200 fighters of the player against 150 orcs in the open field, the
/// same 200 with 2 rams and 6 ladders storming a war camp of 150 behind its palisade, and 120 defenders of a walled town against a Horde
/// of 150. Each measures the average, the 95th and 99th percentile and the worst tick in Release, over every tick and over the ticks of
/// the fight; the budget is the siege stand's (<see cref="SiegeBenchmarkTests"/>: average 4 ms, p99 8 ms; Debug only gets a sanity bound),
/// and the output names the systems that spent the tick. The 200 are fighters that are no residents (the town holds 100 residents at most):
/// the levy's men of decision 3 of STEP4-PLAN §5. The stands are measured again in waves 4.6 (regiments of 24, now the data's <c>squadMax</c>;
/// each stand also with an army of 240), 4.19 and 4.20. Excluded with
/// <c>--filter "Category!=Benchmark"</c>; runs alone (<see cref="TickBudgetBenchmarkGroup"/>).
/// </summary>
[Collection(TickBudgetBenchmarkGroup.Name)]
public sealed class ArmyScaleBenchmarkTests(ITestOutputHelper output)
{
    private const int Size = 2048;
    private const ulong Seed = 1001;
    private const int Ticks = 3000;
    private const int StormTicks = 1500; // as the siege stands (SiegeBenchmarkTests): the storm is decided within them
    private const int StormWarmUpTicks = 300;

    private const int Guards = 150;
    private const int Archers = 50;
    private const int OrcWarriors = 90;
    private const int OrcWolves = 20;
    private const int OrcArchers = 40;
    private const int Rams = 2;
    private const int Ladders = 6;
    private const int TownGuards = 90;
    private const int TownArchers = 30;
    private const int Horde = 150;
    private const int FieldWidth = 25;
    private const int TownTiles = 40;
    private const int Field = 22;

#if DEBUG
    private const double MaxAverageMilliseconds = 12.0;
    private const double MaxP99Milliseconds = 40.0;
#else
    private const double MaxAverageMilliseconds = 4.0;
    private const double MaxP99Milliseconds = 8.0;
#endif

    // The real data with the Horde from day 0, a day of warning and a cap of 150 (the rest as in data/).
    private static readonly Lazy<ContentCatalog> _horde = new(() => Buildings.BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals),
        ("balance/chief.json", json => json.Replace("\"cap\": 80, ", $"\"cap\": {Horde}, ", StringComparison.Ordinal)
            .Replace("\"minDay\": 45, \"warnDays\": 5,", "\"minDay\": 0, \"warnDays\": 1,", StringComparison.Ordinal)))));

    /// <summary>
    /// 200 guards and archers against 150 orc warriors, wolves and archers on open ground, 30 tiles apart, each side going for the other;
    /// wave 4.6 also runs it with the campaign's cap of 240 (180 guards, 60 archers).
    /// </summary>
    [Theory]
    [InlineData(Guards, Archers)]
    [InlineData(180, 60)]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Category", "Benchmark")]
    public void TwoHundredAgainstAHundredAndFiftyInTheFieldKeepTheTickBudget(int guards, int archers)
    {
        Simulation sim = Simulation.CreateNewGame(JobTestWorld.Quiet, new NewGameOptions(Seed, Size, Difficulty.Normal), null, StrategyRunner.Map(Seed, Size));
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        SiegeTestWorld.SendHeroAway(sim);
        int width = FieldWidth;
        (int x0, int y0) = SiegeTestWorld.FlatArea(sim, width, 46, level: false);

        // The player's archers behind its guards (north), the orcs' warriors in front of their wolves and archers (south).
        var player = new List<EntityId>();
        for (int i = 0; i < guards + archers; i++)
        {
            bool archer = i >= guards;
            int row = archer ? (i - guards) / width : ((archers + width - 1) / width) + (i / width);
            player.Add(Spawn(sim, archer ? "unit_archer" : "unit_guard", FactionIds.Player, x0 + (i % width), y0 + row));
        }

        var orcs = new List<EntityId>();
        for (int i = 0; i < OrcWarriors + OrcWolves + OrcArchers; i++)
        {
            string unit = i < OrcWarriors ? "orc_warrior" : i < OrcWarriors + OrcWolves ? "wolf" : "orc_archer";
            orcs.Add(Spawn(sim, unit, Orc, x0 + (i % width), y0 + 38 + (i / width)));
        }

        int north = SiegeTestWorld.Tile(sim, x0 + (width / 2), y0 + 5);
        int south = SiegeTestWorld.Tile(sim, x0 + (width / 2), y0 + 40);
        foreach (EntityId fighter in player)
        {
            Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Objective, south, EntityId.None, CombatStance.Aggressive, sim.Tick)));
        }

        foreach (EntityId fighter in orcs)
        {
            Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Objective, north, EntityId.None, CombatStance.Aggressive, sim.Tick)));
        }

        sim.Step(); // the connectivity map, the squads and the first targets
        var systems = new SystemTimes(sim);
        var stats = new TickStats();
        for (int i = 0; i < Ticks; i++)
        {
            bool fighting = Alive(sim, player) > 0 && Alive(sim, orcs) > 0;
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            stats.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, fighting);
        }

        int fallen = player.Count + orcs.Count - Alive(sim, player) - Alive(sim, orcs);
        output.WriteLine($"field {player.Count} v {orcs.Count} on {Size}²: {stats.Describe()}; {player.Count - Alive(sim, player)} of the player's and "
            + $"{orcs.Count - Alive(sim, orcs)} orcs fell, {sim.World!.Combat.SquadsList.Count} squads, {sim.World.Combat.NextProjectileId - 1} arrows; "
            + $"ms a tick by system: {systems.Describe(Ticks)}");
        Assert.True(fallen >= 100, $"the armies met and fought ({fallen} fell)");
        stats.AssertWithin(MaxAverageMilliseconds, MaxP99Milliseconds);
    }

    /// <summary>
    /// The same 200 (6 of the guards carry ladders to 6 stretches of the palisade, 2 rams go for the gate, the other guards are sent at the
    /// gate as the breach of command mode sends them, <c>CommandOrders.Siege</c>; the archers to a volley ground) storm the nearest orc
    /// camp grown to a war camp, its garrison topped up to 150 inside the palisade; the town, their rally point, stands 40 tiles off.
    /// AX65: with the town 800 tiles off the broken fighters searched their flight every tick at the node limit (198.7 ms a tick on
    /// average); wave 4.2 fixed the flight (<c>CombatRules.Flee</c>) and put the town where the stand meant it.
    /// </summary>
    [Theory]
    [InlineData(Guards, Archers)]
    [InlineData(180, 60)] // wave 4.6: the campaign's cap of 240
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Benchmark")]
    public void TwoHundredWithRamsAndLaddersStormingAWarCampOfAHundredAndFiftyKeepTheTickBudget(int guards, int archers)
    {
        // The opening of the same storm, unmeasured: the paths' and the fight's code is compiled to its final tier first, as in a game
        // played for a while (run alone, the storm's first approach to the palisade otherwise measures the JIT: p99 12 ms against 3).
        _ = Storm(new StormKnobs(Guards: guards, Archers: archers, Ticks: StormWarmUpTicks));
        (TickStats stats, int laddersUp, int campFell) = Storm(new StormKnobs(Guards: guards, Archers: archers));
        Assert.True(laddersUp >= 1, "the army sets up ladders");
        Assert.True(campFell >= 30, $"the army fought its way in ({campFell} of the camp fell)");
        stats.AssertWithin(MaxAverageMilliseconds, MaxP99Milliseconds);
    }

    /// <summary>
    /// AX65's remainder, measured again in wave 4.6 with regiments of 24: the same storm of 240 with the town (the broken fighters' rally
    /// point) left where the game begins, ~800 tiles off, as an army with no campaign far from home. No budget: the number goes to the report.
    /// </summary>
    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Category", "Benchmark")]
    public void AStormFarFromTheTownIsMeasured()
    {
        _ = Storm(new StormKnobs(Guards: 180, Archers: 60, Ticks: StormWarmUpTicks, FarTown: true));
        (TickStats stats, _, int campFell) = Storm(new StormKnobs(Guards: 180, Archers: 60, FarTown: true));
        Assert.True(campFell >= 30, $"the army fought its way in ({campFell} of the camp fell)");
        Assert.True(stats.Count > 0);
    }

    // The storm's make-up; wave 4.2 also measured its variants with it (STEP4-REPORT, AX65), such as the guards sent to the camp's
    // center instead of its gate; FarTown builds the town where the game begins, not 40 tiles from the camp.
    private sealed record StormKnobs(int Guards = Guards, int Archers = Archers, int Rams = Rams, int Ladders = Ladders, int Garrison = OrcWarriors + OrcWolves + OrcArchers,
        bool GateTarget = true, int Size = Size, int Ticks = StormTicks, bool FarTown = false);

    private (TickStats Stats, int LaddersUp, int CampFell) Storm(StormKnobs knobs)
    {
        int size = knobs.Size;
        Simulation sim = Simulation.CreateNewGame(JobTestWorld.Quiet, new NewGameOptions(Seed, size, Difficulty.Normal), null, StrategyRunner.Map(Seed, size));
        sim.Step(); // the faction table sets up in the first tick
        GameWorld world = sim.World!;
        (int sx, int sy) = TileOf(sim, world.HeroEntity);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        SettlementRecord camp = settlements.Where(s => s.Faction == Orc)
            .OrderBy(s => ((long)(s.X - sx) * (s.X - sx)) + ((long)(s.Y - sy) * (s.Y - sy))).First();

        // The town stands TownTiles from the camp: the army's rally point (Squads.RallyTile, the settlement's center for fighters of no
        // party) is as near the battle as the field camp of a campaign (campaign.json campDistanceTiles), and a way of one search
        // (AgentMovement.NodeLimit) leads from it to the camp's gate, as from a field camp (the first such of 16 directions).
        // The hero brings a camp onto the map only from outside the player's land: it comes from behind the camp, then stands in front
        // of it, behind its army, as a campaign's banner.
        (int tx, int ty) = RallySite(sim, camp, sx, sy);
        EntityId campfire = knobs.FarTown ? Buildings.BuildingTestWorld.Build(sim, "campfire") : EntityId.None; // at the start, before the land is revealed
        Put(sim, world.HeroEntity, tx, ty);
        sim.Enqueue(new RevealAllCommand()); // a campfire goes only on explored land
        sim.Step();
        if (!knobs.FarTown)
        {
            campfire = Buildings.BuildingTestWorld.Build(sim, "campfire");
        }

        int townOff = Chebyshev(world.Buildings.Get(campfire).X, world.Buildings.Get(campfire).Y, camp.X, camp.Y);
        Assert.True(knobs.FarTown ? townOff > 200 : townOff <= TownTiles + 8, $"the town stands {townOff} tiles from the camp");
        int index = settlements.FindIndex(s => s.Id == camp.Id);
        RaceDef orcs = FactionIds.RaceOf(sim.Content, Orc);
        settlements[index] = settlements[index] with { Level = 1, Garrison = orcs.SettlementLevels[1].Garrison };
        (int bx, int by) = PassableNear(sim, Math.Clamp(camp.X + ((camp.X - tx) * 24 / TownTiles), 1, size - 2),
            Math.Clamp(camp.Y + ((camp.Y - ty) * 24 / TownTiles), 1, size - 2));
        Put(sim, world.HeroEntity, bx, by);
        sim.Step();
        Assert.True(SettlementMaterializer.IsMaterialized(world, camp.Id), "the hero brought the camp onto the map");
        camp = PlayerRaidTestWorld.Record(sim, camp.Id);
        (int hx, int hy) = PlayerRaidTestWorld.InFront(sim, camp, 24);
        Put(sim, world.HeroEntity, hx, hy);

        // The palisade's gate and walls, the camp's inside (reached from its center without passing the gate on the player's side).
        List<EntityId> buildings = SettlementMaterializer.BuildingsOf(world, camp.Id);
        EntityId gate = buildings.Single(b => Construction.DefOf(sim.Content, world.Buildings.Get(b)).Id == "gate");
        int gateTile = SiegeTestWorld.Tile(sim, world.Buildings.Get(gate).X, world.Buildings.Get(gate).Y);
        int center = SiegeTestWorld.Tile(sim, camp.X, camp.Y);
        List<int> inside = Tiles(sim, PathSide.Player, camp.X, camp.Y, 600, (x, y) => Chebyshev(x, y, camp.X, camp.Y) <= 16);

        // The garrison topped up to 150 inside: warriors defend, archers and wolves hold (the materializer's split).
        int garrison = PlayerRaidTestWorld.Garrison(sim, camp.Id).Count;
        HashSet<int> standing = [.. PlayerRaidTestWorld.Garrison(sim, camp.Id).Select(f => Tile(sim, f))];
        int put = 0;
        foreach (int tile in inside.Where(t => !standing.Contains(t)))
        {
            if (garrison + put >= knobs.Garrison)
            {
                break;
            }

            int k = put % 15; // 9 warriors, 2 wolves, 4 archers in every 15
            string unit = k < 9 ? "orc_warrior" : k < 11 ? "wolf" : "orc_archer";
            EntityId orc = Spawn(sim, unit, Orc, tile % size, tile / size);
            Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, tile, EntityId.None,
                unit == "orc_warrior" ? CombatStance.Defend : CombatStance.Hold, sim.Tick)));
            put++;
        }

        int defenders = PlayerRaidTestWorld.Garrison(sim, camp.Id).Count;
        Assert.True(defenders >= knobs.Garrison, $"the war camp holds {defenders} fighters ({garrison} of its own)");

        // The army 22 tiles in front of the camp: guards, archers, rams.
        (int fx, int fy) = PlayerRaidTestWorld.InFront(sim, camp, Field);
        HashSet<int> camped = [.. inside];
        int men = knobs.Guards + knobs.Archers;
        List<int> field = Tiles(sim, PathSide.Player, fx, fy, men + knobs.Rams, (x, y) => !camped.Contains((y * size) + x) && Chebyshev(x, y, camp.X, camp.Y) > 14);
        Assert.Equal(men + knobs.Rams, field.Count);
        var army = new List<EntityId>();
        for (int i = 0; i < men; i++)
        {
            army.Add(Spawn(sim, i < knobs.Guards ? "unit_guard" : "unit_archer", FactionIds.Player, field[i] % size, field[i] / size));
        }

        for (int r = 0; r < knobs.Rams; r++)
        {
            int tile = field[men + r];
            EntityId ram = Spawn(sim, "orc_ram", FactionIds.Player, tile % size, tile / size);
            Assert.True(CombatRules.SetOrder(sim, ram, new CombatOrder(CombatOrderKind.Objective, gateTile, gate, CombatStance.Aggressive, sim.Tick)));
        }

        // Six stretches of the palisade nearest the army, a ladder's spacing apart; a guard carries a ladder to the foot of each.
        int spacing = sim.Content.Siege.LadderSpacingTiles;
        var carriers = new List<Carrier>();
        foreach ((int wall, int foot) in buildings.Where(b => Construction.DefOf(sim.Content, world.Buildings.Get(b)).Id == "wall")
            .Select(b => SiegeTestWorld.Tile(sim, world.Buildings.Get(b).X, world.Buildings.Get(b).Y))
            .Select(w => (Wall: w, Foot: LadderRules.FootTileOf(sim, w)))
            .Where(p => p.Foot >= 0)
            .OrderBy(p => Chebyshev(p.Foot % size, p.Foot / size, fx, fy)).ThenBy(p => p.Wall))
        {
            if (carriers.Count < knobs.Ladders && carriers.All(c => Chebyshev(c.Foot % size, c.Foot / size, foot % size, foot / size) >= spacing))
            {
                carriers.Add(new Carrier(army[carriers.Count * (knobs.Guards / Ladders)], wall, foot));
            }
        }

        Assert.Equal(knobs.Ladders, carriers.Count);
        int volley = PlayerRaidTestWorld.InFront(sim, camp, 12) is (int vx, int vy) ? (vy * size) + vx : center;
        for (int i = 0; i < army.Count; i++)
        {
            Carrier? carrier = carriers.Find(c => c.Unit == army[i]);
            // The player's orders (ByPlayer): the camp's center (or the gate, as the breach of command mode gives it), the archers' volley ground.
            CombatOrder order = carrier is not null ? new CombatOrder(CombatOrderKind.Move, carrier.Foot, EntityId.None, CombatStance.Aggressive, sim.Tick, ByPlayer: true)
                : i >= knobs.Guards ? new CombatOrder(CombatOrderKind.Objective, volley, EntityId.None, CombatStance.Aggressive, sim.Tick, ByPlayer: true)
                : knobs.GateTarget ? new CombatOrder(CombatOrderKind.Objective, gateTile, gate, CombatStance.Aggressive, sim.Tick, ByPlayer: true)
                : new CombatOrder(CombatOrderKind.Objective, center, EntityId.None, CombatStance.Aggressive, sim.Tick, ByPlayer: true);
            Assert.True(CombatRules.SetOrder(sim, army[i], order));
        }

        sim.Step();
        var systems = new SystemTimes(sim);
        var stats = new TickStats();
        int laddersUp = 0;
        for (int i = 0; i < knobs.Ticks; i++)
        {
            bool fighting = Alive(sim, army) > 0 && PlayerRaidTestWorld.Garrison(sim, camp.Id).Count > 0;
            foreach (Carrier carrier in carriers)
            {
                carrier.Step(sim, center);
            }

            long start = Stopwatch.GetTimestamp();
            sim.Step();
            stats.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, fighting);
            laddersUp = Math.Max(laddersUp, world.Ladders.Values.ToArray().Count(l => l.State == LadderState.Up));
        }

        Assert.True(SettlementMaterializer.IsMaterialized(world, camp.Id), "the camp stayed on the map through the storm");
        int left = PlayerRaidTestWorld.Garrison(sim, camp.Id).Count;
        bool breached = !world.Buildings.Has(gate) || (world.Durabilities.TryGet(gate, out Durability d) && d.Hp == 0);
        output.WriteLine($"storm {army.Count} + {knobs.Rams} rams, {carriers.Count} ladders v a war camp of {defenders} on {size}², town {townOff} tiles off: {stats.Describe()}; "
            + $"{army.Count - Alive(sim, army)} of the army and {defenders - left} of the camp fell, ladders up {laddersUp}, gate {(breached ? "broken" : "holds")}, "
            + $"{world.Combat.SquadsList.Count} squads, {world.Combat.NextProjectileId - 1} arrows; ms a tick by system: {systems.Describe(stats.Count)}");
        return (stats, laddersUp, defenders - left);
    }

    /// <summary>
    /// A Horde of 150 (its own composition and engines, its commander of the assault) on a town of 120 defenders (90 guards, 30 archers:
    /// the town's 100 residents, its limit, and 20 fighters that are no residents) behind a palisade ring with a gate.
    /// </summary>
    /// <remarks>Wave 4.6 also runs it with 240 defenders (180 guards, 60 archers) behind a ring of radius 12.</remarks>
    [Theory]
    [InlineData(TownGuards, TownArchers, 9)]
    [InlineData(180, 60, 12)]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Benchmark")]
    public void AHordeOfAHundredAndFiftyOnAWalledTownOfAHundredAndTwentyKeepsTheTickBudget(int townGuards, int townArchers, int ring)
    {
        ContentCatalog content = _horde.Value;
        Simulation sim = Simulation.CreateNewGame(content, new NewGameOptions(Seed, Size, Difficulty.Normal), null, StrategyRunner.Map(Seed, Size));
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        EntityId storage = Buildings.BuildingTestWorld.Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 600);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        GameWorld world = sim.World!;
        Building hearth = world.Buildings.Get(Construction.FindCenter(sim));
        int walls = WallRing(sim, hearth.X, hearth.Y, r: ring);

        // The town is full (economy.json maxResidents): its residents are all soldiers, the rest of the 120 are fighters that are no
        // residents (the levy's men of decision 3 of the plan's section 5), each holding a free tile inside the ring.
        int residents = sim.Content.Economy.MaxResidents;
        int residentArchers = residents * townArchers / (townGuards + townArchers);
        for (int i = 0; i < residents; i++)
        {
            JobTestWorld.Spawn(sim, i < residents - residentArchers ? "guard" : "archer");
        }

        List<int> inside = Tiles(sim, PathSide.Player, hearth.X, hearth.Y + 3, townGuards + townArchers - residents, (x, y) => Chebyshev(x, y, hearth.X, hearth.Y) <= ring - 2);
        Assert.Equal(townGuards + townArchers - residents, inside.Count);
        for (int i = 0; i < inside.Count; i++)
        {
            bool archer = i < townArchers - residentArchers;
            EntityId fighter = Spawn(sim, archer ? "unit_archer" : "unit_guard", FactionIds.Player, inside[i] % Size, inside[i] / Size);
            Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, inside[i], EntityId.None,
                archer ? CombatStance.Hold : CombatStance.Defend, sim.Tick)));
        }

        sim.Step(); // the faction table sets up in the first tick
        byte orc = Orc;
        RaceDef race = FactionIds.RaceOf(content, orc);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Faction == orc);
        Assert.True(at >= 0, "the real map of the seed has an orc camp");
        settlements[at] = settlements[at] with { Level = race.SettlementLevels.Count - 1, Garrison = 40_000, Might = race.SettlementLevels[^1].Might };
        Assert.True(content.TryGetId(content.Factions.DebugReason, out DefId debug));
        int now = RelationRules.Get(sim, FactionIds.Player, orc);
        if (now != -80)
        {
            Assert.True(RelationRules.Add(sim, FactionIds.Player, orc, debug, 0, -80 - now));
        }

        world.Factions.GraceUntilTick = 0;
        int state = world.Factions.StatesList.FindIndex(s => s.Faction == orc);
        world.Factions.StatesList[state] = world.Factions.StatesList[state] with { CooldownUntilTick = 0 };
        HordeState horde = world.Factions.Horde;
        int limit = sim.Calendar.TicksPerDay * 3;
        for (int i = 0; i < limit && horde.Stage != HordeStage.Marching; i++)
        {
            sim.Step();
        }

        Assert.Equal(HordeStage.Marching, horde.Stage);
        PartyRecord party = world.Factions.Parties.Single(p => p.Id == horde.Party);
        int coming = Raids.RaidParty.CountOf(party.Composition);
        Assert.Equal(Horde, coming);
        FactionTestWorld.StepTo(sim, party.ArriveTick - 1);
        int defenders = world.Combatants.Values.ToArray().Count(c => c.Faction == FactionIds.Player && c.Hp > 0);

        var systems = new SystemTimes(sim);
        var stats = new TickStats();
        for (int i = 0; i < Ticks && world.Factions.Parties.Any(p => p.Id == horde.Party && p.State != PartyState.Returning); i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            stats.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, fighting: true);
        }

        int killed = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled);
        int fallen = world.CombatEvents.Count(e => e.Kind == CombatEventKind.ResidentKilled);
        output.WriteLine($"Horde of {coming} ({string.Join(", ", party.Composition.Select(c => $"{c.Count} {sim.Content.Get<UnitDef>(c.Unit).Id}"))}) v {defenders} "
            + $"defenders behind {walls} tiles of palisade on {Size}²: {stats.Describe()}; {killed} orcs and {fallen} residents killed (last events); ms a tick by system: {systems.Describe(stats.Count)}");
        Assert.True(stats.Count >= 300, $"the Horde came and fought ({stats.Count} ticks)");
        stats.AssertWithin(MaxAverageMilliseconds, MaxP99Milliseconds);
    }

    private static int Alive(Simulation sim, List<EntityId> fighters) => fighters.Count(f => CombatRules.IsAlive(sim, f));

    private static int Tile(Simulation sim, EntityId entity)
    {
        Position p = sim.Positions.Get(entity);
        return (p.TileY * sim.World!.Size) + p.TileX;
    }

    private static int Chebyshev(int x0, int y0, int x1, int y1) => Math.Max(Math.Abs(x0 - x1), Math.Abs(y0 - y1));

    // A passable tile TownTiles from the camp, first towards (sx, sy) and then turning by a sixteenth, from which one search of the
    // movement's node limit (AgentMovement.NodeLimit) finds the way to the army's ground in front of the camp (Field tiles out, same side).
    private static (int X, int Y) RallySite(Simulation sim, SettlementRecord camp, int sx, int sy)
    {
        GameWorld world = sim.World!;
        Pathfinder pathfinder = world.PathfinderFor(PathSide.Player);
        int size = world.Size;
        var path = new List<int>();
        long dx = sx - camp.X;
        long dy = sy - camp.Y;
        long length = Math.Max(1, Raids.RaidParty.ISqrt((dx * dx) + (dy * dy)));
        int[] sin = [0, 383, 707, 924, 1000, 924, 707, 383, 0, -383, -707, -924, -1000, -924, -707, -383]; // 22.5° steps, thousandths
        int[] cos = [1000, 924, 707, 383, 0, -383, -707, -924, -1000, -924, -707, -383, 0, 383, 707, 924];
        for (int turn = 0; turn < 16; turn++)
        {
            long rx = ((dx * cos[turn]) - (dy * sin[turn])) / 1000;
            long ry = ((dx * sin[turn]) + (dy * cos[turn])) / 1000;
            (int px, int py) = PassableNear(sim, (int)Math.Clamp(camp.X + (rx * TownTiles / length), 1, size - 2),
                (int)Math.Clamp(camp.Y + (ry * TownTiles / length), 1, size - 2));
            (int fx, int fy) = PassableNear(sim, (int)Math.Clamp(camp.X + (rx * Field / length), 1, size - 2), (int)Math.Clamp(camp.Y + (ry * Field / length), 1, size - 2));
            if (Chebyshev(px, py, camp.X, camp.Y) >= TownTiles - 4 && Chebyshev(fx, fy, camp.X, camp.Y) > 14
                && pathfinder.FindPath(pathfinder.Grid.Index(px, py), pathfinder.Grid.Index(fx, fy), path, AgentMovement.NodeLimit).Status == PathStatus.Found)
            {
                return (px, py);
            }
        }

        throw new InvalidOperationException("no rally site near the camp");
    }

    // Up to `count` passable tiles of `side` free of buildings, breadth first from (x, y) (itself or the nearest passable tile), that `accept`.
    private static List<int> Tiles(Simulation sim, PathSide side, int x, int y, int count, Func<int, int, bool> accept)
    {
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.PathfinderFor(side).Grid;
        (int sx, int sy) = PassableNear(sim, x, y);
        var seen = new HashSet<int> { grid.Index(sx, sy) };
        var queue = new Queue<int>(seen);
        var tiles = new List<int>();
        while (queue.Count > 0 && tiles.Count < count)
        {
            int tile = queue.Dequeue();
            int tx = tile % grid.Size;
            int ty = tile / grid.Size;
            if (world.Tiles.GetOccupant(tx, ty) == EntityId.None && accept(tx, ty))
            {
                tiles.Add(tile);
            }

            for (int d = 0; d < 4; d++)
            {
                int nx = tx + PassabilityGrid.DirectionX(d);
                int ny = ty + PassabilityGrid.DirectionY(d);
                if (grid.Contains(nx, ny) && grid.IsPassable(nx, ny) && Chebyshev(nx, ny, sx, sy) <= 40 && seen.Add(grid.Index(nx, ny)))
                {
                    queue.Enqueue(grid.Index(nx, ny));
                }
            }
        }

        return tiles;
    }

    // A ring of palisade `r` tiles around (cx, cy) on every free passable tile, a gate in the middle of the first side where it fits; returns the wall tiles.
    private static int WallRing(Simulation sim, int cx, int cy, int r)
    {
        GameWorld world = sim.World!;
        bool Free(int x, int y) => world.Tiles.GetOccupant(x, y) == EntityId.None && world.Pathfinder.Grid.IsPassable(x, y);
        int gateX = Enumerable.Range(-3, 7).Select(d => cx - 1 + d).FirstOrDefault(x => Free(x, cy + r) && Free(x + 1, cy + r), int.MinValue);
        Assert.True(gateX != int.MinValue, "the south side has room for a gate");
        SiegeTestWorld.Fort(sim, "gate", gateX, cy + r);
        int walls = 0;
        for (int y = cy - r; y <= cy + r; y++)
        {
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (Chebyshev(x, y, cx, cy) == r && Free(x, y))
                {
                    SiegeTestWorld.Fort(sim, "wall", x, y);
                    walls++;
                }
            }
        }

        SiegeTestWorld.Fort(sim, "wall_stairs", cx - r + 1, cy - r + 1);
        return walls;
    }

    // A guard carrying a ladder: to the foot of its wall (a move order), sets the ladder up there, and once it stands goes for the center.
    private sealed class Carrier(EntityId unit, int wall, int foot)
    {
        private EntityId _ladder;
        private bool _released;

        public EntityId Unit { get; } = unit;

        public int Foot { get; } = foot;

        public void Step(Simulation sim, int center)
        {
            if (_released || !CombatRules.IsAlive(sim, Unit))
            {
                return;
            }

            if (_ladder == EntityId.None && Tile(sim, Unit) == Foot)
            {
                _ladder = LadderRules.TryPlace(sim, Unit, wall);
            }

            if (_ladder != EntityId.None && sim.World!.Ladders.TryGet(_ladder, out Ladder ladder) && ladder.State == LadderState.Up)
            {
                CombatRules.SetOrder(sim, Unit, new CombatOrder(CombatOrderKind.Objective, center, EntityId.None, CombatStance.Aggressive, sim.Tick, ByPlayer: true));
                _released = true;
            }
        }
    }

    // The stand's profile: every system of the simulation wrapped in place with a stopwatch (the order and the state are untouched).
    private sealed class SystemTimes
    {
        private readonly List<Timed> _timed = [];

        public SystemTimes(Simulation sim)
        {
            var systems = (ISimSystem[])sim.Systems;
            for (int i = 0; i < systems.Length; i++)
            {
                var timed = new Timed(systems[i]);
                _timed.Add(timed);
                systems[i] = timed;
            }
        }

        public void Reset() => _timed.ForEach(t => t.Milliseconds = 0);

        public string Describe(int ticks) => string.Join(", ", _timed.OrderByDescending(t => t.Milliseconds).Take(6)
            .Select(t => $"{t.Name} {t.Milliseconds / Math.Max(1, ticks):F3}"));

        private sealed class Timed(ISimSystem inner) : ISimSystem
        {
            public string Name => inner.Name;

            public double Milliseconds { get; set; }

            public void Update(Simulation sim)
            {
                long start = Stopwatch.GetTimestamp();
                inner.Update(sim);
                Milliseconds += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
        }
    }

    // The ticks of a stand: all of them and those that began with both sides still fighting.
    private sealed class TickStats
    {
        private readonly List<double> _all = [];
        private readonly List<double> _fight = [];

        public int Count => _all.Count;

        public void Add(double milliseconds, bool fighting)
        {
            _all.Add(milliseconds);
            if (fighting)
            {
                _fight.Add(milliseconds);
            }
        }

        public string Describe() => $"{Of(_all, "all")}; {Of(_fight, "fighting")}";

        // The budget holds over every tick of the stand and over the fighting ones alone (the quiet end must not hide a slow battle).
        public void AssertWithin(double average, double p99)
        {
            foreach (List<double> ticks in new[] { _all, _fight }.Where(t => t.Count > 0))
            {
                Assert.InRange(ticks.Average(), 0.0, average);
                Assert.InRange(Percentile(ticks, 99), 0.0, p99);
            }
        }

        private static string Of(List<double> ticks, string name) => ticks.Count == 0 ? $"{name}: none"
            : $"{name} {ticks.Count} ticks: average {ticks.Average():F3} ms, p95 {Percentile(ticks, 95):F2} ms, p99 {Percentile(ticks, 99):F2} ms, "
                + $"worst {ticks.Max():F2} ms (tick {ticks.IndexOf(ticks.Max())})";

        private static double Percentile(List<double> ticks, int percent) => ticks.Order().ElementAt(Math.Max(0, (ticks.Count * percent / 100) - 1));
    }
}
