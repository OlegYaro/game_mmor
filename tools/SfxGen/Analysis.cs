using System.Globalization;

namespace SfxGen;

/// <summary>Measurements of one decoded sound, the stand-in for listening (ADR 0017).</summary>
/// <param name="Seconds">Length.</param>
/// <param name="PeakDb">Peak level, dBFS.</param>
/// <param name="RmsDb">Level of the loudest 400 ms window (one-shots) or of the whole loop, dBFS.</param>
/// <param name="Clipped">Samples at or above full scale.</param>
/// <param name="LeadMs">Silence before the first sample above -50 dBFS, ms.</param>
/// <param name="Dc">Mean sample value.</param>
/// <param name="CentroidHz">Mean spectral centroid of the frames with energy (brightness).</param>
/// <param name="Seam">Loops: the jump at the loop point relative to the largest step between neighbours within 64 samples of it.</param>
/// <param name="EdgeDb">Loops: level difference between the first and the last half second, dB.</param>
public sealed record SoundStats(double Seconds, double PeakDb, double RmsDb, int Clipped, double LeadMs, double Dc, double CentroidHz, double Seam, double EdgeDb)
{
    private const double PeakLimitDb = -0.3;
    private const double QuietLimitDb = -45;
    private const double LeadLimitMs = 40;
    private const double DcLimit = 0.01;
    private const double SeamLimit = 1.5;
    private const int Near = 64;
    private const double EdgeLimitDb = 6;

    /// <summary>Measures <paramref name="x"/> at <paramref name="rate"/> samples per second.</summary>
    public static SoundStats Measure(float[] x, int rate, bool loop)
    {
        double peak = 0;
        int clipped = 0;
        double sum = 0;
        int lead = -1;
        double threshold = Dsp.Db(-50);
        for (int i = 0; i < x.Length; i++)
        {
            double a = Math.Abs(x[i]);
            peak = Math.Max(peak, a);
            clipped += a >= 0.999 ? 1 : 0;
            sum += x[i];
            if (lead < 0 && a > threshold)
            {
                lead = i;
            }
        }

        double rms = loop ? Rms(x, 0, x.Length) : LoudestWindow(x, rate * 2 / 5);
        double seam = 0, edge = 0;
        if (loop && x.Length > rate)
        {
            // The steps between neighbours just before and after the loop point: a seamless loop jumps no more than they do.
            double step = 0;
            for (int i = 1; i < Near; i++)
            {
                step = Math.Max(step, Math.Max(Math.Abs(x[i] - x[i - 1]), Math.Abs(x[^i] - x[^(i + 1)])));
            }

            seam = Math.Abs(x[0] - x[^1]) / Math.Max(step, 1e-9);
            edge = Math.Abs(ToDb(Rms(x, 0, rate / 2)) - ToDb(Rms(x, x.Length - (rate / 2), x.Length)));
        }

        return new SoundStats((double)x.Length / rate, ToDb(peak), ToDb(rms), clipped, lead < 0 ? x.Length * 1000.0 / rate : lead * 1000.0 / rate,
            sum / Math.Max(1, x.Length), Centroid(x, rate), seam, edge);
    }

    /// <summary>The problems of these stats against a recipe's limits (empty when the sound passes).</summary>
    public IEnumerable<string> Problems(Recipe recipe)
    {
        if (Seconds < recipe.MinSeconds - 0.02 || Seconds > recipe.MaxSeconds + 0.05)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"length {Seconds:0.00}s outside {recipe.MinSeconds}–{recipe.MaxSeconds}s");
        }

        if (Clipped > 0 || PeakDb > PeakLimitDb)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"clipping: peak {PeakDb:0.0} dBFS, {Clipped} samples at full scale");
        }

        if (RmsDb < QuietLimitDb)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"too quiet or silent: {RmsDb:0.0} dBFS");
        }

        if (!recipe.Loop && LeadMs > LeadLimitMs)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"starts late: {LeadMs:0} ms of silence");
        }

        if (Math.Abs(Dc) > DcLimit)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"DC offset {Dc:0.000}");
        }

        if (recipe.Loop && (Seam > SeamLimit || EdgeDb > EdgeLimitDb))
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"loop seam: jump {Seam:0.0}× the nearby steps, edges differ {EdgeDb:0.0} dB");
        }
    }

    /// <summary>One line of the report.</summary>
    public string Line(string file) =>
        FormattableString.Invariant($"{file,-26} {Seconds,6:0.00}s peak {PeakDb,5:0.0} rms {RmsDb,6:0.0} lead {LeadMs,4:0}ms centroid {CentroidHz,6:0}Hz")
        + (Seam > 0 ? FormattableString.Invariant($" seam {Seam:0.0} edges {EdgeDb:0.0}dB") : string.Empty);

    /// <summary>Decibels of an amplitude (-120 for silence).</summary>
    public static double ToDb(double amplitude) => amplitude <= 1e-6 ? -120 : 20 * Math.Log10(amplitude);

    private static double Rms(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++)
        {
            sum += x[i] * x[i];
        }

        return Math.Sqrt(sum / Math.Max(1, to - from));
    }

    private static double LoudestWindow(float[] x, int window)
    {
        if (x.Length <= window)
        {
            return Rms(x, 0, x.Length);
        }

        double best = 0;
        for (int start = 0; start + window <= x.Length; start += window / 4)
        {
            best = Math.Max(best, Rms(x, start, start + window));
        }

        return best;
    }

    private static double Centroid(float[] x, int rate)
    {
        const int size = 2048;
        double weighted = 0, total = 0;
        var re = new double[size];
        var im = new double[size];
        for (int start = 0; start + size <= x.Length; start += size)
        {
            Fft.Frame(x, start, re, im);
            for (int k = 1; k < size / 2; k++)
            {
                double mag = Math.Sqrt((re[k] * re[k]) + (im[k] * im[k]));
                weighted += mag * k * rate / size;
                total += mag;
            }
        }

        return total > 0 ? weighted / total : 0;
    }
}

/// <summary>A radix-2 FFT of Hann-windowed frames (the centroid and the spectrograms).</summary>
public static class Fft
{
    /// <summary>Transforms <paramref name="re"/>.Length samples of <paramref name="x"/> from <paramref name="start"/> (zeros outside it).</summary>
    public static void Frame(float[] x, int start, double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 0; i < n; i++)
        {
            double w = 0.5 - (0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
            int at = start + i;
            re[i] = at >= 0 && at < x.Length ? x[at] * w : 0;
            im[i] = 0;
        }

        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double angle = -2 * Math.PI / len;
            double wr = Math.Cos(angle), wi = Math.Sin(angle);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = i + k + (len / 2);
                    double tr = (re[b] * cr) - (im[b] * ci);
                    double ti = (re[b] * ci) + (im[b] * cr);
                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                    double next = (cr * wr) - (ci * wi);
                    ci = (cr * wi) + (ci * wr);
                    cr = next;
                }
            }
        }
    }
}
