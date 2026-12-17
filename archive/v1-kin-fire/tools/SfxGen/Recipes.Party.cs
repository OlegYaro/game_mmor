namespace SfxGen;

/// <summary>
/// The party (wave 5b, ADR 0027): the chief's seal on a decree, the fanfare of a won party, the knell of a lost one and the crash of
/// a settlement set back.
/// </summary>
public static partial class Recipes
{
    private static float[] EdictSeal(Rng rng, int variant)
    {
        // A decree: a parchment unrolled (a short band of noise), the wax seal pressed (a dull knock), then a herald's horn: two short
        // notes and a held third, a fifth above the first. Short and dry: it comes often.
        double length = 2.2;
        var x = Dsp.Silence(length);
        float[] parchment = Dsp.Filter(Dsp.Pink(rng, 0.3), FilterKind.BandPass, 2400, 0.8);
        Dsp.Shape(parchment, t => Math.Min(1, t / 0.05) * Math.Max(0, 1 - (t / 0.3)));
        Dsp.Mix(x, parchment, 0, 0.25);
        Dsp.Mix(x, Drum(rng, 180, 90, 0.25, 0.05), 0.32, 0.6);
        foreach ((double start, double dur, double hz) in new[] { (0.55, 0.16, 392.0), (0.75, 0.16, 392.0), (0.95, 1.0, 587.3) })
        {
            Dsp.Mix(x, Brass(rng, hz, dur), start, 0.45);
        }

        Dsp.Filter(x, FilterKind.LowPass, 5000, 0.7);
        return Dsp.Reverb(x, room: 0.6, damp: 0.5, wet: 0.2, tail: 0.5);
    }

    private static float[] PartyVictory(Rng rng, int variant)
    {
        // The goal of the party is reached: a long fanfare — the brass call climbs C-E-G-C twice, the whole chord holds over a drum
        // roll and the bells of the town ring out over it, slower than the era's fanfare and brighter than a raid's victory.
        double length = 8.0;
        var x = Dsp.Silence(length);
        double[] call = [261.6, 329.6, 392.0, 523.3];
        for (int round = 0; round < 2; round++)
        {
            for (int i = 0; i < call.Length; i++)
            {
                Dsp.Mix(x, Brass(rng, call[i] * (round == 0 ? 1 : 1.5), 0.36), (round * 1.0) + (i * 0.2), 0.45);
            }
        }

        double chordAt = 2.1;
        foreach (double f in new[] { 261.6, 329.6, 392.0, 523.3, 659.3 })
        {
            Dsp.Mix(x, Brass(rng, f * (1 + (rng.Signed() * 0.002)), 3.6), chordAt, 0.26);
        }

        for (int i = 0; i < 10; i++)
        {
            Dsp.Mix(x, Drum(rng, 120, 60, 0.4, 0.1), chordAt - 0.6 + (i * 0.06), 0.2 + (0.04 * i));
        }

        Dsp.Mix(x, Drum(rng, 100, 50, 1.6, 0.6), chordAt, 0.9);
        foreach ((double at, double hz) in new[] { (2.3, 1046.5), (2.9, 784.0), (3.5, 1046.5), (4.1, 659.3), (4.7, 784.0) })
        {
            Dsp.Mix(x, Bell(rng, hz, 2.6, 1.6), at, 0.22);
        }

        return Dsp.Reverb(x, room: 0.9, damp: 0.45, wet: 0.32, tail: 1.4);
    }

    private static float[] PartyDefeat(Rng rng, int variant)
    {
        // The party is lost (or the settlement stands empty): a low bell tolls three times, slowly, over a cold drone that fades.
        double length = 6.5;
        var x = Dsp.Silence(length);
        float[] drone = Dsp.Filter(Dsp.Brown(rng, length), FilterKind.LowPass, 220, 0.9);
        Dsp.Shape(drone, t => Math.Min(1, t / 1.0) * Math.Max(0, 1 - (t / length)));
        Dsp.Mix(x, drone, 0, 0.5);
        for (int i = 0; i < 3; i++)
        {
            Dsp.Mix(x, Bell(rng, 98.0, 3.2, 2.6, 0.5), 0.2 + (i * 1.8), 0.85 - (0.15 * i));
        }

        return Dsp.Reverb(x, room: 0.92, damp: 0.55, wet: 0.35, tail: 1.6);
    }

    private static float[] SetbackCrash(Rng rng, int variant)
    {
        // The settlement is set back: timbers break and fall (a burst of noise with knocks), a low rumble of the collapse, then one
        // dull bell — not the end, but a heavy blow.
        double length = 4.0;
        var x = Dsp.Silence(length);
        float[] crack = Dsp.Filter(Dsp.White(rng, 0.5), FilterKind.BandPass, 1400, 0.7);
        Dsp.Shape(crack, t => Dsp.AttackDecay(t, 0.005, 0.12));
        Dsp.Mix(x, crack, 0, 0.7);
        for (int i = 0; i < 5; i++)
        {
            Dsp.Mix(x, Drum(rng, 160 - (i * 15), 70, 0.35, 0.08), 0.12 + (i * 0.17) + (rng.Signed() * 0.02), 0.5 - (0.05 * i));
        }

        float[] rumble = Dsp.Filter(Dsp.Brown(rng, 2.2), FilterKind.LowPass, 160, 0.8);
        Dsp.Shape(rumble, t => Math.Min(1, t / 0.2) * Math.Max(0, 1 - (t / 2.2)));
        Dsp.Mix(x, rumble, 0.2, 0.8);
        Dsp.Mix(x, Bell(rng, 110.0, 2.0, 1.8, 0.5), 1.6, 0.55);
        return Dsp.Reverb(x, room: 0.8, damp: 0.5, wet: 0.28, tail: 1.0);
    }
}
