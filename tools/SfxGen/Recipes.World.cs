namespace SfxGen;

/// <summary>Ambience loops (fire, wind, meadow, forest, night, water, village), birds, footsteps and the sounds of a fight.</summary>
public static partial class Recipes
{
    // Seconds of the cross-fade that joins a noise bed into a loop.
    private const double BedFade = 1.5;

    /// <summary>A noise bed of <paramref name="length"/> seconds made seamless: rendered longer by the fade, then cross-faded.</summary>
    private static float[] Bed(double length, Func<double, float[]> render) => Dsp.LoopCrossfade(render(length + BedFade), BedFade);

    /// <summary>One bird note: a sine sliding from <paramref name="from"/> to <paramref name="to"/> Hz with a trill on it.</summary>
    private static float[] Chirp(double from, double to, double seconds, double trillHz, double trillDepth)
    {
        float[] x = Dsp.Sine(seconds, t =>
        {
            double k = t / seconds;
            return from + ((to - from) * k * (2 - k)) + (trillDepth * Math.Sin(2 * Math.PI * trillHz * t));
        });
        return Dsp.Shape(x, t => Math.Pow(Math.Sin(Math.PI * Math.Min(1, t / seconds)), 2));
    }

    /// <summary>A bird phrase of 3–8 notes in one of three styles (trill, chirps, warble).</summary>
    private static float[] BirdPhrase(Rng rng, int style)
    {
        var x = Dsp.Silence(1.6);
        double t = 0;
        double baseHz = rng.Range(2600, 4200);
        int notes = 3 + (int)(rng.Next() * 6);
        for (int i = 0; i < notes && t < 1.3; i++)
        {
            float[] note = style switch
            {
                0 => Chirp(baseHz * 1.15, baseHz * 0.95, 0.045, 0, 0),
                1 => Chirp(baseHz * 1.4, baseHz * 0.75, rng.Range(0.06, 0.09), 35, 120),
                _ => Chirp(baseHz * rng.Range(0.8, 1.0), baseHz * rng.Range(1.0, 1.3), rng.Range(0.08, 0.14), 22, 260),
            };
            Dsp.Mix(x, note, t, rng.Range(0.6, 1.0));
            t += style == 0 ? 0.065 : rng.Range(0.1, 0.18);
        }

        return x;
    }

    private static float[] SpotBirds(Rng rng, int variant) => Dsp.Reverb(BirdPhrase(rng, variant % 3), room: 0.6, damp: 0.4, wet: 0.2, tail: 0.4);

    private static float[] FireLoop(Rng rng, int variant)
    {
        // A campfire (Farnell's fire): a low roar, a hiss, crackle grains and the odd louder pop of a log.
        double length = 12;
        float[] x = Bed(length, len =>
        {
            float[] roar = Dsp.Filter(Dsp.Brown(rng, len), FilterKind.LowPass, 220, 0.7);
            Func<double, double> flicker = Dsp.SmoothRandom(rng, len, 3);
            Dsp.Shape(roar, t => 0.35 + (0.15 * flicker(t)));
            float[] hiss = Dsp.Filter(Dsp.Pink(rng, len), FilterKind.HighPass, 2500, 0.7);
            Dsp.Mix(roar, hiss, 0, 0.08);
            return roar;
        });
        var events = new float[x.Length];
        Dsp.Grains(events, rng, 0, length - 0.05, _ => 26, 1800, 6500, 1.0, 0.6);
        Dsp.Grains(events, rng, 0, length - 0.05, _ => 0.8, 600, 1500, 6, 1.2, 0.3);
        Dsp.Mix(x, events);
        return x;
    }

    private static float[] AmbWind(Rng rng, int variant)
    {
        // Wind in the open (mountains, waste, winter): band noise whose centre and level wander, a whistle in the gusts.
        double length = 20;
        return Bed(length, len =>
        {
            Func<double, double> gust = Dsp.SmoothRandom(rng, len, 0.25);
            Func<double, double> centre = Dsp.SmoothRandom(rng, len, 0.18);
            float[] wind = Dsp.Sweep(Dsp.Pink(rng, len), FilterKind.BandPass, t => 550 + (300 * centre(t)), 1.1);
            Dsp.Shape(wind, t => 0.45 + (0.4 * gust(t)));
            float[] whistle = Dsp.Sweep(Dsp.White(rng, len), FilterKind.BandPass, t => 1350 + (350 * centre(t * 1.7)), 9);
            Dsp.Shape(whistle, t => Math.Max(0, gust(t)) * 0.25);
            Dsp.Mix(wind, whistle);
            float[] low = Dsp.Filter(Dsp.Brown(rng, len), FilterKind.LowPass, 160, 0.7);
            Dsp.Mix(wind, low, 0, 0.25);
            return wind;
        });
    }

