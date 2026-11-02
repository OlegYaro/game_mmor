namespace SfxGen;

/// <summary>Strikes of work (axe, pick, anvil, hammer, saw, hoe), the falling tree and the building signals.</summary>
public static partial class Recipes
{
    private static float[] ChopWood(Rng rng, int variant)
    {
        // An axe into a trunk: a dull contact click, the wooden body (a few low inharmonic modes), a short crunch of fibres.
        double length = 0.42;
        double f = rng.Range(150, 230);
        float[] x = Dsp.Modal(rng, length,
        [
            new(f, 1.0, rng.Range(0.05, 0.08)), new(f * 2.37, 0.6, 0.045), new(f * 3.91, 0.35, 0.03), new(f * 6.1, 0.2, 0.018),
        ]);
        Dsp.Mix(x, Dsp.Burst(rng, 0.03, rng.Range(1100, 1700), 0.9, 0.004), 0, 1.2);
        Dsp.Grains(x, rng, 0.002, 0.06, _ => 260, 900, 3500, 1.5, 0.12);
        Dsp.Filter(x, FilterKind.LowPass, 5000, 0.7);
        return Dsp.Reverb(x, room: 0.4, damp: 0.6, wet: 0.12, tail: 0.25);
    }

    private static float[] PickStone(Rng rng, int variant)
    {
        // A pick on rock: a bright, dry tink of the iron head, the crack of the stone and a trickle of chips.
        double length = 0.55;
        double f = rng.Range(1900, 2500);
        float[] x = Dsp.Modal(rng, length, [new(f, 0.7, rng.Range(0.05, 0.09)), new(f * 2.76, 0.35, 0.035), new(f * 1.43, 0.25, 0.03)]);
        Dsp.Mix(x, Dsp.Burst(rng, 0.03, 3200, 0.8, 0.003), 0, 1.4);
        Dsp.Mix(x, Dsp.Modal(rng, 0.2, [new(rng.Range(180, 260), 0.6, 0.03)]), 0, 0.8);
        Dsp.Grains(x, rng, 0.03, 0.35, t => 120 * Math.Exp(-t / 0.12), 2500, 7000, 1.2, 0.18);
        return Dsp.Reverb(x, room: 0.45, damp: 0.5, wet: 0.12, tail: 0.25);
    }

    private static float[] Anvil(Rng rng, int variant)
    {
        // A hammer on an anvil: the modes of a free bar (1, 2.76, 5.40, 8.93) ringing long, a thud of the block, the click.
        double length = 1.4;
        double f = rng.Range(980, 1120);
        float[] x = Dsp.Modal(rng, length,
        [
            new(f, 0.8, 0.55), new(f * 2.76, 0.55, 0.32), new(f * 5.40, 0.3, 0.16), new(f * 8.93, 0.15, 0.08), new(f * 1.003, 0.3, 0.5),
        ]);
        Dsp.Mix(x, Dsp.Modal(rng, 0.3, [new(rng.Range(110, 140), 1.0, 0.05)]), 0, 0.9);
        Dsp.Mix(x, Dsp.Burst(rng, 0.02, 5000, 1.0, 0.0015), 0, 0.8);
        return Dsp.Reverb(x, room: 0.55, damp: 0.4, wet: 0.15, tail: 0.4);
    }

    private static float[] HammerWood(Rng rng, int variant)
    {
        // A hammer on a plank or a nail: a knock with a short hollow ring of the board.
        double length = 0.32;
        double f = rng.Range(200, 260);
        float[] x = Dsp.Modal(rng, length, [new(f, 1.0, 0.05), new(f * 2.45, 0.55, 0.03), new(f * 4.3, 0.3, 0.02), new(rng.Range(850, 1000), 0.3, 0.04)]);
        Dsp.Mix(x, Dsp.Burst(rng, 0.02, 2800, 1.2, 0.002), 0, 1.0);
        return Dsp.Reverb(x, room: 0.4, damp: 0.6, wet: 0.1, tail: 0.2);
    }

    private static float[] SawWood(Rng rng, int variant)
    {
        // Sawing: three strokes, push and pull; a rasp of noise chopped by the teeth, its band rising on the push.
        double stroke = rng.Range(0.42, 0.5);
        double length = (stroke * 3) + 0.1;
        float[] x = Dsp.White(rng, length);
        double teeth = rng.Range(130, 170);
        Dsp.Sweep(x, FilterKind.BandPass, t =>
        {
            double phase = (t / stroke) % 1;
            bool push = (int)(t / stroke) % 2 == 0;
            return (push ? 2600 : 1900) + (700 * Math.Sin(Math.PI * phase));
        }, 2.2);
        Dsp.Shape(x, t =>
        {
            double phase = (t / stroke) % 1;
            double body = Math.Pow(Math.Sin(Math.PI * phase), 0.7);
            double chatter = 0.55 + (0.45 * Math.Max(0, Math.Sin(2 * Math.PI * teeth * t)));
            return t > stroke * 3 ? 0 : body * chatter;
        });
        return Dsp.Reverb(x, room: 0.4, damp: 0.6, wet: 0.1, tail: 0.2);
    }

