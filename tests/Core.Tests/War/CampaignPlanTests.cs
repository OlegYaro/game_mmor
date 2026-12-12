using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using static Core.Tests.War.CampaignTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.15 (A3-04): the campaign by stages — Разведка → Подготовка → Осада → Штурм → Зал вождя. The stage changes by
/// itself with the state, a stage met gives its fame and a chronicle event, a muster earns nothing, a failed campaign keeps what its stages earned;
/// the camp's mock-up grows with the looks, «что взять» is read off it; the save in the middle goes on alike.
/// </summary>
public sealed class CampaignPlanTests
{
    [Fact]
    [Trait("Req", "A3-04")]
    public void TheDataHasTheStagesOfThePlan()
    {
        ContentCatalog content = Core.Tests.Sim.SimTestData.Real;
        CampaignStagesDef def = Assert.IsType<CampaignStagesDef>(content.Campaign.Stages);
        int[] glory = [def.ScoutingGlory, def.PreparationGlory, def.SiegeGlory, def.StormGlory, def.HallGlory];
        Assert.All(glory, g => Assert.InRange(g, 10, 30)); // STEP4-PLAN 4.15: each stage 10–30 fame
        Assert.Equal([1, 2, 3], def.DetailLooks);
        Assert.Equal([0, 1, 2, 3, 3], Enumerable.Range(0, 5).Select(def.DetailOf));
        Assert.InRange(def.ScoutDetail, 1, def.DetailLooks.Count);
        Assert.Equal(["none", "scouting", "preparation", "siege", "storm", "hall", "done"], CampaignPlanRules.StageNames);
    }

    // While the army musters the stage only shows: «Разведка» with one look at the camp, «Подготовка» once the mock-up is detailed enough. No fame.
    [Fact]
    [Trait("Req", "A3-04")]
    public void TheMusterShowsTheStageAndEarnsNothing()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        Assert.Equal(1, Mockup(sim, camp.Id).Detail); // the one look of the exploring
        Assert.Equal(CampaignStage.Scouting, CampaignPlanRules.PreviewStage(sim, camp.Id));
        int fame = ChiefRules.Fame(sim);
        Assert.Equal(new CampaignPlan(CampaignStage.Scouting), Start(sim, camp.Id).Plan);

        SetLooks(sim, camp.Id, 2);
        sim.Step();
        Assert.Equal(new CampaignPlan(CampaignStage.Preparation), Party(sim).Plan);

