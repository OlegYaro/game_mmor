using Godot;

namespace Game.World;

/// <summary>
/// The shields over the orc camps the player has seen (Q28, VIS-26): each camp's arms (<see cref="ClanCrest"/>) on a short pole above
/// its centre, so two camps are told apart at a glance and a raider's shield points to its camp. Drawn by the siege layer, which tells
/// it where the camps are; only the look, nothing here changes the game.
/// </summary>
public partial class CampCrests : Node2D
{
    /// <summary>Height of a shield in pixels.</summary>
    public const float ShieldHeight = 26f;

    /// <summary>Pixels from the camp's ground up to the shield's centre.</summary>
    public const float Rise = 78f;

    private readonly List<(int Settlement, Vector2 At, ClanHeraldry Arms)> _crests = [];

    /// <summary>The camps with a shield now, in settlement order (smoke tests).</summary>
    public IReadOnlyList<(int Settlement, Vector2 At, ClanHeraldry Arms)> Crests => _crests;

    /// <summary>Replaces the shields shown; redraws only when something changed.</summary>
    public void Show(IReadOnlyList<(int Settlement, Vector2 At, ClanHeraldry Arms)> crests)
    {
        ArgumentNullException.ThrowIfNull(crests);
        if (crests.SequenceEqual(_crests))
        {
            return;
        }

        _crests.Clear();
        _crests.AddRange(crests);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var pole = new Color(0.3f, 0.2f, 0.11f);
        foreach ((_, Vector2 at, ClanHeraldry arms) in _crests)
        {
            Vector2 top = at + new Vector2(0, -Rise);
            DrawLine(at + new Vector2(0, -Rise * 0.35f), top + new Vector2(0, ShieldHeight * 0.4f), pole, 2f);
            ClanShield.Draw(this, top, ShieldHeight, arms);
        }
    }
}
