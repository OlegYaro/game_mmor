namespace SfxGen;

/// <summary>Bells, the horn, the war drums and the drone, the era peal and the victory fanfare (the alarm and triumph set).</summary>
public static partial class Recipes
{
    // Partials of a church bell relative to its prime (hum, prime, tierce, quint, nominal and the upper partials), with
    // their loudness. Tuned by ear and spectrum after the usual bell tables; not a measured bell.
    private static readonly (double Ratio, double Amp)[] BellPartials =
    [
        (0.5, 0.55), (1.0, 0.5), (1.183, 0.42), (1.506, 0.22), (2.0, 0.75), (2.514, 0.3), (2.662, 0.22), (3.011, 0.18),
        (4.166, 0.1), (5.433, 0.06), (6.79, 0.04),
    ];

    /// <summary>
    /// A struck bell of prime <paramref name="prime"/> Hz: modal partials (each a slightly detuned doublet for the warble of a
    /// real casting) whose decay shortens with height, plus the clapper's contact noise.
    /// </summary>
    internal static float[] Bell(Rng rng, double prime, double seconds, double ring, double bright = 1)
    {
        var modes = new List<Dsp.Mode>();
        foreach ((double ratio, double amp) in BellPartials)
        {
            double f = prime * ratio * (1 + (rng.Signed() * 0.002));
            double tau = ring / Math.Pow(ratio, 0.85);
            double a = amp * (ratio > 2.1 ? bright : 1);
            modes.Add(new Dsp.Mode(f, a, tau));
            modes.Add(new Dsp.Mode(f * 1.0018, a * 0.35, tau * 0.9));
        }

        float[] x = Dsp.Modal(rng, seconds, modes);
        Dsp.Mix(x, Dsp.Burst(rng, 0.012, Math.Min(prime * 6, 9000), 1.2, 0.002), 0, 0.5);
        return x;
    }

    private static float[] BellAlarm(Rng rng, int variant)
    {
        // The alarm bell (набат): a small high bell struck fast, a little unevenly, for about four seconds.
        double length = 5.2;
        var x = Dsp.Silence(length);
        double t = 0;
        for (int i = 0; i < 12; i++)
        {
            double accent = i % 2 == 0 ? 1.0 : 0.8;
            Dsp.Mix(x, Bell(rng, 690 * (1 + (rng.Signed() * 0.003)), 1.6, 0.9, 1.1), t, accent * rng.Range(0.85, 1.0));
            t += 0.29 + (rng.Signed() * 0.025);
        }

        return Dsp.Reverb(x, room: 0.75, damp: 0.35, wet: 0.22, tail: 0.6);
    }

    private static float[] HornRaid(Rng rng, int variant)
    {
        // A war horn: a buzzing saw tone through two formants, a slow attack, a slight rise at the start and a late vibrato,
        // breath noise; two calls, the second longer.
        double length = 4.6;
        var x = Dsp.Silence(length);
        foreach ((double start, double dur, double pitch) in new[] { (0.0, 1.2, 1.0), (1.45, 2.3, 1.0) })
        {
            double baseHz = 98 * pitch;
            float[] tone = Dsp.Saw(dur, t =>
            {
                double glide = t < 0.18 ? 0.93 + (0.07 * t / 0.18) : 1.0;
                double vibrato = t > 0.6 ? 1 + (0.006 * Math.Sin(2 * Math.PI * 5.2 * t) * Math.Min(1, (t - 0.6) / 0.4)) : 1;
                return baseHz * glide * vibrato;
            });
            float[] low = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 480, 1.6);
            float[] high = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 1150, 2.5);
            var voice = new float[tone.Length];
            for (int i = 0; i < voice.Length; i++)
            {
                voice[i] = (low[i] * 1.0f) + (high[i] * 0.55f) + (tone[i] * 0.12f);
            }

