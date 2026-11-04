namespace SfxGen;

/// <summary>
/// The assault both ways (wave 5b-1, ADR 0028; 06_siege_research §5.3): the ram's dull blow on a gate, a stone dropped from the wall
/// on a climber, boiling oil hissing down, a ladder clattering to the ground, the carpenters finishing a ram and the ram splintering
/// apart. Synthesis after Farnell (ADR 0017): wood as modal resonators with a low body, rubble and spatter as grains, the hiss as
/// filtered noise.
/// </summary>
public static partial class Recipes
{
    private static float[] RamHit(Rng rng, int variant)
    {
        // A ram's blow on a gate: the iron-shod beam meets the planks — a deep thud (a drum dropping from 60 to 35 Hz), the gate's
        // planks ringing low, the iron bands rattling and a creak of the frame as the beam swings back. Each variant a little different.
        double length = 1.3;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, Drum(rng, 62 + (variant * 4), 34, 0.9, 0.22), 0, 1.0);
        Dsp.Mix(x, Dsp.Modal(rng, 0.7, [new(rng.Range(95, 120), 1.0, 0.16), new(rng.Range(210, 250), 0.55, 0.09), new(rng.Range(380, 430), 0.3, 0.05)]), 0.004, 0.8);
        Dsp.Grains(x, rng, 0.01, 0.25, t => 160 * Math.Exp(-t / 0.08), 1800, 5200, 2, 0.12);
        float[] creak = Dsp.Sweep(Dsp.Saw(0.35, t => 140 + (90 * t)), FilterKind.BandPass, t => 600 + (900 * t / 0.35), 4);
        Dsp.Shape(creak, t => Math.Min(1, t / 0.08) * Math.Max(0, 1 - (t / 0.35)));
        Dsp.Mix(x, creak, 0.55, 0.12);
        return Dsp.Reverb(x, room: 0.6, damp: 0.55, wet: 0.18, tail: 0.4);
    }

    private static float[] StoneDrop(Rng rng, int variant)
    {
        // A stone dropped from the wall: a short whistle of the fall, a hard crack on wood or a shield, rubble trickling down.
        double length = 0.9;
        var x = Dsp.Silence(length);
        float[] fall = Dsp.Sweep(Dsp.White(rng, 0.18), FilterKind.BandPass, t => 1800 - (1200 * t / 0.18), 3);
        Dsp.Shape(fall, t => Math.Min(1, 0.5 + (t / 0.12)) * 0.6);
        Dsp.Mix(x, fall, 0, 0.3);
        Dsp.Mix(x, Dsp.Modal(rng, 0.35, [new(rng.Range(600, 900), 1.0, 0.03), new(rng.Range(1500, 2100), 0.6, 0.02), new(rng.Range(180, 240), 0.7, 0.06)]), 0.18, 0.9);
        Dsp.Mix(x, Drum(rng, 140, 70, 0.3, 0.06), 0.18, 0.5);
        Dsp.Grains(x, rng, 0.22, 0.75, t => 90 * Math.Exp(-t / 0.18), 900, 4200, 2, 0.25);
        return Dsp.Reverb(x, room: 0.4, damp: 0.5, wet: 0.12, tail: 0.25);
    }

    private static float[] OilPour(Rng rng, int variant)
    {
        // Boiling oil tipped over the gate: a slosh as the cauldron turns, then a long sizzling hiss on the ground below, bubbling
        // spatters, and a muffled cry under it all.
        double length = 2.4;
        var x = Dsp.Silence(length);
        float[] slosh = Dsp.Filter(Dsp.Brown(rng, 0.4), FilterKind.BandPass, 300, 1.2);
        Dsp.Shape(slosh, t => Math.Sin(Math.PI * Math.Min(1, t / 0.4)));
        Dsp.Mix(x, slosh, 0, 0.5);
        float[] hiss = Dsp.Filter(Dsp.White(rng, 2.0), FilterKind.HighPass, 2600, 0.7);
        Dsp.Shape(hiss, t => Math.Min(1, t / 0.08) * Math.Exp(-t / 0.9));
        Dsp.Mix(x, hiss, 0.3, 0.55);
        Dsp.Grains(x, rng, 0.35, 2.0, t => 70 * Math.Exp(-t / 0.7), 1200, 6000, 2, 0.18);
        float[] cry = Dsp.Filter(Dsp.Saw(0.6, t => 260 - (80 * t)), FilterKind.BandPass, 900, 2);
        Dsp.Shape(cry, t => Math.Min(1, t / 0.1) * Math.Max(0, 1 - (t / 0.6)));
        Dsp.Mix(x, cry, 0.5, 0.08);
        return Dsp.Reverb(x, room: 0.55, damp: 0.5, wet: 0.18, tail: 0.4);
    }

    private static float[] LadderFall(Rng rng, int variant)
    {
        // A ladder pushed off the wall: a scrape along the timber, then the long poles clatter down — several hollow knocks one
        // after another, quieter each time.
        double length = 1.6;
        var x = Dsp.Silence(length);
        float[] scrape = Dsp.Filter(Dsp.Pink(rng, 0.3), FilterKind.BandPass, 1400, 1.5);
        Dsp.Shape(scrape, t => Math.Min(1, t / 0.05) * Math.Max(0, 1 - (t / 0.3)));
        Dsp.Mix(x, scrape, 0, 0.35);
        double at = 0.35;
        for (int i = 0; i < 4; i++)
        {
            Dsp.Mix(x, Dsp.Modal(rng, 0.3, [new(rng.Range(260, 340), 1.0, 0.05), new(rng.Range(620, 760), 0.5, 0.03)]), at, 0.8 - (i * 0.17));
            at += rng.Range(0.1, 0.2);
        }

        return Dsp.Reverb(x, room: 0.45, damp: 0.5, wet: 0.14, tail: 0.3);
    }

    private static float[] RamReady(Rng rng, int variant)
    {
        // The carpenters finish a ram: the last wedges knocked in, the heavy wheels creak as it rolls out, and the beam settles on
        // its chains with a deep wooden boom.
        double length = 2.4;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 3; i++)
        {
            Dsp.Mix(x, HammerWood(rng, i), i * 0.16, 0.7);
        }

        float[] wheels = Dsp.Sweep(Dsp.Saw(0.9, t => 90 + (25 * Math.Sin(t * 9))), FilterKind.BandPass, t => 450 + (250 * Math.Sin(t * 5)), 5);
        Dsp.Shape(wheels, t => Math.Min(1, t / 0.15) * Math.Max(0, 1 - (t / 0.9)));
        Dsp.Mix(x, wheels, 0.6, 0.18);
        Dsp.Mix(x, Drum(rng, 70, 40, 0.8, 0.25), 1.55, 0.7);
        Dsp.Mix(x, Dsp.Modal(rng, 0.6, [new(105, 1.0, 0.15), new(230, 0.5, 0.08)]), 1.55, 0.5);
        return Dsp.Reverb(x, room: 0.55, damp: 0.5, wet: 0.16, tail: 0.4);
    }

    private static float[] RamBreak(Rng rng, int variant)
    {
        // A ram smashed: the roof's beams snap one after another, splinters fly, the heavy log thumps to the ground.
        double length = 2.2;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 3; i++)
        {
            double at = i * rng.Range(0.12, 0.22);
            Dsp.Mix(x, Dsp.Burst(rng, 0.25, rng.Range(1600, 2600), 1.2, 0.04), at, 0.6);
            Dsp.Mix(x, Dsp.Modal(rng, 0.4, [new(rng.Range(160, 240), 1.0, 0.07), new(rng.Range(450, 600), 0.5, 0.04)]), at, 0.7);
        }

        Dsp.Grains(x, rng, 0.05, 1.0, t => 180 * Math.Exp(-t / 0.3), 700, 5000, 3, 0.35);
        Dsp.Mix(x, Drum(rng, 55, 32, 1.0, 0.3), 0.75, 0.9);
        return Dsp.Reverb(x, room: 0.65, damp: 0.5, wet: 0.2, tail: 0.5);
    }
}
