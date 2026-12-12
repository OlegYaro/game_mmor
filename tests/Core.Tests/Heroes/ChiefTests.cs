using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Heroes.HeroTestWorld;

namespace Core.Tests.Heroes;

/// <summary>
/// The hero as chief (wave 5a, ADR 0026; 03_plan §2.H, раздел 7 К19, К32): one scale, fame (= experience), from the deeds of the
/// settlement; its thresholds give the levels; a level adds Attack, Defense and health and the choice of one talent of two from
/// the branches in turn; talents act through the parameters Core already has; the title is the era.
/// </summary>
public sealed class ChiefTests
{
    private static ChiefBalanceDef Chief => SimTestData.Real.Chief;

    private static DefId Id(Simulation sim, string id) => sim.Content.TryGetId(id, out DefId found) ? found : throw new KeyNotFoundException(id);

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    public void TheChiefDataHasTheAgreedValues()
    {
        Assert.Empty(Chief.CheckConsistency());
        Assert.Equal([0, 20, 60, 150, 230, 330, 460, 610, 800], Chief.LevelFame);
        Assert.Equal(9, Chief.MaxLevel);
        Assert.Equal(["warlord", "steward", "wanderer"], Chief.Branches);
        Assert.Equal((3, 40, 30, 3), (Chief.Fame.ResidentArrived, Chief.Fame.RaidRepelled, Chief.Fame.PlaceTaken, Chief.Fame.PointOpened));
        Assert.Equal(12, SimTestData.Real.Talents.Count);
        Assert.All(Chief.Branches, b => Assert.Equal([1, 2, 3, 4], SimTestData.Real.Talents.Where(t => t.Branch == b).Select(t => t.Rank)));
        Assert.Equal(14, SimTestData.Real.Gear.Count);
        Assert.Equal((200, 3), (SimTestData.Real.Hero.GatherPermille, SimTestData.Real.Hero.FoundingDays)); // К19: the chief is no woodcutter after the founding
        Assert.Equal(240, SimTestData.Real.Factions.PlayerRaidFighters); // К32: the soldiers there are, a ceiling (step 4, wave 4.4 Р12: 24 / 48 / 120 / 240 by era)
        Assert.Equal([4, 30, 70], SimTestData.Real.Eras.Take(3).Select(e => e.PopulationCap!.Value));
        Assert.Null(SimTestData.Real.Eras[^1].PopulationCap);

        // A shape the levels cannot use is rejected.
        Assert.NotEmpty((Chief with { LevelFame = [5, 10] }).CheckConsistency());
        Assert.NotEmpty((Chief with { LevelFame = [0, 10, 10] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Branches = ["warlord"] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Branches = ["warlord", "warlord"] }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    public void FameFromTheDeedsGivesTheLevelsAndTheirGainsAndNeverFalls()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.Equal((0, 1, 20), (ChiefRules.Fame(sim), ChiefRules.Level(sim), ChiefRules.FameForNext(sim)));
        Assert.Equal(default, ChiefRules.Bonus(sim));
        Assert.True(world.Chief.IsDefault);

        ChiefRules.OnDeed(sim, ChiefDeeds.Raid);
        Assert.Equal((40, 2), (ChiefRules.Fame(sim), ChiefRules.Level(sim)));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.Raid && e.Amount == 40);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.LevelUp && e.Amount == 2);

        // Several thresholds at once: an event for each level.
        ChiefRules.AddFame(sim, 300, ChiefDeeds.Place);
        Assert.Equal(6, ChiefRules.Level(sim));
        Assert.Equal([2, 3, 4, 5, 6], world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.LevelUp).Select(e => e.Amount));
        Assert.Equal(new HeroBonus(5, 5, 50, 0, 0), ChiefRules.Bonus(sim));
        Assert.Equal(HeroOf(sim).Health + 50, Combatants.MaxHp(sim, Hero(sim)));
        Assert.Equal(5, ChiefRules.PendingChoices(sim));

        // Every deed of the data counts; nothing for 0, and fame never falls.
        foreach (string deed in new[] { ChiefDeeds.Resident, ChiefDeeds.Place, ChiefDeeds.Point, ChiefDeeds.CampPlundered, ChiefDeeds.CampDestroyed })
        {
            int before = ChiefRules.Fame(sim);
            ChiefRules.OnDeed(sim, deed);
            Assert.True(ChiefRules.Fame(sim) > before, deed);
        }

