namespace SfxGen;

/// <summary>The chief (wave 5a): a short fanfare when he rises to a new level, a buckle and a clink of mail when he puts gear on.</summary>
public static partial class Recipes
{
    private static float[] ChiefRise(Rng rng, int variant)
    {
        // The chief rises: a deep bell, then two horns a fifth apart climbing a third and holding together, a drum roll under the
        // last note; warm and short (the letter follows), not the long fanfare of a new era.
        double length = 3.2;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Bell(rng, 130.8, 2.6, 1.6, 0.6), 0, 0.5);
        foreach ((double start, double dur, double hz) in new[] { (0.35, 0.4, 261.6), (0.8, 0.4, 329.6), (1.25, 1.5, 392.0) })
        {
            foreach (double ratio in new[] { 1.0, 1.5 })
            {
                double f = hz * ratio;
                float[] tone = Dsp.Saw(dur, t => f * (t < 0.05 ? 0.97 + (0.03 * t / 0.05) : 1.0) * (1 + (0.004 * Math.Sin(2 * Math.PI * 5.2 * t))));
                float[] body = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 700, 1.3);
                float[] bright = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 1600, 2.2);
                var voice = new float[tone.Length];
                for (int i = 0; i < voice.Length; i++)
                {
                    voice[i] = body[i] + (bright[i] * 0.4f);
                }

                Dsp.Shape(voice, t => Math.Min(1, t / 0.04) * Math.Min(1, (dur - t) / 0.25));
                Dsp.Mix(x, voice, start, ratio == 1.0 ? 0.7 : 0.4);
            }
        }

        for (int i = 0; i < 6; i++)
        {
            Dsp.Mix(x, Drum(rng, 110, 60, 0.5, 0.12), 1.25 + (i * 0.09), 0.25 + (0.05 * i));
        }

        Dsp.Filter(x, FilterKind.LowPass, 4200, 0.7);
        return Dsp.Reverb(x, room: 0.75, damp: 0.5, wet: 0.28, tail: 0.7);
    }

    private static float[] GearOn(Rng rng, int variant)
    {
        // Gear put on: a leather strap pulled (a short band of noise sliding up), a buckle's click, then a soft clink of rings.
        double length = 0.9;
        var x = Dsp.Silence(length);
        float[] strap = Dsp.Filter(Dsp.White(rng, 0.18), FilterKind.BandPass, 900, 0.9);
        Dsp.Shape(strap, t => Math.Min(1, t / 0.03) * Math.Max(0, 1 - (t / 0.18)));
        Dsp.Mix(x, strap, 0, 0.35);
        float[] click = Dsp.Filter(Dsp.White(rng, 0.03), FilterKind.HighPass, 2500, 0.7);
        Dsp.Shape(click, t => Math.Max(0, 1 - (t / 0.03)));
        Dsp.Mix(x, click, 0.2, 0.6);
        foreach ((double start, double hz) in new[] { (0.28, 2350.0), (0.33, 3120.0), (0.4, 2780.0) })
        {
            float[] ring = Dsp.Sine(0.4, t => hz * (1 + (0.002 * Math.Sin(2 * Math.PI * 9 * t))));
            Dsp.Shape(ring, t => Dsp.AttackDecay(t, 0.002, 0.09));
            Dsp.Mix(x, ring, start, 0.18);
        }

        return Dsp.Reverb(x, room: 0.4, damp: 0.6, wet: 0.15, tail: 0.25);
    }
}
