using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Siege;
using Core.Tests.Jobs;
using static Core.Tests.War.CampaignTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.12 (A3-09): the siege platform — the trebuchet and the siege tower built by the field camp from the train's timber;
/// the refusals and the campaign's limit, the builders and the stages, the sortie that ruins a site, the tower's bridge over the wall, the repairs,
/// the engines left behind, the save in the middle; and AX80 (no bombardment without a stone).
/// </summary>
public sealed class SiegePlatformTests(ITestOutputHelper output)
{
    private const string Trebuchet = "siege_trebuchet";
    private const string Tower = "siege_tower";

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheDataHasThePlansNumbers()
    {
        ContentCatalog content = Core.Tests.Sim.SimTestData.Real;
        PlatformDef rules = Assert.IsType<PlatformDef>(content.Siege.Platform);
        Assert.Equal((8, 3, 4, 1, 3), (rules.RadiusTiles, rules.SiteTiles, rules.BuildersMin, rules.RuinRadiusTiles, rules.BridgeWidthTiles));
        Assert.Equal(["wood", "lumber"], rules.Timber);
        PlatformEngineDef trebuchet = rules.EngineOf(Trebuchet)!;
        PlatformEngineDef tower = rules.EngineOf(Tower)!;
        Assert.Equal((90, 375, 2), (trebuchet.Stock, trebuchet.BuildTicks, trebuchet.MaxPerCampaign)); // an hour of 375 ticks
        Assert.Equal((60, 563, 1), (tower.Stock, tower.BuildTicks, tower.MaxPerCampaign)); // an hour and a half
        Assert.Equal(3, Assert.Single(trebuchet.ShotCost!).Count);
        Assert.Null(rules.EngineOf("siege_catapult"));
        UnitDef unit = content.Get<UnitDef>(content.TryGetId(Trebuchet, out DefId id) ? id : default);
        Assert.Equal(("trebuchet", 6, 22), (unit.Engine, unit.MinRange, unit.Range));
        Assert.Equal(3, Core.Siege.Engines.EngineRules.ShotCostOf(content, Trebuchet)![0].Count);
        Assert.Empty(content.Siege.CheckConsistency());
        Assert.NotEmpty((content.Siege with { Platform = rules with { SiteTiles = 9 } }).CheckConsistency());
        Assert.NotEmpty((content.Siege with { Platform = rules with { Engines = [trebuchet, trebuchet] } }).CheckConsistency());
        Assert.Equal((0, 3), (SiegePlatformRules.StageOf(0, 375), SiegePlatformRules.StageOf(375, 375)));
        Assert.Equal((1, 2), (SiegePlatformRules.StageOf(94, 375), SiegePlatformRules.StageOf(200, 375)));
    }

    // The refusals: no campaign, no engine of the platform, not in the field camp, a bad tile, too few builders, no stock, the campaign's limit.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void AWorkIsRefusedOutsideTheCampOrBeyondTheLimitOrTheStock()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        Assert.Equal(CampaignRules.NoCampaign, SiegePlatformRules.WhyNot(sim, Trebuchet, 0));
        JobTestWorld.Fill(sim, storage, "wood", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.March);
        Assert.Equal(CampaignRules.NotNow, SiegePlatformRules.WhyNot(sim, Trebuchet, 0));
        Assert.Equal(-1, SiegePlatformRules.SiteFor(sim, Trebuchet));
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Assert.Equal(SiegePlatformRules.NotAPlatformEngine, SiegePlatformRules.WhyNot(sim, "siege_catapult", 0));
        Assert.Equal(SiegePlatformRules.BadTile, SiegePlatformRules.WhyNot(sim, Trebuchet, 0));
        int site = SiegePlatformRules.SiteFor(sim, Trebuchet);
        Assert.True(site >= 0);
        Assert.Null(SiegePlatformRules.WhyNot(sim, Trebuchet, site));
        Assert.Equal(200, WagonRules.StockLeft(sim.Content, Party(sim)));

