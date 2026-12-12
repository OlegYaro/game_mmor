using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>The strip of the board's level (step 3b wave 3б.5, A2-04): four segments, filled up to the level (0 to 4).</summary>
public partial class LevelPips : Control
{
    private const int Gap = 3;

    private int _level;

    /// <summary>A strip with nothing filled.</summary>
    public LevelPips()
    {
        CustomMinimumSize = new Vector2(0, Tok.SpaceM);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Segments filled now.</summary>
    public int Level => _level;

    /// <summary>Fills the first <paramref name="level"/> segments.</summary>
    public void Set(int level)
    {
        _level = Math.Clamp(level, 0, SearchText.Levels);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float width = (Size.X - (Gap * (SearchText.Levels - 1))) / SearchText.Levels;
        for (int i = 0; i < SearchText.Levels; i++)
        {
            var rect = new Rect2(i * (width + Gap), 0, width, Size.Y);
            DrawRect(rect, i < _level ? Tok.AccentGold : Tok.SurfaceInset);
            DrawRect(rect, i < _level ? Tok.AccentGoldDark : Tok.LineStrong, filled: false, width: 1f);
        }
    }
}
