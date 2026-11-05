namespace SfxGen;

/// <summary>
/// The living world (wave 6, «Замирить край»): a camp subjugated (a low drum, a falling horn and a banner snapping up), the day's tribute
/// (a heavy purse set down, coins counted), a captive freed (a chain dropped and a short rising phrase), a neighbour's order (a seal
/// pressed on a letter and a small bell), the ally's guards arriving (a column's tramp under a bright horn call). Synthesis as in
/// ADR 0017.
/// </summary>
public static partial class Recipes
{
    private static float[] CampSubjugated(Rng rng, int variant)
    {
        // A camp falls under the banner: two low drums, a horn that settles down a fourth (the hold is over), a flag snapping in the wind
        // (a short band of noise) and one deep bell; heavy, final, not a fanfare.
        double length = 3.4;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Drum(rng, 92, 50, 1.0, 0.32), 0, 0.85);
        Dsp.Mix(x, Drum(rng, 88, 48, 1.0, 0.3), 0.42, 0.7);
        Dsp.Mix(x, WarHorn(rng, 146.8, 0.9, 0.04, 1.0), 0.6, 0.75);
        Dsp.Mix(x, WarHorn(rng, 110, 1.4, 0.0, 0.95), 1.4, 0.7);
        float[] flag = Dsp.Filter(Dsp.Pink(rng, 0.4), FilterKind.BandPass, 900, 0.9);
        Dsp.Shape(flag, t => Math.Min(1, t / 0.03) * Math.Max(0, 1 - (t / 0.4)));
        Dsp.Mix(x, flag, 0.55, 0.4);
        Dsp.Mix(x, Bell(rng, 146.8, 2.2, 1.8, 0.6), 1.4, 0.4);
        Dsp.Filter(x, FilterKind.LowPass, 3600, 0.7);
        return Dsp.Reverb(x, room: 0.7, damp: 0.5, wet: 0.24, tail: 0.6);
    }

    private static float[] TributePaid(Rng rng, int variant)
    {
        // The day's tribute: a leather purse set down on a table (a dull knock and a soft thud), then coins spilled and counted, a
        // few slow clinks; short and dry, it comes once a day.
        double length = 1.5;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Drum(rng, 140, 80, 0.3, 0.05), 0, 0.55);
        float[] leather = Dsp.Filter(Dsp.Pink(rng, 0.22), FilterKind.BandPass, 500, 0.9);
        Dsp.Shape(leather, t => Math.Min(1, t / 0.02) * Math.Max(0, 1 - (t / 0.22)));
        Dsp.Mix(x, leather, 0.02, 0.4);
        double at = 0.28;
        for (int i = 0; i < 7; i++)
        {
            double f = rng.Range(3000, 4800);
            float[] clink = Dsp.Modal(rng, 0.3, [new(f, 0.6, rng.Range(0.05, 0.1)), new(f * 2.32, 0.35, 0.05), new(f * 1.47, 0.25, 0.06), new(f * 0.61, 0.15, 0.03)]);
            Dsp.Mix(x, clink, at, rng.Range(0.45, 0.95) * (1 - (0.07 * i)));
            at += rng.Range(0.06, 0.13);
        }

        return Dsp.Reverb(x, room: 0.3, damp: 0.5, wet: 0.08, tail: 0.15);
    }

    private static float[] CaptiveFreed(Rng rng, int variant)
    {
        // A captive set free: iron shackles falling (a few dull metal knocks and a rattle), then a short rising plucked phrase (D4 A4
        // D5) like the newcomer's, warmer and slower.
        double length = 2.2;
        var x = Dsp.Silence(length);
        foreach ((double start, double hz) in new[] { (0.0, 520.0), (0.07, 690.0), (0.19, 410.0) })
        {
            Dsp.Mix(x, Dsp.Modal(rng, 0.35, [new(hz, 0.8, 0.07), new(hz * 2.76, 0.4, 0.04), new(hz * 5.4, 0.2, 0.02)]), start, 0.55);
        }

        Dsp.Grains(x, rng, 0.05, 0.5, t => 90 * Math.Exp(-t / 0.2), 2200, 6500, 1, 0.2);
        double[] notes = [293.7, 440.0, 587.3];
        for (int i = 0; i < notes.Length; i++)
        {
            float[] note = Dsp.Pluck(rng, notes[i], 1.2, 0.9968, 0.35);
            Dsp.Filter(note, FilterKind.LowPass, 3500, 0.7);
            Dsp.Mix(x, note, 0.7 + (i * 0.28), 0.55);
        }

        return Dsp.Reverb(x, room: 0.5, damp: 0.5, wet: 0.16, tail: 0.4);
    }

    private static float[] OrderNew(Rng rng, int variant)
    {
        // A neighbour's order: parchment unrolled (a band of noise), the wax seal pressed (a dull knock) and a small bell rung twice.
        double length = 1.8;
        var x = Dsp.Silence(length);
        float[] parchment = Dsp.Filter(Dsp.Pink(rng, 0.3), FilterKind.BandPass, 2400, 0.8);
        Dsp.Shape(parchment, t => Math.Min(1, t / 0.05) * Math.Max(0, 1 - (t / 0.3)));
        Dsp.Mix(x, parchment, 0, 0.3);
        Dsp.Mix(x, Drum(rng, 170, 85, 0.25, 0.05), 0.3, 0.55);
        Dsp.Mix(x, Bell(rng, 987.8, 1.2, 0.7, 0.9), 0.5, 0.6);
        Dsp.Mix(x, Bell(rng, 987.8, 1.2, 0.7, 0.9), 0.78, 0.5);
        return Dsp.Reverb(x, room: 0.45, damp: 0.5, wet: 0.14, tail: 0.3);
    }

    private static float[] AllyArrive(Rng rng, int variant)
    {
        // The ally's guards come: a column's tramp (soft grains on every step) under a bright short horn call, a fifth up and held; it
        // sounds friendly, unlike the raid's horn (the same fifth, but lighter and higher).
        double length = 3.0;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 5; i++)
        {
            double at = i * 0.38;
            Dsp.Grains(x, rng, at, at + 0.16, t => 240 * Math.Exp(-t / 0.05), 300, 1600, 2, 0.2);
            Dsp.Mix(x, Drum(rng, 110, 62, 0.35, 0.09), at, i % 2 == 0 ? 0.55 : 0.35);
        }

        foreach ((double start, double dur, double hz) in new[] { (0.7, 0.3, 329.6), (1.05, 1.4, 493.9) })
        {
            Dsp.Mix(x, Brass(rng, hz, dur), start, 0.45);
        }

        Dsp.Mix(x, Bell(rng, 987.8, 1.4, 0.8, 0.9), 1.05, 0.25);
        Dsp.Filter(x, FilterKind.LowPass, 4200, 0.7);
        return Dsp.Reverb(x, room: 0.65, damp: 0.5, wet: 0.2, tail: 0.5);
    }
}
