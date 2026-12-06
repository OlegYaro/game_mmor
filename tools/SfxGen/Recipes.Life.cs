namespace SfxGen;

/// <summary>
/// The living town and the fight by ear (VIS-36, ticket Q23): the murmur of a yard, a market and a square without a single word
/// one could make out, a crowd that cheers, wails and prays, horses snorting, neighing and trotting, a cart that creaks, a house
/// ablaze, and the horns of our own kin, pitched an octave and more above the low horn of the foe (<c>horn_raid</c>, 98 Hz), so
/// that the ear tells them apart. All of it synthesised here (ADR 0017), no recordings.
/// </summary>
public static partial class Recipes
{
    // Men, women and children: the pitch ranges a talker is drawn from, Hz.
    private static readonly (double Low, double High)[] _talkerPitches = [(95, 140), (180, 250), (260, 320)];

    /// <summary>
    /// One talker without words: a buzzing glottal tone whose pitch wanders, through two formants that jump every syllable,
    /// a breath of noise for the consonants; syllables come in phrases with pauses (<paramref name="talkShare"/> of the time talking).
    /// </summary>
    private static float[] Talker(Rng rng, double seconds, double pitchHz, double syllables, double talkShare, double openVowels = 0)
    {
        Func<double, double> intonation = Dsp.SmoothRandom(rng, seconds, 1.3);
        Func<double, double> phrase = Dsp.SmoothRandom(rng, seconds, 0.35);
        int count = (int)Math.Ceiling(seconds * syllables) + 2;
        var f1 = new double[count];
        var f2 = new double[count];
        for (int i = 0; i < count; i++)
        {
            f1[i] = rng.Range(320 + (300 * openVowels), 820);
            f2[i] = rng.Range(950, 2300 - (900 * openVowels));
        }

        var tone = new float[Dsp.N(seconds)];
        double phase = 0;
        for (int i = 0; i < tone.Length; i++)
        {
            double t = (double)i / Dsp.Rate;
            phase += pitchHz * (1 + (0.14 * intonation(t))) / Dsp.Rate;
            phase -= Math.Floor(phase);
            tone[i] = (float)((phase * 2) - 1);
        }

        Dsp.Filter(tone, FilterKind.LowPass, 3200, 0.7);
        float[] breath = Dsp.Filter(Dsp.White(rng, seconds), FilterKind.BandPass, 3200, 0.9);
        Dsp.Shape(breath, t => Math.Pow(1 - ((t * syllables) % 1), 8));
        Dsp.Mix(tone, breath, 0, 0.35);
        float[] low = Dsp.Sweep((float[])tone.Clone(), FilterKind.BandPass, t => f1[Math.Min(count - 1, (int)(t * syllables))], 4);
        float[] high = Dsp.Sweep(tone, FilterKind.BandPass, t => f2[Math.Min(count - 1, (int)(t * syllables))], 6);
        double bias = (2 * talkShare) - 1;
        for (int i = 0; i < low.Length; i++)
        {
            double t = (double)i / Dsp.Rate;
            double syllable = Math.Pow(Math.Sin(Math.PI * ((t * syllables) % 1)), 1.5);
            double gate = Math.Clamp((phrase(t) + bias) * 3, 0, 1);
            low[i] = (float)((low[i] + (high[i] * 0.5)) * syllable * gate);
        }

        return low;
    }

    // A talker drawn at random: a man, a woman or a child, speaking 3.5–6 syllables a second.
    private static float[] AnyTalker(Rng rng, double seconds, double talkShare)
    {
        (double lowHz, double highHz) = _talkerPitches[rng.Next() < 0.45 ? 0 : rng.Next() < 0.8 ? 1 : 2];
        return Talker(rng, seconds, rng.Range(lowHz, highHz), rng.Range(3.5, 6), talkShare);
    }

    // A short laugh: "ha-ha-ha", open vowels, fast syllables falling in pitch.
    private static float[] Laugh(Rng rng)
    {
        double length = rng.Range(0.7, 1.1);
        float[] x = Talker(rng, length, rng.Range(170, 280), rng.Range(6.5, 8), 1, openVowels: 1);
        Dsp.Shape(x, t => Math.Min(1, t / 0.05) * Math.Max(0, 1 - (t / length)));
        return x;
    }

