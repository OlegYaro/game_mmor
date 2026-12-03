using System.Text.RegularExpressions;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.War;
using Game.Cinema;
using Game.Ui;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Ui;

/// <summary>
/// The words and the arithmetic of the development ladder's interface (wave 4b-4, 05_progression §2–§4, ADR 0037): the tavern's offers,
/// the scout lodge's order and its scouts, the stable's rider, the Horde's strip and the letters of the ladder. Core decides, the interface
/// only says: every refusal Core can give has its words in both languages, the lines follow the data, and the cinema turns each event of
/// the ladder into a moment with a level.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed partial class LadderTextTests
{
    private static readonly Lazy<Dictionary<string, string[]>> _strings = new(() => LocalizationTests.ReadCsv(out _));

    private static ContentCatalog Content => SimTestData.Real;

    private static string En(string key) => _strings.Value[key][2];

    private static string Ru(string key) => _strings.Value[key][1];

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Placeholder();

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryKeyTheLadderShowsIsInBothLanguagesAndTakesItsArguments()
    {
        var keys = new List<(string Key, int Args)>();
        keys.AddRange(LadderText.TavernReasons.Select(r => (LadderText.WhyKey("tavern", r), 0)));
        keys.AddRange(LadderText.ScoutReasons.Select(r => (LadderText.WhyKey("scout", r), 0)));
        keys.AddRange(LadderText.StableReasons.Select(r => (LadderText.WhyKey("stable", r), 0)));
        keys.AddRange([("ui.scout.phase.going", 0), ("ui.scout.phase.watching", 0), ("ui.scout.phase.returning", 0), ("ui.tavern.rumour.line", 2), ("ui.tavern.veteran.line", 2),
            ("ui.tavern.rest", 1), ("ui.scout.out", 2), ("ui.scout.trip", 4), ("ui.scout.camp", 2), ("ui.stable.line", 5), ("ui.horde.declared", 4), ("ui.horde.marching", 2),
            ("ui.tavern.title", 0), ("ui.tavern.rumour", 0), ("ui.tavern.veteran", 0), ("ui.tavern.veteran.none", 0),
            ("ui.scout.title", 0), ("ui.scout.empty", 0), ("ui.scout.go", 0), ("ui.target.scout", 0), ("ui.stable.title", 0), ("ui.stable.empty", 0), ("ui.stable.full", 0),
            ("ui.stable.train", 0)]);

        foreach ((string key, int args) in keys)
        {
            Assert.True(_strings.Value.TryGetValue(key, out string[]? row), $"'{key}' is not in locale/strings.csv");
            Assert.False(string.IsNullOrWhiteSpace(row![1]), $"'{key}' has no Russian text");
            Assert.False(string.IsNullOrWhiteSpace(row[2]), $"'{key}' has no English text");
            Assert.True(Placeholders(row[1]) <= args && Placeholders(row[2]) <= args, $"'{key}' wants more than {args} argument(s)");
        }
    }

    // The highest placeholder number plus one (0 for a text without any).
    private static int Placeholders(string text) =>
        Placeholder().Matches(text).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) + 1).DefaultIfEmpty(0).Max();

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-PROG-01")]
    public void TheTavernLinesSayThePricesTheRestAndTheEraWithoutVeterans()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 4);
        EntityId tavern = SiegeTestWorld.Fort(sim, "tavern", x + 1, y + 1);
        TavernDef offers = TavernRules.OffersOf(sim, tavern)!;
        Assert.Null(TavernRules.OffersOf(sim, storage));

        Assert.Equal($"A rumour of ruins with a blueprint: {offers.RumourGold} gold, once in {offers.RumourCooldownDays} days. The ruins are marked on the map.",
            LadderText.RumourLine(En, sim, offers));
        Assert.Equal(En("ui.tavern.veteran.none"), LadderText.VeteranLine(En, sim, tavern, offers)); // a camp: no veterans
        world.ReachedEra = Content.TryGetId("town", out DefId town) ? town : throw new KeyNotFoundException("town");
        string veteran = LadderText.VeteranLine(En, sim, tavern, offers);
        Assert.Contains($"{offers.VeteranGoldIn(3)} gold, once in {offers.VeteranCooldownDays} days.", veteran, StringComparison.Ordinal);
        Assert.DoesNotContain("Resting", veteran, StringComparison.Ordinal);

        // Bought a rumour: the line tells the days it rests, down to none.
        world.Tavern.LastRumourTick = sim.Tick;
        Assert.EndsWith($"Resting: {offers.RumourCooldownDays} more days", LadderText.RumourLine(En, sim, offers), StringComparison.Ordinal);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, sim.Tick + (sim.Calendar.TicksPerDay * offers.RumourCooldownDays));
        Assert.DoesNotContain("Resting", LadderText.RumourLine(En, sim, offers), StringComparison.Ordinal);
        Assert.Equal(0, LadderText.DaysUntil(sim, sim.Tick));
        Assert.Equal(1, LadderText.DaysUntil(sim, sim.Tick + 1));
        Assert.Equal(2, LadderText.DaysUntil(sim, sim.Tick + sim.Calendar.TicksPerDay + 1));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR-04")]
    public void TheStableLineSaysTheRidersTheirPriceAndTheKeepAndTheListIsCores()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Core.Tests.Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        RidersDef riders = Content.Combat.Riders!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 4);
        EntityId barracks = SiegeTestWorld.Fort(sim, "barracks", x + 1, y + 1);
        EntityId stable = SiegeTestWorld.Fort(sim, riders.Building, x + 5, y + 1);
        CombatTestWorld.Arm(sim, 2);
        EntityId guard = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(Core.Buildings.BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, guard, "guard")).Result);

        Assert.Equal($"Riders: 0 of {riders.Places}. A rider costs {riders.GoldCost} gold at once and {riders.UpkeepGoldPerDay} gold a day; all riders: 0 gold a day.",
            LadderText.StableLine(En, sim));
        Assert.Equal([guard], Stables.Candidates(sim, stable));
        Assert.Equal(Stables.NotAStable, Stables.WhyNot(sim, barracks, EntityId.None));
        Assert.NotEqual(Stables.NotAStable, Stables.WhyNot(sim, stable, EntityId.None)); // the panel shows for a stable
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR-07")]
    public void TheScoutLodgeListsKnownCampsNearestFirstAndTheScoutsOnTheRoadWithTheirPhase()
    {
        ContentCatalog content = SimTestData.WithFile("balance/campaign.json", json => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 0", StringComparison.Ordinal));
        ScoutingDef rules = content.Campaign.Scouting!;
        Simulation sim = WithoutAutoWants(Simulation.CreateNewGame(content,
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap));
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 100);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 4, 4);
        EntityId lodge = SiegeTestWorld.Fort(sim, rules.Building, x + 1, y + 1);
        GameWorld world = sim.World!;
        EntityId laborer = JobTestWorld.SpawnIdle(sim, "farmer");

        // Nothing is known yet: no camp to list, and the target card gets Core's refusal.
        Assert.Empty(LadderText.KnownCamps(sim, lodge));
        SettlementRecord anyCamp = world.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        Assert.Equal((lodge, Scouting.UnknownCamp), (LadderText.LodgeFor(sim, anyCamp.Id, out string? why), why));

        sim.Enqueue(new RevealAllCommand());
        Run(sim, 1);
        IReadOnlyList<SettlementRecord> camps = LadderText.KnownCamps(sim, lodge);
        Assert.NotEmpty(camps);
        Building b = world.Buildings.Get(lodge);
        int[] distances = [.. camps.Select(c => Math.Max(Math.Abs(c.X - b.X), Math.Abs(c.Y - b.Y)))];
        Assert.Equal(distances.Order(), distances);
        SettlementRecord camp = camps[0];
        Assert.Equal((lodge, (string?)null), (LadderText.LodgeFor(sim, camp.Id, out why), why));
        Assert.Equal($"Scouts out: 0 of {rules.ScoutsPerLodge}", LadderText.ScoutsLine(En, sim, lodge));
        Assert.Empty(LadderText.TripsOf(sim, lodge));

        sim.Enqueue(new ScoutCommand(lodge, camp.Id));
        Run(sim, 1);
        ScoutTrip trip = Assert.Single(LadderText.TripsOf(sim, lodge));
        Assert.Equal(laborer, trip.Scout);
        Assert.Equal($"Scouts out: 1 of {rules.ScoutsPerLodge}", LadderText.ScoutsLine(En, sim, lodge));
        Assert.Equal("going", LadderText.ScoutPhase(sim, trip));
        Assert.True(LadderText.ScoutHoursLeft(sim, trip) >= 1);
        string line = LadderText.TripLine(En, sim, trip, "Boris");
        Assert.StartsWith("Boris → Orcs: going to the camp, ", line, StringComparison.Ordinal);
        Assert.Equal((lodge, Scouting.AlreadyOut), (LadderText.LodgeFor(sim, camp.Id, out why), why));

        Run(sim, (int)(trip.WatchEndTick - rules.LookTicks - sim.Tick));
        Assert.Equal("watching", LadderText.ScoutPhase(sim, Assert.Single(world.Scouting.Trips)));
        Run(sim, (int)(trip.WatchEndTick - sim.Tick));
        Assert.Equal("returning", LadderText.ScoutPhase(sim, Assert.Single(world.Scouting.Trips)));
        Run(sim, (int)(trip.HomeTick - sim.Tick));
        Assert.Empty(LadderText.TripsOf(sim, lodge));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR")]
    public void TheHordeStripShowsOnlyADeclaredOrMarchingHordeWithItsReadinessAndJoiners()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        HordeStripInfo none = LadderText.Horde(sim);
        Assert.False(none.Visible);
        Assert.Equal((HordeStage.None, 0), (none.Stage, none.ReadinessPermille));

        var declared = new HordeStripInfo(HordeStage.Declared, 400, 3, 2, 40, 0, "orc");
        var marching = new HordeStripInfo(HordeStage.Marching, 1000, 0, 2, 40, 55, "orc");
        Assert.True(declared.Visible);
        Assert.True(marching.Visible);
        Assert.False(new HordeStripInfo(HordeStage.Beaten, 1000, 0, 0, 0, 55, "orc").Visible);
        Assert.Equal("The Great Horde (Orcs): the horn has sounded, it marches in 3 days. Camps joining: 2, about 40 points", LadderText.HordeLine(En, declared));
        Assert.Equal("The Great Horde (Orcs) marches on you: 55 fighters", LadderText.HordeLine(En, marching));
        Assert.Equal("Великая орда (Орки) идёт на вас: бойцов — 55", LadderText.HordeLine(Ru, marching));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-PROG-01")]
    public void EveryEventOfTheLadderBecomesAMomentWithWordsAndTheLetterLevelsHoldTheLetters()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.RumourBought, "ruins", "12,34", 80);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.VeteranHired, "guard", string.Empty, 180);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeDeclared, "orc", "7", 5);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeMarched, "orc", "7", 55);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeBeaten, "orc", "7", 5);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeNotBeaten, "orc", string.Empty, 1);
        var moments = new List<Moment>();
        watcher.Collect(sim, moments);

        CinemaFile cinema = CinemaFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Root, "data", "ui", "cinema.json")));
        MomentKind[] kinds =
        [
            MomentKind.RumourBought, MomentKind.VeteranHired, MomentKind.HordeDeclared, MomentKind.HordeMarched, MomentKind.HordeBeaten, MomentKind.HordeNotBeaten,
        ];
        foreach (MomentKind kind in kinds)
        {
            Moment found = Assert.Single(moments, m => m.Kind == kind);
            MomentCard card = MomentText.For(found, "town", 100, Content);
            Assert.True(card.Herald is not null && card.Chronicle is not null, kind.ToString());
            Assert.Equal(cinema.LevelOf(kind) >= CinemaFile.LetterLevel, card.HasLetter);
        }

        Assert.Equal((12, 34), (moments.Single(m => m.Kind == MomentKind.RumourBought).X, moments.Single(m => m.Kind == MomentKind.RumourBought).Y));
        Assert.Equal("guard", moments.Single(m => m.Kind == MomentKind.VeteranHired).Profession);
        Assert.Equal(5, moments.Single(m => m.Kind == MomentKind.HordeDeclared).Amount);
        Assert.All(new[] { MomentKind.HordeDeclared, MomentKind.HordeBeaten }, k => Assert.Equal(CinemaFile.LetterLevel, cinema.LevelOf(k)));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void TheLetterOfAnEraFillsEveryPlaceOfItsTextAndNothingMore()
    {
        foreach (string era in new[] { "village", "town" })
        {
            MomentCard card = MomentText.For(new Moment(MomentKind.EraReached, 0) { EraId = era }, era, 100, Content);
            string[] row = _strings.Value[card.LetterBody!.Key];
            Assert.Equal(card.LetterBody.Args.Count, Placeholders(row[1]));
            Assert.Equal(card.LetterBody.Args.Count, Placeholders(row[2]));
        }
    }

    // Steps with the scouting's part after each step.
    private static void Run(Simulation sim, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Step();
            Scouting.Tick(sim);
        }
    }
}
