namespace SfxGen;

/// <summary>
/// The siege engines of wave 4a (ADR 0035): the ballista's twang and the bolt tearing into timber, the catapult's stone landing on a
/// wall, a wall giving way. Same synthesis as the rest of the siege sounds (ADR 0017): wood and stone as modal resonators over a low
/// body, the string as a decaying pluck, rubble as grains.
/// </summary>
public static partial class Recipes
{
    private static float[] BoltShot(Rng rng, int variant)
    {
        // A ballista loosing a bolt: the heavy string's low twang, the arms' knock against their stops, a hiss as the bolt flies and a
        // dull thunk where it bites. Each variant a little different in pitch.
        double length = 1.1;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Dsp.Modal(rng, 0.7, [new(rng.Range(120, 150) + (variant * 12), 1.0, 0.22), new(rng.Range(310, 380), 0.45, 0.1), new(rng.Range(640, 760), 0.2, 0.05)]), 0, 0.8);
        Dsp.Mix(x, Dsp.Burst(rng, 0.08, rng.Range(900, 1300), 1.4, 0.015), 0.005, 0.5);
        float[] flight = Dsp.Sweep(Dsp.White(rng, 0.3), FilterKind.BandPass, t => 3800 - (2200 * t / 0.3), 3);
        Dsp.Shape(flight, t => Math.Min(1, t / 0.04) * Math.Max(0, 1 - (t / 0.3)));
        Dsp.Mix(x, flight, 0.04, 0.28);
        Dsp.Mix(x, Drum(rng, 150, 80, 0.3, 0.07), 0.34, 0.55);
        Dsp.Mix(x, Dsp.Modal(rng, 0.3, [new(rng.Range(280, 360), 0.8, 0.05), new(rng.Range(900, 1200), 0.35, 0.03)]), 0.34, 0.5);
        return Dsp.Reverb(x, room: 0.45, damp: 0.55, wet: 0.14, tail: 0.3);
    }

    private static float[] CatapultHit(Rng rng, int variant)
    {
        // A catapult stone landing: the arm's creak and thump far away, then the stone — a deep boom of masonry, a crack as the block
        // splits, and rubble trickling down.
        double length = 1.7;
        var x = Dsp.Silence(length);
        float[] creak = Dsp.Sweep(Dsp.Saw(0.3, t => 110 + (70 * t)), FilterKind.BandPass, t => 500 + (600 * t / 0.3), 4);
        Dsp.Shape(creak, t => Math.Min(1, t / 0.06) * Math.Max(0, 1 - (t / 0.3)));
        Dsp.Mix(x, creak, 0, 0.14);
        Dsp.Mix(x, Drum(rng, 80, 38, 1.0, 0.28), 0.32 + (variant * 0.03), 1.0);
        Dsp.Mix(x, Dsp.Modal(rng, 0.6, [new(rng.Range(90, 120), 1.0, 0.16), new(rng.Range(220, 280), 0.55, 0.09), new(rng.Range(520, 640), 0.3, 0.05)]), 0.33, 0.7);
        Dsp.Mix(x, Dsp.Burst(rng, 0.12, rng.Range(1500, 2300), 1.2, 0.03), 0.33, 0.45);
        Dsp.Grains(x, rng, 0.4, 1.4, t => 110 * Math.Exp(-t / 0.3), 800, 4600, 3, 0.3);
        return Dsp.Reverb(x, room: 0.6, damp: 0.5, wet: 0.2, tail: 0.45);
    }

    private static float[] WallCollapse(Rng rng, int variant)
    {
        // A wall giving way: groaning timber and mortar, then the blocks let go one after another with a rolling boom, dust and rubble
        // settling for a long while after.
        double length = 3.2;
        var x = Dsp.Silence(length);
        float[] groan = Dsp.Sweep(Dsp.Saw(0.7, t => 70 - (20 * t)), FilterKind.BandPass, t => 300 + (200 * Math.Sin(t * 6)), 5);
        Dsp.Shape(groan, t => Math.Min(1, t / 0.2) * Math.Max(0, 1 - (t / 0.7)));
        Dsp.Mix(x, groan, 0, 0.3);
        double at = 0.55;
        for (int i = 0; i < 4; i++)
        {
            Dsp.Mix(x, Drum(rng, 70 - (i * 6), 34, 1.1, 0.3), at, 0.9 - (i * 0.15));
            Dsp.Mix(x, Dsp.Modal(rng, 0.5, [new(rng.Range(80, 130), 1.0, 0.14), new(rng.Range(230, 330), 0.5, 0.08)]), at, 0.6);
            Dsp.Mix(x, Dsp.Burst(rng, 0.2, rng.Range(1200, 2400), 1.1, 0.04), at, 0.35);
            at += rng.Range(0.16, 0.3);
        }

        Dsp.Grains(x, rng, 0.6, 3.0, t => 160 * Math.Exp(-t / 0.7), 600, 4800, 3, 0.35);
        return Dsp.Reverb(x, room: 0.7, damp: 0.5, wet: 0.24, tail: 0.6);
    }
}