    // A hawker's call at the market: two or three long, loud syllables pitched up.
    private static float[] Hawker(Rng rng)
    {
        double length = rng.Range(1.0, 1.6);
        float[] x = Talker(rng, length, rng.Range(150, 210), rng.Range(2, 2.8), 1, openVowels: 0.6);
        Dsp.Shape(x, t => Math.Min(1, t / 0.08) * Math.Min(1, (length - t) / 0.2));
        return x;
    }

    // A wooden creak: stick-slip pulses whose rate sweeps up and down, each a short ring of the wood.
    private static float[] Creak(Rng rng, double seconds)
    {
        var x = Dsp.Silence(seconds);
        double pitch = rng.Range(700, 1100);
        double from = rng.Range(25, 35);
        double peak = rng.Range(55, 75);
        for (double t = 0; t < seconds - 0.03;)
        {
            double u = t / seconds;
            double rate = from + ((peak - from) * Math.Sin(Math.PI * u));
            float[] tick = Dsp.Modal(rng, 0.03, [new(pitch * rng.Range(0.97, 1.03), 1, 0.006), new(pitch * 2.3, 0.4, 0.004)]);
            Dsp.Mix(x, tick, t, Math.Sin(Math.PI * u) * rng.Range(0.6, 1));
            t += 1 / rate;
        }

        return x;
    }

    // A hoof on hard ground: a knock and a short click.
    private static float[] Hoof(Rng rng)
    {
        var x = Dsp.Silence(0.12);
        Dsp.Mix(x, Drum(rng, rng.Range(380, 460), rng.Range(180, 220), 0.1, 0.02), 0, 0.8);
        Dsp.Mix(x, Dsp.Burst(rng, 0.03, rng.Range(1300, 1900), 1.4, 0.004), 0, 0.5);
        return x;
    }

    private static float[] AmbCrowdYard(Rng rng, int variant)
    {
        // A yard between the houses: three or four people talking now and then, a laugh, a bucket set down.
        double length = 16;
        float[] x = Bed(length, len =>
        {
            var crowd = new float[Dsp.N(len)];
            for (int v = 0; v < 4; v++)
            {
                Dsp.Mix(crowd, AnyTalker(rng, len, rng.Range(0.3, 0.45)), 0, rng.Range(0.6, 1));
            }

            return Dsp.Filter(crowd, FilterKind.LowPass, 2600, 0.7);
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 2); t < length; t += rng.Range(4, 7))
        {
            Dsp.MixWrapped(events, Laugh(rng), t, rng.Range(0.4, 0.7));
        }

        for (double t = rng.Range(1, 4); t < length; t += rng.Range(5, 9))
        {
            Dsp.MixWrapped(events, Drum(rng, 260, 180, 0.2, 0.05), t, 0.15);
        }

        Dsp.Mix(x, events);
        return ReverbLoop(x, wet: 0.15, room: 0.5);
    }

    private static float[] AmbCrowdMarket(Rng rng, int variant)
    {
        // A market: many people bargaining at once, hawkers calling over them, coins and a creaking cart now and then.
        double length = 16;
        float[] x = Bed(length, len =>
        {
            var crowd = new float[Dsp.N(len)];
            for (int v = 0; v < 10; v++)
            {
                Dsp.Mix(crowd, AnyTalker(rng, len, rng.Range(0.45, 0.65)), 0, rng.Range(0.4, 0.8));
            }

            return Dsp.Filter(crowd, FilterKind.LowPass, 2200, 0.7);
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 1.5); t < length; t += rng.Range(2.2, 4))
        {
            Dsp.MixWrapped(events, Hawker(rng), t, rng.Range(0.5, 0.8));
        }

        for (double t = rng.Range(0, 3); t < length; t += rng.Range(3, 6))
        {
            Dsp.MixWrapped(events, Coins(rng, 0), t, rng.Range(0.1, 0.2));
        }

        Dsp.MixWrapped(events, Creak(rng, 1.2), rng.Range(4, 12), 0.2);
        Dsp.Mix(x, events);
        return ReverbLoop(x, wet: 0.18, room: 0.6);
    }

