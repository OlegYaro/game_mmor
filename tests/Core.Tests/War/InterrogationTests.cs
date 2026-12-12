using Core.Combat;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.War;

/// <summary>
/// A captive becomes a witness (concept rework step 3b, wave 3б.6, A2-20; <see cref="Interrogation"/>): intimidated it answers at once and the
/// relation falls, bribed it answers after hours for gold, fed after days with the relation up; one captive, one interrogation; its words — the clan,
/// the distance in a band, the biome — join the investigation of its camp and cross out what they rule out, while a cunning clan's words may lie and
/// cross nothing; a save in the middle of an interrogation goes on alike.
/// </summary>
public sealed class InterrogationTests
{
    private static readonly string[] _bribeThenFeed = ["bribe", "feed"];

    private static CaptivesBalanceDef Rules => SimTestData.Real.Captives;

    // A cunning clan that always lies.
    private static readonly Lazy<ContentCatalog> _liars = new(() => SimTestData.WithFiles(
        ("balance/captives.json", json => json.Replace("\"cunningLiePermille\": 300", "\"cunningLiePermille\": 1000", StringComparison.Ordinal))));

    // A captive let go after one day: food (two days) comes too late.
    private static readonly Lazy<ContentCatalog> _shortHold = new(() => SimTestData.WithFiles(
        ("balance/captives.json", json => json.Replace("\"holdDays\": 5", "\"holdDays\": 1", StringComparison.Ordinal))));

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TellNamesTheDistanceOffByTheWaysErrorInABandThatHoldsTheTruthAndALieJustOffIt()
    {
        // A true word as it is; off by the most a way of 900 allows, still in the band.
        Assert.Equal((100, 250), Interrogation.Tell(100, 1000, 0, 250, lie: false, far: false));
        Assert.Equal((90, 250), Interrogation.Tell(100, 900, 0, 250, lie: false, far: false));
        Assert.Equal((100, 250), Interrogation.Tell(100, 900, 100, 250, lie: false, far: false));
        Assert.Equal((110, 250), Interrogation.Tell(100, 900, 200, 250, lie: false, far: false));

        // Off by more than the band: the band is widened to hold the truth.
        Assert.Equal((50, 1000), Interrogation.Tell(100, 500, 0, 100, lie: false, far: false));
        Assert.Equal((1, 99000), Interrogation.Tell(100, 0, 0, 250, lie: false, far: false));

        // A lie: just beyond or short of the band, which never holds the truth then.
        Assert.Equal((144, 250), Interrogation.Tell(100, 900, 100, 250, lie: true, far: true));
        Assert.Equal((69, 250), Interrogation.Tell(100, 900, 100, 250, lie: true, far: false));

        // A lie that cannot be told is the truth: a camp too near to be named nearer, a band that holds everything farther; nearer it still lies.
        Assert.Equal((1, 250), Interrogation.Tell(1, 1000, 0, 250, lie: true, far: false));
        Assert.Equal((100, 1000), Interrogation.Tell(100, 1000, 0, 1000, lie: true, far: true));
        Assert.Equal((49, 1000), Interrogation.Tell(100, 1000, 0, 1000, lie: true, far: false));
        Assert.False(Holds(100, 49, 1000));

        // Every distance, accuracy and roll: the truth is in the band, and a lie told leaves it out.
        foreach (int truth in new[] { 1, 2, 7, 40, 100, 333, 700 })
        {
            foreach (int accuracy in new[] { 0, 500, 750, 800, 900, 1000 })
            {
                for (int roll = 0; roll <= 2 * (1000 - accuracy); roll += 25)
                {
                    (int told, int band) = Interrogation.Tell(truth, accuracy, roll, 250, lie: false, far: false);
                    Assert.True(told >= 1 && Holds(truth, told, band), $"{truth} told as {told} in {band}");
                    foreach (bool far in new[] { true, false })
                    {
                        (int lied, int lieBand) = Interrogation.Tell(truth, accuracy, roll, 250, lie: true, far);
                        Assert.True(lied >= 1);
                        Assert.True(!Holds(truth, lied, lieBand) || lied == told || (lied, lieBand) == (told, band), $"{truth} lied as {lied}");
                    }
                }
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-FAC-02")]
    public void IntimidatedTheCaptiveAnswersAtOnceAndItsTrueWordsCrossOutThePlacesTheyRuleOut()
    {
        (Simulation sim, _, SettlementRecord first) = NewGame(SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        SettlementRecord camp = AddCamp(sim, first, 940, 342, 1000, cunning: false);
        SettlementRecord near = AddCamp(sim, first, 990, 139, 500, cunning: false);
        SettlementRecord far = AddCamp(sim, first, 990, -139, 1700, cunning: false);
        Investigation opened = Open(sim, camp, 1);
        Assert.Equal(opened.Candidates.Count, opened.AliveCount);
        CaptiveRecord captive = Hold(sim, camp);
        int before = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
        Assert.Null(CaptiveRules.WhyNot(sim, captive.Id, CaptiveOrder.Intimidate));
        Assert.Equal(0L, Interrogation.DelayOf(sim, InterrogationWay.Intimidate));

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Intimidate));
        sim.Step();

        // Asked: held still, not waiting; −5 with its people.
        Assert.True(CaptiveRules.TryGet(sim, captive.Id, out CaptiveRecord asked));
        Assert.Equal((InterrogationWay.Intimidate, FactionTable.Never, false), (asked.Way, asked.AnswerTick, asked.Answering));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == Rules.IntimidatedReason);
        Assert.Equal((-5, captive.Id), (part.Delta, part.Param));
        Assert.Equal(before - 5, RelationRules.Get(sim, FactionIds.Player, camp.Faction));

        // The answer: the event names the camp, the way, the hours of the raiders' march to it, the captive.
        FactionEvent answered = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveAnswered);
        Assert.Equal((camp.Id, "intimidate", captive.Id), (answered.Settlement, answered.Reason, answered.AtTick));

        // Its words: the clan, the distance (true: its band holds the camp) and maybe the biome; the camp is never crossed out, the places too near
        // and too far are.
        Investigation now = Now(world, opened.Id);
        Clue[] words = [.. now.Clues.Where(c => c.From == ClueFrom.Captive)];
        Assert.Equal(camp.Id, Assert.Single(words, c => c.Kind == ClueKind.Brand).A);
        Clue distance = Assert.Single(words, c => c.Kind == ClueKind.Distance);
        Assert.False(SearchRules.IsUnverified(distance));
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        Assert.True(SearchRules.Holds(world, distance, SearchRules.KeyOf(world, camp), cx, cy));
        long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        Assert.Equal(Math.Max(1, ((long)distance.A * sim.Content.Raids.StrategicTicksPerTile + perHour - 1) / perHour), answered.Shift);
        Assert.True(now.IsAlive(IndexOf(world, now, camp)));
        Assert.False(now.IsAlive(IndexOf(world, now, near)), "the camp at half the distance is ruled out");
        Assert.False(now.IsAlive(IndexOf(world, now, far)), "the camp farther off is ruled out");
        Assert.All(words.Where(c => c.Kind == ClueKind.Biome), b => Assert.Equal((int)world.Map.Terrain.GetBiome(camp.X, camp.Y), b.A));

        // One captive, one interrogation; it may be set free now.
        Assert.Equal(Interrogation.AlreadyAsked, CaptiveRules.WhyNot(sim, captive.Id, CaptiveOrder.Feed));
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Feed));
        sim.Step();
        CombatEvent refused = world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);
        Assert.Equal((CaptiveOrderCommand.KindName, Interrogation.AlreadyAsked), (refused.Name, refused.Reason));
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveAnswered);
        Assert.Null(CaptiveRules.WhyNotRelease(sim, captive.Id));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-FAC-02")]
    public void BribedForGoldOrFedTheCaptiveAnswersLaterAndIsNeitherSetFreeNorRansomedMeanwhile()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        Open(sim, camp, 1);
        CaptiveRecord bribed = Hold(sim, camp);
        CaptiveRecord fed = Hold(sim, camp);
        long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        Assert.Equal(Rules.BribeHours * perHour, Interrogation.DelayOf(sim, InterrogationWay.Bribe));
        Assert.Equal(Rules.FeedDays * sim.Calendar.TicksPerDay, Interrogation.DelayOf(sim, InterrogationWay.Feed));

        // The bribe needs the gold.
        world.Treasury = Rules.BribeGold - 1;
        Assert.Equal(Interrogation.NoGold, CaptiveRules.WhyNot(sim, bribed.Id, CaptiveOrder.Bribe));
        world.Treasury = 100;
        int orcs = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
        sim.Enqueue(new CaptiveOrderCommand(bribed.Id, CaptiveOrder.Bribe));
        sim.Enqueue(new CaptiveOrderCommand(fed.Id, CaptiveOrder.Feed));
        sim.Step();
        Assert.Equal(100 - Rules.BribeGold, world.Treasury);
        Assert.True(CaptiveRules.TryGet(sim, bribed.Id, out CaptiveRecord waiting));
        long asked = waiting.AnswerTick - (Rules.BribeHours * perHour);
        Assert.InRange(asked, sim.Tick - 1, sim.Tick);
        Assert.Equal((InterrogationWay.Bribe, true), (waiting.Way, waiting.Answering));
        Assert.True(CaptiveRules.TryGet(sim, fed.Id, out CaptiveRecord eating));
        Assert.Equal((InterrogationWay.Feed, asked + (Rules.FeedDays * sim.Calendar.TicksPerDay)), (eating.Way, eating.AnswerTick));
        Assert.Equal(orcs + 3, RelationRules.Get(sim, FactionIds.Player, camp.Faction)); // fed: +3, the bribe moves nothing
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveAnswered);

        // Waiting for the answer: not set free, not ransomed, not followed; asked once.
        foreach (CaptiveOrder order in new[] { CaptiveOrder.Release, CaptiveOrder.Ransom, CaptiveOrder.ReleaseFollow })
        {
            Assert.Equal(CaptiveRules.Answering, CaptiveRules.WhyNot(sim, bribed.Id, order));
        }

        Assert.Equal(Interrogation.AlreadyAsked, CaptiveRules.WhyNot(sim, bribed.Id, CaptiveOrder.Intimidate));
        sim.Enqueue(new CaptiveOrderCommand(bribed.Id, CaptiveOrder.Release));
        sim.Step();
        Assert.Equal(CaptiveRules.Answering, world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected).Reason);
        Assert.Equal(2, world.Factions.Captives.Count);

        // The bribed one answers in the hourly pass at its tick, the fed one days later.
        sim.Step((int)(waiting.AnswerTick - sim.Tick) + (int)perHour);
        FactionEvent first = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveAnswered);
        Assert.Equal(("bribe", bribed.Id), (first.Reason, first.AtTick));
        Assert.InRange(first.Tick, waiting.AnswerTick, waiting.AnswerTick + perHour);
        Assert.True(CaptiveRules.TryGet(sim, bribed.Id, out CaptiveRecord told));
        Assert.Equal((FactionTable.Never, false), (told.AnswerTick, told.Answering));
        Assert.Null(CaptiveRules.WhyNotRelease(sim, bribed.Id));

        sim.Step((int)(eating.AnswerTick - sim.Tick) + (int)perHour);
        Assert.Equal(_bribeThenFeed, world.FactionEvents.Where(e => e.Kind == FactionEventKind.CaptiveAnswered).Select(e => e.Reason));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AnInterrogationIsRefusedWithItsReason()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(_shortHold.Value, withLodge: false);
        GameWorld world = sim.World!;
        CaptiveRecord captive = Hold(sim, camp);
        Assert.Equal(CaptiveRules.NoCaptive, Interrogation.WhyNot(sim, 999, InterrogationWay.Intimidate));
        Assert.Equal(CaptiveRules.UnknownOrder, Interrogation.WhyNot(sim, captive.Id, InterrogationWay.None));
        Assert.Equal(CaptiveRules.UnknownOrder, Interrogation.WhyNot(sim, captive.Id, (InterrogationWay)9));

        // Held one day: fed, it would talk after it is let go; bribed, it talks in time.
        world.Treasury = 100;
        Assert.Equal(Interrogation.NoTime, Interrogation.WhyNot(sim, captive.Id, InterrogationWay.Feed));
        Assert.Null(Interrogation.WhyNot(sim, captive.Id, InterrogationWay.Bribe));

        // A captive of a camp that is gone, or of none, has nothing to tell.
        world.Factions.CaptivesList.Add(captive with { Id = world.Factions.NextCaptiveId++, Source = 0 });
        Assert.Equal(Scouting.CampGone, Interrogation.WhyNot(sim, world.Factions.Captives[^1].Id, InterrogationWay.Intimidate));
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == camp.Id);
        settlements[index] = settlements[index] with { State = SettlementState.Destroyed };
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Intimidate));
        sim.Step();
        CombatEvent refused = world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);
        Assert.Equal((CaptiveOrderCommand.KindName, Scouting.CampGone), (refused.Name, refused.Reason));
        Assert.True(CaptiveRules.TryGet(sim, captive.Id, out CaptiveRecord still));
        Assert.Equal(InterrogationWay.None, still.Way);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ACunningClansCaptiveLiesAndItsWordsAreKeptUncheckedAndCrossNothingOut()
    {
        (Simulation sim, _, SettlementRecord first) = NewGame(_liars.Value, withLodge: false);
        GameWorld world = sim.World!;
        SettlementRecord camp = AddCamp(sim, first, 940, 342, 1000, cunning: true);
        AddCamp(sim, first, 990, 139, 500, cunning: false);
        AddCamp(sim, first, 990, -139, 1700, cunning: false);
        Assert.True(Interrogation.IsCunning(sim, camp.Id));
        Investigation opened = Open(sim, camp, 1);
        CaptiveRecord captive = Hold(sim, camp);

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Intimidate));
        sim.Step();

        // A lie: the band leaves the camp out, and the words cross nothing; the brand is true.
        Investigation now = Now(world, opened.Id);
        Assert.Equal(now.Candidates.Count, now.AliveCount);
        Clue distance = Assert.Single(now.Clues, c => c.From == ClueFrom.Captive && c.Kind == ClueKind.Distance);
        Assert.True(SearchRules.IsUnverified(distance));
        Assert.Equal(0UL, distance.Excluded);
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        Assert.False(SearchRules.Holds(world, distance, SearchRules.KeyOf(world, camp), cx, cy));
        Assert.All(now.Clues.Where(c => c.From == ClueFrom.Captive && c.Kind == ClueKind.Biome), b => Assert.True(SearchRules.IsUnverified(b)));
        Assert.Equal(camp.Id, Assert.Single(now.Clues, c => c.From == ClueFrom.Captive && c.Kind == ClueKind.Brand).A);
        Assert.False(SearchRules.IsUnverified(now.Clues.Single(c => c.Kind == ClueKind.Brand)));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveWhileTheAnswerIsAwaitedGoesOnTickForTickAndTheAnswersAreTheSameForTheSameSeed()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        Open(sim, camp, 1);
        CaptiveRecord captive = Hold(sim, camp);
        world.Treasury = 100;
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Bribe));
        sim.Step();

        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.True(CaptiveRules.TryGet(copy, captive.Id, out CaptiveRecord loaded));
        Assert.Equal((camp.Id, InterrogationWay.Bribe, true), (loaded.Source, loaded.Way, loaded.Answering));
        long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        for (long i = 0; i < (Rules.BribeHours + 1) * perHour; i++)
        {
            sim.Step();
            copy.Step();
            if (i % 97 == 0)
            {
                Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
            }
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        FactionEvent answered = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveAnswered);
        Assert.Equal(answered, Assert.Single(copy.World!.FactionEvents, e => e.Kind == FactionEventKind.CaptiveAnswered));
        Assert.Equal(world.Investigations.All, copy.World.Investigations.All);
    }
}
