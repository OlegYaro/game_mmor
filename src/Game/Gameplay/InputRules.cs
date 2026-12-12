using Core.Heroes;
using Core.Sim;

namespace Game.Gameplay;

/// <summary>What a digit key (1 to 9) does (wave 1a, CTRL-009): it means squads and nothing else.</summary>
public enum DigitAction
{
    /// <summary>Not a squad key (no digit).</summary>
    None = 0,

    /// <summary>Selects the squad (pressed twice quickly: the camera goes to it).</summary>
    Select = 1,

    /// <summary>Ctrl or Cmd with fighters selected: the selection becomes the squad.</summary>
    Save = 2,

    /// <summary>Shift: the squad joins the selection.</summary>
    Add = 3,

    /// <summary>A digit (or Shift+digit) of a squad that has nobody: a hint how to make it, nothing else.</summary>
    EmptyHint = 4,

    /// <summary>Ctrl or Cmd with nobody selected: a hint to select fighters first; nothing is disbanded.</summary>
    SelectFirstHint = 5,
}

/// <summary>
/// The key rules of the game screen (wave 1a, CTRL-009, CTRL-011), Godot-free so the tests check them: digits 1–9 are squads only,
/// the game speed has its own keys (<c>[</c> slower, <c>]</c> faster, Space pause), Ctrl+digit without a selection never
/// disbands anything (only the confirmed right click on a squad badge does). The owner's rule of 12.12.2026 (P-348, ADR 0041, refines
/// step 2 wave 2.7): outside the battle mode W, A, S and D walk the chief while he is in the player's hands
/// (<see cref="WasdSteersChief"/>), and the camera follows him; in the battle mode, and while the chief shelters, lies downed or travels,
/// they pan the camera. The arrows, the screen edge and the middle button always pan; the wheel zooms; F brings the camera back to him.
/// </summary>
public static class InputRules
{
    /// <summary>
    /// True when W, A, S and D walk the chief (the owner's rule of 12.12.2026, P-348): not in the battle mode (<paramref name="battle"/>),
    /// a chief is there (<paramref name="activity"/> not null) and in the player's hands — not sheltering or sheltered, not downed, not
    /// travelling across the world map (the states Core refuses his orders in). Otherwise they pan the camera.
    /// </summary>
    public static bool WasdSteersChief(bool battle, HeroActivity? activity) =>
        !battle && activity is { } a && a is not (HeroActivity.Sheltering or HeroActivity.Sheltered or HeroActivity.Downed or HeroActivity.Travelling);

    /// <summary>
    /// The tile direction of the pressed screen directions: up is (−1,−1), right (1,−1), down (1,1), left (−1,1) in tile coordinates (the
    /// isometric projection turns the tile axes 45° on screen). Opposite keys cancel; each axis is clamped to −1..1.
    /// </summary>
    public static (int Dx, int Dy) TileDirection(bool up, bool down, bool left, bool right)
    {
        int dx = 0;
        int dy = 0;
        if (up)
        {
            dx--;
            dy--;
        }

        if (down)
        {
            dx++;
            dy++;
        }

        if (left)
        {
            dx--;
            dy++;
        }

        if (right)
        {
            dx++;
            dy--;
        }

        return (Math.Clamp(dx, -1, 1), Math.Clamp(dy, -1, 1));
    }

    /// <summary>The player's speeds, slowest first (the HUD buttons ×1, ×2, ×4).</summary>
    public static IReadOnlyList<GameSpeed> PlayerSpeeds { get; } = [GameSpeed.X1, GameSpeed.X2, GameSpeed.X4];

    /// <summary>
    /// The player's speeds in the battle mode (iteration 2, Б22, 03_combat_design §17.3): ×4 only for a battle handed to the commander
    /// (<c>data/ui/battle.json delegateMaxSpeed</c>, wave 3b), so ×2 is the top here.
    /// </summary>
    public static IReadOnlyList<GameSpeed> BattleSpeeds { get; } = [GameSpeed.X1, GameSpeed.X2];