    private static float[] TreeFall(Rng rng, int variant)
    {
        // A felled tree: the creak of the hinge, cracks getting denser, the rush of the crown and the thump on the ground with
        // the branches rattling.
        double length = 3.6;
        var x = Dsp.Silence(length);
        float[] creak = Dsp.Saw(1.3, t => 28 + (30 * t));
        Dsp.Filter(creak, FilterKind.BandPass, 520, 4);
        Dsp.Shape(creak, t => Math.Min(1, t / 0.3) * Math.Min(1, (1.3 - t) / 0.2) * (0.6 + (0.4 * Math.Sin(2 * Math.PI * 3 * t))));
        Dsp.Mix(x, creak, 0, 0.9);
        Dsp.Grains(x, rng, 0.3, 1.7, t => 6 + (60 * Math.Pow((t - 0.3) / 1.4, 2)), 500, 3500, 3, 0.45);
        float[] rush = Dsp.White(rng, 1.4);
        Dsp.Sweep(rush, FilterKind.BandPass, t => 2400 - (900 * t), 0.7);
        Dsp.Shape(rush, t => Math.Sin(Math.PI * Math.Min(1, t / 1.4)) * 0.5);
        Dsp.Mix(x, rush, 1.05);
        double impact = 2.2;
        float[] thump = Dsp.Sine(1.0, t => 38 + (30 * Math.Exp(-t / 0.08)));
        Dsp.Shape(thump, t => Dsp.AttackDecay(t, 0.004, 0.25));
        Dsp.Mix(x, thump, impact, 1.4);
        float[] crash = Dsp.Filter(Dsp.White(rng, 0.8), FilterKind.LowPass, 1400, 0.7);
        Dsp.Shape(crash, t => Math.Exp(-t / 0.12));
        Dsp.Mix(x, crash, impact, 0.9);
        Dsp.Grains(x, rng, impact, impact + 0.8, t => 140 * Math.Exp(-(t - impact) / 0.25), 400, 2500, 4, 0.35);
        return Dsp.Reverb(x, room: 0.6, damp: 0.5, wet: 0.18, tail: 0.6);
    }

    private static float[] FarmHoe(Rng rng, int variant)
    {
        // A hoe into soil: a soft low thud and crumbling earth.
        double length = 0.38;
        float[] x = Dsp.Filter(Dsp.White(rng, length), FilterKind.LowPass, rng.Range(500, 700), 0.8);
        Dsp.Shape(x, t => Math.Exp(-t / 0.03));
        Dsp.Mix(x, Dsp.Modal(rng, 0.2, [new(rng.Range(90, 120), 0.8, 0.04)]), 0, 0.8);
        Dsp.Grains(x, rng, 0.01, 0.25, t => 180 * Math.Exp(-t / 0.08), 700, 2200, 2, 0.25);
        return x;
    }

    private static float[] BuildPlace(Rng rng, int variant)
    {
        // A building staked out: a heavy wooden thunk, a rattle of planks.
        double length = 0.6;
        float[] x = Dsp.Modal(rng, length, [new(150, 1.0, 0.09), new(150 * 2.3, 0.5, 0.06), new(150 * 4.1, 0.25, 0.035), new(930, 0.15, 0.05)]);
        Dsp.Mix(x, Dsp.Burst(rng, 0.03, 900, 0.9, 0.006), 0, 1.0);
        Dsp.Mix(x, HammerWood(rng, 0), 0.11, 0.35);
        Dsp.Grains(x, rng, 0.02, 0.2, t => 80 * Math.Exp(-t / 0.08), 600, 2400, 3, 0.12);
        return Dsp.Reverb(x, room: 0.45, damp: 0.5, wet: 0.12, tail: 0.3);
    }

    private static float[] BuildDone(Rng rng, int variant)
    {
        // Construction finished: three hammer knocks and a bright little bell.
        double length = 2.0;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 3; i++)
        {
            Dsp.Mix(x, HammerWood(rng, i), i * 0.17, i == 2 ? 1.0 : 0.8);
        }

        Dsp.Mix(x, Bell(rng, 1318.5, 1.5, 0.9, 0.8), 0.62, 0.55);
        return Dsp.Reverb(x, room: 0.5, damp: 0.5, wet: 0.15, tail: 0.3);
    }

    private static float[] GateBroken(Rng rng, int variant)
    {
        // A gate breaks: a heavy ram blow, splintering wood, planks crashing down, a low boom.
        double length = 2.8;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Drum(rng, 70, 40, 1.5, 0.35), 0, 1.0);
        Dsp.Mix(x, Dsp.Modal(rng, 0.6, [new(110, 1.0, 0.12), new(260, 0.6, 0.08), new(470, 0.4, 0.05)]), 0, 0.9);
        Dsp.Grains(x, rng, 0.02, 0.9, t => 220 * Math.Exp(-t / 0.3), 500, 4000, 3, 0.5);
        for (int i = 0; i < 4; i++)
        {
            double at = 0.35 + (i * rng.Range(0.18, 0.3));
            Dsp.Mix(x, Dsp.Modal(rng, 0.4, [new(rng.Range(140, 220), 1.0, 0.06), new(rng.Range(400, 600), 0.5, 0.04)]), at, 0.6 - (i * 0.1));
        }

        return Dsp.Reverb(x, room: 0.7, damp: 0.5, wet: 0.22, tail: 0.6);
    }
}
