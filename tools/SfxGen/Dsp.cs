namespace SfxGen;

/// <summary>
/// Small deterministic random source (xorshift64*): the same seed gives the same sounds on every run, so a regenerated file
/// only changes when its recipe changes (ADR 0017). Not for security, not shared with the game.
/// </summary>
public sealed class Rng
{
    private ulong _state;

    /// <summary>A generator seeded from a text (FNV-1a of the UTF-16 code units), e.g. <c>chop_wood#2</c>.</summary>
    public Rng(string seed)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in seed)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        _state = hash == 0 ? 0x9E3779B97F4A7C15UL : hash;
    }

    /// <summary>Next raw 64-bit value.</summary>
    public ulong NextU64()
    {
        _state ^= _state >> 12;
        _state ^= _state << 25;
        _state ^= _state >> 27;
        return _state * 2685821657736338717UL;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double Next() => (NextU64() >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>Uniform in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public double Range(double min, double max) => min + ((max - min) * Next());

    /// <summary>Uniform in [-1, 1).</summary>
    public double Signed() => (Next() * 2) - 1;

    /// <summary>Exponentially distributed wait with the given mean (a Poisson process step).</summary>
    public double Exponential(double mean) => -mean * Math.Log(1 - Next());
}

/// <summary>Biquad filter kinds (RBJ audio EQ cookbook).</summary>
public enum FilterKind
{
    LowPass,
    HighPass,
    BandPass,
}

/// <summary>A biquad filter with state; the coefficients may be changed while it runs (sweeps).</summary>
public sealed class Biquad
{
    private double _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

    public Biquad(FilterKind kind, double frequency, double q) => Set(kind, frequency, q);

    /// <summary>Recomputes the coefficients; the state is kept so a sweep has no clicks.</summary>
    public void Set(FilterKind kind, double frequency, double q)
    {
        double f = Math.Clamp(frequency, 10, (Dsp.Rate / 2.0) - 100);
        double w = 2 * Math.PI * f / Dsp.Rate;
        double cos = Math.Cos(w);
        double alpha = Math.Sin(w) / (2 * Math.Max(q, 0.05));
        double b0, b1, b2;
        switch (kind)
        {
            case FilterKind.LowPass:
                b0 = (1 - cos) / 2;
                b1 = 1 - cos;
                b2 = (1 - cos) / 2;
                break;
            case FilterKind.HighPass:
                b0 = (1 + cos) / 2;
                b1 = -(1 + cos);
                b2 = (1 + cos) / 2;
                break;
            default:
                b0 = alpha;
                b1 = 0;
                b2 = -alpha;
                break;
        }

        double a0 = 1 + alpha;
        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = -2 * cos / a0;
        _a2 = (1 - alpha) / a0;
    }

    /// <summary>Filters one sample.</summary>
    public double Step(double x)
    {
        double y = (_b0 * x) + (_b1 * _x1) + (_b2 * _x2) - (_a1 * _y1) - (_a2 * _y2);
        _x2 = _x1;
        _x1 = x;
        _y2 = _y1;
        _y1 = y;
        return y;
    }
}

/// <summary>
/// The building blocks of the recipes (after A. Farnell, "Designing Sound"): noise colours, filters and sweeps, modal
/// (decaying sine) resonators, grains, plucked strings, a small reverb and the finishing steps (normalize, fades, seamless
/// loops). Mono, <see cref="Rate"/> samples per second, samples in floats around ±1.
/// </summary>
public static class Dsp
{
    /// <summary>Sample rate of every generated sound.</summary>
    public const int Rate = 44100;

    /// <summary>Samples in <paramref name="seconds"/>.</summary>
    public static int N(double seconds) => (int)Math.Round(seconds * Rate);

    /// <summary>A silent buffer of <paramref name="seconds"/>.</summary>
    public static float[] Silence(double seconds) => new float[N(seconds)];

    /// <summary>White noise.</summary>
    public static float[] White(Rng rng, double seconds)
    {
        var x = new float[N(seconds)];
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = (float)rng.Signed();
        }

        return x;
    }

    /// <summary>Pink noise (Paul Kellet's filter), about ±1.</summary>
    public static float[] Pink(Rng rng, double seconds)
    {
        var x = new float[N(seconds)];
        double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double w = rng.Signed();
            b0 = (0.99886 * b0) + (w * 0.0555179);
            b1 = (0.99332 * b1) + (w * 0.0750759);
            b2 = (0.96900 * b2) + (w * 0.1538520);
            b3 = (0.86650 * b3) + (w * 0.3104856);
            b4 = (0.55000 * b4) + (w * 0.5329522);
            b5 = (-0.7616 * b5) - (w * 0.0168980);
            x[i] = (float)((b0 + b1 + b2 + b3 + b4 + b5 + b6 + (w * 0.5362)) * 0.11);
            b6 = w * 0.115926;
        }

        return x;
    }

    /// <summary>Brown (red) noise: leaky integrated white noise, about ±1.</summary>
    public static float[] Brown(Rng rng, double seconds)
    {
        var x = new float[N(seconds)];
        double y = 0;
        for (int i = 0; i < x.Length; i++)
        {
            y = (0.996 * y) + (0.06 * rng.Signed());
            x[i] = (float)(y * 2.2);
        }

        return x;
    }

    /// <summary>Filters <paramref name="x"/> in place with a fixed biquad (applied <paramref name="passes"/> times for a steeper slope).</summary>
    public static float[] Filter(float[] x, FilterKind kind, double frequency, double q = 0.707, int passes = 1)
    {
        for (int p = 0; p < passes; p++)
        {
            var f = new Biquad(kind, frequency, q);
            for (int i = 0; i < x.Length; i++)
            {
                x[i] = (float)f.Step(x[i]);
            }
        }

        return x;
    }

    /// <summary>Filters in place with a centre frequency that follows <paramref name="frequency"/>(seconds), updated every 32 samples.</summary>
    public static float[] Sweep(float[] x, FilterKind kind, Func<double, double> frequency, double q)
    {
        var f = new Biquad(kind, frequency(0), q);
        for (int i = 0; i < x.Length; i++)
        {
            if ((i & 31) == 0)
            {
                f.Set(kind, frequency((double)i / Rate), q);
            }

            x[i] = (float)f.Step(x[i]);
        }

        return x;
    }

    /// <summary>Multiplies in place by <paramref name="gain"/>(seconds).</summary>
    public static float[] Shape(float[] x, Func<double, double> gain)
    {
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = (float)(x[i] * gain((double)i / Rate));
        }

        return x;
    }

    /// <summary>Attack (linear) and exponential decay envelope: 0 → 1 over <paramref name="attack"/>, then e^(-t/tau).</summary>
    public static double AttackDecay(double t, double attack, double tau) =>
        t < attack ? t / attack : Math.Exp(-(t - attack) / tau);

    /// <summary>
    /// A smooth random curve between -1 and 1 that changes about <paramref name="rate"/> times a second (cosine-interpolated
    /// random points): wind gusts, wandering filter centres. Periodic over <paramref name="seconds"/> when <paramref name="loop"/>.
    /// </summary>
    public static Func<double, double> SmoothRandom(Rng rng, double seconds, double rate, bool loop = false)
    {
        int points = Math.Max(2, (int)Math.Ceiling(seconds * rate) + 2);
        var values = new double[points];
        for (int i = 0; i < points; i++)
        {
            values[i] = rng.Signed();
        }

        if (loop)
        {
            points = Math.Max(2, (int)Math.Round(seconds * rate));
        }

        double step = loop ? seconds / points : 1 / rate;
        return t =>
        {
            double pos = t / step;
            int i = (int)Math.Floor(pos);
            double frac = pos - i;
            int a = loop ? ((i % points) + points) % points : Math.Clamp(i, 0, values.Length - 1);
            int b = loop ? (a + 1) % points : Math.Clamp(i + 1, 0, values.Length - 1);
            double w = (1 - Math.Cos(frac * Math.PI)) / 2;
            return (values[a] * (1 - w)) + (values[b] * w);
        };
    }

    /// <summary>One resonant mode of a struck body: frequency, relative amplitude and decay time constant (seconds).</summary>
    public readonly record struct Mode(double Frequency, double Amplitude, double Tau);

    /// <summary>Modal synthesis: a sum of exponentially decaying sines with random start phases (bells, bars, wood).</summary>
    public static float[] Modal(Rng rng, double seconds, IEnumerable<Mode> modes)
    {
        var x = new float[N(seconds)];
        foreach (Mode mode in modes)
        {
            if (mode.Frequency >= (Rate / 2.0) - 200)
            {
                continue;
            }

            double phase = rng.Next() * 2 * Math.PI;
            double w = 2 * Math.PI * mode.Frequency / Rate;
            double decay = Math.Exp(-1.0 / (mode.Tau * Rate));
            double amp = mode.Amplitude;
            // A tiny attack ramp (0.5 ms) keeps the onset free of a step click.
            int ramp = N(0.0005);
            for (int i = 0; i < x.Length && amp > 1e-5; i++)
            {
                double a = i < ramp ? amp * i / ramp : amp;
                x[i] += (float)(a * Math.Sin(phase + (w * i)));
                amp *= decay;
            }
        }

        return x;
    }

    /// <summary>A short noise burst through a band-pass: the contact of a strike (2–10 ms).</summary>
    public static float[] Burst(Rng rng, double seconds, double frequency, double q, double tau)
    {
        float[] x = White(rng, seconds);
        Shape(x, t => Math.Exp(-t / tau));
        return Filter(x, FilterKind.BandPass, frequency, q);
    }

    /// <summary>
    /// Scatters grains (tiny decaying sine pings with random pitch inside [<paramref name="lowHz"/>, <paramref name="highHz"/>])
    /// as a Poisson process of <paramref name="rate"/>(t) per second between <paramref name="start"/> and <paramref name="end"/>:
    /// crackle, gravel, splinters, crumbling earth.
    /// </summary>
    public static void Grains(float[] dest, Rng rng, double start, double end, Func<double, double> rate, double lowHz, double highHz,
        double tauMs, double gain, double gainSpread = 0.7)
    {
        double t = start;
        while (true)
        {
            double r = Math.Max(rate(t), 0.01);
            t += rng.Exponential(1 / r);
            if (t >= end)
            {
                break;
            }

            double f = lowHz * Math.Pow(highHz / lowHz, rng.Next());
            double amp = gain * (1 - (gainSpread * rng.Next())) * (rng.Next() < 0.5 ? -1 : 1);
            double tau = tauMs / 1000 * rng.Range(0.6, 1.4);
            int at = N(t);
            int len = Math.Min(N(tau * 6), dest.Length - at);
            double w = 2 * Math.PI * f / Rate;
            for (int i = 0; i < len; i++)
            {
                dest[at + i] += (float)(amp * Math.Exp(-(double)i / (tau * Rate)) * Math.Sin(w * i));
            }
        }
    }

    /// <summary>A plucked string (Karplus-Strong) of <paramref name="frequency"/> Hz; <paramref name="damping"/> near 1 rings longer.</summary>
    public static float[] Pluck(Rng rng, double frequency, double seconds, double damping = 0.996, double brightness = 0.5)
    {
        var x = new float[N(seconds)];
        int period = Math.Max(2, (int)Math.Round(Rate / frequency));
        var line = new double[period];
        for (int i = 0; i < period; i++)
        {
            line[i] = rng.Signed();
        }

        int index = 0;
        double previous = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double current = line[index];
            int next = (index + 1) % period;
            double averaged = damping * (((1 - brightness) * ((current + line[next]) / 2)) + (brightness * current));
            line[index] = averaged;
            x[i] = (float)((current + previous) / 2);
            previous = current;
            index = next;
        }

        return x;
    }

    /// <summary>A band-limited sawtooth (additive, harmonics below 9 kHz) following <paramref name="frequency"/>(t).</summary>
    public static float[] Saw(double seconds, Func<double, double> frequency, int maxHarmonics = 40)
    {
        var x = new float[N(seconds)];
        double phase = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double f = frequency((double)i / Rate);
            phase += f / Rate;
            phase -= Math.Floor(phase);
            int harmonics = Math.Min(maxHarmonics, (int)(9000 / Math.Max(f, 1)));
            double s = 0;
            for (int k = 1; k <= harmonics; k++)
            {
                s += Math.Sin(2 * Math.PI * k * phase) / k;
            }

            x[i] = (float)(s * 0.55);
        }

        return x;
    }

    /// <summary>A sine following <paramref name="frequency"/>(t).</summary>
    public static float[] Sine(double seconds, Func<double, double> frequency, double phase = 0)
    {
        var x = new float[N(seconds)];
        for (int i = 0; i < x.Length; i++)
        {
            phase += 2 * Math.PI * frequency((double)i / Rate) / Rate;
            x[i] = (float)Math.Sin(phase);
        }

        return x;
    }

    /// <summary>Adds <paramref name="source"/> × <paramref name="gain"/> into <paramref name="dest"/> starting at <paramref name="at"/> seconds (clipped to the end).</summary>
    public static void Mix(float[] dest, float[] source, double at = 0, double gain = 1)
    {
        int offset = N(at);
        int count = Math.Min(source.Length, dest.Length - offset);
        for (int i = 0; i < count; i++)
        {
            dest[offset + i] += (float)(source[i] * gain);
        }
    }

    /// <summary>
    /// Adds <paramref name="source"/> into a loop of <paramref name="dest"/>.Length samples starting at <paramref name="at"/>
    /// seconds, wrapping round the end, so an event near the loop point rings on at its start (seamless rhythmic loops).
    /// </summary>
    public static void MixWrapped(float[] dest, float[] source, double at, double gain = 1)
    {
        int offset = N(at);
        for (int i = 0; i < source.Length; i++)
        {
            dest[(offset + i) % dest.Length] += (float)(source[i] * gain);
        }
    }

    /// <summary>Peak absolute sample.</summary>
    public static double Peak(float[] x)
    {
        double peak = 0;
        foreach (float s in x)
        {
            peak = Math.Max(peak, Math.Abs(s));
        }

        return peak;
    }

    /// <summary>Scales to a peak of <paramref name="peakDb"/> dBFS (silence stays silence).</summary>
    public static float[] Normalize(float[] x, double peakDb = -1)
    {
        double peak = Peak(x);
        if (peak < 1e-9)
        {
            return x;
        }

        double gain = Math.Pow(10, peakDb / 20) / peak;
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = (float)(x[i] * gain);
        }

        return x;
    }

    /// <summary>Removes the DC offset (a one-pole high-pass at 20 Hz).</summary>
    public static float[] RemoveDc(float[] x) => Filter(x, FilterKind.HighPass, 20, 0.707);

    /// <summary>Short linear fades at both ends so a one-shot starts and stops without a click.</summary>
    public static float[] Fades(float[] x, double fadeIn = 0.001, double fadeOut = 0.02)
    {
        int a = Math.Min(N(fadeIn), x.Length);
        int b = Math.Min(N(fadeOut), x.Length);
        for (int i = 0; i < a; i++)
        {
            x[i] *= (float)i / a;
        }

        for (int i = 0; i < b; i++)
        {
            x[x.Length - 1 - i] *= (float)i / b;
        }

        return x;
    }

    /// <summary>
    /// Makes a seamless loop: the last <paramref name="seconds"/> of <paramref name="x"/> are cross-faded (equal power) into
    /// its start and cut off, so the loop point joins two neighbouring samples of the original.
    /// </summary>
    public static float[] LoopCrossfade(float[] x, double seconds)
    {
        int fade = N(seconds);
        int length = x.Length - fade;
        var y = new float[length];
        Array.Copy(x, y, length);
        for (int i = 0; i < fade; i++)
        {
            double t = (double)i / fade;
            y[i] = (float)((x[i] * Math.Sin(t * Math.PI / 2)) + (x[length + i] * Math.Cos(t * Math.PI / 2)));
        }

        return y;
    }

    /// <summary>
    /// A small mono Freeverb (4 damped combs and 2 all-passes) mixed in at <paramref name="wet"/>; the buffer grows by
    /// <paramref name="tail"/> seconds for the ring-out (0 keeps the length, e.g. for loops already cut to size).
    /// </summary>
    public static float[] Reverb(float[] x, double room = 0.7, double damp = 0.4, double wet = 0.2, double tail = 0.8)
    {
        int[] combs = [1116, 1188, 1277, 1356];
        int[] allpasses = [556, 441];
        var y = new float[x.Length + N(tail)];
        var combBuffers = combs.Select(c => new double[c * Rate / 44100]).ToArray();
        var combIndex = new int[combs.Length];
        var combStore = new double[combs.Length];
        var allBuffers = allpasses.Select(c => new double[c * Rate / 44100]).ToArray();
        var allIndex = new int[allpasses.Length];
        double feedback = 0.7 + (0.28 * room);
        for (int i = 0; i < y.Length; i++)
        {
            double input = i < x.Length ? x[i] * 0.3 : 0;
            double sum = 0;
            for (int c = 0; c < combs.Length; c++)
            {
                double[] buffer = combBuffers[c];
                double output = buffer[combIndex[c]];
                combStore[c] = (output * (1 - damp)) + (combStore[c] * damp);
                buffer[combIndex[c]] = input + (combStore[c] * feedback);
                combIndex[c] = (combIndex[c] + 1) % buffer.Length;
                sum += output;
            }

            for (int a = 0; a < allpasses.Length; a++)
            {
                double[] buffer = allBuffers[a];
                double delayed = buffer[allIndex[a]];
                double output = -sum + delayed;
                buffer[allIndex[a]] = sum + (delayed * 0.5);
                allIndex[a] = (allIndex[a] + 1) % buffer.Length;
                sum = output;
            }

            double dry = i < x.Length ? x[i] : 0;
            y[i] = (float)((dry * (1 - (wet * 0.5))) + (sum * wet));
        }

        return y;
    }

    /// <summary>Sound pressure ratio of <paramref name="db"/> decibels.</summary>
    public static double Db(double db) => Math.Pow(10, db / 20);
}