        Order(sim, CampaignRules.WithdrawOrder); // called off at the banner
        Assert.False(CampaignRules.TryGet(sim.World!, out _));
        Assert.Equal(fame, ChiefRules.Fame(sim));
        Assert.DoesNotContain(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.StageMet);
    }

    // On setting out the scouting and the preparation settle: the scouting by the mock-up's detail, the preparation by the train and an engine at a gate.
    [Fact]
    [Trait("Req", "A3-04")]
    public void SettingOutSettlesTheScoutingAndThePreparation()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        SetLooks(sim, camp.Id, 2);
        int fame = ChiefRules.Fame(sim);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.March);
        sim.Step();
        CampaignPlan plan = Assert.IsType<CampaignPlan>(Party(sim).Plan);
        CampaignStagesDef def = sim.Content.Campaign.Stages!;
        bool gate = Mockup(sim, camp.Id).GateLevel > 0; // the guards bring no engine
        Assert.True(plan.IsMet(CampaignStage.Scouting));
        Assert.Equal(!gate, plan.IsMet(CampaignStage.Preparation));
        Assert.Equal(gate, plan.IsMissed(CampaignStage.Preparation));
        Assert.Equal(CampaignStage.Siege, plan.Stage);
        int earned = def.ScoutingGlory + (gate ? 0 : def.PreparationGlory);
        Assert.Equal(earned, plan.Glory);
        Assert.Equal(fame + earned, ChiefRules.Fame(sim));
        CampaignEvent met = sim.World!.CampaignEvents.First(e => e.Kind == CampaignEventKind.StageMet);
        Assert.Equal(("scouting", (long)def.ScoutingGlory, camp.Id), (met.Reason, met.Ticks, met.Settlement));
        Assert.Contains(sim.World.ChiefEvents, e => e.Reason == ChiefDeeds.CampaignStage && e.Amount == def.ScoutingGlory);
    }

    // Without a train and with one look only both first stages are missed; turned home from the field camp, the siege and the storm too — yet the
    // report counts what was met, and a campaign with a stage met keeps its fame.
    [Fact]
    [Trait("Req", "A3-04")]
    public void AFailedCampaignKeepsWhatItsStagesEarned()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        int fame = ChiefRules.Fame(sim);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        CampaignPlan plan = Party(sim).Plan!;
        Assert.True(plan.IsMissed(CampaignStage.Scouting) && plan.IsMissed(CampaignStage.Preparation), plan.ToString());
        Assert.Equal(CampaignStage.Siege, plan.Stage);

        // A day of siege meets the siege stage.
        GameWorld world = sim.World!;
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Siege = new SiegeDays(0, SiegeOrder.None, 0, 0, 0, Days: 1) };
        sim.Step();
        Assert.True(Party(sim).Plan!.IsMet(CampaignStage.Siege));
        Assert.Equal(CampaignStage.Storm, Party(sim).Plan!.Stage);

        Order(sim, CampaignRules.WithdrawOrder);
        CampaignReport report = StepUntilHome(sim);
        CampaignStagesDef def = sim.Content.Campaign.Stages!;
        Assert.Equal((1, 4, def.SiegeGlory), (report.StagesMet, report.StageCount, report.StageGlory));
        Assert.Equal(fame + def.SiegeGlory, ChiefRules.Fame(sim));
        Assert.Single(world.CampaignEvents, e => e.Kind == CampaignEventKind.StageMet);
    }

    // The storm begun without a day of siege misses the siege; the walls passed (the garrison falls, the camp plundered) meet the storm.
    [Fact]
    [Trait("Req", "A3-04")]
    public void TheStormIsMetOnceTheWallsArePassed()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 8, food: 1200);
        SetLooks(sim, camp.Id, 3);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Order(sim, CampaignRules.AssaultOrder);
        sim.Step();
        CampaignPlan plan = Party(sim).Plan!;
        Assert.True(plan.IsMissed(CampaignStage.Siege), plan.ToString());
        Assert.Equal(CampaignStage.Storm, plan.Stage);

        CombatTestWorld.StepUntil(sim, () => SettlementMaterializer.IsMaterialized(sim.World!, camp.Id), 400);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id);
        CombatTestWorld.StepUntil(sim, () => !CampaignRules.TryGet(sim.World!, out PartyRecord p) || p.Plan!.IsMet(CampaignStage.Storm), 4000);
        CampaignStagesDef def = sim.Content.Campaign.Stages!;
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.StageMet && e.Reason == "storm" && e.Ticks == def.StormGlory);
        if (CampaignRules.TryGet(sim.World!, out PartyRecord party))
        {
            Assert.Equal(CampaignStage.Done, party.Plan!.Stage); // four stages: no hall at an ordinary camp
        }
    }

    // A stronghold has the fifth stage: its chief fallen (or yielded) meets the hall and the storm with it; fled, the storm is met and the hall missed.
    [Theory]
    [Trait("Req", "A3-04")]
    [InlineData(ChiefFate.Fallen)]
    [InlineData(ChiefFate.Yielded)]
    [InlineData(ChiefFate.Fled)]
    public void AStrongholdHasTheHallStage(ChiefFate fate)
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(8, food: 1200);
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Id == camp.Id);
        settlements[at] = settlements[at] with { Level = 2, Garrison = 60 }; // the stronghold's level, as in ChiefHallTests
        Assert.Equal(5, CampaignPlanRules.StagesOf(sim, camp.Id).Count);

        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Order(sim, CampaignRules.AssaultOrder);
        sim.Step();
        Assert.Equal(CampaignStage.Storm, Party(sim).Plan!.Stage);
        sim.World.Factions.ChiefHalls.Set(new ChiefHall(camp.Id, fate, false, 0, ChiefDuel.None, false));
        sim.Step();
        CampaignPlan plan = Party(sim).Plan!;
        bool caught = fate != ChiefFate.Fled;
        Assert.True(plan.IsMet(CampaignStage.Storm), plan.ToString());
        Assert.Equal((caught, !caught), (plan.IsMet(CampaignStage.Hall), plan.IsMissed(CampaignStage.Hall)));
        Assert.Equal(CampaignStage.Done, plan.Stage);
        CampaignStagesDef def = sim.Content.Campaign.Stages!;
        Assert.Equal(def.StormGlory + (caught ? def.HallGlory : 0), plan.Glory);
    }

    // The mock-up grows with the looks: the garrison, gate and walls; then the towers, cauldron and shooters; then the weak side and the engines.
    [Fact]
    [Trait("Req", "A3-04")]
    public void TheMockupGrowsWithTheLooks()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 1);
        IntelRecord record = Record(sim, camp.Id);
        Assert.Null(CampaignPlanRules.MockupOf(sim, -5));

        CampMockup one = Mockup(sim, camp.Id);
        Assert.Equal((1, 1, 3), (one.Looks, one.Detail, one.MostDetail));
        Assert.Equal((record.GateLevel, record.WallLevel), (one.GateLevel, one.WallLevel));
        Assert.True(one.GarrisonHigh >= one.GarrisonLow && one.GarrisonLow >= 0, one.ToString());
        Assert.True(one is { Towers: -1, Cauldron: false, Shooters: -1, Weak: -1, Engines: 0 }, one.ToString());

        SetLooks(sim, camp.Id, 2);
        CampMockup two = Mockup(sim, camp.Id);
        Assert.Equal((2, record.Towers, record.Cauldron, record.Shooters, -1), (two.Detail, two.Towers, two.Cauldron, two.Shooters, two.Weak));

        SetLooks(sim, camp.Id, 7);
        CampMockup three = Mockup(sim, camp.Id);
        Assert.Equal(3, three.Detail);
        Assert.Contains(three.Weak, (int[])[-1, 0, 2, 4, 6]);
        Assert.Equal(three.Walled, three.Weak >= 0);
    }

    // A look counts when the camp was unseen for lookGapHours; a scout's report, a watch's arrival or the hunters' word counts at once.
    [Fact]
    [Trait("Req", "A3-04")]
    public void ALookCountsAfterTheGapOrWithAReport()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 1);
        IntelState intel = sim.World!.Factions.Intel;
        IntelRecord record = Record(sim, camp.Id);
        Assert.Equal(1, record.Looks);
        long gap = sim.Content.Campaign.Stages!.LookGapHours * (sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

        intel.Look(sim, record with { SeenTick = record.SeenTick + 1 }, newLook: false);
        Assert.Equal(1, Record(sim, camp.Id).Looks); // still the same look
        intel.Look(sim, record with { SeenTick = record.SeenTick + gap + 2 }, newLook: false);
        Assert.Equal(2, Record(sim, camp.Id).Looks);
        intel.Look(sim, Record(sim, camp.Id) with { SeenTick = record.SeenTick + gap + 3 }, newLook: true);
        Assert.Equal(3, Record(sim, camp.Id).Looks);
    }

    // «Что взять» is read off the mock-up: a gate and no engine — a ram; walls — ladders by the garrison, their stock and the train that carries it;
    // many shooters — mantlets; a cauldron — over the walls; a short mock-up — another look.
    [Fact]
    [Trait("Req", "A3-04")]
    public void WhatToTakeIsReadOffTheMockup()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 4);
        IntelRecord record = Record(sim, camp.Id) with
        {
            SeenTick = sim.Tick, GarrisonLow = 11, GarrisonHigh = 13, Shooters = 5, GateLevel = 1, WallLevel = 1, Towers = 2, Cauldron = true, Looks = 3,
        };
        sim.World!.Factions.Intel.Set(record);
        CampaignAdvice advice = Assert.IsType<CampaignAdvice>(CampaignPlanRules.Advise(sim, camp.Id, soldiers));
        CampMockup mockup = advice.Mockup;
        CampaignStagesDef def = sim.Content.Campaign.Stages!;
        int ladders = Math.Clamp((mockup.GarrisonHigh + def.FightersPerLadder - 1) / def.FightersPerLadder, 1, def.MostLadders);
        Assert.Equal(ladders, advice.Ladders);
        Assert.Equal(ladders * WagonRules.StockCost(sim, sim.Content.Siege.LadderCost!), advice.Stock);
        Assert.DoesNotContain(CampaignPlanRules.ScoutItem, advice.Items);
        Assert.Contains(CampaignPlanRules.RamItem, advice.Items);
        Assert.Contains(CampaignPlanRules.LaddersItem, advice.Items);
        Assert.Contains(CampaignPlanRules.MantletsItem, advice.Items);
        Assert.Contains(CampaignPlanRules.CauldronItem, advice.Items);
        Assert.Contains(CampaignPlanRules.WagonItem, advice.Items);
        Assert.False(advice.HasEngine);
        CampaignWagonDef wagons = sim.Content.Campaign.Wagon!;
        WagonSize expected = wagons.Sizes.Select((s, i) => (s, Size: (WagonSize)(i + 1))).First(x => x.s.FoodDays >= def.AdviceFoodDays && x.s.Stock >= advice.Stock).Size;
        Assert.Equal(expected, advice.Wagon);
        Assert.Equal(advice.Band <= StrengthBand.Risky, advice.Items.Contains(CampaignPlanRules.MoreFightersItem));

        // One look: the gate and the walls are known, the shooters and the cauldron not yet — another look.
        sim.World.Factions.Intel.Set(record with { Looks = 1 });
        CampaignAdvice short_ = CampaignPlanRules.Advise(sim, camp.Id, soldiers)!;
        Assert.Contains(CampaignPlanRules.ScoutItem, short_.Items);
        Assert.Contains(CampaignPlanRules.RamItem, short_.Items);
        Assert.DoesNotContain(CampaignPlanRules.MantletsItem, short_.Items);
        Assert.DoesNotContain(CampaignPlanRules.CauldronItem, short_.Items);

        // An open camp: no ram, no ladders.
        sim.World.Factions.Intel.Set(record with { GateLevel = 0, WallLevel = 0, Cauldron = false });
        CampaignAdvice open = CampaignPlanRules.Advise(sim, camp.Id, soldiers)!;
        Assert.DoesNotContain(CampaignPlanRules.RamItem, open.Items);
        Assert.DoesNotContain(CampaignPlanRules.LaddersItem, open.Items);
        Assert.Equal((0, 0), (open.Ladders, open.Stock));
    }

    // The plan's save record goes there and back; an unknown stage or a stage named twice is refused; the plan is in the factions' hash.
    [Fact]
    [Trait("Req", "A3-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ThePlanSavesAndHashes()
    {
        var plan = new CampaignPlan(CampaignStage.Storm, CampaignPlan.Bit(CampaignStage.Scouting) | CampaignPlan.Bit(CampaignStage.Siege),
            CampaignPlan.Bit(CampaignStage.Preparation), 25);
        CampaignPlanDto dto = CampaignPlanRules.ToDto(plan);
        Assert.Equal(new CampaignPlanDto("storm", ["scouting", "siege"], ["preparation"], 25), dto with { Met = dto.Met, Missed = dto.Missed }, new DtoComparer());
        Assert.Equal(plan, CampaignPlanRules.FromDto(dto));
        Assert.Null(CampaignPlanRules.FromDto(dto with { Stage = "feast" }));
        Assert.Null(CampaignPlanRules.FromDto(dto with { Met = ["siege", "siege"] }));
        Assert.Null(CampaignPlanRules.FromDto(dto with { Missed = ["done"] }));

        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 2);
        Start(sim, camp.Id);
        GameWorld world = sim.World!;
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        ulong before = FactionsHash(sim);
        world.Factions.PartiesList[index] = Party(sim) with { Plan = plan };
        ulong planned = FactionsHash(sim);
        Assert.NotEqual(before, planned);
        world.Factions.PartiesList[index] = Party(sim) with { Plan = plan with { Glory = 26 } };
        Assert.NotEqual(planned, FactionsHash(sim));
    }

    private static ulong FactionsHash(Simulation sim) =>
        sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong hash) ? hash : throw new InvalidOperationException("factions");

    // The save in the middle of the march and in the field camp goes on tick for tick, the plan and the looks with it.
    [Theory]
    [Trait("Req", "A3-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("march")]
    [InlineData("camp")]
    public void ASaveInTheMiddleGoesOnAlike(string phase)
    {
        (Simulation first, _, SettlementRecord camp, _) = NewGame(guards: 4, food: 1200);
        SetLooks(first, camp.Id, 2);
        Start(first, camp.Id, wagon: WagonSize.Small);
        StepUntil(first, phase == "march" ? CampaignPhase.March : CampaignPhase.Camp, 8000);
        first.Step(5);
        Simulation copy = SiegeWorksTests.RoundTrip(first);
        Assert.Equal(Party(first).Plan, Party(copy).Plan);
        Assert.Equal(Record(first, camp.Id).Looks, Record(copy, camp.Id).Looks);
        for (int i = 0; i < 200; i++)
        {
            first.Step();
            copy.Step();
            Assert.True(first.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {first.Tick} differs after the load in {phase}.");
        }
    }

    // The game tells the stages in words: the strip with ✓, ✗ and the stage now, the goal, the mock-up, «что взять» ticked by the train; a stage met is a
    // herald's line and a chronicle entry; every key in ru and en.
    [Fact]
    [Trait("Req", "A3-04")]
    public void TheStagesAreToldInWords()
    {
        Dictionary<string, string[]> strings = Core.Tests.Content.LocalizationTests.ReadCsv(out _);
        Func<string, string> tr = key =>
        {
            Assert.True(strings.TryGetValue(key, out string[]? cells) && cells[1].Length > 0 && cells[2].Length > 0, $"'{key}' is not in locale/strings.csv");
            return key;
        };

        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 4);
        Assert.Equal("[ui.stage.scouting] → ui.stage.preparation → ui.stage.siege → ui.stage.storm", Game.Ui.CampaignText.StageStrip(sim, camp.Id, null, tr));
        var plan = new CampaignPlan(CampaignStage.Siege, CampaignPlan.Bit(CampaignStage.Scouting), CampaignPlan.Bit(CampaignStage.Preparation), 10);
        Assert.Equal("✓ ui.stage.scouting → ✗ ui.stage.preparation → [ui.stage.siege] → ui.stage.storm", Game.Ui.CampaignText.StageStrip(sim, camp.Id, plan, tr));
        Assert.Equal("ui.stage.goal.siege", Game.Ui.CampaignText.StageGoal(sim, camp.Id, plan, tr));
        Assert.Equal("ui.stage.goal.done", Game.Ui.CampaignText.StageGoal(sim, camp.Id, plan with { Stage = CampaignStage.Done }, tr));
        foreach (CampaignStage stage in new[] { CampaignStage.Scouting, CampaignStage.Preparation, CampaignStage.Storm, CampaignStage.Hall })
        {
            Assert.NotEmpty(Game.Ui.CampaignText.StageGoal(sim, camp.Id, plan with { Stage = stage }, tr));
        }

        Assert.Equal("ui.mockup.none", Game.Ui.CampaignText.Mockup(null, tr));
        Assert.Contains("ui.mockup.more.2", Game.Ui.CampaignText.Mockup(Mockup(sim, camp.Id), tr), StringComparison.Ordinal);
        sim.World!.Factions.Intel.Set(Record(sim, camp.Id) with { GateLevel = 1, WallLevel = 1, Cauldron = true, Shooters = 6, Looks = 3 });
        string mockup = Game.Ui.CampaignText.Mockup(Mockup(sim, camp.Id), tr);
        Assert.Contains("ui.mockup.cauldron", mockup, StringComparison.Ordinal);
        Assert.DoesNotContain("ui.mockup.more", mockup, StringComparison.Ordinal);
        CampaignAdvice advice = CampaignPlanRules.Advise(sim, camp.Id, soldiers)!;
        string none = Game.Ui.CampaignText.Advice(sim, advice, WagonSize.None, tr);
        Assert.StartsWith("ui.take.title: ✗ ui.take.ram", none, StringComparison.Ordinal);
        Assert.Contains("✗ ui.target.wagon.", none, StringComparison.Ordinal);
        Assert.Contains("✓ ui.target.wagon.", Game.Ui.CampaignText.Advice(sim, advice, WagonSize.Large, tr), StringComparison.Ordinal);
        Assert.Empty(Game.Ui.CampaignText.Advice(sim, null, WagonSize.Large, tr));
        foreach (string item in new[] { CampaignPlanRules.ScoutItem, CampaignPlanRules.RamItem, CampaignPlanRules.MantletsItem, CampaignPlanRules.MoreFightersItem,
                     CampaignPlanRules.CauldronItem, "engine", "cauldron_weak", "tip" })
        {
            tr("ui.take." + item);
        }

        foreach (string key in new[] { "ui.stage.tip", "ui.stage.hall", "ui.stage.event.met", "ui.target.regiments", "ui.target.regiment", "ui.target.regiments.tip",
                     "ui.target.engines", "ui.target.engines.none", "ui.hero.deed.campaign_stage", "ui.mockup.more.3", "ui.mockup.weak", "ui.mockup.engines" })
        {
            tr(key);
        }

        var watcher = new Game.Cinema.MomentWatcher();
        watcher.Collect(sim, []);
        sim.World.AddCampaignEvent(sim.Tick, CampaignEventKind.StageMet, camp.Id, "storm", -1, 20);
        var moments = new List<Game.Cinema.Moment>();
        watcher.Collect(sim, moments);
        Game.Cinema.Moment met = Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.CampaignStage);
        Assert.Equal(("storm", 20), (met.Reason, met.Amount));
        Game.Cinema.MomentCard card = Game.Cinema.MomentText.For(met, "village", 100, Core.Tests.Sim.SimTestData.Real);
        tr(card.Herald!.Key);
        tr(card.Chronicle!.Key);
        Game.Cinema.CinemaFile cinema = Game.Cinema.CinemaFile.Parse(File.ReadAllText(Path.Combine(Core.Tests.Content.TestPaths.Root, "data", "ui", "cinema.json")));
        Assert.Equal(1, cinema.LevelOf(Game.Cinema.MomentKind.CampaignStage));
    }

    private static CampMockup Mockup(Simulation sim, int camp) => Assert.IsType<CampMockup>(CampaignPlanRules.MockupOf(sim, camp));

    // A new game as CampaignTestWorld's, and a scout's report of the camp: the first look.
    private static (Simulation Sim, EntityId Storage, SettlementRecord Camp, List<EntityId> Soldiers) NewGame(int guards, int food = 400)
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, List<EntityId> soldiers) = CampaignTestWorld.NewGame(guards, food: food);
        Assert.Null(CampaignPlanRules.MockupOf(sim, camp.Id) is { Detail: > 0 } ? "seen" : null);
        sim.World!.Factions.Intel.Look(sim, Assert.IsType<IntelRecord>(Scouting.Look(sim, camp)), newLook: true);
        return (sim, storage, camp, soldiers);
    }

    private static IntelRecord Record(Simulation sim, int camp)
    {
        Assert.True(sim.World!.Factions.Intel.TryGet(FactionIds.Player, camp, out IntelRecord record));
        return record;
    }

    private static void SetLooks(Simulation sim, int camp, int looks) => sim.World!.Factions.Intel.Set(Record(sim, camp) with { Looks = looks });

    // The save records compare their lists by items.
    private sealed class DtoComparer : IEqualityComparer<CampaignPlanDto>
    {
        public bool Equals(CampaignPlanDto? x, CampaignPlanDto? y) =>
            x is not null && y is not null && x.Stage == y.Stage && x.Met.SequenceEqual(y.Met) && x.Missed.SequenceEqual(y.Missed) && x.Glory == y.Glory;

        public int GetHashCode(CampaignPlanDto obj) => obj.Stage.GetHashCode(StringComparison.Ordinal);
    }
}
