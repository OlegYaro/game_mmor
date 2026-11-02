namespace SfxGen;

/// <summary>The interface (click, error, coins) and the settlement's signals (newcomer, death, hunger, caravan).</summary>
public static partial class Recipes
{
    private static float[] UiClick(Rng rng, int variant)
    {
        // A dry wooden tick, not a chiptune blip: a tiny burst and two short wood modes.
        double length = 0.09;
        float[] x = Dsp.Modal(rng, length, [new(1150, 0.8, 0.012), new(2650, 0.5, 0.008), new(4100, 0.2, 0.005)]);
        Dsp.Mix(x, Dsp.Burst(rng, 0.01, 3000, 1.5, 0.0012), 0, 0.8);
        return x;
    }

    private static float[] UiError(Rng rng, int variant)
    {
        // A refusal: a dull double knock on wood, the second lower.
        double length = 0.38;
        var x = Dsp.Silence(length);
        foreach ((double at, double f) in new[] { (0.0, 330.0), (0.12, 270.0) })
        {
            float[] knock = Dsp.Modal(rng, 0.2, [new(f, 1.0, 0.035), new(f * 2.2, 0.45, 0.02), new(f * 3.6, 0.15, 0.012)]);
            Dsp.Mix(knock, Dsp.Burst(rng, 0.01, 1200, 1.0, 0.002), 0, 0.6);
            Dsp.Mix(x, knock, at);
        }

        return Dsp.Filter(x, FilterKind.LowPass, 2500, 0.7);
    }

    private static float[] Coins(Rng rng, int variant)
    {
        // A handful of coins: small inharmonic metal clinks, dense at first, thinning out.
        double length = 0.85;
        var x = Dsp.Silence(length);
        double t = 0;
        int count = 9;
        for (int i = 0; i < count; i++)
        {
            double f = rng.Range(3200, 5200);
            float[] clink = Dsp.Modal(rng, 0.3,
            [
                new(f, 0.6, rng.Range(0.04, 0.12)), new(f * 2.32, 0.35, 0.05), new(f * 1.47, 0.25, 0.06), new(f * 0.61, 0.15, 0.03),
            ]);
            Dsp.Mix(x, clink, t, rng.Range(0.4, 1.0) * (1 - (0.05 * i)));
            t += rng.Exponential(0.035) + (0.012 * i);
            if (t > length - 0.3)
            {
                break;
            }
        }

        return Dsp.Reverb(x, room: 0.3, damp: 0.5, wet: 0.08, tail: 0.15);
    }

    private static float[] ResidentArrived(Rng rng, int variant)
    {
        // A newcomer: a short plucked phrase (D4 A4 D5), like a lute picked once.
        double length = 1.6;
        var x = Dsp.Silence(length);
        double[] notes = [293.7, 440.0, 587.3];
        for (int i = 0; i < notes.Length; i++)
        {
            float[] note = Dsp.Pluck(rng, notes[i], 1.2, 0.9965, 0.35);
            Dsp.Filter(note, FilterKind.LowPass, 3500, 0.7);
            Dsp.Mix(x, note, i * 0.13, i == 2 ? 0.8 : 0.65);
        }

        return Dsp.Reverb(x, room: 0.55, damp: 0.5, wet: 0.2, tail: 0.4);
    }

    private static float[] ResidentKilled(Rng rng, int variant)
    {
        // A death: one deep bell stroke, dark and long.
        float[] x = Bell(rng, 123.5, 4.2, 3.2, 0.5);
        Dsp.Filter(x, FilterKind.LowPass, 2400, 0.7);
        return Dsp.Reverb(x, room: 0.85, damp: 0.5, wet: 0.25, tail: 0.8);
    }

    private static float[] FoodWarning(Rng rng, int variant)
    {
        // Hunger near: two low, muted bell notes a semitone apart, an uneasy fall.
        double length = 2.2;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Bell(rng, 233.1, 1.6, 1.1, 0.4), 0, 0.8);
        Dsp.Mix(x, Bell(rng, 220.0, 1.8, 1.3, 0.4), 0.38, 0.9);
        Dsp.Filter(x, FilterKind.LowPass, 1800, 0.7);
        return Dsp.Reverb(x, room: 0.6, damp: 0.5, wet: 0.18, tail: 0.3);
    }

    private static float[] CaravanBells(Rng rng, int variant)
    {
        // A caravan: harness bells shaken in step, now and then the clonk of a bigger bell.
        double length = 2.6;
        var x = Dsp.Silence(length);
        for (double shake = 0; shake < length - 0.4; shake += 0.4 + (rng.Signed() * 0.04))
        {
            int hits = 3 + (int)(rng.Next() * 4);
            for (int h = 0; h < hits; h++)
            {
                double f = rng.Range(2600, 4300);
                float[] bell = Dsp.Modal(rng, 0.35, [new(f, 0.5, rng.Range(0.08, 0.2)), new(f * 1.48, 0.3, 0.1), new(f * 2.1, 0.2, 0.06)]);
                Dsp.Mix(x, bell, shake + (h * rng.Range(0.008, 0.02)), rng.Range(0.3, 0.7));
            }

            if (rng.Next() < 0.35)
            {
                Dsp.Mix(x, Dsp.Modal(rng, 0.5, [new(790, 0.8, 0.15), new(1260, 0.5, 0.1), new(2050, 0.2, 0.05)]), shake + 0.05, 0.6);
            }
        }

        return Dsp.Reverb(x, room: 0.5, damp: 0.5, wet: 0.12, tail: 0.3);
    }
}