            float[] breath = Dsp.Filter(Dsp.White(rng, dur), FilterKind.BandPass, 1500, 0.8);
            Dsp.Mix(voice, breath, 0, 0.05);
            Dsp.Filter(voice, FilterKind.LowPass, 3200, 0.7);
            Dsp.Shape(voice, t => Math.Min(1, t / 0.22) * Math.Min(1, (dur - t) / 0.35));
            Dsp.Mix(x, voice, start);
        }

        return Dsp.Reverb(x, room: 0.85, damp: 0.5, wet: 0.3, tail: 1.2);
    }

    // Step 3b, wave 3б.18 (VIS-26): the same war horn blown in the voice of a camp's character. The cunning blow high and thin through a muffled
    // bell, in short stabs and a last long note that sags; the cautious blow low and soft, with a slow swell, two long calls and no breath.
    private static float[] HornCunning(Rng rng, int variant) => HornVoice(rng, 3.9, [(0.0, 0.32, 1.0), (0.5, 0.32, 1.0), (1.0, 0.32, 1.12), (1.65, 2.0, 0.9)],
        baseHz: 137, lowHz: 700, highHz: 1650, highGain: 0.7, lowPass: 2300, attack: 0.05, breath: 0.09, reverb: 0.2);

    private static float[] HornCautious(Rng rng, int variant) => HornVoice(rng, 5.4, [(0.0, 2.1, 1.0), (2.5, 2.4, 0.89)],
        baseHz: 73, lowHz: 330, highHz: 820, highGain: 0.35, lowPass: 1500, attack: 0.55, breath: 0.01, reverb: 0.4);

    private static float[] HornVoice(Rng rng, double length, (double Start, double Dur, double Pitch)[] calls, double baseHz, double lowHz, double highHz, double highGain,
        double lowPass, double attack, double breath, double reverb)
    {
        var x = Dsp.Silence(length);
        foreach ((double start, double dur, double pitch) in calls)
        {
            double hz = baseHz * pitch;
            float[] tone = Dsp.Saw(dur, t =>
            {
                double glide = t < 0.12 ? 0.95 + (0.05 * t / 0.12) : 1.0;
                double vibrato = t > 0.5 ? 1 + (0.005 * Math.Sin(2 * Math.PI * 5.0 * t) * Math.Min(1, (t - 0.5) / 0.4)) : 1;
                return hz * glide * vibrato;
            });
            float[] low = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, lowHz, 1.6);
            float[] high = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, highHz, 2.5);
            var voice = new float[tone.Length];
            for (int i = 0; i < voice.Length; i++)
            {
                voice[i] = (low[i] * 1.0f) + (high[i] * (float)highGain) + (tone[i] * 0.1f);
            }

            float[] air = Dsp.Filter(Dsp.White(rng, dur), FilterKind.BandPass, 1500, 0.8);
            Dsp.Mix(voice, air, 0, breath);
            Dsp.Filter(voice, FilterKind.LowPass, lowPass, 0.7);
            Dsp.Shape(voice, t => Math.Min(1, t / attack) * Math.Min(1, (dur - t) / 0.3));
            Dsp.Mix(x, voice, start);
        }

        return Dsp.Reverb(x, room: 0.8, damp: 0.5, wet: reverb, tail: 1.0);
    }

    /// <summary>A big low drum hit: a falling sine, a low-passed noise thump and the skin's slap.</summary>
    internal static float[] Drum(Rng rng, double fromHz, double toHz, double seconds, double tau)
    {
        float[] body = Dsp.Sine(seconds, t => toHz + ((fromHz - toHz) * Math.Exp(-t / 0.05)));
        Dsp.Shape(body, t => Dsp.AttackDecay(t, 0.002, tau));
        float[] thump = Dsp.Filter(Dsp.White(rng, seconds), FilterKind.LowPass, 260, 0.8, passes: 2);
        Dsp.Shape(thump, t => Math.Exp(-t / 0.06));
        Dsp.Mix(body, thump, 0, 1.4);
        Dsp.Mix(body, Dsp.Burst(rng, 0.03, 1800, 0.9, 0.006), 0, 0.25);
        return body;
    }

    private static float[] DrumsWarLoop(Rng rng, int variant)
    {
        // War drums at 96 beats a minute, 4 bars of 4 (10 s): the big drum on 1 and 3 with a pickup, a frame drum answering.
        // Events wrap round the loop point, so the ring of the last hit sounds at the start.
        const double beat = 60.0 / 96;
        double length = beat * 16;
        var x = Dsp.Silence(length);
        for (int bar = 0; bar < 4; bar++)
        {
            double b = bar * 4 * beat;
            Dsp.MixWrapped(x, Drum(rng, 95, 48, 1.2, 0.45), b, 1.0);
            Dsp.MixWrapped(x, Drum(rng, 92, 47, 1.2, 0.4), b + (2 * beat), 0.85);
            Dsp.MixWrapped(x, Drum(rng, 90, 46, 1.0, 0.35), b + (3.5 * beat), 0.55);
            if (bar == 3)
            {
                Dsp.MixWrapped(x, Drum(rng, 90, 46, 1.0, 0.35), b + (3.75 * beat), 0.6);
            }

            foreach (double off in new[] { 1.0, 1.5, 3.0 })
            {
                Dsp.MixWrapped(x, Drum(rng, 210, 150, 0.5, 0.12), b + (off * beat), 0.35);
            }
        }

        return ReverbLoop(x, wet: 0.28);
    }

    private static float[] DroneThreatLoop(Rng rng, int variant)
    {
        // A dark drone on A1 and E2 (55 and 82.4 Hz) with a slow filter swell. Every frequency and the swell are a whole number
        // of cycles in the loop, so the cross-fade of the bed joins two copies in the same phase.
        double length = 20;
        double Snap(double f) => Math.Round(f * length) / length;
        double lfo = 1 / length;
        return Bed(length, len =>
        {
            var x = Dsp.Silence(len);
            foreach ((double f, double gain) in new[] { (55.0, 1.0), (55.0 * 1.003, 0.6), (82.41, 0.7), (82.41 * 0.997, 0.4), (110.0, 0.25) })
            {
                double hz = Snap(f);
                Dsp.Mix(x, Dsp.Saw(len, _ => hz, 30), 0, gain * 0.5);
            }

            Dsp.Sweep(x, FilterKind.LowPass, t => 260 + (220 * (1 - Math.Cos(2 * Math.PI * lfo * t))), 1.4);
            float[] rumble = Dsp.Filter(Dsp.Brown(rng, len), FilterKind.LowPass, 120, 0.7);
            Dsp.Mix(x, rumble, 0, 0.5);
            return Dsp.Shape(x, t => 0.85 + (0.15 * Math.Sin(2 * Math.PI * 2 * lfo * t)));
        });
    }

    private static float[] FanfareEra(Rng rng, int variant)
    {
        // A new era: a peal of three bells (G4, E4, C4) twice, then the great bell on C3 under it all, a long hall.
        double length = 7.5;
        var x = Dsp.Silence(length);
        double[] peal = [392.0, 329.6, 261.6];
        double t = 0;
        for (int round = 0; round < 2; round++)
        {
            foreach (double f in peal)
            {
                Dsp.Mix(x, Bell(rng, f, 3.5, 2.2, 0.9), t, 0.55);
                t += 0.42;
            }

            t += 0.25;
        }

        Dsp.Mix(x, Bell(rng, 130.8, 5.5, 4.0, 0.8), 0.9, 1.0);
        Dsp.Mix(x, Bell(rng, 130.8, 4.5, 4.0, 0.8), 3.4, 0.8);
        return Dsp.Reverb(x, room: 0.9, damp: 0.45, wet: 0.35, tail: 1.5);
    }

    /// <summary>A brass-like note: a saw through a rising brightness filter (the lip opening), a little vibrato.</summary>
    private static float[] Brass(Rng rng, double hz, double seconds)
    {
        float[] tone = Dsp.Saw(seconds, t => hz * (1 + (0.004 * Math.Sin((2 * Math.PI * 5.5 * t) + rng.Next()))));
        Dsp.Sweep(tone, FilterKind.LowPass, t => 500 + (2600 * Math.Min(1, t / 0.12)), 1.1);
        Dsp.Shape(tone, t => Math.Min(1, t / 0.05) * Math.Min(1, (seconds - t) / 0.25));
        return tone;
    }

    private static float[] StingerVictory(Rng rng, int variant)
    {
        // Victory: a brass call C4-G4-C5 in triplets, then a held C major chord, a drum on the chord and bells over it.
        double length = 4.8;
        var x = Dsp.Silence(length);
        double[] call = [261.6, 392.0, 523.3];
        for (int i = 0; i < call.Length; i++)
        {
            Dsp.Mix(x, Brass(rng, call[i], 0.32), i * 0.17, 0.5);
        }

        double chordAt = 0.62;
        foreach (double f in new[] { 261.6, 329.6, 392.0, 523.3 })
        {
            Dsp.Mix(x, Brass(rng, f * (1 + (rng.Signed() * 0.002)), 2.4), chordAt, 0.3);
        }

        Dsp.Mix(x, Drum(rng, 110, 55, 1.5, 0.5), chordAt, 0.9);
        Dsp.Mix(x, Drum(rng, 110, 55, 1.5, 0.5), 0, 0.45);
        Dsp.Mix(x, Bell(rng, 1046.5, 2.5, 1.4), chordAt + 0.05, 0.25);
        Dsp.Mix(x, Bell(rng, 784.0, 2.5, 1.4), chordAt + 0.45, 0.2);
        return Dsp.Reverb(x, room: 0.85, damp: 0.45, wet: 0.3, tail: 1.0);
    }

    /// <summary>Reverb for a loop: the tail past the end is folded onto the start, so the loop point stays seamless.</summary>
    internal static float[] ReverbLoop(float[] x, double wet, double room = 0.8)
    {
        float[] y = Dsp.Reverb(x, room: room, damp: 0.45, wet: wet, tail: 3);
        var loop = new float[x.Length];
        for (int i = 0; i < y.Length; i++)
        {
            loop[i % x.Length] += y[i];
        }

        return loop;
    }
}
