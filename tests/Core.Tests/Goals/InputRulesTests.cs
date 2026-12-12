using Core.Heroes;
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

    // The owner's rule of 12.12.2026 (P-348): outside the battle mode W, A, S and D walk the chief while he is in the player's hands; in the
    // battle mode, without a chief and while he shelters, lies downed or travels across the world map they pan the camera.
    [Theory]
    [InlineData(false, HeroActivity.Idle, true)]
    [InlineData(false, HeroActivity.Walking, true)]
    [InlineData(false, HeroActivity.Gathering, true)]
    [InlineData(false, HeroActivity.Opening, true)]
    [InlineData(false, HeroActivity.Sheltering, false)]
    [InlineData(false, HeroActivity.Sheltered, false)]
    [InlineData(false, HeroActivity.Downed, false)]
    [InlineData(false, HeroActivity.Travelling, false)]
    [InlineData(true, HeroActivity.Idle, false)]
    [InlineData(true, HeroActivity.Walking, false)]
    public void WasdWalkTheChiefOutsideTheBattleWhileHeIsInThePlayersHands(bool battle, HeroActivity activity, bool steers) =>
        Assert.Equal(steers, InputRules.WasdSteersChief(battle, activity));

    [Fact]
    public void WithoutAChiefWasdPanTheCamera()
    {
        Assert.False(InputRules.WasdSteersChief(battle: false, activity: null));
        Assert.False(InputRules.WasdSteersChief(battle: true, activity: null));

        // Every activity a later wave adds is either the chief's or the camera's on purpose: the list above covers them all.
        Assert.Equal(8, Enum.GetValues<HeroActivity>().Length);
    }

    // The isometric view turns the tile axes 45° on screen: up is (−1,−1), right (1,−1), down (1,1), left (−1,1); opposite keys cancel.
    [Theory]
    [InlineData(true, false, false, false, -1, -1)]
    [InlineData(false, true, false, false, 1, 1)]
    [InlineData(false, false, true, false, -1, 1)]
    [InlineData(false, false, false, true, 1, -1)]
    [InlineData(true, false, false, true, 0, -1)]
    [InlineData(true, false, true, false, -1, 0)]
    [InlineData(false, true, false, true, 1, 0)]
    [InlineData(false, true, true, false, 0, 1)]
    [InlineData(true, true, false, false, 0, 0)]
    [InlineData(false, false, true, true, 0, 0)]
    [InlineData(true, true, true, true, 0, 0)]
    [InlineData(false, false, false, false, 0, 0)]
    public void TheKeysWalkTheChiefAlongTheScreensDirections(bool up, bool down, bool left, bool right, int dx, int dy) =>
        Assert.Equal((dx, dy), InputRules.TileDirection(up, down, left, right));
}
