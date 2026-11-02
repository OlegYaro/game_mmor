namespace SfxGen;

/// <summary>
/// One generated sound: its id (the file name stem under <c>src/Game/audio/</c>), how many variants, whether it loops, and the
/// recipe that renders one variant. Variant files are <c>{id}_{n}.ogg</c> (from 1); a single sound is <c>{id}.ogg</c>.
/// </summary>
/// <param name="Id">Sound id, as in <c>data/audio/sounds.json</c>.</param>
/// <param name="Variants">Number of variants (each with its own seed).</param>
/// <param name="Loop">True for a seamless loop (ambience, music layers): no fades, the recipe makes the ends meet.</param>
/// <param name="MinSeconds">Shortest acceptable length (the check fails below it).</param>
/// <param name="MaxSeconds">Longest acceptable length.</param>
/// <param name="Make">Renders variant <c>n</c> (from 0) with a generator seeded from <c>{id}#{n}</c>.</param>
/// <param name="PeakDb">Peak level after normalization, dBFS.</param>
public sealed record Recipe(string Id, int Variants, bool Loop, double MinSeconds, double MaxSeconds, Func<Rng, int, float[]> Make, double PeakDb = -1)
{
    /// <summary>File names of the variants, in order.</summary>
    public IEnumerable<string> FileNames => Variants == 1 ? [Id + ".ogg"] : Enumerable.Range(1, Variants).Select(n => $"{Id}_{n}.ogg");

    /// <summary>Renders, cleans and normalizes variant <paramref name="n"/>.</summary>
    public float[] Render(int n)
    {
        float[] x = Make(new Rng($"{Id}#{n}"), n);
        if (Loop)
        {
            // A filter would start from rest and break the seam; a loop only loses its mean.
            double mean = x.Average(s => (double)s);
            for (int i = 0; i < x.Length; i++)
            {
                x[i] = (float)(x[i] - mean);
            }
        }
        else
        {
            Dsp.RemoveDc(x);
            Dsp.Fades(x);
        }

        return Dsp.Normalize(x, PeakDb);
    }
}
