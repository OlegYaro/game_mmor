using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.War;
using Game.Cinema;
using Game.Ui;
using Game.World;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.Ui;

/// <summary>
/// The words of the captives who talk (concept rework step 3b, wave 3б.6, A2-20, A2-21, A2-05), Godot-free: the captive's row of the embassies
/// (where its interrogation stands, the three ways with price, time and truth, «Отпустить и проследить», every refusal in words), the board's
/// «Допросить пленного», the captive's clues, the letter of the answer, the letters of the follower and of «Вернуть»; every word in both languages.
/// </summary>
public sealed class CaptiveTalkTextTests
{
    private static readonly Lazy<Dictionary<string, string[]>> _strings = new(() => LocalizationTests.ReadCsv(out _));

    private static string Ru(string key) => Translate(key, 1);

    private static string En(string key) => Translate(key, 2);

    private static string Translate(string key, int column)
    {
        Assert.True(_strings.Value.TryGetValue(key, out string[]? cells), $"'{key}' is not in locale/strings.csv");
        Assert.False(string.IsNullOrWhiteSpace(cells![column]), $"'{key}' has no text in column {column}");
        return cells[column];
    }

    private static void Plain(string line)
    {
        Assert.NotEmpty(line);
        Assert.DoesNotContain("ui.", line, StringComparison.Ordinal);
        Assert.DoesNotContain("{", line, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "FR-WAR-07")]
    public void TheCaptivesRowSaysHowEachWayAsksAndWhereTheInterrogationStands()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(SimTestData.Real, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        CaptiveRecord captive = Hold(sim, camp);
        world.Treasury = 100;
        CaptivesBalanceDefTexts(sim, captive.Id);

        // Not asked: no status, «Допросить» opens the ways; every way and «Отпустить и проследить» tell what they give.
        Assert.True(FactionsText.CanBeAsked(sim, captive.Id));
        Assert.Equal(string.Empty, FactionsText.AskStatus(sim, captive.Id, Ru));
        Assert.Equal(Ru("ui.factions.captive.ask.tip"), FactionsText.AskTip(sim, captive.Id, Ru));
        Assert.Equal("Подкупить (30 золота)", FactionsText.WayLabel(sim, InterrogationWay.Bribe, Ru));
        Assert.Equal("Ответит сразу. Верно примерно в 90% случаев. Отношение с его народом -5.", FactionsText.WayTip(sim, captive.Id, InterrogationWay.Intimidate, Ru));
        Assert.Equal("30 золота из казны. Ответит через 6 ч. Верно примерно в 75% случаев.", FactionsText.WayTip(sim, captive.Id, InterrogationWay.Bribe, Ru));
        Assert.Equal("Ответит через 2 дн. Верно примерно в 80% случаев. Отношение с его народом +3.", FactionsText.WayTip(sim, captive.Id, InterrogationWay.Feed, Ru));
        Assert.Contains("+8", FactionsText.FollowTip(sim, captive.Id, Ru), StringComparison.Ordinal);
        Assert.Contains(Ru("ui.track.who.scout"), FactionsText.FollowTip(sim, captive.Id, Ru), StringComparison.Ordinal);

        // Bribed: the answer is awaited — the line says when, the ways and the other orders are shut with the reason.
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.Bribe));
        sim.Step();
        Assert.False(FactionsText.CanBeAsked(sim, captive.Id));
        Assert.Equal("Допрошен за золото: ответит примерно через 6 ч.", FactionsText.AskStatus(sim, captive.Id, Ru));
        Assert.Equal(FactionsText.AskStatus(sim, captive.Id, Ru), FactionsText.AskTip(sim, captive.Id, Ru));
        Assert.Equal(Ru("ui.factions.refused.already_asked"), FactionsText.WayTip(sim, captive.Id, InterrogationWay.Feed, Ru));
        Assert.Equal(Ru("ui.factions.refused.answering"), FactionsText.FollowTip(sim, captive.Id, Ru));
        FactionCaptiveView view = Assert.Single(FactionsView.Build(sim).Single(f => f.RaceId == "orc").Captives);
        Assert.EndsWith(" Допрошен за золото: ответит примерно через 6 ч.", FactionsText.CaptiveLineWithTalk(sim, view, Ru), StringComparison.Ordinal);

        // Answered: asked already.
        long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        sim.Step((int)(7 * perHour));
        Assert.Equal("Уже допрошен (за золото).", FactionsText.AskStatus(sim, captive.Id, Ru));
        Assert.Equal(string.Empty, FactionsText.AskStatus(sim, 999, Ru));
        Assert.Equal(Ru("ui.factions.refused.no_captive"), FactionsText.AskTip(sim, 999, Ru));
    }

    // Every line of the row in both languages has no raw key and no hole.
    private static void CaptivesBalanceDefTexts(Simulation sim, int captive)
    {
        foreach (Func<string, string> tr in new Func<string, string>[] { Ru, En })
        {
            foreach (InterrogationWay way in new[] { InterrogationWay.Intimidate, InterrogationWay.Bribe, InterrogationWay.Feed })
            {
                Plain(FactionsText.WayLabel(sim, way, tr));
                Plain(FactionsText.WayTip(sim, captive, way, tr));
            }

            Plain(FactionsText.AskTip(sim, captive, tr));
            Plain(FactionsText.FollowTip(sim, captive, tr));
        }
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void EveryRefusalOfTheCaptiveAndOfTheScoutIsInWords()
    {
        foreach (string why in new[] { CaptiveRules.Answering, CaptiveRules.UnknownOrder, Interrogation.AlreadyAsked, Interrogation.NoGold, Interrogation.NoTime })
        {
            Assert.Equal(Ru(FactionsText.RefusalPrefix + why), FactionsText.CaptiveRefusal(why, Ru));
            Assert.NotEmpty(En(FactionsText.RefusalPrefix + why));
        }

        // The reasons of the track are told as for the track; none is nothing.
        foreach (string why in TrackText.Reasons)
        {
            Assert.Equal(Ru(TrackText.WhyKey(why)), FactionsText.CaptiveRefusal(why, Ru));
        }

        Assert.Equal(string.Empty, FactionsText.CaptiveRefusal(null, Ru));
        foreach (string why in TrackText.RecallReasons)
        {
            Assert.NotEmpty(Ru(TrackText.WhyKey(why)));
            Assert.NotEmpty(En(TrackText.WhyKey(why)));
        }

        foreach (string key in new[] { "ui.factions.captive.ask", "ui.factions.captive.ask.close", "ui.factions.captive.follow", "ui.scout_card.recall",
            "ui.scout_card.recall.tip", "relation.captive_intimidated.name", "relation.captive_fed.name" })
        {
            Assert.NotEmpty(Ru(key));
            Assert.NotEmpty(En(key));
        }

        foreach (string way in CaptiveOrderNames.Ways)
        {
            Assert.NotEmpty(Ru("ui.factions.captive.way." + way));
            Assert.NotEmpty(En("ui.factions.captive.way." + way));
        }
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR-07")]
    public void TheBoardAsksTheCaptiveOfItsRaidAndTellsItsWords()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        Investigation opened = Open(sim, camp, 1);
        Assert.Equal((-1, (string?)null), (SearchText.Of(sim, 0, Ru)!.AskCaptive, SearchText.Of(sim, 0, Ru)!.AskRefusal)); // no captive: no button

        CaptiveRecord first = Hold(sim, camp);
        CaptiveRecord second = Hold(sim, camp);
        SearchBoardView view = SearchText.Of(sim, 0, Ru)!;
        Assert.Equal((first.Id, (int)camp.Faction, (string?)null), (view.AskCaptive, view.AskFaction, view.AskRefusal));

        // The first asked: the board offers the other; both asked, the first with its reason.
        sim.Enqueue(new CaptiveOrderCommand(first.Id, CaptiveOrder.Intimidate));
        sim.Step();
        Assert.Equal(second.Id, SearchText.CaptiveOf(world, Now(world, opened.Id)));
        sim.Enqueue(new CaptiveOrderCommand(second.Id, CaptiveOrder.Intimidate));
        sim.Step();
        view = SearchText.Of(sim, 0, Ru)!;
        Assert.Equal((first.Id, "Уже допрошен (под угрозой)."), (view.AskCaptive, view.AskRefusal));

        // Its words: the clan named by the captive, the distance in its band.
        SearchClueView brand = view.Clues.First(c => c.Kind == ClueKind.Brand);
        Assert.StartsWith("Пленный, день 1: Пленный назвал свой клан", brand.Text, StringComparison.Ordinal);
        SearchClueView distance = view.Clues.First(c => c.Kind == ClueKind.Distance);
        Assert.Matches(@"^Пленный, день 1: Лагерь примерно в \d+ клетках от города \(±\d+(\.\d)?%\)\.", distance.Text);
        Assert.Equal(Interrogation.IsCunning(sim, camp.Id), distance.Text.EndsWith(Ru("ui.search.clue.unverified"), StringComparison.Ordinal));

        // A cunning clan's words say they are not checked.
        Investigation now = Now(world, opened.Id);
        Clue said = now.Clues.First(c => c.Kind == ClueKind.Distance);
        world.Investigations.Set(now with { Clues = [.. now.Clues.Select(c => c == said ? c with { C = 1 } : c)] });
        Assert.EndsWith(" " + Ru("ui.search.clue.unverified"), SearchText.Of(sim, 0, Ru)!.Clues.First(c => c.Kind == ClueKind.Distance).Text, StringComparison.Ordinal);

        // Found: no button.
        Scouting.ExploreCamp(sim, world, camp);
        SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Scout);
        Assert.Equal(-1, SearchText.Of(sim, 0, Ru)!.AskCaptive);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheAnswerIsALetterThatNamesTheWayTheHoursTheClanAndTheDoubtOfACunningClan()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveAnswered, camp.Faction, camp.Id, "feed", 3, 12, CompassDirection.North, 1);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveAnswered, camp.Faction, camp.Id, "bribe", 5, -1, CompassDirection.North, 2);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveAnswered, camp.Faction, camp.Id, "intimidate", 0, -1, CompassDirection.North, 3);
        var moments = new List<Moment>();
        watcher.Collect(sim, moments);

        Moment[] answers = [.. moments.Where(m => m.Kind == MomentKind.CaptiveAnswered)];
        Assert.Equal(3, answers.Length);
        int doubt = Interrogation.IsCunning(sim, camp.Id) ? 1 : 0;
        Assert.Equal(("feed", 3L, 12L, (long)doubt), (answers[0].Reason, answers[0].Amount, answers[0].Numbers[0], answers[0].Numbers[1]));
        Assert.Equal((CampNames.Of(sim, camp.Id)!.Value.Clan, false), (answers[0].Clan, answers[0].HasPlace)); // the camp is not shown

        CinemaFile cinema = CinemaFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Root, "data", "ui", "cinema.json")));
        Assert.Equal(CinemaFile.LetterLevel, cinema.LevelOf(MomentKind.CaptiveAnswered));
        MomentCard fed = MomentText.For(answers[0], "village", 375, sim.Content);
        MomentCard bribed = MomentText.For(answers[1], "village", 375, sim.Content);
        MomentCard silent = MomentText.For(answers[2], "village", 375, sim.Content);
        Assert.True(fed.HasLetter && bribed.HasLetter);
        Assert.False(silent.HasLetter);
        Assert.Equal("letter.captive_answered.body_fighters", fed.LetterBody!.Key);
        Assert.Equal("letter.captive_answered.body", bribed.LetterBody!.Key);
        Assert.NotNull(silent.Chronicle);

        // A cunning clan's answer carries its doubt and the threat seal.
        MomentCard doubted = MomentText.For(answers[1] with { Numbers = [-1, 1] }, "village", 375, sim.Content);
        Assert.Equal(SealKind.Threat, doubted.Seal);
        Assert.Contains(doubted.LetterBody!.Args, a => a.Value.StartsWith("letter.captive_answered.doubt", StringComparison.Ordinal));
        foreach (string key in new[] { "letter.captive_answered.title", "letter.captive_answered.body", "letter.captive_answered.body_fighters",
            "letter.captive_answered.doubt", "herald.captive_answered", "chronicle.captive_answered", "herald.captive_answered.silent",
            "chronicle.captive_answered.silent" })
        {
            Assert.NotEmpty(Ru(key));
            Assert.NotEmpty(En(key));
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheFollowerTheFooledAndTheRecalledAreToldAndTheMapKnowsTheScoutsToken()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);
        string[] steps = [Scouting.TrackFollow, Scouting.TrackDeceived, Scouting.TrackRecalled];
        foreach (string step in steps)
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidTrack, camp.Faction, camp.Id, step, 1, -1, CompassDirection.North, sim.Tick + 900);
        }

        var moments = new List<Moment>();
        watcher.Collect(sim, moments);
        Moment[] track = [.. moments.Where(MomentText.IsTrack)];
        Assert.Equal(steps.Length, track.Length);
        MomentCard follow = MomentText.For(track[0], "village", 375, sim.Content);
        MomentCard fooled = MomentText.For(track[1], "village", 375, sim.Content);
        MomentCard recalled = MomentText.For(track[2], "village", 375, sim.Content);
        Assert.Equal(("herald.track.follow", "letter.track.follow"), (follow.Herald!.Key, follow.LetterBody!.Key));
        Assert.Equal(("herald.track.deceived", "letter.track.deceived"), (fooled.Herald!.Key, fooled.LetterBody!.Key));
        Assert.Equal(("herald.track.recalled", false), (recalled.Herald!.Key, recalled.HasLetter));
        Assert.True(MomentText.OffersTrack(track[1]));
        Assert.False(MomentText.OffersTrack(track[0]));
        Assert.False(MomentText.OffersTrack(track[2]));
        foreach (string key in new[] { "herald.track.follow", "chronicle.track.follow", "letter.track.follow", "herald.track.deceived", "chronicle.track.deceived",
            "letter.track.deceived.title", "letter.track.deceived", "herald.track.recalled", "chronicle.track.recalled" })
        {
            Assert.NotEmpty(Ru(key));
            Assert.NotEmpty(En(key));
        }

        // The token on the map names its scout (the scout's card and «Вернуть»).
        (Simulation out_, _, SettlementRecord target) = NewGame(Sure(0), withLodge: true);
        JobTestWorld.SpawnIdle(out_, "farmer");
        out_.World!.Factions.LastRaid = new LastRaidRecord(target.Id, target.Faction, Toward(out_, target, 30), out_.Tick, RaidOutcome.Retreated, 2, 0);
        out_.Enqueue(new TrackRaidCommand());
        out_.Step();
        ScoutTrip trip = Assert.Single(out_.World.Scouting.Trips);
        Assert.Equal(trip.Scout, Assert.Single(MinimapMarks.Scouts(out_)).Scout);
        Assert.Equal(trip, TrackText.TripOfScout(out_, trip.Scout));
        Assert.Null(TrackText.TripOfScout(out_, Core.Entities.EntityId.None));
    }
}