    private static float[] AmbCrowdSquare(Rng rng, int variant)
    {
        // A full square heard from a little way off: two dozen voices run together into one wash, far laughter rising out of it.
        double length = 16;
        float[] x = Bed(length, len =>
        {
            var crowd = new float[Dsp.N(len)];
            for (int v = 0; v < 24; v++)
            {
                Dsp.Mix(crowd, AnyTalker(rng, len, rng.Range(0.5, 0.75)), 0, rng.Range(0.3, 0.6));
            }

            Func<double, double> swell = Dsp.SmoothRandom(rng, len, 0.2);
            Dsp.Shape(crowd, t => 0.8 + (0.2 * swell(t)));
            return Dsp.Filter(crowd, FilterKind.LowPass, 1600, 0.7);
        });
        var events = new float[x.Length];
        for (double t = rng.Range(0, 3); t < length; t += rng.Range(3, 6))
        {
            Dsp.MixWrapped(events, Dsp.Filter(Laugh(rng), FilterKind.LowPass, 1800, 0.7), t, rng.Range(0.2, 0.35));
        }

        Dsp.Mix(x, events);
        return ReverbLoop(x, wet: 0.3, room: 0.8);
    }

    private static float[] CrowdCheer(Rng rng, int variant)
    {
        // A crowd cheers: a dozen open throats rising together and falling away, hands clapping under them.
        double length = 2.8;
        var x = Dsp.Silence(length);
        for (int v = 0; v < 12; v++)
        {
            (double lowHz, double highHz) = _talkerPitches[v % 3 == 0 ? 1 : 0];
            double pitch = rng.Range(lowHz, highHz) * 1.4;
            double voice = rng.Range(1.6, 2.3);
            float[] shout = Talker(rng, voice, pitch, rng.Range(0.8, 1.4), 1, openVowels: 1);
            Dsp.Shape(shout, t => Math.Min(1, t / 0.25) * Math.Max(0, 1 - Math.Pow(t / voice, 2)));
            Dsp.Mix(x, shout, v == 0 ? 0 : rng.Range(0, 0.25), rng.Range(0.3, 0.5));
        }

        for (int i = 0; i < 40; i++)
        {
            double at = i == 0 ? 0 : rng.Range(0.05, length - 0.4);
            float[] clap = Dsp.Burst(rng, 0.04, rng.Range(1100, 1800), 1.0, 0.006);
            Dsp.Mix(x, clap, at, 0.25 * (1 - (at / length)));
        }

        return Dsp.Reverb(x, room: 0.7, damp: 0.45, wet: 0.25, tail: 0.6);
    }

    private static float[] CrowdWail(Rng rng, int variant)
    {
        // Mourning: a few voices keening on long falling vowels, a sob shaking them; slow, with the room behind.
        double length = 4.4;
        var x = Dsp.Silence(length);
        for (int v = 0; v < 5; v++)
        {
            double start = v == 0 ? 0 : rng.Range(0.1, 0.8);
            double voice = rng.Range(2.6, 3.4);
            double pitch = rng.Range(210, 300);
            float[] tone = Dsp.Saw(voice, t => pitch * (1.1 - (0.25 * t / voice)) * (1 + (0.01 * Math.Sin(2 * Math.PI * 5.5 * t))), 20);
            Dsp.Filter(tone, FilterKind.BandPass, rng.Range(420, 520), 3);
            Dsp.Shape(tone, t => Math.Min(1, t / 0.4) * Math.Min(1, (voice - t) / 0.8) * (0.75 + (0.25 * Math.Sin(2 * Math.PI * 3.2 * t))));
            Dsp.Mix(x, tone, start, rng.Range(0.4, 0.7));
        }

        return Dsp.Reverb(x, room: 0.8, damp: 0.5, wet: 0.3, tail: 0.8);
    }

    private static float[] CrowdPrayer(Rng rng, int variant)
    {
        // A prayer of many: low voices chanting on one note, slow syllables on "o" and "u", a hum closing each line.
        double length = 5.2;
        var x = Dsp.Silence(length);
        for (int v = 0; v < 8; v++)
        {
            double pitch = 110 * (1 + (rng.Signed() * 0.012)) * (v % 4 == 0 ? 2 : 1);
            double voice = 4.6;
            float[] tone = Dsp.Saw(voice, t => pitch * (t > 3.6 ? 0.89 : 1), 30);
            float[] low = Dsp.Sweep((float[])tone.Clone(), FilterKind.BandPass, t => ((int)(t * 1.25) % 2 == 0) ? 420 : 330, 4);
            float[] high = Dsp.Sweep(tone, FilterKind.BandPass, t => ((int)(t * 1.25) % 2 == 0) ? 800 : 650, 6);
            for (int i = 0; i < low.Length; i++)
            {
                double t = (double)i / Dsp.Rate;
                double syllable = 0.55 + (0.45 * Math.Pow(Math.Sin(Math.PI * ((t * 1.25) % 1)), 2));
                low[i] = (float)((low[i] + (high[i] * 0.4)) * syllable * Math.Min(1, t / 0.15) * Math.Min(1, (voice - t) / 0.6));
            }

            Dsp.Mix(x, low, v == 0 ? 0 : rng.Range(0, 0.12), 0.4);
        }

        return Dsp.Reverb(x, room: 0.85, damp: 0.5, wet: 0.35, tail: 0.9);
    }

