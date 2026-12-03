using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim;
using Game.Cinema;
using Game.Sound;
using Game.Ui;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The presentation of wave 6 (plan «Замирить край» п. 7), Godot-free: the words of the factions window and of the subjugation button
/// (<see cref="FactionsText"/>), the friend tier that the label and the discount share, the moments the director makes of the new faction
/// events and the cues the router makes of them.
/// </summary>
public sealed class PacificationGameTests
{
    private static readonly Lazy<Dictionary<string, string[]>> _strings = new(() => LocalizationTests.ReadCsv(out _));

    private static readonly string[] _newSounds = ["camp_subjugated", "tribute_paid", "captive_freed", "order_new", "ally_arrive"];

    private static string Ru(string key) => Translate(key, 1);

    private static string En(string key) => Translate(key, 2);

    private static string Translate(string key, int column)
    {
        Assert.True(_strings.Value.TryGetValue(key, out string[]? cells), $"'{key}' is not in locale/strings.csv");
        return cells![column];
    }

    // A subjugated camp the player has seen, a captive and an open goods order of the humans, in a small town.
    private static (Simulation Sim, int Camp, int Village) NewWorld()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1);
        int village = AddCamp(sim, Human);
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == camp);
        settlements[index] = settlements[index] with { State = SettlementState.Subjugated, SubjugatedSinceTick = sim.Tick };
        Assert.True(world.Fog.Update([new RevealSource(settlements[index].X, settlements[index].Y, 3), new RevealSource(settlements[^1].X, settlements[^1].Y, 3)]));
        world.Factions.CaptivesList.Add(new CaptiveRecord(world.Factions.NextCaptiveId++, FactionIds.Player, Orc, Core.Buildings.Building.PlayerSettlement, Id("orc_warrior"), sim.Tick));
        world.Factions.OrdersList.Add(new NeighbourOrder(Human, 1, NeighbourOrderKind.Goods, village, Id("wood"), 400, -1, sim.Tick, sim.Tick + (4 * sim.Calendar.TicksPerDay)));
        return (sim, camp, village);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "FR-FAC-05")]
    public void TheFactionsWindowTellsTheSubjugatedCampTheCaptiveAndTheOrderWithoutRawKeys()
    {
        (Simulation sim, int camp, _) = NewWorld();
        IReadOnlyList<FactionView> view = FactionsView.Build(sim);
        FactionView orcs = view.Single(f => f.RaceId == "orc");
        FactionView humans = view.Single(f => f.RaceId == "human");
        FactionSettlementView subjugated = Assert.Single(orcs.Settlements, s => s.Id == camp);
        FactionCaptiveView captive = Assert.Single(orcs.Captives);
        FactionOrderView order = Assert.IsType<FactionOrderView>(humans.Order);
        Assert.Equal("subjugated", subjugated.State);
        Assert.True(subjugated.TributePerDay > 0);
        Assert.Equal(OrderRules.NotEnough, order.DeliverRefusal);

        foreach (Func<string, string> tr in new Func<string, string>[] { Ru, En })
        {
            string[] lines =
            [
                FactionsText.SettlementState(subjugated, tr), FactionsText.SubjugatedLine(subjugated, tr), FactionsText.ReleaseRefusal(SubjugationRules.WhyNotRelease(sim, camp), tr),
                FactionsText.CaptiveLine(captive, tr), FactionsText.RansomLabel(captive, tr), FactionsText.RansomTip(captive, tr, sim), FactionsText.ReleaseTip(sim, tr),
                FactionsText.OrderLine(order, tr), FactionsText.DeliverRefusal(order.DeliverRefusal, tr), FactionsText.Tiers(sim, tr),
                FactionsText.SubjugateTip(sim, sim.World!.Factions.Settlements.First(s => s.Id == camp), tr),
            ];
            Assert.All(lines.Where(l => l.Length > 0), l =>
            {
                Assert.DoesNotContain("ui.", l, StringComparison.Ordinal);
                Assert.DoesNotContain("{", l, StringComparison.Ordinal);
            });
            Assert.Equal(string.Empty, lines[2]); // a subjugated camp may be released: no refusal
        }

        // The numbers of the data reach the lines: the tribute, the ransom, the order's have/need and days.
        Assert.Contains(subjugated.TributePerDay.ToString(System.Globalization.CultureInfo.InvariantCulture), FactionsText.SubjugatedLine(subjugated, En), StringComparison.Ordinal);
        Assert.Contains(captive.Ransom.ToString(System.Globalization.CultureInfo.InvariantCulture), FactionsText.RansomLabel(captive, En), StringComparison.Ordinal);
        string orderLine = FactionsText.OrderLine(order, En);
        Assert.Contains("0 of 400", orderLine, StringComparison.Ordinal);
        Assert.Contains("4 days", orderLine, StringComparison.Ordinal);
        Assert.Contains("Wood", orderLine, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void ALairOrderNamesThePlaceAndEveryRefusalOfTheButtonsIsTranslated()
    {
        var lair = new FactionOrderView(2, "human", 5, "clear_lair", string.Empty, 0, 0, "old_mine", 40, 41, 3, 0, 80, 10, "order_done", 10, "order_failed", -3, OrderRules.NotGoods);
        string line = FactionsText.OrderLine(lair, En);
        Assert.Contains("40,41", line, StringComparison.Ordinal);
        Assert.Contains("3 days", line, StringComparison.Ordinal);
        Assert.DoesNotContain("lair.kind", line, StringComparison.Ordinal);

        foreach (string why in new[]
        {
            SubjugationRules.ReleaseOff, SubjugationRules.NotSubjugated, PlayerRaidRules.NoSettlement, CaptiveRules.NoCaptive, CaptiveRules.FactionPoor,
            OrderRules.NoOrder, OrderRules.NotGoods, OrderRules.Expired, OrderRules.NotEnough,
        })
        {
            Assert.NotEmpty(Ru(FactionsText.RefusalPrefix + why));
            Assert.NotEmpty(En(FactionsText.RefusalPrefix + why));
        }

        // The refusals of the subjugation button (a campaign or a plain raid) and every relation reason the window lists have names.
        Assert.NotEmpty(Ru("ui.campaign.refused." + PlayerRaidRules.SubjugatedTarget));
        Assert.NotEmpty(Ru("ui.player_raid.refused." + PlayerRaidRules.SubjugatedTarget));
        foreach (RelationModifierDef reason in SimTestData.Real.RelationModifiers)
        {
            Assert.NotEmpty(Ru(FactionsText.ReasonKey(reason.Id)));
            Assert.NotEmpty(En(FactionsText.ReasonKey(reason.Id)));
        }
    }

    [Fact]
    [Trait("Req", "FR-FAC-05")]
    public void ARansomThatTheFactionCannotPayIsShutWithItsReasonAsTheTip()
    {
        (Simulation sim, _, _) = NewWorld();
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            settlements[i] = settlements[i] with { Treasury = 0 };
        }

        FactionCaptiveView captive = Assert.Single(FactionsView.Build(sim).Single(f => f.RaceId == "orc").Captives);

        Assert.Equal(CaptiveRules.FactionPoor, captive.RansomRefusal);
        Assert.Equal(Ru(FactionsText.RefusalPrefix + CaptiveRules.FactionPoor), FactionsText.RansomTip(captive, Ru, sim));
    }

    // Wave 6 (open issue of the plan): at exactly the friendly threshold the label said neutral while the friend's discount applied.
    [Theory]
    [Trait("Req", "FR-FAC-05")]
    [InlineData(-5)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(49)]
    [InlineData(50)]
    public void TheFriendLabelAndTheFriendDiscountChangeAtTheSameRelation(int relation)
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1);
        AddCamp(sim, Human);
        int shift = relation - RelationRules.Get(sim, FactionIds.Player, Human);
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, Id("debug"), 0, shift));
        Assert.Equal(relation, RelationRules.Get(sim, FactionIds.Player, Human));

        string stance = FactionsView.Build(sim).Single(f => f.RaceId == "human").Stance;

        Assert.Equal(FriendPerks.IsFriend(sim, Human), stance is FactionsView.Friendly or FactionsView.Alliance);
        Assert.Equal(FriendPerks.IsAlly(sim, Human), stance == FactionsView.Alliance);
        Assert.Equal(relation >= sim.Content.Factions.FriendlyMin ? sim.Content.Factions.FriendPerks.MarketDiscountPermille : 0, FriendPerks.MarketDiscountPermille(sim, Human));
    }

    [Fact]
    public void TheTiersLineNamesTheThresholdsAndThePerksOfTheData()
    {
        Simulation sim = RaidTestWorld.NewTown(villagers: 1).Sim;
        FactionBalanceDef f = sim.Content.Factions;

        string en = FactionsText.Tiers(sim, En);

        Assert.Contains("+" + f.FriendlyMin, en, StringComparison.Ordinal);
        Assert.Contains(FactionsText.PercentOf(f.FriendPerks.MarketDiscountPermille) + " %", en, StringComparison.Ordinal);
        Assert.Contains(FactionsText.PercentOf(f.FriendPerks.PoachDiscountPermille) + " %", en, StringComparison.Ordinal);
        Assert.Contains("+" + f.AllianceMin, en, StringComparison.Ordinal);
        Assert.Equal("друг", Ru("ui.factions.stance.friendly"));
        Assert.Equal("союз", Ru("ui.factions.stance.alliance"));
        Assert.Equal("10", FactionsText.PercentOf(100));
        Assert.Equal("12.5", FactionsText.PercentOf(125));
    }

    [Fact]
    public void TheSubjugationButtonSaysWhatItGivesAndCosts()
    {
        (Simulation sim, int camp, _) = NewWorld();
        SettlementRecord record = sim.World!.Factions.Settlements.Single(s => s.Id == camp);
        string tip = FactionsText.SubjugateTip(sim, record, En);

        Assert.Contains(SubjugationRules.TributeOf(sim.Content, record).ToString(System.Globalization.CultureInfo.InvariantCulture) + " gold a day", tip, StringComparison.Ordinal);
        Assert.Contains("-20", tip, StringComparison.Ordinal);
        string line = FactionsText.SubjugateLine(sim, record, En);
        Assert.Contains(SubjugationRules.TributeOf(sim.Content, record).ToString(System.Globalization.CultureInfo.InvariantCulture) + " gold a day", line, StringComparison.Ordinal);
        Assert.True(line.Length < tip.Length, "the line in the campaign window is shorter than the tooltip");
        long perHour = sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay;
        Assert.Contains(" " + ((sim.Content.Factions.Subjugation.SubjugateTicks + perHour - 1) / perHour) + " h", tip, StringComparison.Ordinal);
    }

    // Every kind of faction event wave 6 added becomes a moment of its own kind (the watcher is the one place the game reads them), and
    // each moment has words and a level in the cinema data.
    [Fact]
    public void EveryFactionEventOfWaveSixBecomesAMomentWithWordsAndALevel()
    {
        (Simulation sim, int camp, int village) = NewWorld();
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);
        var expected = new Dictionary<FactionEventKind, MomentKind>
        {
            [FactionEventKind.SubjugationStarted] = MomentKind.SubjugationStarted,
            [FactionEventKind.CampSubjugated] = MomentKind.CampSubjugated,
            [FactionEventKind.TributePaid] = MomentKind.TributePaid,
            [FactionEventKind.CampReleased] = MomentKind.CampReleased,
            [FactionEventKind.CaptivesTaken] = MomentKind.CaptivesTaken,
            [FactionEventKind.CaptiveReleased] = MomentKind.CaptiveReleased,
            [FactionEventKind.CaptiveRansomed] = MomentKind.CaptiveRansomed,
            [FactionEventKind.CaptiveLetGo] = MomentKind.CaptiveLetGo,
            [FactionEventKind.OrderGiven] = MomentKind.OrderGiven,
            [FactionEventKind.OrderDone] = MomentKind.OrderDone,
            [FactionEventKind.OrderFailed] = MomentKind.OrderFailed,
            [FactionEventKind.AllyHelpSent] = MomentKind.AllyHelpSent,
            [FactionEventKind.AllyArrived] = MomentKind.AllyArrived,
            [FactionEventKind.AllyLeft] = MomentKind.AllyLeft,
        };
        // The kinds of wave 6 are the run from SubjugationStarted to AllyLeft; the track of concept rework step 1 (RaidTrack) has its own test
        // (War/TrackRaidTests: every step becomes a letter of the track).
        Assert.Equal(Enum.GetValues<FactionEventKind>().Where(k => k is >= FactionEventKind.SubjugationStarted and <= FactionEventKind.AllyLeft).OrderBy(k => k),
            expected.Keys.OrderBy(k => k));

        foreach ((FactionEventKind kind, _) in expected)
        {
            byte faction = kind is FactionEventKind.OrderGiven or FactionEventKind.OrderDone or FactionEventKind.OrderFailed or FactionEventKind.AllyHelpSent
                or FactionEventKind.AllyArrived or FactionEventKind.AllyLeft ? Human : Orc;
            int settlement = faction == Human ? village : camp;
            world.AddFactionEvent(sim.Tick, kind, faction, settlement, kind == FactionEventKind.OrderGiven ? "goods" : kind == FactionEventKind.AllyLeft ? AllyHelpRules.WentHome : string.Empty,
                kind == FactionEventKind.OrderGiven ? 400 : 3, 1, CompassDirection.North, sim.Tick + 3000);
        }

        var moments = new List<Moment>();
        watcher.Collect(sim, moments);

        CinemaFile cinema = CinemaFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Root, "data", "ui", "cinema.json")));
        foreach ((FactionEventKind kind, MomentKind moment) in expected)
        {
            Moment found = Assert.Single(moments, m => m.Kind == moment);
            MomentCard card = MomentText.For(found, "village", 100, SimTestData.Real);
            Assert.True(card.Herald is not null || card.Chronicle is not null, kind.ToString());
            Assert.True(cinema.LevelOf(moment) <= CinemaFile.LetterLevel, moment.ToString());
            Assert.Equal(cinema.LevelOf(moment) >= CinemaFile.LetterLevel, card.HasLetter);
        }

        // The subjugated camp and a neighbour's order are the two letters; a day's tribute is a herald line, not a letter.
        Assert.Equal(CinemaFile.LetterLevel, cinema.LevelOf(MomentKind.CampSubjugated));
        Assert.Equal(CinemaFile.LetterLevel, cinema.LevelOf(MomentKind.OrderGiven));
        Assert.Equal(CinemaFile.HeraldLevel, cinema.LevelOf(MomentKind.TributePaid));
        Moment order = Assert.Single(moments, m => m.Kind == MomentKind.OrderGiven);
        Assert.Equal("wood", order.Name); // the order the world holds, not the event's bare numbers
        Assert.Equal(400, order.Numbers[0]);
        Assert.Equal((world.Factions.Settlements.Single(s => s.Id == village).X, world.Factions.Settlements.Single(s => s.Id == village).Y), (order.X, order.Y));
    }

    [Fact]
    public void TheNewEventsGetTheirSoundsAndEveryCueIsInTheSoundData()
    {
        (Simulation sim, int camp, _) = NewWorld();
        GameWorld world = sim.World!;
        var router = new AudioRouter();
        router.Collect(sim, []);
        var expected = new Dictionary<FactionEventKind, string>
        {
            [FactionEventKind.CampSubjugated] = AudioEventKeys.CampSubjugated,
            [FactionEventKind.TributePaid] = AudioEventKeys.TributePaid,
            [FactionEventKind.CaptiveReleased] = AudioEventKeys.CaptiveFreed,
            [FactionEventKind.CaptiveRansomed] = AudioEventKeys.CaptiveFreed,
            [FactionEventKind.CampReleased] = AudioEventKeys.CaptiveFreed,
            [FactionEventKind.OrderGiven] = AudioEventKeys.OrderNew,
            [FactionEventKind.OrderDone] = AudioEventKeys.OrderDone,
            [FactionEventKind.OrderFailed] = AudioEventKeys.OrderFailed,
            [FactionEventKind.AllyArrived] = AudioEventKeys.AllyArrive,
        };
        AudioConfig config = AudioConfig.Parse(file => File.ReadAllText(Path.Combine(TestPaths.Root, "data", "audio", file)));
        foreach ((FactionEventKind kind, string key) in expected)
        {
            sim.Step();
            world.AddFactionEvent(sim.Tick, kind, Orc, camp, string.Empty, 1, 1, CompassDirection.North, 0);
            var cues = new List<AudioCue>();
            router.Collect(sim, cues);

            Assert.Contains(cues, c => c.Key == key);
            Assert.Contains(config.Sounds.Events, e => e.Event == key);
        }

        Assert.All(_newSounds, id => Assert.Contains(config.Sounds.Sounds, s => s.Id == id));
    }
}
