using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using Game.Cinema;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.War;

/// <summary>
/// The fork of a raid's way back (concept rework step 3b, wave 3б.14, A2-07, <see cref="TrackFork"/>; <see cref="ScoutOrderCommand"/> with
/// <see cref="ScoutOrder.Branch"/>): a way back of four or more survivors may split at a halt — some walk to an abandoned site (from a stand to its
/// camp); the scout at the fork writes and waits four hours, the answer sends him on at once («Решай сам»: the stronger way), with no answer he takes
/// the stronger way himself; the side way's end sends him back to the fork, and the fork is not asked about again; at most two letters about a fork;
/// everything saves and goes on alike.
/// </summary>
public sealed class TrackForkTests
{
    private static TrailForkDef Rules => SimTestData.Real.Raids.Fork!;

    private static long Hour(Simulation sim) => sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

    // The sure data (every trail read, no ambush) with `permille` for the fork's chance.
    private static ContentCatalog Data(int permille = 300) => SimTestData.WithFiles(
        ("balance/campaign.json", json => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"trackLaborerLossPermille\": 250", "\"trackLaborerLossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"terrain\": { \"meadow\": 1000, \"forest\": 900, \"mountain\": 750, \"stone\": 800, \"wasteland\": 950, \"ford\": 600 }",
                "\"terrain\": { \"meadow\": 1000, \"forest\": 1000, \"mountain\": 1000, \"stone\": 1000, \"wasteland\": 1000, \"ford\": 1000 }", StringComparison.Ordinal)),
        ("balance/raids.json", json => json.Replace("\"retreatBonus\": 100", "\"retreatBonus\": 1000", StringComparison.Ordinal)
            .Replace("\"permille\": 300", "\"permille\": " + permille, StringComparison.Ordinal)));

    // A game with a lodge and a farmer, a last raid of the first orc camp entered at the town's center, its way back laid from the record and forked at its
    // halt nearest the middle: the side way runs 24 tiles across, its marks as strong as `asideStrength`, `letters` letters sent about it already.
    private static (Simulation Sim, SettlementRecord Camp, RaidTrail Trail) Forked(int asideStrength, int letters = 0)
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Data(), withLodge: true);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        world.Factions.GraceUntilTick = long.MaxValue / 4; // no raid of its own in these tests
        Territory town = Construction.GetTerritory(sim)!.Value;
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, (town.CenterY * world.Size) + town.CenterX, sim.Tick, RaidOutcome.Retreated, 2, 0);
        RaidTrail trail = TrailRules.LayFromRecord(sim, world)!;
        RaidTrailDef trails = sim.Content.Raids.Trail!;
        int at = TrackFork.ForkMark(trails, trail.LastMark);
        int from = trail.Marks[at].Tile;
        int size = world.Size;
        (int fx, int fy) = (from % size, from / size);
        (int dx, int dy) = Math.Abs((camp.X - town.CenterX)) >= Math.Abs(camp.Y - town.CenterY) ? (0, 24) : (24, 0);
        int ex = Math.Clamp(fx + dx < size - 2 ? fx + dx : fx - dx, 2, size - 3);
        int ey = Math.Clamp(fy + dy < size - 2 ? fy + dy : fy - dy, 2, size - 3);
        List<TrailMark> side = TrailRules.MarksOf(trails, TrailRules.RouteOf(sim, world, from, (ey * size) + ex), asideStrength, TrailMarkKind.Path);
        side[0] = side[0] with { Tile = from };
        RaidTrail forked = trail with { Fork = new TrailFork(at, side, 0, 2, 4, letters) };
        world.Factions.Trails.Set(forked);
        return (sim, camp, forked);
    }

    private static ScoutTrip Go(Simulation sim)
    {
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        return Assert.Single(sim.World!.Scouting.Trips);
    }

    private static RaidTrail Now(Simulation sim, int id)
    {
        Assert.True(sim.World!.Factions.Trails.TryGet(id, out RaidTrail trail));
        return trail;
    }

    private static List<string> TrackReasons(GameWorld world) =>
        [.. world.FactionEvents.Where(e => e.Kind == FactionEventKind.RaidTrack).Select(e => e.Reason)];

    // The halt nearest the middle (the lower on a tie), never an end; the middle without a halt.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheForkStandsAtTheHaltNearestTheMiddleOfTheWay()
    {
        RaidTrailDef rules = SimTestData.Real.Raids.Trail!;
        Assert.Equal(4, rules.HaltEveryMarks);
        Assert.Equal(8, TrackFork.ForkMark(rules, 15));
        Assert.Equal(4, TrackFork.ForkMark(rules, 7));
        Assert.Equal(4, TrackFork.ForkMark(rules, 6));
        Assert.Equal(1, TrackFork.ForkMark(rules, 2)); // no halt between the ends: the middle
        Assert.Equal(1, TrackFork.ForkMark(rules, 3));
        Assert.Equal((4, 300, 4, 2), (Rules.MinSurvivors, Rules.Permille, Rules.WaitHours, Rules.MaxLetters));
    }

    // On the map of 2048 (seed 1001: abandoned sites) a way back of six with loot forks towards the nearest abandoned site no farther than the camp; the
    // loot goes with the bigger group, the way before the fork stays as it was; fewer than four, or a chance of 0, never fork.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void AWayBackOfFourOrMoreSplitsTowardsAnAbandonedSite()
    {
        foreach ((int permille, int survivors, bool forks) in new[] { (1000, 6, true), (1000, 3, false), (0, 6, false) })
        {
            Simulation sim = Simulation.CreateNewGame(Data(permille), new NewGameOptions(1001, 2048, Difficulty.Normal));
            GameWorld world = sim.World!;
            SettlementRecord camp = world.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
            int size = world.Size;
            int entry = ((camp.Y < size / 2 ? size - 40 : 40) * size) + (camp.X < size / 2 ? size - 40 : 40); // the far corner: a long way home
            world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, entry, sim.Tick, RaidOutcome.Retreated, 2, survivors);
            RaidTrail laid = TrailRules.LayFromRecord(sim, world)!;
            laid = laid with { Marks = [.. laid.Marks.Select(m => m with { Kind = TrailMarkKind.Pack })] }; // they carried loot home
            world.Factions.Trails.Set(laid);
            RaidTrailDef trails = sim.Content.Raids.Trail!;
            TrackFork.Split(sim, world, trails, laid, camp, survivors, loot: true, repelled: false, cloth: 0);
            RaidTrail trail = Now(sim, laid.Id);
            if (!forks)
            {
                Assert.Null(trail.Fork);
                Assert.Equal(laid, trail);

                // The screenshots' helper forks it whatever the roll, once.
                Assert.True(TrackFork.ForceSplit(sim, laid.Id, survivors));
                Assert.NotNull(Now(sim, laid.Id).Fork);
                Assert.False(TrackFork.ForceSplit(sim, laid.Id, survivors));
                Assert.False(TrackFork.ForceSplit(sim, 999, survivors));
                continue;
            }

            TrailFork fork = Assert.IsType<TrailFork>(trail.Fork);
            Assert.Equal(TrackFork.ForkMark(trails, trail.LastMark), fork.At);
            Assert.Equal(trail.Marks[fork.At].Tile, fork.Marks[0].Tile);
            Assert.InRange(fork.Walkers, 1, survivors - 1);
            Assert.Equal(survivors, fork.Walkers + fork.MainWalkers);
            Assert.Equal((0, 0), (fork.FurthestRead, fork.Letters));
            Assert.True(laid.Marks.Take(fork.At + 1).SequenceEqual(trail.Marks.Take(fork.At + 1)), "the way before the fork is as it was");

            // The side way ends at an abandoned site, the nearest to the fork, no farther from it than the camp.
            int end = fork.Marks[^1].Tile;
            int Chebyshev(int a, int b) => Math.Max(Math.Abs((a % size) - (b % size)), Math.Abs((a / size) - (b / size)));
            int[] sites = [.. SearchRules.AbandonedSites(world).Select(i => (world.Map.SettlementSites[i].Y * size) + world.Map.SettlementSites[i].X)];
            Assert.Contains(end, sites);
            int from = fork.Marks[0].Tile;
            int source = (camp.Y * size) + camp.X;
            Assert.True(Chebyshev(from, end) <= Chebyshev(from, source));
            Assert.Equal(sites.Where(s => Chebyshev(from, s) <= Chebyshev(from, source)).Min(s => Chebyshev(from, s)), Chebyshev(from, end));

            // The loot goes with the bigger group: its marks show packs, the other's do not; each way as strong as its walkers make it.
            bool onwardCarries = fork.MainWalkers >= fork.Walkers;
            Assert.Equal(onwardCarries, fork.Marks.Skip(1).All(m => m.Kind != TrailMarkKind.Pack));
            IReadOnlyList<ForkWay> ways = TrackFork.WaysOf(sim, trail);
            Assert.Equal(2, ways.Count);
            Assert.True((int)ways[0].Direction <= (int)ways[1].Direction, "the ways are told in the order of their directions");
            ForkWay onward = ways.Single(w => w.Way == TrackFork.Onward);
            ForkWay aside = ways.Single(w => w.Way == TrackFork.Aside);
            Assert.Equal((fork.MainWalkers, onwardCarries, fork.Walkers, !onwardCarries), (onward.Walkers, onward.Packs, aside.Walkers, aside.Packs));
            Assert.Equal(aside.Strength > onward.Strength ? TrackFork.Aside : TrackFork.Onward, TrackFork.Stronger(sim, trail));
        }
    }

    // AX60 (в): on a map without abandoned sites (512) the side way leads to the camp of the race nearest the fork that is not the source; the scout sent
    // there finds it on the map, tells it as another camp of theirs and walks back to the fork.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void WithoutAnAbandonedSiteTheSideWayLeadsToAnotherCamp()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Data(1000), withLodge: true);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        world.Factions.GraceUntilTick = long.MaxValue / 4;
        Assert.Empty(SearchRules.AbandonedSites(world));
        Territory town = Construction.GetTerritory(sim)!.Value;
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, (town.CenterY * world.Size) + town.CenterX, sim.Tick, RaidOutcome.Retreated, 2, 6);
        RaidTrail laid = TrailRules.LayFromRecord(sim, world)!;

        // The only orc camp of this map: no place for a side way, no fork.
        Assert.DoesNotContain(world.Factions.Settlements, s => s.Faction == camp.Faction && s.Id != camp.Id);
        TrackFork.Split(sim, world, sim.Content.Raids.Trail!, laid, camp, 6, loot: false, repelled: false, cloth: 0);
        Assert.Null(Now(sim, laid.Id).Fork);

        AddCamp(sim, camp, cos: 0, sin: 1000, lengthPermille: 900, cunning: false); // a second camp of the orcs, a quarter turn away
        TrackFork.Split(sim, world, sim.Content.Raids.Trail!, laid, camp, 6, loot: false, repelled: false, cloth: 0);
        TrailFork fork = Assert.IsType<TrailFork>(Now(sim, laid.Id).Fork);

        int size = world.Size;
        int from = fork.Marks[0].Tile;
        SettlementRecord other = world.Factions.Settlements.Where(s => s.Faction == camp.Faction && s.Id != camp.Id && !s.IsStand)
            .OrderBy(s => ((long)(s.X - (from % size)) * (s.X - (from % size))) + ((long)(s.Y - (from / size)) * (s.Y - (from / size)))).ThenBy(s => s.Id).First();
        Assert.Equal((other.Y * size) + other.X, fork.Marks[^1].Tile);

        // Sent the side way, he finds the other camp, tells it and walks back.
        Go(sim);
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.AwaitingBranch);
        sim.Enqueue(new ScoutOrderCommand(Assert.Single(world.Scouting.Trips).Scout, ScoutOrder.Branch, TrackFork.Aside));
        sim.Step();
        StepUntil(sim, () => !Assert.Single(world.Scouting.Trips).Branch);
        Assert.Equal(TrackFork.ForkAstrayCamp, TrackReasons(world)[^1]);
        Assert.True(world.Fog.IsExplored(other.X, other.Y));
        Assert.Equal(ScoutMode.ToTrail, Assert.Single(world.Scouting.Trips).Mode);
    }

    // The scout reaches the fork, writes and waits four hours (the letter names both ways); with no answer he takes the stronger way himself and reads on.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void AtTheForkTheScoutWritesWaitsAndTakesTheStrongerWayHimself()
    {
        (Simulation sim, SettlementRecord camp, RaidTrail trail) = Forked(asideStrength: 1900);
        GameWorld world = sim.World!;
        ScoutTrip trip = Go(sim);
        Assert.Equal(trail.Id, trip.TrailId);
        var watcher = new MomentWatcher { RumourTicks = 0 };
        watcher.Collect(sim, []);
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.AwaitingBranch);

        ScoutTrip waiting = Assert.Single(world.Scouting.Trips);
        Assert.Equal((trail.Fork!.At, false, true), (waiting.MarkIndex, waiting.Branch, waiting.Searching));
        Assert.Equal(sim.Tick + (Rules.WaitHours * Hour(sim)), waiting.NextTick);
        Assert.Equal(1, Now(sim, trail.Id).Fork!.Letters);
        Assert.Same(waiting, TrackFork.Waiting(world));
        FactionEvent asked = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((TrackFork.ForkReached, camp.Id, waiting.NextTick), (asked.Reason, asked.Settlement, asked.AtTick));
        Assert.InRange(TrackReading.EstimateHours(sim, waiting), Rules.WaitHours, 200);

        // The letter: both ways with their walkers and packs, in the order of their directions; the hint; «Решай сам» is offered by the card.
        var moments = new List<Moment>();
        watcher.Collect(sim, moments);
        Moment letter = Assert.Single(moments, m => m.Reason == MomentText.TrackPrefix + TrackFork.ForkReached);
        Assert.True(MomentText.IsFork(letter));
        IReadOnlyList<(int Way, CompassDirection Direction, int Walkers, bool Packs)> told = MomentText.ForkWays(letter);
        Assert.Equal([.. TrackFork.WaysOf(sim, trail).Select(w => (w.Way, w.Direction, w.Walkers, w.Packs))], told);
        MomentCard card = MomentText.For(letter, "camp", Hour(sim), sim.Content);
        Assert.Equal(("letter.track.fork.title", "letter.track.fork"), (card.LetterTitle!.Key, card.LetterBody!.Key));
        Assert.Equal(("4", "letter.track.fork.light"), (card.LetterBody.Args[^1].Value, card.LetterBody.Args[4].Value));

        // No word: at the end of the wait he takes the stronger way (here the side way) himself and tells it.
        Assert.Equal(TrackFork.Aside, TrackFork.Stronger(sim, Now(sim, trail.Id)));
        sim.Step((int)(waiting.NextTick - sim.Tick) + 1);
        ScoutTrip on = Assert.Single(world.Scouting.Trips);
        Assert.True(on.Branch, "he went the stronger, side way");
        Assert.NotEqual(ScoutMode.AwaitingBranch, on.Mode);
        Assert.Contains(TrackFork.ForkTaken, TrackReasons(world));
        Assert.Null(TrackFork.Waiting(world));
    }

    // The answer sends him on at once: the side way leads to its end, he looks around, tells it and walks back to the fork, then reads on along the trail
    // to the camp without asking again; «Решай сам» takes the stronger way at once.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void TheAnswerSendsHimOnAndTheSideWayLeadsBackToTheFork()
    {
        (Simulation sim, SettlementRecord camp, RaidTrail trail) = Forked(asideStrength: 1900);
        GameWorld world = sim.World!;
        Go(sim);
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.AwaitingBranch);
        ScoutTrip waiting = Assert.Single(world.Scouting.Trips);
        sim.Enqueue(new ScoutOrderCommand(waiting.Scout, ScoutOrder.Branch, TrackFork.Aside));
        sim.Step();
        ScoutTrip aside = Assert.Single(world.Scouting.Trips);
        Assert.True(aside.Branch);
        Assert.True(aside.NextTick < waiting.NextTick, "he went on at once");
        Assert.DoesNotContain(TrackFork.ForkTaken, TrackReasons(world));
        Assert.Equal("ui.track.mode.reading_branch", Game.Ui.TrackText.ModeLine(k => k, sim, aside with { Mode = ScoutMode.Reading }));

        // The side way's end: he looks around it, writes, and walks back to the fork; the side way is known to lead astray now.
        StepUntil(sim, () => !Assert.Single(world.Scouting.Trips).Branch);
        ScoutTrip back = Assert.Single(world.Scouting.Trips);
        TrailFork fork = Now(sim, trail.Id).Fork!;
        Assert.Equal((ScoutMode.ToTrail, fork.At, fork.Marks[^1].Tile), (back.Mode, back.MarkIndex, back.Tile));
        Assert.True(fork.KnownAstray);
        Assert.True(world.Fog.IsExplored(fork.Marks[^1].Tile % world.Size, fork.Marks[^1].Tile / world.Size));
        Assert.Equal(TrackFork.ForkAstraySite, TrackReasons(world)[^1]);

        // Back at the fork he reads on along the trail without a second letter, and finds the camp.
        StepUntil(sim, () => !Assert.Single(world.Scouting.Trips).Searching);
        Assert.Equal(ScoutMode.FoundReturning, Assert.Single(world.Scouting.Trips).Mode);
        Assert.True(Scouting.IsFound(world, camp));
        Assert.Equal(1, TrackReasons(world).Count(r => r == TrackFork.ForkReached));
        Assert.Equal(1, Now(sim, trail.Id).Fork!.Letters);

        // «Решай сам» on a weaker side way: on along the trail at once.
        (Simulation self, _, RaidTrail weak) = Forked(asideStrength: 100);
        Go(self);
        StepUntil(self, () => Assert.Single(self.World!.Scouting.Trips).Mode == ScoutMode.AwaitingBranch);
        ScoutTrip asking = Assert.Single(self.World!.Scouting.Trips);
        Assert.Equal(TrackFork.Onward, TrackFork.Stronger(self, Now(self, weak.Id)));
        self.Enqueue(new ScoutOrderCommand(asking.Scout, ScoutOrder.Branch, TrackFork.Self));
        self.Step();
        ScoutTrip onward = Assert.Single(self.World.Scouting.Trips);
        Assert.False(onward.Branch);
        Assert.NotEqual(ScoutMode.AwaitingBranch, onward.Mode);
        Assert.True(onward.MarkIndex > weak.Fork!.At || onward.Mode == ScoutMode.Circling);
    }

    // The answer is refused off a fork, for an unknown way and for nobody; past the letters he takes the stronger way himself without waiting; «Вернуть»
    // calls a waiting scout home.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void RefusalsTheLetterLimitAndTheRecall()
    {
        (Simulation sim, _, RaidTrail trail) = Forked(asideStrength: 100);
        GameWorld world = sim.World!;
        Assert.Equal(Scouting.NoTrip, TrackFork.WhyNot(sim, EntityId.None, TrackFork.Self));
        ScoutTrip trip = Go(sim);
        Assert.Equal(TrackFork.NotAtFork, TrackFork.WhyNot(sim, trip.Scout, TrackFork.Self));
        sim.Enqueue(new ScoutOrderCommand(trip.Scout, ScoutOrder.Branch, TrackFork.Aside));
        sim.Step();
        CombatEvent refused = world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);
        Assert.Equal((ScoutOrderCommand.KindName, TrackFork.NotAtFork), (refused.Name, refused.Reason));

        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.AwaitingBranch);
        ScoutTrip waiting = Assert.Single(world.Scouting.Trips);
        Assert.Equal(TrackFork.UnknownWay, TrackFork.WhyNot(sim, waiting.Scout, 3));
        Assert.Null(Scouting.WhyNotRecall(sim, waiting.Scout));
        sim.Enqueue(new ScoutOrderCommand(waiting.Scout, ScoutOrder.Recall));
        sim.Step();
        Assert.Equal(ScoutMode.Returning, Assert.Single(world.Scouting.Trips).Mode);
        Assert.Contains(trail.Id, world.Factions.Trails.All.Select(t => t.Id));

        // Past the letters (two sent already) he does not wait: the stronger way at once, told as his own choice.
        (Simulation full, _, RaidTrail spent) = Forked(asideStrength: 100, letters: Rules.MaxLetters);
        GameWorld fullWorld = full.World!;
        Go(full);
        StepUntil(full, () => Assert.Single(fullWorld.Scouting.Trips) is { } t && (t.MarkIndex > spent.Fork!.At || t.Mode != ScoutMode.Reading && t.Mode != ScoutMode.ToTrail));
        Assert.DoesNotContain(TrackFork.ForkReached, TrackReasons(fullWorld));
        Assert.Contains(TrackFork.ForkTaken, TrackReasons(fullWorld));
        Assert.Equal(Rules.MaxLetters, Now(full, spent.Id).Fork!.Letters);
    }

    // A save while he waits at the fork and one while he reads the side way go on tick for tick; a side way without a fork, or a wait off the fork, does
    // not load; a fork off its trail does not load.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveAtTheForkGoesOnTickForTick()
    {
        (Simulation a, _, RaidTrail trail) = Forked(asideStrength: 1900);
        GameWorld world = a.World!;
        Go(a);
        StepUntil(a, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.AwaitingBranch);
        Check(a, a.Tick + Hour(a));
        ScoutTrip waiting = Assert.Single(world.Scouting.Trips);
        Assert.Equal(ScoutMode.AwaitingBranch, waiting.Mode);

        // A wait off the fork, or a side way on a trail without a fork, does not load.
        world.Scouting.Set(waiting with { MarkIndex = waiting.MarkIndex - 1 });
        Assert.False(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);
        world.Scouting.Set(waiting with { Mode = ScoutMode.Reading, Branch = true, MarkIndex = 99 });
        Assert.False(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);
        world.Scouting.Set(waiting);
        RaidTrail forked = Now(a, trail.Id);
        world.Factions.Trails.Set(forked with { Fork = forked.Fork! with { At = forked.LastMark } });
        Assert.False(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);
        world.Factions.Trails.Set(forked);
        Assert.True(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);

        // The answer as a replay writes it: the command read back from the replay's JSON does on a loaded copy what it does here.
        Simulation copy = SaveGame.Read(SaveGame.ToBytes(a), a.Content).Simulation!;
        var answer = new ScoutOrderCommand(waiting.Scout, ScoutOrder.Branch, TrackFork.Aside);
        var replay = new Core.Replay.ReplayFile(a.Seed, a.Content.ContentHash, a.Tick + 1, [new Core.Replay.ReplayCommand(a.Tick + 1, answer)]);
        Core.Replay.ReplayFile parsed = Core.Replay.ReplayFile.Parse(replay.ToJson());
        Assert.Equal(replay.Commands, parsed.Commands);
        a.Enqueue(answer);
        a.Step();
        copy.Enqueue(parsed.Commands[0].Command);
        copy.Step();
        Assert.Null(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        // On the side way.
        Assert.True(Assert.Single(world.Scouting.Trips).Branch);
        Check(a, a.Tick + (3 * Hour(a)));
    }

    // The save of `a` loads, writes the same bytes and goes on with the same hashes until `until`.
    private static void Check(Simulation a, long until)
    {
        byte[] bytes = SaveGame.ToBytes(a);
        SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(a.World!.Scouting.Trips, copy.World!.Scouting.Trips);
        Assert.Equal(a.World.Factions.Trails.All, copy.World.Factions.Trails.All);
        while (a.Tick < until)
        {
            a.Step();
            copy.Step();
        }

        Assert.Null(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }
}
