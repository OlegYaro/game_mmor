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
/// disbands anything (only the confirmed right click on a squad badge does), and WASD belongs to the hero — the camera pans with
/// the arrows, the screen edge, the middle button and the wheel zooms.
/// </summary>
public static class InputRules
{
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
