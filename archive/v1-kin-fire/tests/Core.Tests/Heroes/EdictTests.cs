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
/// The chief's decrees (wave 5b, ADR 0027; `04_critic.md` К28; step 2 wave 2.4b, CUT-08): two permanent toggles with a price a day,
/// switched on from a finished center (the first day paid at once), paid every morning after the wages and switched off by a morning
/// the treasury cannot pay; off is free. While on their effects act through the talents' parameters (newcomers, drill, militia). The
/// feast of a new era (wave 4b, Г9) is held once per era, paid at once and in force for its hours, in a loaded game too.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class EdictTests
{
    private static ChiefBalanceDef Chief => SimTestData.Real.Chief;

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void TheDecreesAreTwoTogglesWithAGoldADayAndTheFeastOfAnEraIsItsOwn()
    {
        Assert.Equal(["call_wanderers", "martial_law"], Chief.Edicts.Select(e => e.Id));
        Assert.Equal((20, 10), (Chief.EdictOf("call_wanderers")!.GoldPerDay, Chief.EdictOf("martial_law")!.GoldPerDay));
        Assert.Equal([(TalentEffects.ArrivalPeople, 1)], Chief.EdictOf("call_wanderers")!.Effects.Select(e => (e.Kind, e.Value)));
        Assert.Equal(
            [(TalentEffects.MilitiaShare, 150), (TalentEffects.MilitiaAttack, 1), (TalentEffects.MilitiaDefense, 1)],
            Chief.EdictOf("martial_law")!.Effects.Select(e => (e.Kind, e.Value))); // its price is the gold a day, no tax cut
        Assert.Null(Chief.EdictOf("nap"));
        Assert.Null(Chief.EdictOf(EraFeastDef.Id)); // the feast is no toggle
        Assert.Equal((40, 48), (Chief.EraFeast.Gold, Chief.EraFeast.Hours));
        Assert.Equal([(TalentEffects.ArrivalPeople, 1), (TalentEffects.BuildPermille, 250)], Chief.EraFeast.Effects.Select(e => (e.Kind, e.Value)));
        Assert.Equal(Enum.GetValues<EdictRefusal>().Length, Enum.GetValues<EdictRefusal>().Select(EdictRules.RefusalName).Distinct().Count());

        Assert.Empty(Chief.CheckConsistency());
        Assert.NotEmpty((Chief with { Edicts = [.. Chief.Edicts, Chief.Edicts[0]] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Edicts = [new EdictDef("idle", 5, [])] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Edicts = [Chief.Edicts[0] with { Id = EraFeastDef.Id }] }).CheckConsistency());
        Assert.NotEmpty((Chief with { EraFeast = Chief.EraFeast with { Effects = [] } }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void ADecreeOnPaysItsFirstDayAndEveryMorningActsUntilLiftedAndOffIsFree()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 100;
        int wanted = Arrivals.ComputeOdds(sim).Wanted;
        Assert.Equal(EdictRefusal.None, EdictRules.Check(sim, "call_wanderers"));

        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Step();
        Assert.Equal(["call_wanderers"], world.Chief.Edicts);
        Assert.Equal(80, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictIssued && e.Name == "call_wanderers" && e.Amount == 20);
        Assert.Equal((1, 1), (ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPeople)));
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        Assert.Equal((1, 0, wanted + 1), (odds.EdictPeople, odds.TalentPeople, odds.Wanted));
        Assert.Equal(EdictRefusal.InForce, EdictRules.Check(sim, "call_wanderers"));
        Assert.Equal((20, 20), (EdictRules.GoldPerDay(sim), DailyBalance.Of(sim).Edicts));
        Assert.Equal(DailyBalance.Of(sim).Tax - DailyBalance.Of(sim).Wages - 20, DailyBalance.Of(sim).Net);
        Assert.False(world.Chief.IsDefault);

        // Every morning, after the tax and the wages, the decree takes its gold; nothing between the mornings.
        for (int day = 0; day < 2; day++)
        {
            StepToDayStart(sim, out int before, out int tax, out int wages);
            Assert.Equal(before + tax - wages - 20, world.Treasury);
            Assert.True(EdictRules.IsOn(sim, "call_wanderers"));
        }

        int gold = world.Treasury;
        sim.Step(10);
        Assert.Equal(gold, world.Treasury);

        // Off is free and immediate; off again changes nothing and is no refusal.
        sim.Enqueue(new SetEdictCommand("call_wanderers", false));
        sim.Step();
        Assert.Empty(world.Chief.Edicts);
        Assert.Equal(gold, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictEnded && e.Name == "call_wanderers" && e.Reason.Length == 0);
        Assert.Equal((0, 0), (ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), EdictRules.GoldPerDay(sim)));
        Assert.True(world.Chief.IsDefault);
        int events = world.ChiefEvents.Count;
        sim.Enqueue(new SetEdictCommand("call_wanderers", false));
        sim.Step();
        Assert.Equal(events, world.ChiefEvents.Count);
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void AMorningTheTreasuryCannotPaySwitchesTheDecreeOffWithoutDebt()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 45;
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Step();
        Assert.Equal(["call_wanderers", "martial_law"], world.Chief.Edicts); // data order, not the order of the switches
        Assert.Equal(15, world.Treasury);

        // The first in data order cannot be paid: off, with the reason; the next one still is.
        StepToDayStart(sim, out int before, out int tax, out int wages);
        int left = before + tax - wages;
        Assert.True(left is >= 10 and < 20, $"{left} gold at the morning");
        Assert.Equal(["martial_law"], world.Chief.Edicts);
        Assert.Equal(left - 10, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictEnded && e.Name == "call_wanderers" && e.Reason == EdictRules.UnpaidReason);

        // The next morning the last one goes the same way; the treasury never goes below nothing.
        StepToDayStart(sim, out before, out tax, out wages);
        Assert.Equal(before + tax - wages >= 10 ? ["martial_law"] : [], world.Chief.Edicts);
        Assert.True(world.Treasury >= 0);
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    public void ADecreeIsRefusedWithoutACenterGoldOrKnownNameAndARefusalChangesNothing()
    {
        Simulation bare = NewGame();
        bare.World!.Treasury = 100;
        Assert.Equal(EdictRefusal.NoCenter, EdictRules.Check(bare, "martial_law"));
        Assert.Equal(EdictRefusal.Unknown, EdictRules.Check(bare, "nap"));

        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 15;
        Assert.Equal(EdictRefusal.NoGold, EdictRules.Check(sim, "call_wanderers"));
        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Enqueue(new SetEdictCommand("nap", true));
        sim.Enqueue(new SetEdictCommand("nap", false));
        sim.Enqueue(new HoldFeastCommand());
        sim.Step();
        Assert.Equal(["martial_law"], world.Chief.Edicts);
        Assert.Equal(5, world.Treasury);
        string[] refused = [.. world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.Refused).Select(e => e.Name + ":" + e.Reason)];
        Assert.Equal(["set_edict:no_gold", "set_edict:in_force", "set_edict:unknown", "set_edict:unknown", "hold_feast:feast_closed"], refused);
    }

    [Fact]
    [Trait("Req", "FR-TECH-05")]
    [Trait("Req", "FR-ECO-06")]
    public void MartialLawDrillsFasterAndCallsMoreMilitiaOnlyWhileOnAndLeavesTheTaxAlone()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 100;
        Build(sim, "house");
        for (int i = 0; i < 4; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        int tax = FoodSupply.TaxPerDay(sim);
        int militia = Core.Raids.AlarmRules.QuoteMilitia(sim).Cap;
        Assert.True(tax > 0);
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Step();
        Assert.Equal((0, 1, 1), (ChiefRules.Effect(sim, TalentEffects.RegimentStars), ChiefRules.Effect(sim, TalentEffects.MilitiaAttack), ChiefRules.Effect(sim, TalentEffects.MilitiaDefense))); // step 4 wave 4.6: no drill any more
        Assert.Equal(150, ChiefRules.Effect(sim, TalentEffects.MilitiaShare));
        Assert.Equal(tax, FoodSupply.TaxPerDay(sim)); // step 2 wave 2.4b: the price is the gold a day
        Assert.True(Core.Raids.AlarmRules.QuoteMilitia(sim).Cap >= militia);

        sim.Enqueue(new SetEdictCommand("martial_law", false));
        sim.Step();
        Assert.Equal((0, 0), (ChiefRules.Effect(sim, TalentEffects.MilitiaAttack), ChiefRules.Effect(sim, TalentEffects.MilitiaShare)));
        Assert.Equal(militia, Core.Raids.AlarmRules.QuoteMilitia(sim).Cap);
    }

    // Wave 4b (Г9, «пир эпохи»): at a new era the chief may hold its feast, once per era, beside the decrees that are on.
    [Fact]
    [Trait("Req", "FR-TECH-05")]
    [Trait("Req", "FR-TECH-03")]
    public void TheFeastOfANewEraIsHeldOncePerEraBesideTheDecrees()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 1000;
        JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.Fill(sim, storage, "bread", 400);
        Assert.False(EdictRules.EraFeastOpen(sim)); // the first era is no change
        Assert.Equal(EdictRefusal.FeastClosed, EdictRules.CheckFeast(sim));
        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Step();

        // The village: the feast is open, past both decrees that are on.
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        Assert.True(EdictRules.EraFeastOpen(sim));
        Assert.Equal(EdictRefusal.None, EdictRules.CheckFeast(sim));
        int gold = world.Treasury;
        sim.Enqueue(new HoldFeastCommand());
        sim.Step();
        long until = sim.Tick + (48 * EdictRules.TicksPerHour(sim));
        Assert.Equal(gold - 40, world.Treasury);
        Assert.Equal(until, world.Chief.FeastUntilTick);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictIssued && e.Name == EraFeastDef.Id && e.Reason == EdictRules.EraFeastReason && e.Amount == 48);
        Assert.Equal(2, world.EraFeast.FeastedEraOrder);
        Assert.False(EdictRules.EraFeastOpen(sim));
        Assert.Equal(EdictRefusal.InForce, EdictRules.CheckFeast(sim));
        Assert.Equal((2, 250), (ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.Effect(sim, TalentEffects.BuildPermille)));
        Assert.Equal(2, ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPeople)); // the call and the feast

        // The last tick in force, then the end: the effects go in that very tick; this era's feast was held.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, until - 1);
        Assert.Equal(250, ChiefRules.Effect(sim, TalentEffects.BuildPermille));
        sim.Step();
        Assert.Equal((1, 0), (ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.Effect(sim, TalentEffects.BuildPermille)));
        Assert.Equal(-1, world.Chief.FeastUntilTick);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.EdictEnded && e.Name == EraFeastDef.Id);
        Assert.Equal(EdictRefusal.FeastClosed, EdictRules.CheckFeast(sim));

        // The town opens the next feast.
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        Assert.Equal(EdictRefusal.None, EdictRules.CheckFeast(sim));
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
        Assert.DoesNotContain("\"feastUntil\"", Json(sim), StringComparison.Ordinal);
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        sim.Enqueue(new HoldFeastCommand());
        sim.Step();
        Assert.Contains("\"eraFeast\": \"village\"", Json(sim), StringComparison.Ordinal);
        Assert.Contains("\"feastUntil\"", Json(sim), StringComparison.Ordinal);

        Simulation copy = Core.Tests.War.SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(world.EraFeast.FeastedEraOrder, copy.World!.EraFeast.FeastedEraOrder);
        Assert.Equal(world.Chief.FeastUntilTick, copy.World.Chief.FeastUntilTick);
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
    public void AGameLoadedWhileTheFeastIsInForceEndsItInTheSameTickAsTheRun()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        sim.World!.Treasury = 100;
        sim.World.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        sim.Enqueue(new HoldFeastCommand());
        sim.Step();
        long until = sim.World.Chief.FeastUntilTick;
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, until - 1);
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

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void AGameLoadedWithADecreeOnPaysTheSameMorningsAsTheRun()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        sim.World!.Treasury = 100;
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Step();
        long tpd = sim.Calendar.TicksPerDay;
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, (((sim.Tick / tpd) + 1) * tpd) - 1);

        Simulation restored = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;
        Assert.Equal(sim.World.Chief.Edicts, restored.World!.Chief.Edicts);
        int gold = sim.World.Treasury;
        for (int i = 0; i < 3; i++)
        {
            sim.Step();
            restored.Step();
            Assert.Equal(sim.World.Treasury, restored.World.Treasury);
            Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.True(restored.World.Treasury < gold); // the morning was paid in both
    }

    // Steps to the first tick of the next day; the treasury, the tax and the wages just before it.
    private static void StepToDayStart(Simulation sim, out int before, out int tax, out int wages)
    {
        long tpd = sim.Calendar.TicksPerDay;
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, (((sim.Tick / tpd) + 1) * tpd) - 1);
        before = sim.World!.Treasury;
        tax = FoodSupply.TaxPerDay(sim);
        wages = FoodSupply.WagesPerDay(sim);
        sim.Step();
    }
}
