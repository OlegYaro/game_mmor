using Core.Battle;
using Core.Sim;
using Core.Tests.Content;
using Game.Battle;
using Game.Gameplay;

namespace Core.Tests.Battle;

// UX-21: a battle handed to the commander runs ×4 (battle.json delegateMaxSpeed) and stops on what the player must see.
public sealed class DelegateRunTests
{
    [Fact]
    public void TheFastPaceComesAfterTimesTwoAndRunsAtTheDataSpeed()
    {
        Assert.Equal(InputRules.BattlePaceCount, DelegateRun.FastPace);
        Assert.Equal(GameSpeed.X4, DelegateRun.FastSpeed(4));
        Assert.Equal(GameSpeed.X4, DelegateRun.FastSpeed(16));
        Assert.Equal(GameSpeed.X2, DelegateRun.FastSpeed(3));
        Assert.Equal(GameSpeed.X2, DelegateRun.FastSpeed(1));
        Assert.Equal("×4", DelegateRun.Label(4));
    }

    [Fact]
    public void ThePaceShownForAFastSpeedIsTheFastPace()
    {
        Assert.Equal(DelegateRun.FastPace, DelegateRun.PaceOf(paused: false, GameSpeed.X4, half: false));
        Assert.Equal(InputRules.BattlePause, DelegateRun.PaceOf(paused: true, GameSpeed.X4, half: false));
        Assert.Equal(InputRules.BattlePaceOf(false, GameSpeed.X2, false), DelegateRun.PaceOf(false, GameSpeed.X2, false));
        Assert.Equal(InputRules.BattleHalf, DelegateRun.PaceOf(false, GameSpeed.X1, half: true));
    }

    [Fact]
    public void WithoutABattleThereIsNoFastRun()
    {
        Assert.False(DelegateRun.Allowed(null));
    }

    [Fact]
    public void TheDataAllowsTimesFour()
    {
        string path = Path.Combine(TestPaths.Data, BattleViewFile.Folder, BattleViewFile.FileName);
        BattleViewFile file = BattleViewFile.Parse(File.ReadAllText(path));

        Assert.Equal(GameSpeed.X4, DelegateRun.FastSpeed(file.DelegateMaxSpeed));
    }

    [Fact]
    public void TheStopReasonsHaveText()
    {
        string csv = File.ReadAllText(Path.Combine(TestPaths.Locale, "strings.csv"));
        foreach (string reason in new[]
        {
            BattleDelegation.PhaseStop, BattleDelegation.ClosedStop, BattleDelegation.RoutedStop, BattleDelegation.ChiefDownStop,
            BattleDelegation.CityThreatStop, DelegateRun.TakenBack,
        })
        {
            Assert.Contains("\n" + DelegateRun.StopKeyPrefix + reason + ",", csv, StringComparison.Ordinal);
        }

        Assert.Contains("\n" + DelegateRun.ShutKey + ",", csv, StringComparison.Ordinal);
    }
}
