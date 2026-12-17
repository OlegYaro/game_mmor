using Core.Content;
using Core.Raids;
using Core.Tests.Content;
using Core.Tests.Sim;
using Game.Cinema;

namespace Core.Tests.Cinema;

/// <summary>
/// Step 3b wave 3б.17 (VIS-27, VIS-31): the two scenes of the search without Godot — the clues after a raid went away (the timeline of the frames, where
/// they look) and the camp found (the scout's way laid on a sheet with its loops, the camp's sketch), their limits in <c>cinema.json scenes</c> (10 and
/// 15 seconds), and the planner's choice of a scene or a letter.
/// </summary>
public sealed class SearchScenesTests
{
    private static readonly CinemaFile _data = CinemaFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName)));

    private static string Text => File.ReadAllText(Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName));

    private static string Changed(Func<string, string> change) => change(Text);

    private static MomentCard RetreatedCard() =>
        MomentText.For(new Moment(MomentKind.RaidRetreated, 0, 4, 4) { Faction = "orc", Amount = 2, Direction = CompassDirection.NorthEast }, "village", 100, SimTestData.Real);

    private static Moment FoundMoment(int camp = 7) =>
        new(MomentKind.CampaignReport, 0, 30, 40) { Faction = "orc", Reason = MomentText.TrackPrefix + Scouting.TrackFound, Name = "Bram", Amount = 1, AtTick = 900, Numbers = [camp] };

    [Fact]
    public void TheScenesStayWithinTheLimitsOfThePlanAndTheParserRefusesLongerOnes()
    {
        CinemaScenes s = _data.Scenes;
        float back = _data.Timing.ShotOutSeconds;

        Assert.InRange(s.ClueSeconds, 1f, 10f);
        Assert.InRange(s.FoundSeconds, 1f, 15f);
        Assert.True(s.ClueLength(shield: true, back) <= s.ClueSeconds);
        Assert.True(s.FoundLength(back) <= s.FoundSeconds);
        Assert.True(s.ClueLength(shield: false, back) < s.ClueLength(shield: true, back)); // no shield, no frame for it

        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(Changed(t => t.Replace("\"clueCrowsSeconds\": 1.8", "\"clueCrowsSeconds\": 4.5", StringComparison.Ordinal))));
        Assert.Throws<InvalidDataException>(() => CinemaFile.Parse(Changed(t => t.Replace("\"foundCampSeconds\": 5", "\"foundCampSeconds\": 9", StringComparison.Ordinal))));
    }

    [Fact]
    public void TheCluesSceneGoesGateShieldCrowsAndLeavesTheShieldOutWhenNoneLies()
    {
        CinemaScenes s = _data.Scenes;
        IReadOnlyList<ClueShot> withShield = ClueSceneRules.Shots(s, shield: true);
        IReadOnlyList<ClueShot> without = ClueSceneRules.Shots(s, shield: false);

        Assert.Equal([ClueFrame.Gate, ClueFrame.Shield, ClueFrame.Crows], withShield.Select(x => x.Frame));
        Assert.Equal([ClueFrame.Gate, ClueFrame.Crows], without.Select(x => x.Frame));
        Assert.Equal(0f, withShield[0].At);
        Assert.Equal(withShield[0].Glide + withShield[0].Stay, withShield[1].At, 3);
        Assert.Equal(s.ClueLength(shield: true, 0f), ClueSceneRules.EndOfShots(withShield), 3);
        Assert.Equal(s.ClueLength(shield: false, 0f), ClueSceneRules.EndOfShots(without), 3);
    }

    [Fact]
    public void TheCluesLeadTheWayTheTownTrailGoesAndTheCrowsAreFollowedAlongIt()
    {
        var site = new RaidClueSite(10f, 10f, 0.7071f, -0.7071f, 14, true, 3, 1f, 0, 5);

        Assert.Equal(CompassDirection.NorthEast, ClueSceneRules.Heading(site));
        Assert.Equal(CompassDirection.South, ClueSceneRules.Heading(site with { DirX = 0f, DirY = 1f }));
        Assert.Equal(CompassDirection.West, ClueSceneRules.Heading(site with { DirX = -1f, DirY = 0f }));
        (float x, float y) = ClueSceneRules.FlightPoint(site with { DirX = 1f, DirY = 0f }, 14);
        Assert.Equal((24f, 10f), (x, y));
    }

    [Fact]
    public void ARaidThatLeftIsAClueSceneAndACampFoundIsASceneWithTheirTitlesButNotInCooldownOrWithScenesOff()
    {
        var planner = new MomentPlanner(_data);
        MomentCard retreated = RetreatedCard();
        MomentCard found = MomentText.For(FoundMoment(), "village", 100, SimTestData.Real);

        Assert.True(retreated.HasTitle);
        Assert.True(found.HasTitle);
        Assert.True(retreated.HasLetter);
        Assert.True(found.HasLetter);
        Assert.Equal(Presentation.Scene, planner.Plan(retreated, 0));
        Assert.Equal(Presentation.Letter, planner.Plan(found, 5)); // the cooldown: one scene at a time
        Assert.Equal(Presentation.Scene, planner.Plan(found, 5 + _data.Timing.SceneCooldownSeconds));
        Assert.Equal(Presentation.Letter, new MomentPlanner(_data) { Level = CinemaLevel.Letters }.Plan(found, 0));
        Assert.Equal(Presentation.Herald, new MomentPlanner(_data) { Level = CinemaLevel.Off }.Plan(retreated, 0));

        // The word of a camp found is a scene by its own level, not the track's other letters.
        MomentCard lost = MomentText.For(FoundMoment() with { Reason = MomentText.TrackPrefix + Scouting.TrackLostTrail }, "village", 100, SimTestData.Real);
        Assert.Equal(Presentation.Letter, new MomentPlanner(_data).Plan(lost, 0));
        CinemaFile noScene = CinemaFile.Parse(Changed(t => t.Replace("\"campFoundLevel\": 3", "\"campFoundLevel\": 2", StringComparison.Ordinal)));
        Assert.Equal(Presentation.Letter, new MomentPlanner(noScene).Plan(found, 0));
    }

    [Fact]
    public void TheScoutsWayIsLaidInTheUnitSquareWithItsLoopsAndWhereAnEarlierScoutLostTheTrail()
    {
        int size = 100;
        // From the town at (10, 10) east to (30, 10), a round at (20..22, 10..12), on to the camp at (40, 12).
        int[] path = [.. Enumerable.Range(12, 9).Select(x => (10 * size) + x), (11 * size) + 21, (12 * size) + 22, (12 * size) + 21, (11 * size) + 20, (10 * size) + 20,
            (10 * size) + 21, (10 * size) + 22, (10 * size) + 23, (10 * size) + 24, (11 * size) + 25, (12 * size) + 26, (12 * size) + 28, (12 * size) + 30];
        FoundMap? map = FoundSceneRules.Layout(path, (10 * size) + 10, (12 * size) + 40, size, lostBefore: true);

        Assert.NotNull(map);
        Assert.Equal(path.Length, map.Way.Count);
        Assert.All(map.Way.Append(map.Home).Append(map.Camp), p => Assert.InRange(p.X, 0f, 1f));
        Assert.All(map.Way.Append(map.Home).Append(map.Camp), p => Assert.InRange(p.Y, 0f, 1f));
        Assert.True(map.Camp.X > map.Way[^1].X && map.Way[0].X > map.Home.X); // east is right
        Assert.Equal(0, map.LostAt);
        Assert.Equal(-1, FoundSceneRules.Layout(path, (10 * size) + 10, (12 * size) + 40, size, lostBefore: false)!.LostAt);
        MapLoop loop = Assert.Single(map.Loops);
        Assert.InRange(loop.X, 0.3f, 0.7f);
        Assert.True(loop.Radius > 0f && loop.Index >= FoundSceneRules.LoopGapSteps);
        Assert.Null(FoundSceneRules.Layout([], 1, 2, size, lostBefore: false));

        // A straight way has no loop, and the same input gives the same map.
        int[] straight = [.. Enumerable.Range(12, 20).Select(x => (10 * size) + x)];
        Assert.Empty(FoundSceneRules.Layout(straight, (10 * size) + 10, (10 * size) + 40, size, lostBefore: false)!.Loops);
        FoundMap again = FoundSceneRules.Layout(path, (10 * size) + 10, (12 * size) + 40, size, lostBefore: true)!;
        Assert.Equal(map.Way, again.Way);
        Assert.Equal(map.Loops, again.Loops);
        Assert.Equal((map.Home, map.Camp), (again.Home, again.Camp));
    }

    [Fact]
    public void TheSketchOfACampIsItsTemplateWithTheWallsLinkedAndEveryKindOfBuildingNamed()
    {
        SettlementTemplateDef camp = SimTestData.Real.SettlementTemplates.First(t => t.Race == "orc" && !t.Stand && t.Buildings.Any(b => b.Building == "orc_hut"));
        CampSketch sketch = FoundSceneRules.SketchOf(camp);

        Assert.Equal(camp.Buildings.Count, sketch.Marks.Count);
        Assert.Contains(sketch.Marks, m => m.Kind == SketchKind.Hut);
        Assert.Contains(sketch.Marks, m => m.Kind == SketchKind.Wall);
        Assert.NotEmpty(sketch.Links);
        Assert.All(sketch.Links, l => Assert.Equal(1, Math.Abs(l.X2 - l.X1) + Math.Abs(l.Y2 - l.Y1))); // neighbours only
        Assert.All(sketch.Marks, m => Assert.True(Math.Abs(m.X) <= sketch.Half && Math.Abs(m.Y) <= sketch.Half));
        Assert.Equal((SketchKind.Wall, SketchKind.Gate, SketchKind.Tower, SketchKind.Hall, SketchKind.Fire, SketchKind.Hut, SketchKind.Other),
            (FoundSceneRules.KindOf("wall"), FoundSceneRules.KindOf("gate"), FoundSceneRules.KindOf("tower"), FoundSceneRules.KindOf("orc_hall"),
                FoundSceneRules.KindOf("orc_bonfire"), FoundSceneRules.KindOf("orc_hut"), FoundSceneRules.KindOf("forge")));
    }
}
