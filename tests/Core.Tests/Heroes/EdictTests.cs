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
        int arrival = Arrivals.ComputeOdds(sim).Points;
        Assert.Equal(EdictRefusal.None, EdictRules.Check(sim, "feast"));

        sim.Enqueue(new IssueEdictCommand("feast"));
        sim.Step();
        EdictRecord record = Assert.Single(world.Chief.Edicts);
        long perHour = EdictRules.TicksPerHour(sim);
        Assert.Equal(("feast", sim.Tick, sim.Tick + (48 * perHour)), (record.Edict, record.StartTick, record.UntilTick));
        Assert.Equal(60, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictIssued && e.Name == "feast" && e.Amount == 48);
        Assert.Equal((10, 250), (ChiefRules.Effect(sim, TalentEffects.ArrivalPoints), ChiefRules.Effect(sim, TalentEffects.BuildPermille)));
        Assert.Equal(10, ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPoints));
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        Assert.Equal((10, 0), (odds.EdictPoints, odds.FamePoints)); // the decree's term, not the fame's
        Assert.Equal(arrival + 10, odds.Points);
        Assert.Equal(EdictRefusal.InForce, EdictRules.Check(sim, "feast"));
        Assert.Equal(1, EdictRules.InForceCount(sim));
        Assert.False(world.Chief.IsDefault);

        // The last tick in force, then the end: the effects go in that very tick, the decree rests.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, record.UntilTick - 1);
        Assert.Equal(10, ChiefRules.Effect(sim, TalentEffects.ArrivalPoints));
        sim.Step();
        Assert.Equal(record.UntilTick, sim.Tick);
        Assert.Equal((0, 0), (ChiefRules.Effect(sim, TalentEffects.ArrivalPoints), ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPoints)));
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
        Assert.Equal(20, ChiefRules.Effect(sim, TalentEffects.ArrivalPoints)); // the cache is warm in the run

        Simulation restored = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;
        for (int i = 0; i < 3; i++)
        {
            sim.Step();
            restored.Step();
            Assert.Equal(ChiefRules.Effect(sim, TalentEffects.ArrivalPoints), ChiefRules.Effect(restored, TalentEffects.ArrivalPoints));
            Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.Equal(0, ChiefRules.Effect(restored, TalentEffects.ArrivalPoints));
    }
}