        Build(sim, Trebuchet, site);
        Assert.Equal(110, WagonRules.StockLeft(sim.Content, Party(sim)));
        Assert.Equal(SiegePlatformRules.BadTile, SiegePlatformRules.WhyNot(sim, Trebuchet, site)); // a site is taken
        Build(sim, Trebuchet, SiegePlatformRules.SiteFor(sim, Trebuchet));
        Assert.Equal(2, Party(sim).Platform!.Works.Count);
        Assert.Equal(SiegeWorks.EngineLimit, SiegePlatformRules.WhyNot(sim, Trebuchet, SiegePlatformRules.SiteFor(sim, Trebuchet)));
        Assert.Equal(SiegeDayRules.NoStock, SiegePlatformRules.WhyNot(sim, Tower, SiegePlatformRules.SiteFor(sim, Tower))); // 20 left, the tower is 60
        Build(sim, Tower, SiegePlatformRules.SiteFor(sim, Tower));
        Assert.Equal(SiegeDayRules.NoStock, sim.World!.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected).Reason);
        Assert.Equal(2, Party(sim).Platform!.Works.Count);
        Assert.All(SiegePlatformRules.Sites(sim), v => Assert.Equal((Trebuchet, false), (v.Unit, v.Built)));

        // Too few melee fighters: the guards are archers in the second game.
        (Simulation few, EntityId fewStorage, SettlementRecord fewCamp, _) = NewGame(2, archers: 4, food: 1200);
        JobTestWorld.Fill(few, fewStorage, "wood", 200);
        Start(few, fewCamp.Id, wagon: WagonSize.Large);
        StepUntil(few, CampaignPhase.Camp, 8000);
        Assert.Equal(SiegePlatformRules.NoBuilders, SiegePlatformRules.WhyNot(few, Trebuchet, SiegePlatformRules.SiteFor(few, Trebuchet)));

        // No train, no stock.
        (Simulation bare, _, SettlementRecord bareCamp, _) = NewGame(8, food: 1200);
        Start(bare, bareCamp.Id);
        StepUntil(bare, CampaignPhase.Camp, 8000);
        Assert.Equal(SiegeDayRules.NoStock, SiegePlatformRules.WhyNot(bare, Trebuchet, SiegePlatformRules.SiteFor(bare, Trebuchet)));
    }

    // Paid timber first; the builders walk to the site and the work goes through its four stages; at the end the trebuchet stands, a gun of the campaign.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheBuildersRaiseATrebuchetThroughItsStages()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        JobTestWorld.Fill(sim, storage, "stone", 60);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        int stone = Count(sim, "stone");
        int site = SiegePlatformRules.SiteFor(sim, Trebuchet);
        Build(sim, Trebuchet, site);
        Assert.Equal(stone, Count(sim, "stone")); // the timber first, the stones kept for the shots
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.PlatformOrdered && e.Reason == Trebuchet);

        var stages = new SortedSet<int>();
        int took = CombatTestWorld.StepUntil(sim, () =>
        {
            PlatformSiteView view = SiegePlatformRules.Sites(sim)[0];
            stages.Add(view.Stage);
            return view.Built;
        }, 4000);
        output.WriteLine($"built in {took} ticks, stages {string.Join(",", stages)}");
        Assert.Equal([0, 1, 2, 3], stages);
        Assert.True(took >= sim.Content.Siege.Platform!.EngineOf(Trebuchet)!.BuildTicks);
        PlatformWork work = Party(sim).Platform!.Works[0];
        Assert.True(CombatRules.IsAlive(sim, work.Engine));
        Assert.Equal(site, (CombatTestWorld.TileOf(sim, work.Engine).Y * sim.World!.Size) + CombatTestWorld.TileOf(sim, work.Engine).X);
        Assert.True(sim.World.PartyMembers.TryGet(work.Engine, out PartyMember member) && member.Party == Party(sim).Id);
        Assert.Contains(sim.World.CampaignEvents, e => e.Kind == CampaignEventKind.PlatformBuilt && e.Reason == Trebuchet);
        Assert.Null(SiegeDayRules.WhyNot(sim, "bombard")); // a gun with stones in the train
    }

    // An enemy by a site under way ruins it: the work and its stock are lost; the next one can be ordered.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ASortieRuinsTheSite()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        int site = SiegePlatformRules.SiteFor(sim, Trebuchet);
        Build(sim, Trebuchet, site);
        sim.Step(20);
        int size = sim.World!.Size;
        (int x, int y) = CombatTestWorld.PassableAt(sim, site % size, site / size, 1);
        CombatTestWorld.Spawn(sim, "orc_warrior", CombatTestWorld.Orc, x, y);
        sim.Step();

        Assert.Empty(Party(sim).Platform!.Works);
        Assert.Equal(1, Party(sim).Platform!.Ruined);
        Assert.Contains(sim.World.CampaignEvents, e => e.Kind == CampaignEventKind.PlatformRuined && e.Tile == site);
        Assert.Equal(110, WagonRules.StockLeft(sim.Content, Party(sim)));
    }

    // The tower walks to the foot of the wall in the storm and lays its ladders there: they stand and the defenders cannot push them off; when the
    // tower falls, so do they. The army leaving takes nothing of the platform home.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheTowerLaysABridgeOverTheWall()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(12, food: 1200);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Build(sim, Tower, SiegePlatformRules.SiteFor(sim, Tower));
        CombatTestWorld.StepUntil(sim, () => SiegePlatformRules.Sites(sim)[0].Built, 5000);
        EntityId tower = Party(sim).Platform!.Works[0].Engine;
        Assert.False(world.PartyMembers.Has(tower)); // the platform's, not a fighter of the campaign

        Order(sim, CampaignRules.AssaultOrder);
        CombatTestWorld.StepUntil(sim, () => Party(sim).Platform!.Works[0].BridgeList.Count > 0 || Phase(sim) != CampaignPhase.Assault, 4000);
        PlatformWork work = Party(sim).Platform!.Works[0];
        output.WriteLine($"tower at {CombatTestWorld.TileOf(sim, tower)}, goal {work.Goal}, {work.BridgeList.Count} ladders");
        Assert.NotEmpty(work.BridgeList);
        Assert.InRange(work.BridgeList.Count, 1, sim.Content.Siege.Platform!.BridgeWidthTiles);
        Assert.All(work.BridgeList, b =>
        {
            Assert.Equal(LadderState.Up, world.Ladders.Get(b).State);
            Assert.True(SiegePlatformRules.IsBridge(world, b));
        });
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.TowerBridge && e.Ticks == work.BridgeList.Count);

        IReadOnlyList<EntityId> bridges = work.BridgeList;
        world.Combatants.Get(tower) = world.Combatants.Get(tower) with { Hp = 0 };
        CombatTestWorld.StepUntil(sim, () => bridges.All(b => !sim.Entities.IsAlive(b) || world.Ladders.Get(b).State != LadderState.Up), 200);
        Assert.Empty(Party(sim).Platform!.Works[0].BridgeList);
    }

    // When the campaign is over the platform's engines are taken apart; its report counts them.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheEnginesStayBehindWhenTheArmyLeaves()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Build(sim, Trebuchet, SiegePlatformRules.SiteFor(sim, Trebuchet));
        CombatTestWorld.StepUntil(sim, () => SiegePlatformRules.Sites(sim)[0].Built, 4000);
        EntityId engine = Party(sim).Platform!.Works[0].Engine;
        Order(sim, CampaignRules.WithdrawOrder);
        CampaignReport report = StepUntilHome(sim, 30000);
        Assert.False(sim.Entities.IsAlive(engine));
        Assert.Equal(1, report.PlatformBuilt);
    }

    // A damaged engine by the camp is mended once an hour for the stock.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheEnginesAreMendedForTheStock()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Build(sim, Trebuchet, SiegePlatformRules.SiteFor(sim, Trebuchet));
        CombatTestWorld.StepUntil(sim, () => SiegePlatformRules.Sites(sim)[0].Built, 4000);
        EntityId engine = Party(sim).Platform!.Works[0].Engine;
        GameWorld world = sim.World!;
        world.Combatants.Get(engine) = world.Combatants.Get(engine) with { Hp = 100 };
        int stock = WagonRules.StockLeft(sim.Content, Party(sim));
        PlatformDef rules = sim.Content.Siege.Platform!;
        CombatTestWorld.StepUntil(sim, () => world.Combatants.Get(engine).Hp > 100, (int)(sim.Calendar.TicksPerDay / Calendar.HoursPerDay) + 2);
        int healed = CombatRules.HealPerHour(sim, engine, world.Combatants.Get(engine), Combatants.MaxHp(sim, engine));
        output.WriteLine($"mended to {world.Combatants.Get(engine).Hp} (the hour's heal {healed})");
        Assert.True(world.Combatants.Get(engine).Hp >= 100 + rules.RepairHpPerHour, "the platform's repair came not on top of the heal");
        Assert.Equal(stock - rules.RepairStockPerHour, WagonRules.StockLeft(sim.Content, Party(sim)));
    }

    // AX80: a gun without a stone to shoot bombards nothing — the order of the day is refused and costs the garrison no morale.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ABombardmentWithoutAStoneIsRefused()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(8, food: 1200);
        (int hx, int hy) = CombatTestWorld.TileOf(sim, sim.World!.HeroEntity);
        (int x, int y) = CombatTestWorld.PassableNear(sim, hx - 3, hy + 3);
        CombatTestWorld.Spawn(sim, "siege_catapult", FactionIds.Player, x, y);
        Start(sim, camp.Id, wagon: WagonSize.Medium);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Assert.Equal(SiegeDayRules.NoStock, SiegeDayRules.WhyNot(sim, "bombard"));
        Order(sim, "bombard");
        Assert.Equal(SiegeDayRules.NoStock, LastRefusal(sim));
        Assert.Equal(SiegeOrder.None, SiegeDayRules.Of(sim)!.Order);
    }

    // The save in the middle of a work and with the engine standing goes on tick for tick; a strange platform is refused on load.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveInTheMiddleOfTheWorkGoesOnAlike()
    {
        (Simulation first, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        JobTestWorld.Fill(first, storage, "wood", 200);
        JobTestWorld.Fill(first, storage, "stone", 20);
        Start(first, camp.Id, wagon: WagonSize.Large);
        StepUntil(first, CampaignPhase.Camp, 8000);
        Build(first, Trebuchet, SiegePlatformRules.SiteFor(first, Trebuchet));
        first.Step(100);
        Same(first, 300);
        CombatTestWorld.StepUntil(first, () => SiegePlatformRules.Sites(first)[0].Built, 4000);
        Same(first, 100);

        GameWorld world = first.World!;
        Assert.Null(FactionTable.Check(world.Factions.CaptureState(), first.Content, world.Size));
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        PartyRecord good = world.Factions.PartiesList[index];
        PlatformWork work = good.Platform!.Works[0];
        world.Factions.PartiesList[index] = good with { Platform = good.Platform with { Works = [work with { Progress = work.Progress + 1 }] } };
        Assert.NotNull(FactionTable.Check(world.Factions.CaptureState(), first.Content, world.Size));
        world.Factions.PartiesList[index] = good with { Platform = good.Platform with { Works = [work with { Unit = CombatTestWorld.Id(first, "siege_catapult") }] } };
        Assert.NotNull(FactionTable.Check(world.Factions.CaptureState(), first.Content, world.Size));
        world.Factions.PartiesList[index] = good with { Platform = good.Platform with { Ruined = -1 } };
        Assert.NotNull(FactionTable.Check(world.Factions.CaptureState(), first.Content, world.Size));
        world.Factions.PartiesList[index] = good;
    }

    private void Same(Simulation first, int ticks)
    {
        Simulation copy = SiegeWorksTests.RoundTrip(first);
        Assert.Equal(Party(first).Platform, Party(copy).Platform);
        for (int i = 0; i < ticks; i++)
        {
            first.Step();
            copy.Step();
            Assert.True(first.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {first.Tick} differs after the load.");
        }

        output.WriteLine($"tick {first.Tick}: alike for {ticks} ticks");
    }

    private static void Build(Simulation sim, string unit, int tile)
    {
        sim.Enqueue(new BuildEngineCommand(EntityId.None, unit, tile));
        sim.Step();
    }

    private static int Count(Simulation sim, string item) =>
        Party(sim).SupplyList.Where(s => sim.Content.Get(s.Item).Id == item).Sum(s => s.Count);
}
