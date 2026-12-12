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

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): the share of a camp's shield (its height and the height of its pole) a stand's shield has: a stand is told from its
    /// camp by the smaller shield on the lower pole, with a pennant of the clan's paint under it.
    /// </summary>
    public const float StandScale = 0.62f;

    private readonly List<(int Settlement, Vector2 At, ClanHeraldry Arms)> _crests = [];
    private readonly HashSet<int> _stands = [];

    /// <summary>The camps with a shield now, in settlement order (smoke tests).</summary>
    public IReadOnlyList<(int Settlement, Vector2 At, ClanHeraldry Arms)> Crests => _crests;

    /// <summary>True when the shield of settlement <paramref name="settlement"/> is a stand's (the small one).</summary>
    public bool IsStand(int settlement) => _stands.Contains(settlement);

    /// <summary>Replaces the shields shown (those of <paramref name="stands"/> are stands'); redraws only when something changed.</summary>
    public void Show(IReadOnlyList<(int Settlement, Vector2 At, ClanHeraldry Arms)> crests, IReadOnlyCollection<int>? stands = null)
    {
        ArgumentNullException.ThrowIfNull(crests);
        if (crests.SequenceEqual(_crests) && (stands ?? []).OrderBy(s => s).SequenceEqual(_stands.OrderBy(s => s)))
        {
            return;
        }

        _crests.Clear();
        _crests.AddRange(crests);
        _stands.Clear();
        _stands.UnionWith(stands ?? []);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var pole = new Color(0.3f, 0.2f, 0.11f);
        foreach ((int settlement, Vector2 at, ClanHeraldry arms) in _crests)
        {
            float scale = _stands.Contains(settlement) ? StandScale : 1f;
            float height = ShieldHeight * scale;
            Vector2 top = at + new Vector2(0, -Rise * scale);
            DrawLine(at + new Vector2(0, -Rise * scale * 0.35f), top + new Vector2(0, height * 0.4f), pole, 2f);
            ClanShield.Draw(this, top, height, arms);
            if (scale < 1f)
            {
                // The pennant of a stand: a swallow-tailed strip of the clan's war paint under the shield.
                (float r, float g, float b) = ClanCrest.PaintOf(arms.Paint);
                var paint = new Color(r, g, b);
                Vector2 p = top + new Vector2(0, (height * 0.5f) + 1f);
                DrawColoredPolygon([p + new Vector2(-1, 0), p + new Vector2(11, 1), p + new Vector2(8, 4), p + new Vector2(11, 7), p + new Vector2(-1, 6)], paint);
            }
        }
    }
}
