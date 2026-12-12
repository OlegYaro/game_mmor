using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 3b, wave 3б.7 (A2-26): the ladder of threats. A raid the camps decide takes the lower of the step its player's era reached and
/// the step its camp reached; below the assault the plan buys no engine; the thieves go for the edge and run from a soldier, the foray goes for the
/// richest storage; a retaliation and the console's raids stay off the ladder; the step survives a save tick for tick.
/// </summary>
public sealed class RaidTierTests
{
    private static ContentCatalog Data => SimTestData.Real;

    // Step 4, wave 4.3 (A2-28): the ladder's own town has no first-raid lesson, so its first raid takes its step by the ladder (the lesson has its
    // own tests, FirstRaidLessonTests).
    private static (Simulation Sim, EntityId Storage) NewTown(int villagers = 3, int guards = 0) =>
        RaidTestWorld.NewTown(villagers: villagers, guards: guards, content: SimTestData.NoFirstRaidLesson);

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheDataHasFourStepsThatClimbWithTheEraAndTheCamp()
    {
        Assert.Equal(["theft", "foray", "raid", "assault"], Data.Raids.TierList.Select(t => t.Id));
        Assert.Equal(["camp", "village", "town", "town"], Data.Raids.TierList.Select(t => t.MinPlayerEra));
        Assert.Equal([1, 2, 2, 3], Data.Raids.TierList.Select(t => t.MinCampLevel)); // a fresh camp only steals (AX50)
        Assert.Equal([false, false, false, true], Data.Raids.TierList.Select(t => t.Engines));
        Assert.Equal([RaidObjective.Edge, RaidObjective.Storage, RaidObjective.Center, RaidObjective.Center],
            Enumerable.Range(1, 4).Select(t => RaidTiers.ObjectiveOf(Data, t)));
        Assert.True(Data.Raids.FleeAtSoldierTiles > 0);
        Assert.Equal(RaidObjective.Center, RaidTiers.ObjectiveOf(Data, 0)); // off the ladder: the center, as before
        Assert.Equal(Data.Raids.RetreatAtPermille, RaidTiers.RetreatAtPermille(Data, 0));
        Assert.Equal((3, "foray", 0), (RaidTiers.NumberOf(Data, "raid"), RaidTiers.IdOf(Data, 2), RaidTiers.NumberOf(Data, "siege")));
    }

    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData("camp", 0, "theft")]
    [InlineData("camp", 2, "theft")]
    [InlineData("village", 0, "theft")]
    [InlineData("village", 1, "foray")]
    [InlineData("village", 2, "foray")]
    [InlineData("town", 0, "theft")]
    [InlineData("town", 1, "raid")]
    [InlineData("town", 2, "assault")]
    [InlineData("fortress", 2, "assault")]
    public void TheStepIsTheLowerOfTheEraAndTheCamp(string era, int campLevel, string step)
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        Reach(sim, era);
        Assert.Equal(step, RaidTiers.IdOf(Data, RaidTiers.TierFor(sim, campLevel)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void BelowTheAssaultThePlanBuysNoEngineWhateverTheCampKnows()
    {
        // The population's cap of the raid points lets a ram in; step 4, wave 4.4: the ladder without the readiness's gates (WarReadinessTests has them).
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 16, content: SimTestData.WarReadyNoFirstRaidLesson);
        GameWorld world = sim.World!;
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        SiegeTestWorld.Fort(sim, "gate", center.X - 1, center.Y + 5); // a whole gate: the plan wants the ram the stronghold knows

        // The village: a foray of the stronghold — infantry only, at most the step's fighters.
        Reach(sim, "village");
        PartyRecord foray = Launch(sim, level: 2, garrison: 900);
        Assert.Equal("foray", RaidTiers.IdOf(Data, foray.Tier));
        Assert.DoesNotContain(foray.Composition, c => Data.Get<UnitDef>(c.Unit).Engine is not null);
        Assert.True(RaidParty.CountOf(foray.Composition) <= Data.Raids.TierList[1].MaxFighters);
        world.Factions.PartiesList.Clear();

        // The town: the same stronghold storms with its ram.
        Reach(sim, "town");
        PartyRecord assault = Launch(sim, level: 2, garrison: 900);
        Assert.Equal("assault", RaidTiers.IdOf(Data, assault.Tier));
        Assert.Equal(1, assault.Composition.Where(c => Data.Get(c.Unit).Id == "orc_ram").Sum(c => c.Count));
        world.Factions.PartiesList.Clear();

        // The town and a war camp: a raid with ladders, no engine.
        PartyRecord raid = Launch(sim, level: 1, garrison: 480);
        Assert.Equal("raid", RaidTiers.IdOf(Data, raid.Tier));
        Assert.DoesNotContain(raid.Composition, c => Data.Get<UnitDef>(c.Unit).Engine is not null);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARetaliationAndTheConsoleStayOffTheLadder()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 0, 0, out PartyRecord? console, out _));
        Assert.Equal(0, console!.Tier);
        world.Factions.PartiesList.Clear();
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Retaliation, 0, world.Factions.Settlements[0].Id, out PartyRecord? revenge, out _, ladder: true));
        Assert.Equal(0, revenge!.Tier);
        world.Factions.PartiesList.Clear();
        Assert.Equal(0, ForceRaid(sim).Tier); // the console's force raid: the size and the kind it asks for
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheWarningNamesTheStep()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        PartyRecord theft = Launch(sim);
        Factions.FactionTestWorld.StepTo(sim, theft.WarnTick);
        Assert.Equal("theft", Assert.Single(sim.World!.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning).Tier);
        StepUntil(sim, PartyState.Engaged);
        Assert.Equal("theft", Assert.Single(sim.World.FactionEvents, e => e.Kind == FactionEventKind.RaidArrived).Tier);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheThievesStealAtTheEdgeAndGoHomeWithLoot()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3);
        PartyRecord theft = Launch(sim);
        Assert.Equal("theft", RaidTiers.IdOf(Data, theft.Tier));
        Assert.True(RaidParty.CountOf(theft.Composition) <= Data.Raids.TierList[0].MaxFighters);
        int target = RaidTactics.TargetTile(sim, sim.World!, theft, RaidObjective.Edge);
        Assert.True(NextTo(sim, storage, target), $"The thieves' target {target} is not next to the storage.");
        Assert.True(sim.World!.PathfinderFor(PathSide.Ai).IsReachable(theft.EntryTile, target));

        StepUntil(sim, PartyState.Engaged);
        long arrived = sim.Tick;
        sim.Step(10);
        Assert.All(Members(sim, Party(sim)), m => Assert.Equal(target, sim.World.CombatOrders.Get(m).Tile));

        // Nobody stands in their way: at the storage they turn back at once, long before the raid's time, and none of them fell.
        StepUntil(sim, PartyState.Retreating);
        Assert.True(sim.Tick - arrived < Data.Raids.MaxSiegeTicks, $"The thieves turned back only after {sim.Tick - arrived} ticks.");
        Assert.Empty(Party(sim).FallenList);
        StepUntil(sim, null);
        PartyRecord home = Party(sim);
        Assert.Equal(PartyState.Returning, home.State);
        Assert.True(home.StacksTaken + home.GoldTaken > 0, "The thieves went home empty-handed.");
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheForayGrabsAtTheStorageAndRunsWithoutStormingTheCenter()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3);
        Reach(sim, "village");
        PartyRecord foray = Launch(sim, level: 1);
        Assert.Equal("foray", RaidTiers.IdOf(Data, foray.Tier));
        int target = RaidTactics.TargetTile(sim, sim.World!, foray, RaidObjective.Storage);
        Assert.True(NextTo(sim, storage, target));
        StepUntil(sim, PartyState.Engaged);
        long arrived = sim.Tick;
        sim.Step(10);
        Assert.All(Members(sim, Party(sim)), m => Assert.Equal((CombatOrderKind.Objective, target),
            (sim.World!.CombatOrders.Get(m).Kind, sim.World.CombatOrders.Get(m).Tile)));

        // At the storage they turn back at once ("taken", not the center's "undefended") and carry off what they grab.
        var why = new List<string>();
        using (sim.Log.Subscribe(e => why.AddRange(e.Find("why") is { } w ? [w.ValueText] : [])))
        {
            StepUntil(sim, PartyState.Retreating);
        }

        Assert.Equal(["taken"], why);
        Assert.True(sim.Tick - arrived < Data.Raids.MaxSiegeTicks, $"The foray turned back only after {sim.Tick - arrived} ticks.");
        StepUntil(sim, null);
        Assert.True(Party(sim).StacksTaken > 0, "The foray went home empty-handed.");
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-NPC-10")]
    public void AtTheAlarmTheGuardsTakePostAtTheForaysStorageAndItIsFoughtFor()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3, guards: 2);
        Reach(sim, "village");
        PartyRecord foray = Launch(sim, level: 1);
        Assert.Equal("foray", RaidTiers.IdOf(Data, foray.Tier));
        int target = RaidTactics.TargetTile(sim, sim.World!, foray, RaidObjective.Storage);
        Factions.FactionTestWorld.StepTo(sim, foray.WarnTick);
        sim.Step(5);
        Assert.True(AlarmRules.IsOn(sim));
        int size = sim.World!.Size;
        List<EntityId> guards = [.. sim.World.Residents.Entities.ToArray().Where(r => sim.World.Residents.Get(r).State == Core.Residents.ResidentState.Defending)];
        Assert.Equal(2, guards.Count);
        Assert.All(guards, g =>
        {
            int post = sim.World.CombatOrders.Get(g).Tile;
            Assert.True(AgentMovement.Distance(post % size, post / size, target % size, target / size) <= Data.Combat.ContactTiles,
                $"Guard {g} holds post {post}, not by the storage's tile {target}.");
        });

        // The foray reaches the storage and fights for it: it never takes the storage while a guard stands by.
        var taken = new List<bool>();
        using (sim.Log.Subscribe(e =>
        {
            if (e.Find("why") is { ValueText: "taken" })
            {
                taken.Add(guards.Any(g => CombatRules.IsAlive(sim, g)
                    && AgentMovement.Distance(sim.Positions.Get(g).TileX, sim.Positions.Get(g).TileY, target % size, target / size) <= Data.Raids.FleeAtSoldierTiles));
            }
        }))
        {
            StepUntil(sim, PartyState.Retreating);
        }

        Assert.DoesNotContain(true, taken);
        Assert.True(NextTo(sim, storage, target));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheThievesRunFromASoldierWithoutStoppingForLoot()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        Launch(sim);
        StepUntil(sim, PartyState.Engaged);
        sim.Step();
        List<EntityId> members = Members(sim, Party(sim));
        Position at = sim.Positions.Get(members[0]);
        CombatTestWorld.Spawn(sim, "unit_guard", FactionIds.Player, at.TileX, at.TileY);
        sim.Step();
        Assert.Equal(PartyState.Retreating, Party(sim).State);

        // Once they stand (a halted walker finishes its step), each one's way is planned: home, not to a storage.
        CombatTestWorld.StepUntil(sim, () => Members(sim, Party(sim)).All(m => sim.World!.CombatOrders.Get(m).Tile >= 0), 100);
        Assert.All(Members(sim, Party(sim)), m =>
        {
            CombatOrder order = sim.World!.CombatOrders.Get(m);
            Assert.Equal((CombatOrderKind.Retreat, EntityId.None, RaidParty.ExitTileOf(Party(sim))), (order.Kind, order.Target, order.Tile));
        });
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ThievesThatRunEmptyHandedAreARaidBeatenForTheGoalButGiveNoGlory()
    {
        // Step 3b, wave 3б.12 (AX53): the first thieves that ran from the soldiers with nothing were no «repelled raid» before: the chronicle's
        // milestone stood a month on a town that lost nothing.
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        int fame = world.Chief.Fame;
        Assert.Equal(1, Launch(sim).Tier); // 1: the theft (the tier counts from 1)
        Reach(sim, "town"); // after the plan: the thieves are on their step, the goal stands at its second milestone
        Core.Heroes.PartyRules.Update(sim, world);
        Assert.Equal("beat_raid", Core.Heroes.PartyRules.NextMilestone(sim)?.Id);
        StepUntil(sim, PartyState.Engaged);
        sim.Step();
        Position at = sim.Positions.Get(Members(sim, Party(sim))[0]);
        CombatTestWorld.Spawn(sim, "unit_guard", FactionIds.Player, at.TileX, at.TileY);
        CombatTestWorld.StepUntil(sim, () => Party(sim).State == PartyState.Returning, 3000);

        Assert.Equal(RaidOutcome.Retreated, world.Factions.LastRaid!.Outcome);
        Assert.Contains(world.ChiefEvents, e => e.Kind == Core.Heroes.ChiefEventKind.MilestoneReached && e.Name == "beat_raid");
        Assert.Equal(fame, world.Chief.Fame);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.RaidRepelled);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheForayGoesForTheRichestStorageAndTheThievesForTheNearest()
    {
        (Simulation sim, EntityId berries) = NewTown(villagers: 3);
        EntityId ingots = BuildingTestWorld.Build(sim, "storage");
        EmptyStorages(sim);
        JobTestWorld.Fill(sim, berries, "berries", 200);
        JobTestWorld.Fill(sim, ingots, "ingot", 20);
        Reach(sim, "village");
        PartyRecord foray = Launch(sim, level: 1);
        Assert.Equal("foray", RaidTiers.IdOf(Data, foray.Tier));
        GameWorld world = sim.World!;
        int ex = foray.EntryTile % world.Size;
        int ey = foray.EntryTile / world.Size;
        // 20 ingots (10 each) outweigh a load of berries (1 each), wherever they lie.
        int richest = RaidTactics.TargetTile(sim, world, foray, RaidObjective.Storage);
        Assert.True(NextTo(sim, ingots, richest));

        // The thieves take the storage nearest to their entry (measured to where they would stand).
        long Distance(int tile) => ((long)(tile % world.Size) - ex) * ((tile % world.Size) - ex) + ((long)(tile / world.Size) - ey) * ((tile / world.Size) - ey);
        int edge = RaidTactics.TargetTile(sim, world, foray, RaidObjective.Edge);
        Assert.True(NextTo(sim, berries, edge) || NextTo(sim, ingots, edge));
        Assert.True(Distance(edge) <= Distance(richest));
        EmptyStorages(sim);
        JobTestWorld.Fill(sim, berries, "berries", 1); // one load anywhere is the target of both
        Assert.True(NextTo(sim, berries, RaidTactics.TargetTile(sim, world, foray, RaidObjective.Edge)));
        Assert.True(NextTo(sim, berries, RaidTactics.TargetTile(sim, world, foray, RaidObjective.Storage)));

        // Nothing to take: the foray has no target (it storms the center as before), the thieves go for a field.
        EmptyStorages(sim);
        Assert.Equal(-1, RaidTactics.TargetTile(sim, world, foray, RaidObjective.Storage));
        Assert.Equal(-1, RaidTactics.TargetTile(sim, world, foray, RaidObjective.Edge));
        EntityId field = BuildingTestWorld.Build(sim, "field");
        Assert.True(NextTo(sim, field, RaidTactics.TargetTile(sim, world, foray, RaidObjective.Edge)));
        Assert.Equal(-1, RaidTactics.TargetTile(sim, world, foray, RaidObjective.Center));
    }

    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData(PartyState.Engaged, 20)]
    [InlineData(PartyState.Retreating, 10)]
    public void ASaveOnTheLadderGoesOnTickForTick(PartyState state, int ticksInto)
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        Launch(sim);
        StepUntil(sim, state);
        sim.Step(ticksInto);
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(Party(sim).Tier, Party(copy).Tier);
        Assert.Equal(1, Party(copy).Tier);
        for (int i = 0; i < 1000; i++)
        {
            sim.Step();
            copy.Step();
            SubsystemHashes a = sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AStepTheLadderDoesNotHaveIsRefused()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        Launch(sim);
        FactionTableState state = sim.World!.Factions.CaptureState();
        FactionTableState broken = state with { Parties = [.. state.Parties.Select(p => p with { Tier = Data.Raids.TierList.Count + 1 })] };
        Assert.Contains("party", FactionTable.Check(broken, Data, sim.World.Size), StringComparison.Ordinal);
        Assert.Null(FactionTable.Check(state, Data, sim.World.Size));
    }

    [Fact]
    public void TheLadderIsCheckedWhenTheDataLoads()
    {
        RaidTierDef theft = Data.Raids.TierList[0];
        RaidBalanceDef raids = Data.Raids with
        {
            Tiers = [theft with { Objective = "fields" }, theft with { Id = "theft", MinFighters = 4, MaxFighters = 2, MinCampLevel = 2 }],
            FleeAtSoldierTiles = 0,
        };
        string[] paths = [.. raids.CheckConsistency().Select(p => p.Path)];
        Assert.Contains("tiers[0].objective", paths);
        Assert.Contains("tiers[1].id", paths);
        Assert.Contains("tiers[1].maxFighters", paths);
        Assert.Contains("fleeAtSoldierTiles", paths);
        Assert.Contains((Data.Raids with { Tiers = [theft with { MinCampLevel = 2 }] }).CheckConsistency(), p => p.Path == "tiers[0].minCampLevel");
        Assert.Empty(Data.Raids.CheckConsistency());

        // The eras are references: the ladder starts at the first era and never steps down one.
        InvalidOperationException reversed = Assert.Throws<InvalidOperationException>(() => SimTestData.WithFile("balance/raids.json", json => json
            .Replace("\"minPlayerEra\": \"camp\"", "\"minPlayerEra\": \"tmp\"", StringComparison.Ordinal)
            .Replace("\"minPlayerEra\": \"village\"", "\"minPlayerEra\": \"camp\"", StringComparison.Ordinal)
            .Replace("\"minPlayerEra\": \"tmp\"", "\"minPlayerEra\": \"village\"", StringComparison.Ordinal)));
        Assert.Contains("ladder of threats", reversed.Message, StringComparison.Ordinal);
        InvalidOperationException unknown = Assert.Throws<InvalidOperationException>(() => SimTestData.WithFile("balance/raids.json", json => json
            .Replace("\"minPlayerEra\": \"town\", \"minCampLevel\": 2", "\"minPlayerEra\": \"city\", \"minCampLevel\": 2", StringComparison.Ordinal)));
        Assert.Contains("city", unknown.Message, StringComparison.Ordinal);
    }

    // True when `tile` lies right next to the footprint of `building` (Chebyshev 1) and is passable.
    private static bool NextTo(Simulation sim, EntityId building, int tile)
    {
        GameWorld world = sim.World!;
        Building b = world.Buildings.Get(building);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int x = tile % world.Size;
        int y = tile / world.Size;
        int dx = x < b.X ? b.X - x : x >= b.X + width ? x - (b.X + width - 1) : 0;
        int dy = y < b.Y ? b.Y - y : y >= b.Y + height ? y - (b.Y + height - 1) : 0;
        return tile >= 0 && Math.Max(dx, dy) == 1 && world.PathfinderFor(PathSide.Ai).Grid.IsPassable(tile);
    }

    // Every storage of the town holds nothing.
    private static void EmptyStorages(Simulation sim)
    {
        GameWorld world = sim.World!;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if (Storages.IsAvailableStorage(sim, owners[i]))
            {
                ref Core.Heroes.Inventory stock = ref world.Inventories.Get(owners[i]);
                stock = Core.Heroes.Inventory.Create(stock.Backpack.Count, stock.Equipment.Count);
            }
        }
    }

    // Lifts the player's era to `era` (the highest era reached: the era never falls below it).
    private static void Reach(Simulation sim, string era) =>
        sim.World!.ReachedEra = sim.Content.TryGetId(era, out DefId id) ? id : throw new KeyNotFoundException(era);

    // A raid the camps decide (on the ladder) from the first camp, set to `level` and `garrison` first (-1: as it is).
    private static PartyRecord Launch(Simulation sim, int level = -1, int garrison = -1)
    {
        GameWorld world = sim.World!;
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        settlements[0] = settlements[0] with { Level = level >= 0 ? level : settlements[0].Level, Garrison = garrison >= 0 ? garrison : settlements[0].Garrison };
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true), why);
        return party!;
    }
}
