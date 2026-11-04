namespace SfxGen;

/// <summary>
/// Wave 3: the seasons and the gold spent on people. The winter's arrival is a gust of cold wind with a creak of frost; the cold
/// houses are a short shiver of the wind with a dying ember; a feast is a frame drum in a dance step with a pipe tune on top.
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

    private static float[] Feast(Rng rng, int variant)
    {
        // A feast: a frame drum in a skipping step (long-short-short) and a bright pipe playing five notes of a dance over it.
        double length = 2.8;
        var x = Dsp.Silence(length);
        double[] steps = [0.0, 0.36, 0.54, 0.9, 1.26, 1.44, 1.8, 2.16, 2.34];
        for (int i = 0; i < steps.Length; i++)
        {
            Dsp.Mix(x, Drum(rng, i % 3 == 0 ? 150 : 210, 90, 0.3, i % 3 == 0 ? 0.12 : 0.06), steps[i], i % 3 == 0 ? 0.8 : 0.45);
        }

        double[] tune = [587.3, 659.3, 740.0, 659.3, 880.0];
        for (int n = 0; n < tune.Length; n++)
        {
            double f = tune[n];
            double dur = n == tune.Length - 1 ? 0.7 : 0.34;
            float[] pipe = Dsp.Saw(dur, t => f * (1 + (0.006 * Math.Sin(t * 33))));
            Dsp.Filter(pipe, FilterKind.LowPass, 2600, 0.8);
            Dsp.Mix(pipe, Dsp.Filter(Dsp.White(rng, dur), FilterKind.BandPass, f * 2, 3), 0, 0.05);
            Dsp.Shape(pipe, t => Math.Min(1, t / 0.03) * Math.Min(1, (dur - t) / 0.08));
            Dsp.Mix(x, pipe, 0.4 + (n * 0.36), 0.32);
        }

        return Dsp.Reverb(x, room: 0.45, damp: 0.5, wet: 0.14, tail: 0.3);
    }
}