    private static float[] AmbMeadowDay(Rng rng, int variant)
    {
        // A meadow by day: a soft wind in the grass, grasshoppers buzzing in bursts, far birds now and then.
        double length = 20;
        float[] x = Bed(length, len =>
        {
            Func<double, double> sway = Dsp.SmoothRandom(rng, len, 0.3);
            float[] grass = Dsp.Filter(Dsp.Pink(rng, len), FilterKind.LowPass, 1100, 0.7);
            return Dsp.Shape(grass, t => 0.16 + (0.1 * sway(t)));
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 1); t < length; t += rng.Range(1.2, 3.5))
        {
            double dur = rng.Range(0.4, 1.3);
            double carrier = rng.Range(6000, 7400);
            double rate = rng.Range(18, 28);
            float[] buzz = Dsp.Sine(dur, _ => carrier);
            Dsp.Shape(buzz, s => Math.Pow(Math.Max(0, Math.Sin(2 * Math.PI * rate * s)), 6) * Math.Sin(Math.PI * s / dur));
            Dsp.MixWrapped(events, buzz, t, rng.Range(0.12, 0.25));
        }

        for (double t = rng.Range(1, 4); t < length; t += rng.Range(3.5, 7))
        {
            Dsp.MixWrapped(events, BirdPhrase(rng, (int)(rng.Next() * 3)), t, rng.Range(0.12, 0.22));
        }

        Dsp.Mix(x, events);
        return x;
    }

    private static float[] AmbForestDay(Rng rng, int variant)
    {
        // A forest by day: leaves rustling in gusts, a deep wind in the crowns, birds close and far, a woodpecker once.
        double length = 24;
        float[] x = Bed(length, len =>
        {
            Func<double, double> gust = Dsp.SmoothRandom(rng, len, 0.2);
            float[] leaves = Dsp.Filter(Dsp.White(rng, len), FilterKind.BandPass, 3200, 0.6);
            Dsp.Shape(leaves, t => 0.12 + (0.1 * gust(t)));
            float[] crowns = Dsp.Filter(Dsp.Pink(rng, len), FilterKind.LowPass, 420, 0.7);
            Dsp.Shape(crowns, t => 0.22 + (0.12 * gust(t + 1.3)));
            Dsp.Mix(leaves, crowns);
            return leaves;
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 1); t < length; t += rng.Range(1.0, 3.2))
        {
            Dsp.MixWrapped(events, BirdPhrase(rng, (int)(rng.Next() * 3)), t, rng.Range(0.15, 0.35));
        }

        double knock = rng.Range(6, 16);
        for (int i = 0; i < 14; i++)
        {
            Dsp.MixWrapped(events, Dsp.Modal(rng, 0.08, [new(rng.Range(900, 1100), 0.6, 0.012), new(2400, 0.3, 0.006)]), knock + (i * 0.055), 0.2);
        }

        Dsp.Mix(x, ReverbLoop(events, wet: 0.25, room: 0.7));
        return x;
    }

    private static float[] AmbNight(Rng rng, int variant)
    {
        // A night: crickets (three, each its own pitch and pace), a quiet low wind.
        double length = 20;
        float[] x = Bed(length, len =>
        {
            float[] wind = Dsp.Filter(Dsp.Pink(rng, len), FilterKind.LowPass, 300, 0.7);
            return Dsp.Shape(wind, _ => 0.14);
        });
        var events = new float[x.Length];
        foreach (double carrier in new[] { 4300.0, 4750.0, 5150.0 })
        {
            double period = rng.Range(0.55, 0.95);
            int pulses = 3 + (int)(rng.Next() * 3);
            float[] pulse = Dsp.Sine(0.012, _ => carrier);
            Dsp.Shape(pulse, s => Math.Sin(Math.PI * s / 0.012));
            for (double t = rng.Range(0, period); t < length; t += period * rng.Range(0.95, 1.05))
            {
                for (int p = 0; p < pulses; p++)
                {
                    Dsp.MixWrapped(events, pulse, t + (p * 0.028), 0.3);
                }
            }
        }

        Dsp.Mix(x, events);
        return x;
    }

    private static float[] AmbWater(Rng rng, int variant)
    {
        // Running water: a few resonant noise bands with wandering centres and levels, bubbles rising in pitch.
        double length = 16;
        float[] x = Bed(length, len =>
        {
            var water = new float[Dsp.N(len)];
            foreach ((double centre, double q, double gain) in new[] { (420.0, 1.5, 0.6), (900.0, 2.0, 0.45), (1800.0, 2.5, 0.3), (3600.0, 2.0, 0.15) })
            {
                Func<double, double> wander = Dsp.SmoothRandom(rng, len, 1.2);
                Func<double, double> level = Dsp.SmoothRandom(rng, len, 2.0);
                float[] band = Dsp.Sweep(Dsp.White(rng, len), FilterKind.BandPass, t => centre * (1 + (0.25 * wander(t))), q);
                Dsp.Shape(band, t => gain * (0.6 + (0.4 * level(t))));
                Dsp.Mix(water, band);
            }

            return water;
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 0.3); t < length; t += rng.Exponential(0.15))
        {
            double f0 = rng.Range(350, 1300);
            double dur = rng.Range(0.02, 0.06);
            float[] bubble = Dsp.Sine(dur, s => f0 * (1 + (4 * s)));
            Dsp.Shape(bubble, s => Math.Exp(-s / (dur / 3)));
            Dsp.MixWrapped(events, bubble, t, rng.Range(0.03, 0.12));
        }

        Dsp.Mix(x, events);
        return x;
    }

