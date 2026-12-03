using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Heroes;

/// <summary>
/// The chief's decrees (wave 5b, ADR 0027; `04_critic.md` К28, plan раздел 7 К26–К31): a price from the treasury, hours in force and
/// hours of rest, at most two at once, proclaimed from a finished center; while in force their effects act through the talents'
/// parameters (arrival chance, building speed, drill, militia, tax, sight, banner) and end exactly at their tick, in a loaded game
/// too.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class EdictTests
{
    private static ChiefBalanceDef Chief => SimTestData.Real.Chief;

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void TheDecreesHaveTheAgreedPricesHoursAndEffects()
    {
        Assert.Equal(2, Chief.EdictsInForce);
        Assert.Equal(["feast", "call_wanderers", "martial_law", "watch"], Chief.Edicts.Select(e => e.Id));
        EdictDef feast = Chief.EdictOf("feast")!;
        Assert.Equal((40, 48, 168), (feast.Gold, feast.Hours, feast.RestHours));
        Assert.All(Chief.Edicts, e => Assert.NotEmpty(e.Effects));
        Assert.Contains(Chief.EdictOf("martial_law")!.Effects, e => e is { Kind: TalentEffects.TaxPerResident, Value: < 0 }); // a visible price
        Assert.Null(Chief.EdictOf("nap"));
        Assert.Equal(EdictRules.RefusalNames.Count, Enum.GetValues<EdictRefusal>().Length);

        Assert.NotEmpty((Chief with { Edicts = [.. Chief.Edicts, Chief.Edicts[0]] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Edicts = [new EdictDef("idle", 0, 1, 0, [])] }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void ADecreeIsPaidActsWhileInForceThenRestsAndCanBeProclaimedAgain()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 100;
        JobTestWorld.SpawnIdle(sim, "farmer"); // somebody lives here, fed: the week of the decree's rest is no ruin
        JobTestWorld.Fill(sim, storage, "bread", 200);
        int wanted = Arrivals.ComputeOdds(sim).Wanted;
        Assert.Equal(EdictRefusal.None, EdictRules.Check(sim, "feast"));

        sim.Enqueue(new IssueEdictCommand("feast"));
        sim.Step();
        EdictRecord record = Assert.Single(world.Chief.Edicts);
        long perHour = EdictRules.TicksPerHour(sim);
        Assert.Equal(("feast", sim.Tick, sim.Tick + (48 * perHour)), (record.Edict, record.StartTick, record.UntilTick));
        Assert.Equal(60, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictIssued && e.Name == "feast" && e.Amount == 48);
        Assert.Equal((1, 250), (ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.Effect(sim, TalentEffects.BuildPermille)));
        Assert.Equal(1, ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPeople));
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        Assert.Equal((1, 0), (odds.EdictPeople, odds.TalentPeople)); // step 2, wave 2.3a: one more newcomer a morning, the decree's
        Assert.Equal(wanted + 1, odds.Wanted);
        Assert.Equal(EdictRefusal.InForce, EdictRules.Check(sim, "feast"));
        Assert.Equal(1, EdictRules.InForceCount(sim));
        Assert.False(world.Chief.IsDefault);

        // The last tick in force, then the end: the effects go in that very tick, the decree rests.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, record.UntilTick - 1);
        Assert.Equal(1, ChiefRules.Effect(sim, TalentEffects.ArrivalPeople));
        sim.Step();
        Assert.Equal(record.UntilTick, sim.Tick);
        Assert.Equal((0, 0), (ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPeople)));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictEnded && e.Name == "feast");
        Assert.Equal(EdictRefusal.Resting, EdictRules.Check(sim, "feast"));
        Assert.Equal(record.UntilTick + (168 * perHour), EdictRules.RestUntil(sim, record));

        // The rest is over: the record goes and the decree can be proclaimed again.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, EdictRules.RestUntil(sim, record));
        Assert.Empty(world.Chief.Edicts);
        Assert.Equal(EdictRefusal.None, EdictRules.Check(sim, "feast"));
        Assert.True(world.Chief.IsDefault);
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void ADecreeIsRefusedWithoutACenterGoldOrRoomAndARefusalChangesNothing()
    {
        Simulation bare = NewGame();
        bare.World!.Treasury = 100;
        Assert.Equal(EdictRefusal.NoCenter, EdictRules.Check(bare, "watch"));
        Assert.Equal(EdictRefusal.Unknown, EdictRules.Check(bare, "nap"));

        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 30;
        Assert.Equal(EdictRefusal.NoGold, EdictRules.Check(sim, "feast"));
        sim.Enqueue(new IssueEdictCommand("feast"));
        sim.Enqueue(new IssueEdictCommand("martial_law"));
        sim.Enqueue(new IssueEdictCommand("watch"));
        sim.Enqueue(new IssueEdictCommand("call_wanderers"));
        sim.Enqueue(new IssueEdictCommand("nap"));
        sim.Step();
        Assert.Equal(["martial_law", "watch"], world.Chief.Edicts.Select(e => e.Edict));
        Assert.Equal(10, world.Treasury);
        string[] refused = [.. world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.Refused && e.Name == IssueEdictCommand.KindName).Select(e => e.Reason)];
        Assert.Equal(["no_gold", "limit", "unknown"], refused);

        // Both talents and decrees count: the watch's banner reaches 10 tiles, the banner talent's 6 do not lower it.
        Assert.Equal(10, ChiefRules.Effect(sim, TalentEffects.BannerRadius));
        Assert.Equal(6, ChiefRules.Bonus(sim).Sight);
        ChiefRules.AddFame(sim, Chief.LevelFame[1], ChiefDeeds.Raid);
        sim.Enqueue(new ChooseTalentCommand("warlord_banner"));
        sim.Step();
        Assert.Equal(10, ChiefRules.Effect(sim, TalentEffects.BannerRadius));
        Assert.True(ChiefRules.Effect(sim, TalentEffects.BannerDefense) > 2);
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    [Trait("Req", "FR-ECO-06")]
    public void MartialLawDrillsFasterCallsMoreMilitiaAndTakesTaxButNeverBelowNothing()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        Build(sim, "house");
        for (int i = 0; i < 4; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        int tax = FoodSupply.TaxPerDay(sim);
        int militia = Core.Raids.AlarmRules.QuoteMilitia(sim).Cap;
        Assert.True(tax > 0);
        sim.Enqueue(new IssueEdictCommand("martial_law"));
        sim.Step();
        Assert.Equal(2, ChiefRules.Effect(sim, TalentEffects.TrainCycles));
        Assert.Equal(Math.Max(0, tax - 2), FoodSupply.TaxPerDay(sim)); // half a coin less from each of the four payers
        Assert.True(Core.Raids.AlarmRules.QuoteMilitia(sim).Cap >= militia);
        world.Chief.EdictList.Add(new EdictRecord("feast", sim.Tick, sim.Tick + 10)); // a second levy cut cannot push the tax below 0
        ChiefRules.AddFame(sim, 0, ChiefDeeds.Raid);
        Assert.True(FoodSupply.TaxPerDay(sim) >= 0);
    }

    // Wave 4b (Г9, «пир эпохи»): at a new era the feast comes out of turn — past its rest and the limit — once per era.
    [Fact]
    [Trait("Req", "FR-TECH-05")]
    [Trait("Req", "FR-TECH-03")]
    public void TheFeastOfANewEraComesOutOfTurnOncePerEra()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 1000;
        JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.Fill(sim, storage, "bread", 400);
        Assert.True(Chief.EdictOf("feast")!.EraFeast);
        Assert.DoesNotContain(Chief.Edicts, e => e.EraFeast && e.Id != "feast");
        Assert.False(EdictRules.EraFeastOpen(sim)); // the first era is no change

        sim.Enqueue(new IssueEdictCommand("feast"));
        sim.Step();
        EdictRecord first = Assert.Single(world.Chief.Edicts);
        Assert.True(world.EraFeast.IsDefault);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, first.UntilTick);
        Assert.Equal(EdictRefusal.Resting, EdictRules.Check(sim, "feast"));
        sim.Enqueue(new IssueEdictCommand("martial_law"));
        sim.Enqueue(new IssueEdictCommand("watch"));
        sim.Step();
        Assert.Equal(EdictRefusal.Limit, EdictRules.Check(sim, "call_wanderers"));

        // The village: the resting feast comes again at once, past the two decrees in force.
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        Assert.True(EdictRules.EraFeastOpen(sim));
        Assert.Equal(EdictRefusal.None, EdictRules.Check(sim, "feast"));
        Assert.Equal(EdictRefusal.Limit, EdictRules.Check(sim, "call_wanderers")); // the others wait their turn
        int gold = world.Treasury;
        sim.Enqueue(new IssueEdictCommand("feast"));
        sim.Step();
        Assert.Equal(gold - Chief.EdictOf("feast")!.Gold, world.Treasury);
        EdictRecord feast = world.Chief.Edicts.Single(e => e.Edict == "feast");
        Assert.Equal(sim.Tick, feast.StartTick);
        Assert.Equal(3, EdictRules.InForceCount(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictIssued && e.Name == "feast" && e.Reason == EdictRules.EraFeastReason);
        Assert.Equal(2, world.EraFeast.FeastedEraOrder);
        Assert.False(EdictRules.EraFeastOpen(sim));
        Assert.Equal(EdictRefusal.InForce, EdictRules.Check(sim, "feast"));

        // Once per era: after it ends it rests as always; the town opens the next feast.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, feast.UntilTick);
        Assert.Equal(EdictRefusal.Resting, EdictRules.Check(sim, "feast"));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        Assert.Equal(EdictRefusal.None, EdictRules.Check(sim, "feast"));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheFeastOfAnEraIsSavedOnlyOnceHeldAndLoadsAlike()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 100;
        string Json(Simulation s) => System.Text.Encoding.UTF8.GetString(Core.Save.SaveGame.ToBytes(s, new Core.Save.SaveWriteOptions(Indented: true)));
        Assert.DoesNotContain("\"eraFeast\"", Json(sim), StringComparison.Ordinal);
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        sim.Enqueue(new IssueEdictCommand("feast"));
        sim.Step();
        Assert.Contains("\"eraFeast\": \"village\"", Json(sim), StringComparison.Ordinal);

        Simulation copy = Core.Tests.War.SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(world.EraFeast.FeastedEraOrder, copy.World!.EraFeast.FeastedEraOrder);
        Assert.False(EdictRules.EraFeastOpen(copy));
        sim.Step(5);
        copy.Step(5);
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        byte[] broken = System.Text.Encoding.UTF8.GetBytes(Json(sim).Replace("\"eraFeast\": \"village\"", "\"eraFeast\": \"empire\"", StringComparison.Ordinal));
        Core.Save.SaveLoadResult loaded = Core.Save.SaveGame.Read(broken, sim.Content);
        Assert.Equal(Core.Save.SaveErrorKind.InvalidState, loaded.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void AGameLoadedWhileADecreeIsInForceEndsItInTheSameTickAsTheRun()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        sim.World!.Treasury = 100;
        sim.Enqueue(new IssueEdictCommand("call_wanderers"));
        sim.Step();
        EdictRecord record = sim.World.Chief.Edicts[0];
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, record.UntilTick - 1);
        Assert.Equal(1, ChiefRules.Effect(sim, TalentEffects.ArrivalPeople)); // the cache is warm in the run

        Simulation restored = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;
        for (int i = 0; i < 3; i++)
        {
            sim.Step();
            restored.Step();
            Assert.Equal(ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.Effect(restored, TalentEffects.ArrivalPeople));
            Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.Equal(0, ChiefRules.Effect(restored, TalentEffects.ArrivalPeople));
    }
}