    private static float[] HorseSnort(Rng rng, int variant)
    {
        // A horse snorts: a short sniff in, then a breath blown out through the nostrils that flutter.
        double length = 0.95;
        var x = Dsp.Silence(length);
        float[] sniff = Dsp.Filter(Dsp.White(rng, 0.15), FilterKind.BandPass, rng.Range(1800, 2400), 1.2);
        Dsp.Shape(sniff, t => Math.Sin(Math.PI * t / 0.15));
        Dsp.Mix(x, sniff, 0, 0.1);
        double blow = rng.Range(0.5, 0.65);
        double flutter = rng.Range(24, 34);
        float[] breath = Dsp.Filter(Dsp.Pink(rng, blow), FilterKind.BandPass, rng.Range(450, 750), 0.9);
        Dsp.Shape(breath, t => Dsp.AttackDecay(t, 0.03, blow / 3) * (0.55 + (0.45 * Math.Sin(2 * Math.PI * flutter * t))));
        Dsp.Mix(x, breath, 0.2, 1);
        float[] rasp = Dsp.Filter(Dsp.White(rng, blow), FilterKind.BandPass, 2200, 0.8);
        Dsp.Shape(rasp, t => Dsp.AttackDecay(t, 0.02, blow / 4));
        Dsp.Mix(x, rasp, 0.2, 0.04);
        return Dsp.Filter(x, FilterKind.LowPass, 4000, 0.7);
    }

    private static float[] HorseNeigh(Rng rng, int variant)
    {
        // A whinny: a high voiced cry shaking fast, falling in steps, ending in a low flutter of the lips.
        double length = 1.8;
        var x = Dsp.Silence(length);
        double cry = 1.2;
        double top = rng.Range(480, 560);
        float[] tone = Dsp.Saw(cry, t => top * (1 - (0.45 * Math.Pow(t / cry, 0.7))) * (1 + (0.05 * Math.Sin(2 * Math.PI * 11 * t))), 25);
        float[] low = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 950, 2);
        float[] high = Dsp.Filter(tone, FilterKind.BandPass, 1900, 3);
        for (int i = 0; i < low.Length; i++)
        {
            double t = (double)i / Dsp.Rate;
            low[i] = (float)((low[i] + (high[i] * 0.6)) * Math.Min(1, t / 0.06) * Math.Min(1, (cry - t) / 0.3) * (0.8 + (0.2 * Math.Sin(2 * Math.PI * 9 * t))));
        }

