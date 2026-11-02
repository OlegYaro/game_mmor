using Core.Tests.Content;
using Core.Tests.Sim;
using Game.Cinema;

namespace Core.Tests.Cinema;

/// <summary>
/// The editing rules of the director (ADR 0019): levels from the data, the player's cinema setting, the scene cooldown with its
/// urgent exceptions, the newcomers heralded while few, the pause at a raid letter.
/// </summary>
public sealed class MomentPlannerTests
{
    private static readonly CinemaFile _data = CinemaFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName)));

    private static MomentCard Card(MomentKind kind, int amount = 1) =>
        MomentText.For(new Moment(kind, 0, 4, 4) { Faction = "orc", Name = "Bram", Profession = "lumberjack", EraId = "village", Amount = amount }, "camp", 100, SimTestData.Real);

    [Fact]
    public void FullCinemaPlaysScenesAndTheirLevelsFromTheData()
    {
        var planner = new MomentPlanner(_data);

        Assert.Equal(Presentation.Scene, planner.Plan(Card(MomentKind.FirstDawn), 0));
        Assert.Equal(Presentation.Letter, planner.Plan(Card(MomentKind.RaidWarning), 1));
        Assert.Equal(Presentation.Scene, planner.Plan(Card(MomentKind.RaidArrived), 2));
        Assert.Equal(Presentation.Herald, planner.Plan(Card(MomentKind.AlarmOn), 3));
        Assert.Equal(Presentation.Chronicle, planner.Plan(Card(MomentKind.ResidentKilled), 4));
    }

    [Fact]
    public void ASceneWithinTheCooldownBecomesItsLetterButUrgentScenesDoNotWait()
    {
        var planner = new MomentPlanner(_data);
        Assert.Equal(Presentation.Scene, planner.Plan(Card(MomentKind.RaidDefeated), 0));

        Assert.Equal(Presentation.Letter, planner.Plan(Card(MomentKind.RaidDefeated), 10));
        Assert.Equal(Presentation.Scene, planner.Plan(Card(MomentKind.RaidArrived), 11));
        Assert.Equal(Presentation.Scene, planner.Plan(Card(MomentKind.EraReached), 12));
        Assert.Equal(Presentation.Scene, planner.Plan(Card(MomentKind.RaidDefeated), 12 + _data.Timing.SceneCooldownSeconds));
    }

    [Fact]
    public void LettersOnlyAndOffTurnScenesAndLettersDown()
    {
        var letters = new MomentPlanner(_data) { Level = CinemaLevel.Letters };
        var off = new MomentPlanner(_data) { Level = CinemaLevel.Off };

        Assert.Equal(Presentation.Letter, letters.Plan(Card(MomentKind.EraReached), 0));
        Assert.Equal(Presentation.Herald, letters.Plan(Card(MomentKind.RaidArrived), 0)); // no letter: the herald
        Assert.Equal(Presentation.Chronicle, letters.Plan(Card(MomentKind.FirstDawn), 0));
        Assert.Equal(Presentation.Herald, off.Plan(Card(MomentKind.RaidWarning), 0));
        Assert.Equal(Presentation.Herald, off.Plan(Card(MomentKind.EraReached), 0));
        Assert.Equal(0f, off.TraumaOf(MomentKind.GateBroken));
        Assert.Equal(_data.Shake.Of(MomentKind.GateBroken), letters.TraumaOf(MomentKind.GateBroken));
    }

    [Fact]
    public void NewcomersAreHeraldedWhileFewThenEveryNth()
    {
        var planner = new MomentPlanner(_data);
        int first = _data.Herald.FirstResidents;
        int every = _data.Herald.EveryResident;

        Assert.Equal(Presentation.Herald, planner.Plan(Card(MomentKind.ResidentArrived, first), 0));
        Assert.Equal(Presentation.Chronicle, planner.Plan(Card(MomentKind.ResidentArrived, first + 1), 0));
        Assert.Equal(Presentation.Herald, planner.Plan(Card(MomentKind.ResidentArrived, every * 4), 0));
    }

    [Fact]
    public void TheRaidLetterPausesWhenTheSettingSaysSoAndEverySceneDoes()
    {
        var planner = new MomentPlanner(_data);
        MomentCard warning = Card(MomentKind.RaidWarning);

        Assert.True(planner.Pauses(warning, Presentation.Letter));
        Assert.True(planner.Pauses(warning, Presentation.Herald));
        Assert.True(planner.Pauses(Card(MomentKind.EraReached), Presentation.Scene));
        Assert.False(planner.Pauses(Card(MomentKind.CaravanArrived), Presentation.Letter));
        planner.RaidAutoPause = false;
        Assert.False(planner.Pauses(warning, Presentation.Letter));
    }
}
