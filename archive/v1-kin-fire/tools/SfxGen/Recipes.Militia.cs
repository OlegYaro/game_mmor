namespace SfxGen;

/// <summary>
/// The militia (wave 2b): the call to the posts — a short village horn and the drum that gathers the people — and the dismissal,
/// one long falling note of the same horn.
/// </summary>
public static partial class Recipes
{
    private static float[] MilitiaMuster(Rng rng, int variant)
    {
        // The militia is called: a cow horn (higher and shorter than the war horn) blown twice, then a near drum beating the
        // gathering — three quick strokes and a heavy one; no reverb tail of a far field, the people are in the square.
        double length = 2.6;
        var x = Dsp.Silence(length);
        foreach ((double start, double dur) in new[] { (0.0, 0.45), (0.55, 0.7) })
        {
            float[] tone = Dsp.Saw(dur, t => 147 * (t < 0.08 ? 0.94 + (0.06 * t / 0.08) : 1.0));
            float[] low = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 620, 1.7);
            float[] high = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 1400, 2.4);
            var voice = new float[tone.Length];
            for (int i = 0; i < voice.Length; i++)
            {
                voice[i] = low[i] + (high[i] * 0.45f) + (tone[i] * 0.08f);
            }

            Dsp.Mix(voice, Dsp.Filter(Dsp.White(rng, dur), FilterKind.BandPass, 1700, 0.8), 0, 0.04);
            Dsp.Filter(voice, FilterKind.LowPass, 3400, 0.7);
            Dsp.Shape(voice, t => Math.Min(1, t / 0.06) * Math.Min(1, (dur - t) / 0.12));
            Dsp.Mix(x, voice, start, 0.8);
        }

        double[] beats = [1.4, 1.62, 1.84, 2.1];
        for (int i = 0; i < beats.Length; i++)
        {
            Dsp.Mix(x, Drum(rng, 110, 62, 0.5, i == 3 ? 0.22 : 0.12), beats[i], i == 3 ? 1.0 : 0.7);
        }

        return Dsp.Reverb(x, room: 0.45, damp: 0.5, wet: 0.16, tail: 0.3);
    }

    private static float[] MilitiaHome(Rng rng, int variant)
    {
        // The militia goes home: the village horn once, long and falling a whole tone, softer — the danger is over.
        double dur = 1.25;
        var x = Dsp.Silence(1.6);
        float[] tone = Dsp.Saw(dur, t => 147 * (1 - (0.11 * Math.Min(1, t / dur))));
        float[] low = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 560, 1.7);
        float[] high = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 1250, 2.4);
        var voice = new float[tone.Length];
        for (int i = 0; i < voice.Length; i++)
        {
            voice[i] = low[i] + (high[i] * 0.35f) + (tone[i] * 0.06f);
        }

        Dsp.Mix(voice, Dsp.Filter(Dsp.White(rng, dur), FilterKind.BandPass, 1500, 0.8), 0, 0.05);
        Dsp.Filter(voice, FilterKind.LowPass, 2800, 0.7);
        Dsp.Shape(voice, t => Math.Min(1, t / 0.1) * Math.Min(1, (dur - t) / 0.45));
        Dsp.Mix(x, voice, 0, 0.75);
        return Dsp.Reverb(x, room: 0.5, damp: 0.55, wet: 0.18, tail: 0.3);
    }
}