        Dsp.Mix(x, low, 0, 0.9);
        float[] lips = Dsp.Filter(Dsp.Pink(rng, 0.5), FilterKind.BandPass, 300, 1);
        Dsp.Shape(lips, t => Dsp.AttackDecay(t, 0.02, 0.15) * (0.5 + (0.5 * Math.Sin(2 * Math.PI * 28 * t))));
        Dsp.Mix(x, lips, cry - 0.05, 0.6);
        return Dsp.Reverb(x, room: 0.5, damp: 0.5, wet: 0.15, tail: 0.3);
    }

    private static float[] HoovesTrot(Rng rng, int variant)
    {
        // A horse trots past: hoof pairs a beat apart, coming close and going away, a harness jingle on top.
        double length = 2.2;
        var x = Dsp.Silence(length);
        double beat = rng.Range(0.28, 0.34);
        for (double t = 0.02; t < length - 0.15; t += beat)
        {
            double near = Math.Sin(Math.PI * t / length);
            Dsp.Mix(x, Hoof(rng), t + rng.Range(0, 0.01), 0.4 + (0.6 * near));
            Dsp.Mix(x, Hoof(rng), t + 0.075 + rng.Range(0, 0.01), (0.3 + (0.5 * near)) * 0.8);
        }

        Dsp.Grains(x, rng, 0.3, length - 0.3, t => 14 * Math.Sin(Math.PI * t / length), 3500, 6500, 4, 0.06);
        return Dsp.Reverb(x, room: 0.4, damp: 0.5, wet: 0.12, tail: 0.25);
    }

    private static float[] CartCreak(Rng rng, int variant)
    {
        // A cart: the axle creaks, the wheels rumble on the ruts, the load knocks once.
        double length = 1.3;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Creak(rng, rng.Range(0.7, 1.0)), rng.Range(0, 0.15), 0.8);
        float[] rumble = Dsp.Filter(Dsp.Brown(rng, length), FilterKind.LowPass, 140, 0.7);
        Dsp.Shape(rumble, t => Math.Sin(Math.PI * t / length));
        Dsp.Mix(x, rumble, 0, 0.5);
        Dsp.Mix(x, Drum(rng, 220, 150, 0.15, 0.03), rng.Range(0.3, 0.9), 0.3);
        return x;
    }

    private static float[] FireBlazeLoop(Rng rng, int variant)
    {
        // A house ablaze: a deep roar that heaves with the draught, a rushing of flame, dense crackle, beams splitting and a timber falling.
        double length = 12;
        float[] x = Bed(length, len =>
        {
            Func<double, double> draught = Dsp.SmoothRandom(rng, len, 0.6);
            float[] roar = Dsp.Filter(Dsp.Brown(rng, len), FilterKind.LowPass, 380, 0.7);
            Dsp.Shape(roar, t => 0.6 + (0.25 * draught(t)));
            float[] rush = Dsp.Sweep(Dsp.Pink(rng, len), FilterKind.BandPass, t => 650 + (250 * draught(t * 1.3)), 0.8);
            Dsp.Shape(rush, t => 0.3 + (0.15 * draught(t)));
            Dsp.Mix(roar, rush);
            float[] hiss = Dsp.Filter(Dsp.Pink(rng, len), FilterKind.HighPass, 2200, 0.7);
            Dsp.Mix(roar, hiss, 0, 0.12);

            // The crackle is rendered with the bed, so the cross-fade of the loop point covers it too.
            Dsp.Grains(roar, rng, 0, len - 0.1, _ => 70, 1500, 7000, 0.8, 0.5);
            Dsp.Grains(roar, rng, 0, len - 0.1, _ => 3, 500, 1400, 8, 1.4, 0.3);
            return roar;
        });
        var events = new float[x.Length];
        for (double t = rng.Range(1, 3); t < length; t += rng.Range(4, 6))
        {
            Dsp.MixWrapped(events, Drum(rng, 120, 60, 0.6, 0.15), t, 0.5);
            var splinters = Dsp.Silence(0.5);
            Dsp.Grains(splinters, rng, 0, 0.4, u => 120 * Math.Exp(-u / 0.1), 1200, 5000, 2, 0.6);
            Dsp.MixWrapped(events, splinters, t, 0.8);
        }

        Dsp.Mix(x, events);
        return x;
    }

    private static float[] HornKin(Rng rng, int variant)
    {
        // Our own horn: an octave over the foe's, bright and clean, two calls rising a third (G3 to B3), the second held.
        double length = 3.0;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, WarHorn(rng, 196, 0.75, 0.04, 1.3), 0, 0.8);
        Dsp.Mix(x, WarHorn(rng, 247, 1.5, 0.03, 1.35), 0.9, 0.9);
        return Dsp.Reverb(x, room: 0.75, damp: 0.4, wet: 0.22, tail: 0.5);
    }

    private static float[] HornMuster(Rng rng, int variant)
    {
        // The call to gather the host: three short blasts on one note and a long one a fourth higher (E3, E3, E3, A3).
        double length = 3.0;
        var x = Dsp.Silence(length);
        double[] starts = [0, 0.42, 0.84];
        foreach (double start in starts)
        {
            Dsp.Mix(x, WarHorn(rng, 165, 0.32, 0.05, 1.2), start, 0.75);
        }

        Dsp.Mix(x, WarHorn(rng, 220, 1.4, 0.04, 1.25), 1.3, 0.9);
        return Dsp.Reverb(x, room: 0.75, damp: 0.4, wet: 0.22, tail: 0.5);
    }
}
