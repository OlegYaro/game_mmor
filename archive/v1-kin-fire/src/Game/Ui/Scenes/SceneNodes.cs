namespace Game.Ui.Scenes;

/// <summary>A part of a card scene (UI v2 wave 4): a layer of pixels, a gradient fill, or a group with its motion.</summary>
public abstract class SceneNode
{
}

/// <summary>A layer of art pixels (a <see cref="Px"/>), baked once into a texture by <see cref="SceneView"/>.</summary>
public sealed class PixelNode(Px pixels) : SceneNode
{
    /// <summary>The pixels.</summary>
    public Px Pixels { get; } = pixels;

    /// <summary>The baked texture and its art-pixel box, set on first draw.</summary>
    internal (Godot.ImageTexture? Texture, int X, int Y, int W, int H) Baked { get; set; }
}

/// <summary>The kind of a gradient.</summary>
public enum PaintKind
{
    /// <summary>From (X1, Y1) to (X2, Y2).</summary>
    Linear = 0,

    /// <summary>Around (X1, Y1) with radius R; (Sx, Sy) squash it into an ellipse.</summary>
    Radial = 1,
}

/// <summary>One stop of a gradient: where, which palette colour, how opaque.</summary>
/// <param name="At">0 to 1.</param>
/// <param name="Color">A palette name of <see cref="ScenePalette.Named"/>.</param>
/// <param name="Alpha">0 to 1.</param>
public readonly record struct Stop(double At, string Color, double Alpha);

/// <summary>A gradient in art pixels (the SVG <c>linearGradient</c> / <c>radialGradient</c> of the mockups).</summary>
public sealed record Paint(PaintKind Kind, double X1, double Y1, double X2, double Y2, double R, double Sx, double Sy, IReadOnlyList<Stop> Stops)
{
    /// <summary>A linear gradient.</summary>
    public static Paint Line(double x1, double y1, double x2, double y2, params Stop[] stops) => new(PaintKind.Linear, x1, y1, x2, y2, 0, 1, 1, stops);

    /// <summary>A round radial gradient.</summary>
    public static Paint Round(double cx, double cy, double r, params Stop[] stops) => new(PaintKind.Radial, cx, cy, 0, 0, r, 1, 1, stops);

    /// <summary>An elliptic radial gradient, radius <paramref name="r"/> scaled by (sx, sy).</summary>
    public static Paint Ellipse(double cx, double cy, double r, double sx, double sy, params Stop[] stops) => new(PaintKind.Radial, cx, cy, 0, 0, r, sx, sy, stops);
}

/// <summary>A gradient poured into a rectangle or a polygon (art pixels).</summary>
public sealed class FillNode(Paint paint, double[][] shape) : SceneNode
{
    /// <summary>The gradient.</summary>
    public Paint Paint { get; } = paint;

    /// <summary>The outline: four corners of a rectangle or any polygon.</summary>
    public double[][] Shape { get; } = shape;

    /// <summary>The baked texture and its box in art pixels, set on first draw.</summary>
    internal (Godot.ImageTexture? Texture, int X, int Y, int W, int H) Baked { get; set; }
}

/// <summary>
/// A group: its children drawn moved by (X, Y), mirrored (<see cref="FlipX"/>, the SVG <c>scale(-1 1)</c> after the move), at an
/// opacity, with a keyframe motion (<see cref="Motion"/>) or as frames of a cycle (<see cref="CycleSeconds"/>), cut above
/// <see cref="ClipTop"/>.
/// </summary>
public sealed class GroupNode : SceneNode
{
    /// <summary>The children, drawn in order (or the frames of a cycle).</summary>
    public List<SceneNode> Children { get; } = [];

    /// <summary>The move.</summary>
    public int X { get; init; }

    /// <summary>The move.</summary>
    public int Y { get; init; }

    /// <summary>Mirrors the children after the move.</summary>
    public bool FlipX { get; init; }

    /// <summary>The group's own opacity.</summary>
    public float Opacity { get; init; } = 1f;

    /// <summary>The keyframe motion, or null.</summary>
    public SceneMotion? Motion { get; init; }

    /// <summary>The motion's loop in seconds.</summary>
    public double Seconds { get; init; }

    /// <summary>The motion's phase (the CSS delay, usually negative).</summary>
    public double Delay { get; init; }

    /// <summary>When above 0, the children are frames: one shown at a time, each for a 1/N of this many seconds.</summary>
    public double CycleSeconds { get; init; }

    /// <summary>The cycle's phase.</summary>
    public double CycleDelay { get; init; }

    /// <summary>Art pixels above this row are not drawn (null: no cut).</summary>
    public int? ClipTop { get; init; }
}
