using Core.Entities;
using Godot;

namespace Game.World;

/// <summary>
/// The building shadows on the ground (ADR 0016), drawn by one node under <see cref="WorldView.Shadows"/>: per building a dark
/// rim round its footprint (the contact shadow) and the footprint dragged away from the light by the building's height (the
/// cast shadow), both as flat polygons. The parent is a <see cref="CanvasGroup"/> faded to the shadow strength, so where two
/// shadows overlap the ground does not get darker twice. Redraws only when a shadow is set or removed.
/// </summary>
public sealed partial class ShadowCanvas : Node2D
{
    private readonly Dictionary<EntityId, (Vector2[] Cast, Vector2[] Contact)> _shadows = [];
    private Color _cast = Colors.Black;
    private Color _contact = Colors.Black;

    /// <summary>Shadows drawn.</summary>
    public int Count => _shadows.Count;

    /// <summary>The cast polygon of <paramref name="building"/>, or null.</summary>
    public Vector2[]? CastOf(EntityId building) => _shadows.TryGetValue(building, out var s) ? s.Cast : null;

    /// <summary>
    /// Step 3a (A1-20): how much of the footprint's size the far end of a cast shadow keeps — a roof is narrower than the plot under it, and
    /// a shadow as wide as the footprint all the way read as a second dark diamond printed beside the building.
    /// </summary>
    public const float FarEndSize = 0.62f;

    /// <summary>
    /// The cast shadow of a box standing on <paramref name="foot"/> (top, right, bottom, left corner) and rising
    /// <paramref name="rise"/> pixels: the hull of the footprint and the footprint, shrunk to <see cref="FarEndSize"/> about its centre and moved
    /// by <paramref name="rise"/> × <paramref name="reach"/>.
    /// </summary>
    public static Vector2[] Cast(IReadOnlyList<Vector2> foot, float rise, Vector2 reach)
    {
        ArgumentNullException.ThrowIfNull(foot);
        Vector2 centre = (foot[0] + foot[2]) / 2;
        var points = new List<Vector2>(foot.Count * 2);
        points.AddRange(foot);
        points.AddRange(foot.Select(p => (centre + ((p - centre) * FarEndSize) + (reach * rise)).Round()));
        return Hull(points);
    }

    /// <summary>The footprint grown by <paramref name="grow"/> pixels on every side (the contact rim).</summary>
    public static Vector2[] Grown(IReadOnlyList<Vector2> foot, float grow)
    {
        ArgumentNullException.ThrowIfNull(foot);
        // Top, right, bottom, left corners move outwards; the sides of a 2:1 diamond need twice the reach sideways.
        return [foot[0] + new Vector2(0, -grow), foot[1] + new Vector2(2 * grow, 0), foot[2] + new Vector2(0, grow), foot[3] + new Vector2(-2 * grow, 0)];
    }

    /// <summary>Takes the colours from the data: the cast in full, the rim at its share of the cast strength.</summary>
    public void Configure(ShadowSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _cast = Color.FromHtml(settings.Color);
        _contact = _cast with { A = settings.Alpha <= 0f ? 0f : Math.Min(1f, settings.ContactAlpha / settings.Alpha) };
        if (GetParent() is CanvasItem group)
        {
            group.SelfModulate = new Color(1, 1, 1, settings.Alpha);
        }

        QueueRedraw();
    }

    /// <summary>Sets the shadow of <paramref name="building"/>.</summary>
    public void Set(EntityId building, Vector2[] cast, Vector2[] contact)
    {
        _shadows[building] = (cast, contact);
        QueueRedraw();
    }

    /// <summary>Drops the shadow of <paramref name="building"/>.</summary>
    public void Remove(EntityId building)
    {
        if (_shadows.Remove(building))
        {
            QueueRedraw();
        }
    }

    /// <summary>Drops every shadow.</summary>
    public void Clear()
    {
        _shadows.Clear();
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Rims first: a cast shadow over a rim keeps the full strength, never more.
        foreach ((_, Vector2[] contact) in _shadows.Values)
        {
            if (contact.Length >= 3)
            {
                DrawColoredPolygon(contact, _contact);
            }
        }

        foreach ((Vector2[] cast, _) in _shadows.Values)
        {
            DrawColoredPolygon(cast, _cast);
        }
    }

    // Convex hull (monotone chain), clockwise on screen.
    private static Vector2[] Hull(List<Vector2> points)
    {
        points.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        var hull = new List<Vector2>(points.Count + 1);
        for (int pass = 0; pass < 2; pass++)
        {
            int start = hull.Count;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 p = pass == 0 ? points[i] : points[points.Count - 1 - i];
                while (hull.Count >= start + 2 && (hull[^1] - hull[^2]).Cross(p - hull[^2]) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(p);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        return [.. hull];
    }
}
