using System.Globalization;

namespace Game.Ui.Kit;

/// <summary>A colour of the theme data as bytes (alpha 255 when the token has none).</summary>
/// <param name="R">Red.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
/// <param name="A">Alpha.</param>
public readonly record struct Rgba(byte R, byte G, byte B, byte A)
{
    /// <summary>Reads <c>#rrggbb</c> or <c>#rrggbbaa</c> (<see cref="ThemeFile.ColorPattern"/>).</summary>
    public static Rgba Parse(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        if (hex.Length is not (7 or 9) || hex[0] != '#')
        {
            throw new FormatException($"'{hex}' is not #rrggbb or #rrggbbaa.");
        }

        byte Part(int at) => byte.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgba(Part(1), Part(3), Part(5), hex.Length == 9 ? Part(7) : (byte)255);
    }

    /// <summary>This colour laid over <paramref name="backdrop"/> (its alpha mixes it with what is under it); the result is opaque.</summary>
    public Rgba Over(Rgba backdrop)
    {
        double a = A / 255.0;
        byte Mix(byte top, byte under) => (byte)Math.Round((top * a) + (under * (1 - a)));
        return new Rgba(Mix(R, backdrop.R), Mix(G, backdrop.G), Mix(B, backdrop.B), 255);
    }
}

/// <summary>
/// Contrast of text on its background as WCAG 2 defines it (iteration 2, В1, 04_ui_design.md §A2, docs/research/ui-style.md §4),
/// without Godot so <c>UiThemeContrastTests</c> checks the tokens of <c>data/ui/theme.json</c>: main text at least 4.5:1,
/// disabled text at least 3:1.
/// </summary>
public static class ContrastMath
{
    /// <summary>The relative luminance of an opaque colour (0 black, 1 white).</summary>
    public static double Luminance(Rgba color)
    {
        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
    }

    /// <summary>The contrast ratio of two opaque colours, 1 to 21.</summary>
    public static double Ratio(Rgba a, Rgba b)
    {
        double la = Luminance(a);
        double lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>
    /// The contrast of <paramref name="text"/> on <paramref name="surface"/> where the surface lies over
    /// <paramref name="backdrop"/> (a see-through panel over the world): both are laid down first.
    /// </summary>
    public static double TextOn(Rgba text, Rgba surface, Rgba backdrop)
    {
        Rgba ground = surface.Over(backdrop);
        return Ratio(text.Over(ground), ground);
    }
}
