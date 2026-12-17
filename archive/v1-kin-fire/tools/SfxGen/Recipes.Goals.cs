namespace SfxGen;

/// <summary>The goals panel and the answers to the player's orders (wave 1a): the quill tick, the small bell, the order's knock, the far drums.</summary>
public static partial class Recipes
{
    private static float[] GoalTick(Rng rng, int variant)
    {
        // A step ticked off: a quill scratching a short tick on parchment, then a light wooden tap.
        double length = 0.32;
        var x = Dsp.Silence(length);
        float[] scratch = Dsp.Filter(Dsp.White(rng, 0.09), FilterKind.BandPass, 4200, 1.4);
        Dsp.Shape(scratch, t => Dsp.AttackDecay(t, 0.004, 0.03));
        Dsp.Mix(x, scratch, 0, 0.5);
        float[] flick = Dsp.Filter(Dsp.White(rng, 0.05), FilterKind.BandPass, 6200, 1.8);
        Dsp.Shape(flick, t => Dsp.AttackDecay(t, 0.002, 0.015));
        Dsp.Mix(x, flick, 0.07, 0.4);
        Dsp.Mix(x, Dsp.Modal(rng, 0.18, [new(1480, 0.7, 0.02), new(3300, 0.35, 0.012)]), 0.1, 0.55);
        return Dsp.Reverb(x, room: 0.3, damp: 0.5, wet: 0.08, tail: 0.1);
    }

    private static float[] GoalChime(Rng rng, int variant)
    {
        // A goal of the era or of the game reached: a small handbell rung twice, a fifth up (A5, E6), bright and short.
        double length = 1.5;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Bell(rng, 880.0, 1.3, 0.7, 0.9), 0, 0.75);
        Dsp.Mix(x, Bell(rng, 1318.5, 1.2, 0.75, 0.85), 0.16, 0.85);
        return Dsp.Reverb(x, room: 0.55, damp: 0.45, wet: 0.18, tail: 0.3);
    }

    private static float[] OrderAck(Rng rng, int variant)
    {
        // An order taken (a click on a tree, a stone, the ground): a soft, low knock of a staff on wood — at once, before the walk.
        double length = 0.16;
        float[] x = Dsp.Modal(rng, length, [new(420, 0.9, 0.03), new(420 * 2.6, 0.35, 0.015), new(1900, 0.15, 0.008)]);
        Dsp.Mix(x, Dsp.Burst(rng, 0.008, 1400, 1.0, 0.0015), 0, 0.5);
        return Dsp.Filter(x, FilterKind.LowPass, 3200, 0.7);
    }

    private static float[] RumourDrums(Rng rng, int variant)
    {
        // A rumour from the border: war drums far away, through the woods — low, dull, a slow pattern dying out.
        double length = 3.0;
        var x = Dsp.Silence(length);
        double[] beats = [0, 0.55, 1.1, 1.38, 1.9];
        for (int i = 0; i < beats.Length; i++)
        {
            Dsp.Mix(x, Drum(rng, 82, 44, 1.0, 0.38), beats[i], (i == 3 ? 0.55 : 0.9) * (1 - (0.08 * i)));
        }

        Dsp.Filter(x, FilterKind.LowPass, 420, 0.7, passes: 2);
        return Dsp.Reverb(x, room: 0.9, damp: 0.6, wet: 0.35, tail: 0.8);
    }
}
