namespace SfxGen;

/// <summary>The places of power (wave 4): a wolf's howl when a pack's guard comes out, a short horn call when a place is taken.</summary>
public static partial class Recipes
{
    private static float[] WolfHowl(Rng rng, int variant)
    {
        // A wolf howling far off: a breathy sine that rises from a low start, holds with a slow wobble and falls away, a second
        // shorter voice answering a fourth below; much room, the high end rolled off by the distance.
        double length = 3.4;
        var x = Dsp.Silence(length);
        foreach ((double start, double dur, double baseHz, double gain) in new[] { (0.0, 2.3, 420.0, 0.85), (1.6, 1.4, 315.0, 0.5) })
        {
            float[] voice = Dsp.Sine(dur, t =>
            {
                double rise = t < 0.35 ? 0.72 + (0.28 * t / 0.35) : 1.0;
                double fall = t > dur - 0.5 ? 1.0 - (0.18 * (t - (dur - 0.5)) / 0.5) : 1.0;
                double wobble = 1 + (0.012 * Math.Sin(2 * Math.PI * 4.3 * t));
                return baseHz * rise * fall * wobble;
            });
            float[] breath = Dsp.Filter(Dsp.White(rng, dur), FilterKind.BandPass, baseHz * 2.2, 1.2);
            Dsp.Mix(voice, breath, 0, 0.08);
            Dsp.Shape(voice, t => Math.Min(1, t / 0.3) * Math.Min(1, (dur - t) / 0.6));
            Dsp.Mix(x, voice, start, gain);
        }

        Dsp.Filter(x, FilterKind.LowPass, 2400, 0.7);
        return Dsp.Reverb(x, room: 0.9, damp: 0.55, wet: 0.4, tail: 1.0);
    }

    private static float[] PlaceTaken(Rng rng, int variant)
    {
        // A place of power taken: one low drum, then a short rising horn call (a fifth and an octave) and a bell under it.
        double length = 2.8;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Drum(rng, 90, 50, 1.0, 0.3), 0, 0.8);
        foreach ((double start, double dur, double hz) in new[] { (0.25, 0.45, 196.0), (0.72, 0.45, 293.7), (1.2, 1.1, 392.0) })
        {
            float[] tone = Dsp.Saw(dur, t => hz * (t < 0.06 ? 0.96 + (0.04 * t / 0.06) : 1.0));
            float[] body = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 620, 1.4);
            float[] bright = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 1400, 2.4);
            var voice = new float[tone.Length];
            for (int i = 0; i < voice.Length; i++)
            {
                voice[i] = body[i] + (bright[i] * 0.45f);
            }

            Dsp.Shape(voice, t => Math.Min(1, t / 0.05) * Math.Min(1, (dur - t) / 0.18));
            Dsp.Mix(x, voice, start, 0.8);
        }

        Dsp.Mix(x, Bell(rng, 784.0, 1.2, 0.7, 0.9), 1.2, 0.35);
        Dsp.Filter(x, FilterKind.LowPass, 3600, 0.7);
        return Dsp.Reverb(x, room: 0.7, damp: 0.5, wet: 0.25, tail: 0.6);
    }
}