    /// <summary>
    /// The meaning of digit <paramref name="digit"/> (1 to 9; anything else is <see cref="DigitAction.None"/>) with the
    /// modifiers held, <paramref name="selected"/> fighters selected and <paramref name="squadSize"/> fighters in that squad.
    /// </summary>
    public static DigitAction Digit(int digit, bool ctrlOrMeta, bool shift, int selected, int squadSize)
    {
        if (digit is < 1 or > 9)
        {
            return DigitAction.None;
        }

        if (ctrlOrMeta)
        {
            return selected > 0 ? DigitAction.Save : DigitAction.SelectFirstHint;
        }

        if (shift)
        {
            return squadSize > 0 ? DigitAction.Add : DigitAction.EmptyHint;
        }

        return squadSize > 0 ? DigitAction.Select : DigitAction.EmptyHint;
    }

    /// <summary>
    /// The next player speed from <paramref name="current"/> one step in <paramref name="direction"/> (−1 slower, +1 faster),
    /// clamped to <see cref="PlayerSpeeds"/>; a developer speed steps down to the fastest player speed.
    /// </summary>
    public static GameSpeed StepSpeed(GameSpeed current, int direction) => StepSpeed(current, direction, PlayerSpeeds);

    /// <summary>
    /// The next of <paramref name="speeds"/> (slowest first) from <paramref name="current"/> one step in <paramref name="direction"/>;
    /// a speed not in the list (a developer speed) steps down to the fastest of it or, going up, stays.
    /// </summary>
    public static GameSpeed StepSpeed(GameSpeed current, int direction, IReadOnlyList<GameSpeed> speeds)
    {
        ArgumentNullException.ThrowIfNull(speeds);
        int index = -1;
        for (int i = 0; i < speeds.Count; i++)
        {
            if (speeds[i] == current)
            {
                index = i;
            }
        }

        if (index < 0)
        {
            return direction < 0 ? speeds[^1] : current;
        }

        return speeds[Math.Clamp(index + Math.Sign(direction), 0, speeds.Count - 1)];
    }

    /// <summary>
    /// The paces of the battle's speed switch (iteration 2, Б22, 04_ui_design §B13 «[||][x½][x1][x2]»), in its order: <see cref="BattlePause"/>,
    /// <see cref="BattleHalf"/> (×1 fed with half the real time, <c>SimulationHost.TimeScalePermille</c>), ×1, ×2.
    /// </summary>
    public const int BattlePaceCount = 4;

    /// <summary>The pause of the battle's speed switch.</summary>
    public const int BattlePause = 0;

    /// <summary>×0,5 of the battle's speed switch.</summary>
    public const int BattleHalf = 1;

    /// <summary>
    /// The pace of the battle's switch the host runs at: paused, ×0,5 (×1 with <paramref name="half"/>), ×1 or ×2 (a faster speed counts as ×2, a
    /// slower one as ×1).
    /// </summary>
    public static int BattlePaceOf(bool paused, GameSpeed speed, bool half) =>
        paused ? BattlePause : (int)speed >= (int)GameSpeed.X2 ? BattleHalf + 2 : half ? BattleHalf : BattleHalf + 1;

    /// <summary>
    /// The speed and the slow-down of pace <paramref name="pace"/>; out of range is ×1. For the pause the switch only pauses: the speed it
    /// names (×1) is not set.
    /// </summary>
    public static (bool Paused, GameSpeed Speed, bool Half) BattlePace(int pace) => pace switch
    {
        BattlePause => (true, GameSpeed.X1, false),
        BattleHalf => (false, GameSpeed.X1, true),
        BattleHalf + 2 => (false, GameSpeed.X2, false),
        _ => (false, GameSpeed.X1, false),
    };

    /// <summary>The pace one step from <paramref name="pace"/> in <paramref name="direction"/> among ×0,5, ×1 and ×2 (a step lifts the pause).</summary>
    public static int StepBattlePace(int pace, int direction) =>
        pace == BattlePause ? BattleHalf + 1 : Math.Clamp(pace + Math.Sign(direction), BattleHalf, BattlePaceCount - 1);

    /// <summary>The fastest of <paramref name="speeds"/> not above <paramref name="current"/> (entering the battle mode at ×4 goes to ×2).</summary>
    public static GameSpeed Cap(GameSpeed current, IReadOnlyList<GameSpeed> speeds)
    {
        ArgumentNullException.ThrowIfNull(speeds);
        GameSpeed best = speeds[0];
        foreach (GameSpeed speed in speeds)
        {
            if ((int)speed <= (int)current)
            {
                best = speed;
            }
        }

        return best;
    }
}
