using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>A clan's shield in the interface (Q28, VIS-26): the corner of a raid letter shows which camp the raiders came from.</summary>
public partial class CrestView : Control
{
    private ClanHeraldry? _arms;

    /// <summary>A shield <paramref name="height"/> design pixels high, hidden until it has arms.</summary>
    public CrestView(float height)
    {
        CustomMinimumSize = new Vector2(height * 0.9f, height);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Visible = false;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public CrestView()
        : this(Tok.IconL)
    {
    }

    /// <summary>The arms shown, or null (hidden).</summary>
    public ClanHeraldry? Arms
    {
        get => _arms;
        set
        {
            _arms = value;
            Visible = value is not null;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_arms is { } arms)
        {
            ClanShield.Draw(this, Size / 2, Size.Y - 2, arms);
        }
    }
}
