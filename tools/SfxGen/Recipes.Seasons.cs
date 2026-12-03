namespace SfxGen;

/// <summary>
/// Wave 3: the seasons. The winter's arrival is a gust of cold wind with a creak of frost; the cold houses are a short shiver of
/// the wind with a dying ember.
/// </summary>
public static partial class Recipes
{
    private static float[] WinterGust(Rng rng, int variant)
    {
        // A cold gust: band-passed noise swelling and fading with a slow moving centre, then two dry ice cracks.
        double length = 3.2;
        var x = Dsp.Silence(length);
        float[] wind = Dsp.White(rng, length);
        Dsp.Filter(wind, FilterKind.BandPass, 520, 0.6);
        float[] whistle = Dsp.Filter(Dsp.White(rng, length), FilterKind.BandPass, 1900, 6.0);
        Dsp.Shape(wind, t => Math.Sin(Math.PI * Math.Min(1, t / length)) * (0.7 + (0.3 * Math.Sin(t * 3.1))));
        Dsp.Shape(whistle, t => 0.35 * Math.Max(0, Math.Sin(Math.PI * Math.Min(1, (t - 0.6) / 2.0))));
        Dsp.Mix(x, wind, 0, 0.9);
        Dsp.Mix(x, whistle, 0, 0.5);
        foreach (double at in new[] { 2.1, 2.45 })
        {
            float[] crack = Dsp.Filter(Dsp.White(rng, 0.05), FilterKind.HighPass, 2600, 0.7);
            Dsp.Shape(crack, t => Math.Exp(-t * 90));
            Dsp.Mix(x, crack, at, 0.35);
        }

        return Dsp.Reverb(x, room: 0.7, damp: 0.6, wet: 0.2, tail: 0.4);
    }

    private static float[] ColdShiver(Rng rng, int variant)
    {
        // The houses are cold: a short low gust and the hiss of a last ember going out.
        double length = 1.6;
        var x = Dsp.Silence(length);
        float[] gust = Dsp.Filter(Dsp.White(rng, 1.2), FilterKind.BandPass, 380, 0.7);
        Dsp.Shape(gust, t => Math.Sin(Math.PI * Math.Min(1, t / 1.2)));
        Dsp.Mix(x, gust, 0, 0.7);
        float[] ember = Dsp.Filter(Dsp.White(rng, 0.6), FilterKind.HighPass, 3800, 0.7);
        Dsp.Shape(ember, t => 0.4 * Math.Exp(-t * 6));
        Dsp.Mix(x, ember, 0.8, 0.3);
        return Dsp.Reverb(x, room: 0.4, damp: 0.6, wet: 0.12, tail: 0.2);
    }
}
