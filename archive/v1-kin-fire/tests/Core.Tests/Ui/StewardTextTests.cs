using Core.Entities;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim;
using Game.Cinema;
using Game.Ui;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Ui;

/// <summary>
/// Step 3a, wave 3а.6 (UX-09 «Староста»): the Game logic of the steward without Godot — the switch of four courses and its commands, what the
/// course holds, the pins' commands and tooltips, the chronicle's daily line.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StewardTextTests
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> _keys = new(() => File.ReadAllLines(Path.Combine(TestPaths.Root, "locale", "strings.csv"))
        .Skip(1).Select(l => l.Split(',')[0]).Distinct(StringComparer.Ordinal).ToDictionary(k => k, k => k, StringComparer.Ordinal));

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheSwitchHasFourCoursesWithWordsAndSendsOnlyAChange()
    {
        Simulation sim = NewGame();
        IReadOnlyList<string> keys = StewardText.CourseKeys(sim.Content);
        Assert.Equal(["steward.course.steady", "steward.course.build", "steward.course.stock", "steward.course.war"], keys);
        Assert.All(keys, k => Assert.True(_keys.Value.ContainsKey(k), k));
        Assert.All(sim.Content.Steward.Courses, c => Assert.True(_keys.Value.ContainsKey(StewardText.TipKey(c.Id)), c.Id));

        Assert.Equal(0, StewardText.CourseIndex(sim));
        Assert.Null(StewardText.Choose(sim, 0)); // already «ровно»
        Assert.Null(StewardText.Choose(sim, 7));
        Assert.Equal(new SetStewardCourseCommand("build"), StewardText.Choose(sim, 1));
        Assert.Empty(StewardText.Holds(sim)); // «ровно» holds nothing otherwise
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheLineNamesWhatTheCourseHoldsAndWhatThePlayerPinned()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        sim.Enqueue(new SetStockLimitCommand("stone", 40));
        sim.Enqueue(StewardText.Choose(sim, 1)!);
        sim.Step();

        IReadOnlyList<StewardHold> holds = StewardText.Holds(sim);
        Assert.Equal(["wood", "stone", "lumber", "stone_block"], holds.Select(h => h.Limit));
        Assert.Equal(new StewardHold("wood", 340, false), holds[0]);
        Assert.True(holds[1].Pinned); // set by hand: the steward leaves it at the player's 40
        Assert.Equal(40, sim.World!.StockHolds[sim.Content.Labor.LimitIndexOf("stone")]);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void APinPinsWhatIsFreeAndGivesBackWhatIsPinned()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        EntityId sawmill = Build(sim, "sawmill");
        Assert.Equal(new PinCommand("wood", EntityId.None, true), StewardText.Toggle(sim, "wood"));
        Assert.Equal(new PinCommand(string.Empty, sawmill, true), StewardText.Toggle(sim, sawmill));
        sim.Enqueue(StewardText.Toggle(sim, "wood"));
        sim.Enqueue(StewardText.Toggle(sim, sawmill));
        sim.Step();
        Assert.True(StewardText.IsPinned(sim, "wood"));
        Assert.True(StewardText.IsPinned(sim, sawmill));
        Assert.Equal(new PinCommand("wood", EntityId.None, false), StewardText.Toggle(sim, "wood"));
        Assert.Equal(new PinCommand(string.Empty, sawmill, false), StewardText.Toggle(sim, sawmill));

        // Every tooltip of a pin has its words.
        foreach (bool pinned in new[] { true, false })
        {
            foreach (bool active in new[] { true, false })
            {
                foreach (bool building in new[] { true, false })
                {
                    Assert.True(_keys.Value.ContainsKey(StewardText.PinTipKey(pinned, active, building)), $"{pinned} {active} {building}");
                }
            }
        }

        Assert.NotEqual(StewardText.PinTipKey(false, true, false), StewardText.PinTipKey(false, false, false));
        Assert.Equal(StewardText.PinTipKey(true, true, true), StewardText.PinTipKey(true, false, true));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheStewardsDayIsOneChronicleLine()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);
        sim.Enqueue(new SetStewardCourseCommand("build"));
        long report = sim.Calendar.FirstTickOf(sim.Now.Hour < sim.Content.Steward.ReportHour ? sim.Now.Day : sim.Now.Day + 1, sim.Content.Steward.ReportHour);
        Residents.ResidentTestWorld.StepTo(sim, report + 1);

        var found = new List<Moment>();
        watcher.Collect(sim, found);
        Moment day = Assert.Single(found, m => m.Kind == MomentKind.StewardReport);
        Assert.Equal("build", day.Name);
        MomentCard card = MomentText.For(day, "camp", sim.Calendar.TicksPerDay / 24, sim.Content);
        Assert.Null(card.Herald);
        Assert.Equal("chronicle.steward", card.Chronicle!.Key);
        Assert.Equal("steward.course.build", card.Chronicle.Args[0].Value);
        Assert.True(_keys.Value.ContainsKey("chronicle.steward"));
        var planner = new MomentPlanner(CinemaFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName))));
        Assert.Equal(Presentation.Chronicle, planner.Plan(card, 0));
    }
}
