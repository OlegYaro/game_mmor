using Core.Raids;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui.Battle;

/// <summary>
/// Step 4, wave 4.10 (A3-19): the two stripes of the campaign's wagon train on the battle's strip — the food left and the siege stock left, as on the
/// banner of the world map (<see cref="ArmyBanner.DrawStripes"/>), with the words in the tooltip. Hidden without a campaign with a train. Only a look.
/// </summary>
public partial class TrainStripes : Control
{
    private WagonStripes? _stripes;

    /// <summary>A view of the stripes.</summary>
    public TrainStripes()
    {
        Name = "TrainStripes";
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Tok.IconXl * 2, Tok.SpaceL);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Visible = false;
    }

    /// <summary>Shows <paramref name="stripes"/> (null hides it) with <paramref name="words"/> in the tooltip.</summary>
    public void Set(WagonStripes? stripes, string words)
    {
        Visible = stripes is not null;
        TooltipText = words;
        if (!Equals(stripes, _stripes))
        {
            _stripes = stripes;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_stripes is { } stripes)
        {
            ArmyBanner.DrawStripes(this, new Vector2(1, 1), Size.X - 2, (Size.Y - 3) / 2, stripes);
        }
    }
}
