namespace SfxGen;

/// <summary>The show of the battle (iteration 2, Б3, 03_combat_design §2.4): a blow that lands, the din of a melee, a volley, the battle cry and the horn of a rout.</summary>
public static partial class Recipes
{
    private static float[] BlowThud(Rng rng, int variant)
    {
        // A blow that lands on a body or a shield: a dull low knock, a short leathery slap, a breath of grit; no ring (the clang is the parry's).
        double length = 0.35;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Drum(rng, rng.Range(150, 190), rng.Range(80, 100), 0.25, 0.05), 0, 0.9);
        float[] slap = Dsp.Filter(Dsp.Burst(rng, 0.06, rng.Range(900, 1300), 0.9, 0.012), FilterKind.LowPass, 2600);
        Dsp.Mix(x, slap, 0.002, 0.6);
        float[] grit = Dsp.Filter(Dsp.White(rng, 0.08), FilterKind.BandPass, rng.Range(1800, 2400), 1.2);
        Dsp.Shape(grit, t => Math.Exp(-t / 0.02));
        Dsp.Mix(x, grit, 0.005, 0.25);
        return x;
    }

    private static float[] MeleeDin(Rng rng, int variant)
    {
        // The wall of a big melee: a dozen clangs and thuds scattered over two seconds, a low shouting murmur under them.
        double length = 2.2;
        var x = Dsp.Silence(length);
        float[] murmur = Dsp.Filter(Dsp.Pink(rng, length), FilterKind.BandPass, 520, 0.6);
        Dsp.Shape(murmur, t => Math.Min(1, t / 0.2) * Math.Min(1, (length - t) / 0.4));
        Dsp.Mix(x, murmur, 0, 0.3);
        for (int i = 0; i < 14; i++)
        {
            double at = rng.Range(0, length - 0.5);
            if (i % 3 == 0)
            {
                Dsp.Mix(x, BlowThud(rng, variant), at, 0.45);
                continue;
            }

            double f = rng.Range(1800, 2700);
            float[] clang = Dsp.Modal(rng, 0.4, [new(f, 0.5, rng.Range(0.08, 0.16)), new(f * 1.7, 0.35, 0.1), new(f * 2.4, 0.2, 0.06)]);
            Dsp.Mix(x, clang, at, rng.Range(0.18, 0.35));
        }

        return Dsp.Reverb(x, room: 0.6, damp: 0.5, wet: 0.2, tail: 0.4);
    }

    private static float[] BowVolley(Rng rng, int variant)
    {
        // A volley: several strings loosed almost together, the arrows hissing away as one.
        double length = 0.8;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 5; i++)
        {
            float[] twang = Dsp.Pluck(rng, rng.Range(100, 140), 0.4, 0.985, 0.6);
            Dsp.Shape(twang, t => Math.Exp(-t / 0.07));
            Dsp.Mix(x, twang, rng.Range(0, 0.07), 0.35);
        }

        float[] hiss = Dsp.White(rng, 0.6);
        Dsp.Sweep(hiss, FilterKind.BandPass, t => 1800 - (2000 * t), 1.2);
        Dsp.Shape(hiss, t => Math.Pow(Math.Sin(Math.PI * Math.Min(1, t / 0.6)), 2));
        Dsp.Mix(x, hiss, 0.03, 0.4);
        return x;
    }

    private static float[] BattleCry(Rng rng, int variant)
    {
        // A squad charges: a rough roar of many throats rising to a peak, feet pounding under it.
        double length = 1.6;
        var x = Dsp.Silence(length);
        for (int voice = 0; voice < 3; voice++)
        {
            float[] roar = Dsp.Filter(Dsp.Pink(rng, 1.3), FilterKind.BandPass, rng.Range(420, 760), 0.9);
            Dsp.Shape(roar, t => Math.Min(1, t / 0.3) * Math.Max(0, 1 - Math.Pow(t / 1.3, 3)));
            Dsp.Mix(x, roar, rng.Range(0, 0.1), 0.35);
        }

        for (int i = 0; i < 6; i++)
        {
            Dsp.Mix(x, Drum(rng, 90, 55, 0.2, 0.05), 0.2 + (i * 0.18) + rng.Range(0, 0.04), 0.35);
        }

        return Dsp.Reverb(x, room: 0.6, damp: 0.5, wet: 0.18, tail: 0.3);
    }

    private static float[] HornRout(Rng rng, int variant)
    {
        // A squad breaks: a short broken horn call sliding down, a second one cut off.
        double length = 2.0;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, WarHorn(rng, 123.5, 0.9, -0.12, 0.9), 0, 0.8);
        Dsp.Mix(x, WarHorn(rng, 98, 0.45, -0.08, 0.8), 1.0, 0.6);
        return Dsp.Reverb(x, room: 0.75, damp: 0.55, wet: 0.24, tail: 0.5);
    }
}
