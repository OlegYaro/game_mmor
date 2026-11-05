using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Trade;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// Poaching specialists (M5 slice C4; FR-NPC-14, FR-FAC-04; owner's decision d2): the hero at a town's market talks a
/// specialist into moving for gold; the price grows with the poachings of the last 20 days, the town keeps its last one, gives
/// at most 2 in 10 days and gets one back every 10 days; each poaching costs −5 relation, fading; every refusal says why.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class PoachTests
{
    private static PoachingDef Poaching => SimTestData.Real.Trade.Poaching!;

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ThePriceIsSeventyPercentOfTheBaseAndGrowsByAQuarterPerRecentPoaching()
    {
        TradeSpecialistDef healer = SimTestData.Real.Trade.SpecialistOf("healer")!;
        var village = new SettlementRecord(2, Human, 0, 0, 0, 0, 0, SettlementState.Active, FactionTable.Never, AssaultMode.None, FactionTable.Never);

        // Wave 4 (ECO-040): 70 % of the base at any level of the town, below its hire (100 %) and the caravan's (120 %).
        Assert.Equal(105, PoachRules.Price(Poaching, healer, village, 0));
        Assert.Equal(131, PoachRules.Price(Poaching, healer, village, 1)); // 150 × 70 % × 125 %, rounded down once
        Assert.Equal(105, PoachRules.Price(Poaching, healer, village with { Level = 1 }, 0));
        Assert.Equal(157, PoachRules.Price(Poaching, healer, village with { Level = 2 }, 2));

        // The formula of M5 C4 is the case of 100 % and a full step per level.
        PoachingDef before = Poaching with { PricePercent = 100, LevelStepPercent = 100 };
        Assert.Equal(150, PoachRules.Price(before, healer, village, 0));
        Assert.Equal(187, PoachRules.Price(before, healer, village, 1));
        Assert.Equal(300, PoachRules.Price(before, healer, village with { Level = 1 }, 0));
        Assert.Equal(675, PoachRules.Price(before, healer, village with { Level = 2 }, 2));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    public void APoachedSpecialistBecomesAResidentForGoldAndTheTownHasOneFewer()
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = PoachTown(level: 1);
        DefId healer = TradeTestWorld.Id(sim, "healer");
        Assert.Equal(3, SettlementSpecialists.CountOf(sim, town, healer));
        PoachOffer offer = PoachRules.Offers(sim).Single(o => o.Profession == "healer");
        Assert.Equal(new PoachOffer("healer", 105, 3, TradeRefusal.None), offer);
        int residents = sim.World!.Residents.Count;
        int relation = TradeTestWorld.Relation(sim);

        TradeEvent poached = Assert.Single(TradeTestWorld.Run(sim, new PoachCommand("healer")));

        Assert.Equal((TradeEventKind.Poached, town.Id, "healer", 2, 105), (poached.Kind, poached.Settlement, poached.Item, poached.Count, poached.Gold));
        Assert.Equal(900 - 105, JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Equal(residents + 1, sim.World.Residents.Count);
        Assert.Contains(sim.World.Residents.Values.ToArray(), r => r.Profession == healer);
        Assert.Equal(2, SettlementSpecialists.CountOf(sim, town, healer));
        SpecialistRecord record = Assert.IsType<SpecialistRecord>(SettlementSpecialists.RecordOf(sim.World, town.Id));
        Assert.Equal([sim.Tick], record.PoachTicks);
        Assert.Equal(sim.Tick + (10L * sim.Calendar.TicksPerDay), record.RefillTick);

        // −5 relation with the town as the subject; no trade bonus for a poaching.
        Assert.Equal(relation - 5, TradeTestWorld.Relation(sim));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == Poaching.Reason);
        Assert.Equal((town.Id, -5), (part.Param, part.Delta));
        Assert.DoesNotContain(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == sim.Content.Trade.TradeReason);

        // The next one costs a quarter more: 200 × 70 % × 125 %.
        Assert.Equal(175, PoachRules.Offers(sim).Single(o => o.Profession == "blacksmith").Price);
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ThePoachingModifierFadesOutOverItsDecay()
    {
        (Simulation sim, _, _) = PoachTown(level: 1);
        TradeTestWorld.Run(sim, new PoachCommand("healer"));
        RelationModifier modifier = sim.World!.Factions.Relations.SelectMany(p => p.Modifiers).Single(m => sim.Content.Get(m.Reason).Id == Poaching.Reason);
        RelationModifierDef def = sim.Content.Get<RelationModifierDef>(modifier.Reason);

        Assert.Equal(("fading", -5), (def.DecayKind, def.Delta));
        Assert.Equal(-5, RelationRules.ValueAt(sim.Content, modifier, modifier.CreatedTick));
        Assert.Equal(-2, RelationRules.ValueAt(sim.Content, modifier, modifier.CreatedTick + (def.DecayTicks / 2)));
        Assert.Equal(0, RelationRules.ValueAt(sim.Content, modifier, modifier.CreatedTick + def.DecayTicks));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void TheTownKeepsItsLastSpecialistOfAProfession()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTown(level: 0); // a village: 2 healers, 2 blacksmiths (wave 4: no armorer)
        Assert.Equal(TradeRefusal.None, PoachRules.Check(sim, "healer", out int price, out _));
        Assert.Equal(105, price);

        Assert.Equal(TradeEventKind.Poached, Assert.Single(TradeTestWorld.Run(sim, new PoachCommand("healer"))).Kind);
        Assert.Equal(TradeRefusal.LastSpecialist, PoachRules.Check(sim, "healer", out price, out _));
        Assert.Equal(131, price); // the price is still shown
        TradeEvent refused = Assert.Single(TradeTestWorld.Run(sim, new PoachCommand("healer")));
        Assert.Equal((TradeEventKind.Refused, "last_specialist"), (refused.Kind, refused.Reason));
        Assert.Equal(1, SettlementSpecialists.CountOf(sim, town, TradeTestWorld.Id(sim, "healer")));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ATownGivesAtMostTwoInTenDaysAndTheRecentOnesRaiseThePriceForTwenty()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTown(level: 2, gold: 5000, houses: 2);
        TradeTestWorld.Run(sim, new PoachCommand("healer"));
        TradeTestWorld.Run(sim, new PoachCommand("blacksmith"));
        Assert.Equal(TradeRefusal.PoachLimit, PoachRules.Check(sim, "healer", out int price, out _));
        Assert.Equal(150 * 70 * 150 / 10_000, price);

        // Ten days later the limit lets one more go, but both still raise the price (20 days).
        ShiftPoachings(sim, town, -10L * sim.Calendar.TicksPerDay);
        Assert.Equal(TradeRefusal.None, PoachRules.Check(sim, "healer", out price, out _));
        Assert.Equal(150 * 70 * 150 / 10_000, price);

        // Twenty days later they no longer count, and the hourly pass forgets them.
        ShiftPoachings(sim, town, -10L * sim.Calendar.TicksPerDay);
        Assert.Equal(TradeRefusal.None, PoachRules.Check(sim, "healer", out price, out _));
        Assert.Equal(150 * 70 / 100, price);
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour + 1));
        Assert.Empty(SettlementSpecialists.RecordOf(sim.World!, town.Id)!.PoachTicks);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    public void ATownGetsOneSpecialistBackEveryTenDaysInTheHourlyPass()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTown(level: 2, gold: 5000, houses: 2);
        DefId healer = TradeTestWorld.Id(sim, "healer");
        DefId blacksmith = TradeTestWorld.Id(sim, "blacksmith");
        TradeTestWorld.Run(sim, new PoachCommand("healer"));
        TradeTestWorld.Run(sim, new PoachCommand("blacksmith"));
        Assert.Equal((3, 3), (SettlementSpecialists.CountOf(sim, town, healer), SettlementSpecialists.CountOf(sim, town, blacksmith)));
        long refill = SettlementSpecialists.RecordOf(sim.World!, town.Id)!.RefillTick;
        Assert.Equal(sim.Tick - 1 + (10L * sim.Calendar.TicksPerDay), refill); // from the first one

        // The refill comes due: the next hourly pass gives back one (both short by one: the first in data order, the healer)
        // and schedules the next one ten days later.
        SetRefillTick(sim, town, sim.Tick + 1);
        long hour = sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour + 1);
        Factions.FactionTestWorld.StepTo(sim, hour - 1);
        Assert.Equal(3, SettlementSpecialists.CountOf(sim, town, healer));
        Factions.FactionTestWorld.StepTo(sim, hour);
        Assert.Equal((4, 3), (SettlementSpecialists.CountOf(sim, town, healer), SettlementSpecialists.CountOf(sim, town, blacksmith)));
        Assert.Equal(hour + (10L * sim.Calendar.TicksPerDay), SettlementSpecialists.RecordOf(sim.World!, town.Id)!.RefillTick);

        // The second refill brings the blacksmith back; with nothing short and nothing to remember the record goes.
        SetRefillTick(sim, town, sim.Tick + 1);
        ShiftPoachings(sim, town, -20L * sim.Calendar.TicksPerDay);
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour + 1));
        Assert.Equal(4, SettlementSpecialists.CountOf(sim, town, blacksmith));
        Assert.Null(SettlementSpecialists.RecordOf(sim.World!, town.Id));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void EveryRefusalSaysWhyAndChangesNothing()
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = PoachTown(level: 1, gold: 100);
        Assert.Equal(TradeRefusal.NoGold, PoachRules.Check(sim, "healer", out _, out _));
        Assert.Equal(TradeRefusal.NoSpecialist, PoachRules.Check(sim, "farmer", out _, out _));
        Assert.Equal(TradeRefusal.NoSpecialist, PoachRules.Check(sim, "no_such_profession", out _, out _));
        TradeEvent refused = Assert.Single(TradeTestWorld.Run(sim, new PoachCommand("healer")));
        Assert.Equal((TradeEventKind.Refused, "no_gold", 105), (refused.Kind, refused.Reason, refused.Gold));
        Assert.Equal(100, JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Null(SettlementSpecialists.RecordOf(sim.World!, town.Id));

        // Away from the market: not in a town (the window shows no price then).
        HeroAway(sim, town);
        Assert.Equal(TradeRefusal.NotInTown, PoachRules.Check(sim, "healer", out _, out _));
        Assert.All(PoachRules.Offers(sim), o => Assert.Equal((0, 0, TradeRefusal.NotInTown), (o.Price, o.Count, o.Refusal)));

        // Closed while it recovers from a plunder; too low a relation to talk.
        HeroAtMarket(sim, town);
        Assert.Equal(TradeRefusal.NoGold, PoachRules.Check(sim, "healer", out _, out _));
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == town.Id);
        SettlementRecord saved = settlements[index];
        settlements[index] = saved with { StateUntilTick = sim.Tick + 1000 };
        Assert.Equal(TradeRefusal.TownClosed, PoachRules.Check(sim, "healer", out _, out _));
        settlements[index] = saved;
        TradeTestWorld.Run(sim, new DevRelationCommand("human", Poaching.MinRelation - TradeTestWorld.Relation(sim) - 1));
        Assert.Equal(TradeRefusal.PoachRelation, PoachRules.Check(sim, "healer", out _, out _));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void APoachedSpecialistNeedsAFreePlaceInTheHousesLikeANewcomer()
    {
        (Simulation sim, _, _) = PoachTown(level: 1, houses: 0);
        Assert.Equal(TradeRefusal.NoHousing, PoachRules.Check(sim, "healer", out int price, out _));
        Assert.Equal(105, price);
        Assert.Equal("no_housing", Assert.Single(TradeTestWorld.Run(sim, new PoachCommand("healer"))).Reason);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void HiringAtTheTownsMarketTakesFromItsSpecialistsAndItNeverSellsItsLast()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTown(level: 0);
        TradeSpecialistView offered = Assert.Single(TradeView.Build(sim)!.Specialists);
        DefId profession = TradeTestWorld.Id(sim, offered.Profession);

        Assert.Equal(TradeEventKind.Hired, Assert.Single(TradeTestWorld.Run(sim, new HireSpecialistCommand(offered.Profession))).Kind);

        Assert.Equal(1, SettlementSpecialists.CountOf(sim, town, profession));
        Assert.Empty(SettlementSpecialists.RecordOf(sim.World!, town.Id)!.PoachTicks); // a hire is no poaching
        Assert.Equal(TradeRefusal.LastSpecialist, PoachRules.Check(sim, offered.Profession, out _, out _));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ThePoachedLeaveTheTownsMarketOfferForTheDay()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTown(level: 0, gold: 2000);
        string offered = Assert.Single(TradeView.Build(sim)!.Specialists).Profession;
        TradeTestWorld.Run(sim, new TradeBuyCommand("bread", 1)); // the day's market record lists it now

        TradeTestWorld.Run(sim, new PoachCommand(offered));

        Assert.Empty(TradeView.Build(sim)!.Specialists); // its last one is not for hire either
        Assert.Equal(TradeRefusal.NoSpecialist, TradeRules.CheckHire(sim, offered, out _));
        Assert.Equal(1, SettlementSpecialists.CountOf(sim, town, TradeTestWorld.Id(sim, offered)));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void HiringAtACaravanTakesOneFromItsSourceSettlement()
    {
        (Simulation sim, _, int village) = TradeTestWorld.NewTradeTown(gold: 900);
        Buildings.BuildingTestWorld.Build(sim, "house"); // places for the hired specialists (wave 2, BUG-1)
        TradeTestWorld.ArriveNow(sim);
        TradeTestWorld.WithSpecialists(sim, "healer", "healer", "healer");
        Assert.True(StrategicSettlements.TryGet(sim.World!, village, out SettlementRecord source));
        DefId healer = TradeTestWorld.Id(sim, "healer");
        Assert.Equal(2, SettlementSpecialists.CountOf(sim, source, healer));

        TradeTestWorld.Run(sim, new HireSpecialistCommand("healer"));
        Assert.Equal(1, SettlementSpecialists.CountOf(sim, source, healer));
        TradeTestWorld.Run(sim, new HireSpecialistCommand("healer"));
        Assert.Equal(0, SettlementSpecialists.CountOf(sim, source, healer));

        // The caravan left before the count fell: a third one stays at 0, never below.
        TradeTestWorld.Run(sim, new HireSpecialistCommand("healer"));
        Assert.Equal(0, SettlementSpecialists.CountOf(sim, source, healer));
        Assert.Equal(TradeRefusal.NotInTown, PoachRules.Check(sim, "healer", out _, out _)); // a caravan is no town
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void OnlySettlementsOfTradingRacesHaveSpecialists()
    {
        ContentCatalog content = SimTestData.Real;
        Assert.True(content.TryGetId("healer", out DefId healer));
        var camp = new SettlementRecord(2, Factions.FactionTestWorld.Orc, 0, 0, 0, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None,
            FactionTable.Never);

        Assert.Equal(0, SettlementSpecialists.StockOf(content, camp, healer));
        Assert.Equal([2, 3, 4], Enumerable.Range(0, 3).Select(l => SettlementSpecialists.StockOf(content, camp with { Faction = Human, Level = l }, healer)));
        Assert.Equal(4, SettlementSpecialists.StockOf(content, camp with { Faction = Human, Level = 9 }, healer)); // beyond: the last entry
    }

    // A town of `level` on the map with the hero at its market, `gold` in the storage and `houses` built houses. Wave 6: the humans start
    // at 20, a friend's relation (friendlyMin 10), so the poaching would cost the friend's discount less; unless `friend`, the relation is
    // put just below the friend's line and the prices are the base ones (the discount is FriendPerksTests').
    internal static (Simulation Sim, EntityId Storage, SettlementRecord Town) PoachTown(int level, int gold = 900, int houses = 1, bool friend = false)
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = NewTown(gold, level);
        if (!friend)
        {
            Assert.True(sim.Content.TryGetId(sim.Content.Factions.DebugReason, out DefId debug));
            Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, sim.Content.Factions.FriendlyMin - 1 - TradeTestWorld.Relation(sim)));
        }

        for (int i = 0; i < houses; i++)
        {
            BuildingTestWorld.Build(sim, "house");
        }

        HeroAtMarket(sim, town);
        return (sim, storage, Record(sim, town.Id));
    }

    // Moves the remembered poachings of `town` by `ticks` (as if they were that much older).
    private static void ShiftPoachings(Simulation sim, SettlementRecord town, long ticks)
    {
        List<SpecialistRecord> records = sim.World!.Factions.SpecialistsList;
        int at = records.FindIndex(r => r.Settlement == town.Id);
        records[at] = records[at] with { PoachTicks = records[at].PoachTicks.Select(t => t + ticks).ToArray() };
    }

    private static void SetRefillTick(Simulation sim, SettlementRecord town, long tick)
    {
        List<SpecialistRecord> records = sim.World!.Factions.SpecialistsList;
        int at = records.FindIndex(r => r.Settlement == town.Id);
        records[at] = records[at] with { RefillTick = tick };
    }
}
