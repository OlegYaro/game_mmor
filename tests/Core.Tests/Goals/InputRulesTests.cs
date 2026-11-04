using Core.Sim;
using Game.Gameplay;

namespace Core.Tests.Goals;

/// <summary>
/// The key rules of the game screen (wave 1a, CTRL-009): digits are squads only; Ctrl+digit with nobody selected disbands
/// nothing; the speed steps with its own keys between ×1, ×2 and ×4.
/// </summary>
public sealed class InputRulesTests
{
    [Theory]
    [InlineData(1, false, false, 0, 3, DigitAction.Select)]
    [InlineData(1, false, false, 0, 0, DigitAction.EmptyHint)] // no squad: never the speed any more
    [InlineData(2, true, false, 4, 0, DigitAction.Save)]
    [InlineData(2, true, false, 0, 5, DigitAction.SelectFirstHint)] // nobody selected: nothing is disbanded
    [InlineData(3, false, true, 1, 2, DigitAction.Add)]
    [InlineData(3, false, true, 1, 0, DigitAction.EmptyHint)]
    [InlineData(0, false, false, 0, 0, DigitAction.None)]
    [InlineData(10, true, false, 2, 0, DigitAction.None)]
    public void DigitsMeanSquadsOnly(int digit, bool ctrl, bool shift, int selected, int squad, DigitAction action) =>
        Assert.Equal(action, InputRules.Digit(digit, ctrl, shift, selected, squad));

    [Theory]
    [InlineData(GameSpeed.X1, 1, GameSpeed.X2)]
    [InlineData(GameSpeed.X2, 1, GameSpeed.X4)]
    [InlineData(GameSpeed.X4, 1, GameSpeed.X4)]
    [InlineData(GameSpeed.X4, -1, GameSpeed.X2)]
    [InlineData(GameSpeed.X1, -1, GameSpeed.X1)]
    [InlineData(GameSpeed.X20, -1, GameSpeed.X4)]
    [InlineData(GameSpeed.X20, 1, GameSpeed.X20)]
    public void TheSpeedStepsBetweenThePlayersSpeeds(GameSpeed from, int direction, GameSpeed to) =>
        Assert.Equal(to, InputRules.StepSpeed(from, direction));
}