    private static float[] AmbVillage(Rng rng, int variant)
    {
        // A village heard from above: a far murmur of voices (noise through jumping formants, low-passed), knocks of work.
        double length = 16;
        float[] x = Bed(length, len =>
        {
            var crowd = new float[Dsp.N(len)];
            for (int v = 0; v < 6; v++)
            {
                double syllable = rng.Range(3.5, 6);
                var formant = new double[(int)(len * syllable) + 2];
                for (int i = 0; i < formant.Length; i++)
                {
                    formant[i] = rng.Range(350, 1100);
                }

                float[] voice = Dsp.Sweep(Dsp.White(rng, len), FilterKind.BandPass, t => formant[(int)(t * syllable)], 5);
                Func<double, double> phrase = Dsp.SmoothRandom(rng, len, 0.4);
                Dsp.Shape(voice, t => Math.Pow(Math.Max(0, Math.Sin(Math.PI * ((t * syllable) % 1))), 2) * Math.Max(0, 0.3 + phrase(t)));
                Dsp.Mix(crowd, voice);
            }

            return Dsp.Filter(crowd, FilterKind.LowPass, 1300, 0.7);
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 1); t < length; t += rng.Range(0.8, 2.6))
        {
            Dsp.MixWrapped(events, HammerWood(rng, 0), t, rng.Range(0.05, 0.15));
        }

        Dsp.Mix(x, ReverbLoop(events, wet: 0.3, room: 0.6));
        return x;
    }

    private static float[] Step(Rng rng, string surface)
    {
        double length = 0.26;
        var x = Dsp.Silence(length);
        float[] thud = Dsp.Filter(Dsp.White(rng, 0.1), FilterKind.LowPass, 160, 0.7);
        Dsp.Shape(thud, t => Math.Exp(-t / 0.02));
        Dsp.Mix(x, thud, 0, 1.2);
        switch (surface)
        {
            case "grass":
                float[] rustle = Dsp.Filter(Dsp.White(rng, 0.18), FilterKind.BandPass, rng.Range(2500, 3800), 0.8);
                Dsp.Shape(rustle, t => Dsp.AttackDecay(t, 0.015, 0.04));
                Dsp.Mix(x, rustle, 0.005, 0.5);
                Dsp.Grains(x, rng, 0.0, 0.08, _ => 250, 2000, 6000, 0.8, 0.12);
                break;
            case "stone":
                Dsp.Mix(x, Dsp.Burst(rng, 0.02, rng.Range(2500, 3500), 1.2, 0.003), 0, 0.6);
                Dsp.Grains(x, rng, 0.0, 0.07, _ => 400, 2500, 7000, 0.7, 0.2);
                break;
            default:
                Dsp.Mix(x, Dsp.Modal(rng, 0.15, [new(rng.Range(170, 210), 0.8, 0.04), new(rng.Range(420, 470), 0.4, 0.025)]), 0, 0.9);
                Dsp.Mix(x, Dsp.Burst(rng, 0.01, 1800, 1.2, 0.002), 0, 0.3);
                break;
        }

        return x;
    }

    private static float[] SwordClash(Rng rng, int variant)
    {
        // Blades meeting: a bright inharmonic clang, the hiss of the strike, a short scrape.
        double length = 0.7;
        double f = rng.Range(2000, 2500);
        float[] x = Dsp.Modal(rng, length,
        [
            new(f, 0.6, rng.Range(0.15, 0.3)), new(f * 1.68, 0.5, 0.2), new(f * 2.35, 0.35, 0.12), new(f * 3.6, 0.2, 0.08), new(f * 0.53, 0.25, 0.1),
        ]);
        Dsp.Mix(x, Dsp.Filter(Dsp.Burst(rng, 0.03, 6000, 0.7, 0.004), FilterKind.HighPass, 3000), 0, 1.0);
        float[] scrape = Dsp.Filter(Dsp.White(rng, 0.12), FilterKind.BandPass, 4200, 3);
        Dsp.Shape(scrape, t => Math.Exp(-t / 0.035));
        Dsp.Mix(x, scrape, 0.004, 0.4);
        return Dsp.Reverb(x, room: 0.4, damp: 0.5, wet: 0.1, tail: 0.25);
    }

    private static float[] BowShot(Rng rng, int variant)
    {
        // A bow loosed: the twang of the string and the whoosh of the arrow leaving.
        double length = 0.5;
        float[] x = Dsp.Pluck(rng, rng.Range(105, 135), length, 0.985, 0.6);
        Dsp.Shape(x, t => Math.Exp(-t / 0.08));
        float[] whoosh = Dsp.White(rng, 0.32);
        Dsp.Sweep(whoosh, FilterKind.BandPass, t => 1500 - (2200 * t), 1.5);
        Dsp.Shape(whoosh, t => Math.Pow(Math.Sin(Math.PI * Math.Min(1, t / 0.32)), 2));
        Dsp.Mix(x, whoosh, 0.02, 0.35);
        return x;
    }
}