        int fame = ChiefRules.Fame(sim);
        ChiefRules.AddFame(sim, 0, ChiefDeeds.Raid);
        ChiefRules.AddFame(sim, -5, ChiefDeeds.Raid);
        Assert.Equal(fame, ChiefRules.Fame(sim));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChiefRules.OnDeed(sim, "nap"));

        // The top: no next threshold.
        ChiefRules.AddFame(sim, 10_000, ChiefDeeds.Raid);
        Assert.Equal((9, -1), (ChiefRules.Level(sim), ChiefRules.FameForNext(sim)));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-NPC-01")]
    public void ANewcomerIsTheChiefsFameButASpawnedResidentIsNot()
    {
        Simulation sim = Core.Tests.Residents.ResidentTestWorld.NewResidentGame(Core.Tests.Residents.ResidentTestWorld.Certain);
        Core.Tests.Residents.ResidentTestWorld.Settle(sim, houses: 2);
        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(0, ChiefRules.Fame(sim));

        // The morning's newcomers (the arrival roll is certain here) each add the data's fame.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, Core.Tests.Residents.ResidentTestWorld.ArrivalTick(sim, 0));
        int arrived = sim.World!.ResidentEvents.Count(e => e.Kind == Core.Residents.ResidentEventKind.Arrived);
        Assert.True(arrived > 0);
        Assert.Equal(arrived * Chief.Fame.ResidentArrived, ChiefRules.Fame(sim));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    public void EachLevelOffersTheNextTalentOfTwoBranchesInTurnAndOnlyAnOfferIsTaken()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.Empty(ChiefRules.Offer(sim));
        sim.Enqueue(new ChooseTalentCommand("warlord_banner"));
        sim.Step();
        Assert.Empty(world.Chief.Talents);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Refused && e.Name == ChooseTalentCommand.KindName);

        ChiefRules.AddFame(sim, Chief.LevelFame[^1], ChiefDeeds.Raid);
        Assert.Equal(8, ChiefRules.PendingChoices(sim));
        Assert.Equal(["warlord_banner", "steward_tax"], ChiefRules.Offer(sim).Select(t => t.Id));
        sim.Enqueue(new ChooseTalentCommand("wanderer_eye")); // not offered
        sim.Step();
        Assert.Empty(world.Chief.Talents);

        // The choices rotate: warlord/steward, steward/wanderer, wanderer/warlord, …; the branch keeps its lowest untaken rank.
        string[] picks = ["warlord_banner", "steward_tax", "wanderer_eye", "warlord_front", "steward_builder", "wanderer_stride", "warlord_drill", "steward_granary"];
        string[][] offers = [["warlord_banner", "steward_tax"], ["steward_tax", "wanderer_eye"], ["wanderer_eye", "warlord_front"],
            ["warlord_front", "steward_builder"], ["steward_builder", "wanderer_stride"], ["wanderer_stride", "warlord_drill"],
            ["warlord_drill", "steward_granary"], ["steward_granary", "wanderer_trader"]];
        for (int i = 0; i < picks.Length; i++)
        {
            Assert.Equal(offers[i], ChiefRules.Offer(sim).Select(t => t.Id));
            sim.Enqueue(new ChooseTalentCommand(picks[i]));
            sim.Step();
            Assert.Equal(picks[i], sim.Content.Get(world.Chief.Talents[^1]).Id);
            Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.TalentChosen && e.Name == picks[i]);
        }

        // Nine levels give eight talents; none is pending at the top.
        Assert.Equal(0, ChiefRules.PendingChoices(sim));
        Assert.Empty(ChiefRules.Offer(sim));
        Assert.True(ChiefRules.Has(sim, world.Chief, "warlord_drill"));
        Assert.Null(ChiefRules.NextOf(sim, new ChiefState(), "nobody"));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    public void TheEffectsOfTheTalentsCombineByTheirKind()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.Equal((0, 1000, 1000), (ChiefRules.Effect(sim, TalentEffects.TaxPerResident), ChiefRules.Effect(sim, TalentEffects.BuyPermille),
            ChiefRules.Effect(sim, TalentEffects.SellPermille)));
        Assert.False(ChiefRules.HasEffect(sim, TalentEffects.StandInAlarm));
        Assert.Equal(100, ChiefRules.Scale(sim, TalentEffects.BuyPermille, 100, up: true));
        foreach (string talent in new[] { "wanderer_trader", "steward_granary", "warlord_front", "wanderer_eye", "wanderer_stride", "warlord_banner" })
        {
            world.Chief.TalentList.Add(Id(sim, talent));
        }

        Assert.Equal((800, 1200, 500), (ChiefRules.Effect(sim, TalentEffects.BuyPermille), ChiefRules.Effect(sim, TalentEffects.SellPermille),
            ChiefRules.Effect(sim, TalentEffects.FirewoodPermille)));
        Assert.Equal((81L, 107L, 120L), (ChiefRules.Scale(sim, TalentEffects.BuyPermille, 101, up: true), ChiefRules.Scale(sim, TalentEffects.BuyPermille, 134, up: false),
            ChiefRules.Scale(sim, TalentEffects.SellPermille, 100, up: false)));
        Assert.True(ChiefRules.HasEffect(sim, TalentEffects.StandInAlarm));
        Assert.Equal(new HeroBonus(2, 2, 0, 8, 300), ChiefRules.Bonus(sim));
        Assert.Equal(700, ChiefRules.Effect(sim, TalentEffects.TravelPermille));
        Assert.Equal(6, ChiefRules.Effect(sim, TalentEffects.BannerRadius));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChiefRules.Effect(sim, "fly"));
        Assert.Equal(0, ChiefRules.Effect(new Simulation(1, SimTestData.Real), TalentEffects.TaxPerResident));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-ECO-10")]
    public void TheStewardsTalentsAddTaxSpeedUpBuildingAndKeepTheWinterStores()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        for (int i = 0; i < 3; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        int tax = FoodSupply.TaxPerDay(sim);
        sim.World!.Chief.TalentList.Add(Id(sim, "steward_tax"));
        Assert.Equal(tax + 1, FoodSupply.TaxPerDay(sim)); // half a coin a payer: 3 × 500 ‰, rounded down
        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal((tax * 4 / 3) + 2, FoodSupply.TaxPerDay(sim));

        // The builder takes half a tick more a tick off the player's sites: a house goes up in two thirds of the time.
        int plain = BuildTicksOf(SimTestData.Real, withBuilder: false);
        int fast = BuildTicksOf(SimTestData.Real, withBuilder: true);
        Assert.InRange(fast, (plain * 2 / 3) - 2, (plain * 2 / 3) + 2);
    }

    // Ticks a house needs from its order to active, with or without the builder's talent.
    private static int BuildTicksOf(ContentCatalog content, bool withBuilder)
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(content);
        if (withBuilder)
        {
            sim.World!.Chief.TalentList.Add(Id(sim, "steward_builder"));
        }

        Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "house", 1);
        (int x, int y) = Core.Tests.Buildings.BuildingTestWorld.FindSpot(sim, "house");
        EntityId house = Core.Tests.Buildings.BuildingTestWorld.Place(sim, "house", x, y, give: false);
        return Core.Tests.Buildings.BuildingTestWorld.StepUntilActive(sim, house);
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-WAR-02")]
    public void TheWarlordStaysInTheAlarmAndHisBannerStrengthensTheFightersNearHim()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        EntityId guard = JobTestWorld.SpawnIdle(sim, "guard");
        FighterStats before = WeaponTiers.StatsOf(sim, guard, world.Combatants.Get(guard), 1);

        // Without the talent the hero takes shelter; the front-rank chief stays where he stands.
        Assert.True(AlarmRules.Raise(sim, AlarmReason.Manual));
        Assert.True(AlarmRules.IsHeroSheltered(world, Hero(sim)));
        AlarmRules.End(sim, "test");
        sim.Step();
        world.Chief.TalentList.Add(Id(sim, "warlord_front"));
        Assert.True(AlarmRules.Raise(sim, AlarmReason.Manual));
        Assert.False(AlarmRules.IsHeroSheltered(world, Hero(sim)));
        AlarmRules.End(sim, "test");

        // The banner: +2/+2 to the player's fighters within six tiles of the hero, nothing farther off or for the enemy.
        world.Chief.TalentList.Add(Id(sim, "warlord_banner"));
        sim.Positions.Get(guard) = sim.Positions.Get(Hero(sim));
        FighterStats near = WeaponTiers.StatsOf(sim, guard, world.Combatants.Get(guard), 1);
        Assert.Equal((before.Attack + 2, before.Defense + 2), (near.Attack, near.Defense));
        (int hx, int hy) = HeroTile(sim);
        Assert.Equal((0, 0), ChiefRules.BannerOf(sim, hx + 7, hy));
        Assert.Equal((2, 2), ChiefRules.BannerOf(sim, hx + 6, hy - 6));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-WAR-01")]
    public void TheDrillHalvesTheTrainingAndTheHornCallsMoreOfTheMilitia()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        for (int i = 0; i < 10; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        int cap = AlarmRules.QuoteMilitia(sim).Cap;
        world.Chief.TalentList.Add(Id(sim, "warlord_horn"));
        Assert.Equal(cap + 2, AlarmRules.QuoteMilitia(sim).Cap); // 300 ‰ + 200 ‰ of ten
        Assert.Equal((1, 1), (ChiefRules.Effect(sim, TalentEffects.MilitiaAttack), ChiefRules.Effect(sim, TalentEffects.MilitiaDefense)));
        world.Chief.TalentList.Add(Id(sim, "warlord_drill"));
        Assert.Equal(1, ChiefRules.Effect(sim, TalentEffects.RegimentStars)); // step 4 wave 4.6: one star for every new regiment
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-WORLD-04")]
    public void TheWanderersEyeAndStrideReachFartherAndWalkFaster()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        (int hx, int hy) = HeroTile(sim);
        int radius = sim.Content.Fog.HeroDay;
        sim.Step();
        bool farBefore = world.Fog.IsVisible(Math.Min(world.Size - 1, hx + radius + 4), hy);
        world.Chief.TalentList.Add(Id(sim, "wanderer_eye"));
        sim.Step();
        Assert.False(farBefore);
        Assert.True(world.Fog.IsVisible(Math.Min(world.Size - 1, hx + radius + 4), hy));

        Mover mover = Mover.Idle;
        int plain = HeroRules.WalkRate(sim, sim.Content.Hero, HeroOf(sim), mover);
        world.Chief.TalentList.Add(Id(sim, "wanderer_stride"));
        Assert.Equal(plain * 13 / 10, HeroRules.WalkRate(sim, sim.Content.Hero, HeroOf(sim), mover));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-ECO-07")]
    public void ABigDealBringsFameOnceADay()
    {
        Simulation sim = NewGame();
        int big = Chief.Fame.BigDealGold;
        ChiefRules.OnDeal(sim, big - 1);
        Assert.Equal(0, ChiefRules.Fame(sim));
        ChiefRules.OnDeal(sim, big);
        ChiefRules.OnDeal(sim, big * 3);
        Assert.Equal(Chief.Fame.BigDeal * Chief.Fame.BigDealsPerDay, ChiefRules.Fame(sim));
        Residents.ResidentTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0));
        ChiefRules.OnDeal(sim, big);
        Assert.Equal(Chief.Fame.BigDeal * (Chief.Fame.BigDealsPerDay + 1), ChiefRules.Fame(sim));
    }

    [Fact]
    [Trait("Req", "FR-HERO-05")]
    [Trait("Req", "FR-ECO-07")]
    public void TheTradersTalentMovesTheCaravansPricesAndABigDealAtItIsFame()
    {
        // Step 2 wave 2.4б (CUT-12): the caravan is the only partner; the talent scales its constant prices once per deal.
        (Simulation sim, EntityId storage, _) = Core.Tests.Trade.TradeTestWorld.NewTradeTown(gold: 5000);
        int big = Chief.Fame.BigDealGold;
        int lumber = (big * 10 / 13) + 10; // sold at 13 per ten (P-270), worth more than a big deal even without the talent
        JobTestWorld.Fill(sim, storage, "lumber", lumber);
        Core.Tests.Trade.TradeTestWorld.ArriveNow(sim);
        Assert.Equal(Core.Trade.TradeRefusal.None, Core.Trade.TradeRules.Check(sim, "wood", 10, out int plainBuy));
        Assert.Equal(Core.Trade.TradeRefusal.None, Core.Trade.TradeRules.Check(sim, "lumber", -lumber, out int plainSell));
        Assert.Equal((26, lumber * 13 / 10), (plainBuy, plainSell)); // the friend's discount, no talent yet

        sim.World!.Chief.TalentList.Add(Id(sim, "wanderer_trader"));
        Assert.Equal(Core.Trade.TradeRefusal.None, Core.Trade.TradeRules.Check(sim, "wood", 10, out int buy));
        Assert.Equal(ChiefRules.Scale(sim, TalentEffects.BuyPermille, plainBuy, up: true), buy);
        Assert.True(buy < plainBuy);
        Assert.Equal(Core.Trade.TradeRefusal.None, Core.Trade.TradeRules.Check(sim, "lumber", -lumber, out int sell));
        Assert.Equal(ChiefRules.Scale(sim, TalentEffects.SellPermille, plainSell, up: false), sell);
        Assert.True(sell > plainSell);

        // A small deal is no fame; the big sale is, once.
        int fame = ChiefRules.Fame(sim);
        Assert.True(buy < big);
        Assert.Equal(buy, Assert.Single(Core.Tests.Trade.TradeTestWorld.Run(sim, new TradeCommand("wood", 10))).Gold);
        Assert.Equal(fame, ChiefRules.Fame(sim));
        Assert.Equal(sell, Assert.Single(Core.Tests.Trade.TradeTestWorld.Run(sim, new TradeCommand("lumber", -lumber))).Gold);
        Assert.Equal(fame + Chief.Fame.BigDeal, ChiefRules.Fame(sim));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    [Trait("Req", "FR-HERO-05")]
    public void TheTitleIsTheEraAndNoCenterNeedsTheChiefsLevel()
    {
        // Step 1 of the concept rework (owner's decision Р4, A1-12): the town hall asks for the village's residents, not for fame —
        // a chief without any fame builds it once four residents live in the camp.
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        Assert.Equal("camp", ChiefRules.Title(sim).Id);
        BuildingLevelDef hall = sim.Content.Get<BuildingDef>(Id(sim, "town_hall")).Levels[0];
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(new RequirementDef("population", "village"), Construction.FirstUnmetRequirement(sim, hall));
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        Assert.Equal(0, ChiefRules.Fame(sim));
        Assert.Equal(1, ChiefRules.Level(sim));
        Assert.Null(Construction.FirstUnmetRequirement(sim, hall));
        Assert.Equal("camp", ChiefRules.Title(new Simulation(1, SimTestData.Real)).Id);

        // A fame gate still works where data asks for one (the requirement kind of wave 5a stays for mods and later acts).
        InMemoryContentSource source = new();
        foreach (ContentFile file in Core.Tests.Content.TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path != "buildings/buildings.json")
            {
                source.Add(file.Path, file.Text);
                continue;
            }

            System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(file.Text)!;
            root["items"]!.AsArray().Single(i => (string?)i!["id"] == "town_hall")!["levels"]![0]!["requirements"]!.AsArray()
                .Add(new System.Text.Json.Nodes.JsonObject { ["kind"] = "hero_level", ["value"] = "hero", ["count"] = 2 });
            source.Add(file.Path, root.ToJsonString());
        }

        ContentLoadResult gated = ContentCatalog.Load(source);
        Assert.True(gated.Catalog is not null, string.Join("\n", gated.Errors));
        (Simulation fame, _) = JobTestWorld.NewSettlement(gated.Catalog);
        for (int i = 0; i < 4; i++)
        {
            JobTestWorld.SpawnIdle(fame, "farmer");
        }

        BuildingLevelDef gatedHall = fame.Content.Get<BuildingDef>(Id(fame, "town_hall")).Levels[0];
        Assert.Equal(new RequirementDef("hero_level", "hero", 2), Construction.FirstUnmetRequirement(fame, gatedHall));
        ChiefRules.AddFame(fame, Chief.LevelFame[1], ChiefDeeds.Point);
        Assert.Null(Construction.FirstUnmetRequirement(fame, gatedHall));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void AChiefInTheMiddleOfAGameSavesLoadsAndGoesOnLikeTheRun()
    {
        Simulation sim = Core.Tests.Save.SaveTestData.BuildChiefSlice();
        byte[] bytes = SaveGame.ToBytes(sim);
        Simulation restored = SaveGame.Read(bytes, SimTestData.Real).Simulation!;
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            restored.Step();
        }

        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(restored));

        // The mail shirt from the ruins is worn.
        Assert.Contains(GearRules.Worn(restored), g => g.Id == "gear_mail_shirt");
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AnInconsistentSavedChiefIsRejected()
    {
        Simulation sim = Core.Tests.Save.SaveTestData.BuildChiefSlice();
        Assert.False(Load(sim, c => c with { Fame = -1 }));
        Assert.False(Load(sim, c => c with { Talents = [.. c.Talents, c.Talents[0]] }));
        Assert.False(Load(sim, c => c with { Fame = 0 })); // two talents for level 1
        Assert.False(Load(sim, c => c with { Armory = [Id(sim, "wood")] }));
        Assert.False(Load(sim, c => c with { Wounds = [new PlaceWound(0, 0, 1)] }));
        Assert.False(Load(sim, c => c with { TrophiesGiven = 99 }));
        Assert.True(Load(sim, c => c));
    }

    // Restores the state of `sim` with its chief edited; false when the simulation rejects it.
    private static bool Load(Simulation sim, Func<ChiefSnapshot, ChiefSnapshot> edit)
    {
        SimulationState state = sim.CaptureState();
        SimulationState edited = state with { World = state.World! with { Chief = edit(state.World.Chief!) } };
        try
        {
            Simulation.Restore(SimTestData.Real, edited);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
