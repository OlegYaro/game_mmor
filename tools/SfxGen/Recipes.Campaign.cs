namespace SfxGen;

/// <summary>
/// The thin campaign (wave 5b-2, ADR 0029; 06_siege_research §5.3): the war horn calling the soldiers to the banner, the drums and the
/// tramp of the column setting out, the field camp pitched (pegs knocked in, canvas, a fire caught), the storm's horn and the shout, the
/// falling horn of the withdrawal and a hut pulled down. Synthesis after Farnell (ADR 0017): the horn as a saw through formant
/// filters, the drums from <see cref="Drum"/>, the feet and the thatch as grains.
/// </summary>
public static partial class Recipes
{
    // A war horn note: a deep saw through two formants and a breath of noise, the pitch sliding up into the note.
    private static float[] WarHorn(Rng rng, double hz, double seconds, double slide, double brightness)
    {
        float[] tone = Dsp.Saw(seconds, t => hz * (t < 0.12 ? 1 - (slide * (1 - (t / 0.12))) : 1.0));
        float[] low = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 480 * brightness, 1.6);
        float[] high = Dsp.Filter((float[])tone.Clone(), FilterKind.BandPass, 1150 * brightness, 2.4);
        var voice = new float[tone.Length];
        for (int i = 0; i < voice.Length; i++)
        {
            voice[i] = low[i] + (high[i] * 0.4f) + (tone[i] * 0.07f);
        }

        Dsp.Mix(voice, Dsp.Filter(Dsp.White(rng, seconds), FilterKind.BandPass, 1300, 0.8), 0, 0.05);
        Dsp.Filter(voice, FilterKind.LowPass, 3000, 0.7);
        Dsp.Shape(voice, t => Math.Min(1, t / 0.08) * Math.Min(1, (seconds - t) / 0.3));
        return voice;
    }

    private static float[] CampaignMuster(Rng rng, int variant)
    {
        // The soldiers called to the banner: the war horn blown long, a step up, and long again; a drum answers with the gathering beat.
        double length = 3.4;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, WarHorn(rng, 98, 0.9, 0.08, 1.0), 0, 0.85);
        Dsp.Mix(x, WarHorn(rng, 110, 1.2, 0.05, 1.05), 1.0, 0.9);
        double[] beats = [2.3, 2.55, 2.8];
        for (int i = 0; i < beats.Length; i++)
        {
            Dsp.Mix(x, Drum(rng, 95, 55, 0.55, 0.16), beats[i], i == 2 ? 1.0 : 0.75);
        }

        return Dsp.Reverb(x, room: 0.75, damp: 0.5, wet: 0.24, tail: 0.6);
    }

    private static float[] CampaignMarch(Rng rng, int variant)
    {
        // The column sets out: two drums in a marching beat, the tramp of many feet on the road (soft grains on every step), a rattle
        // of gear; the whole thing fading as it goes off.
        double length = 3.2;
        var x = Dsp.Silence(length);
        double beat = 0.42;
        for (int i = 0; i * beat < length - 0.5; i++)
        {
            double at = i * beat;
            Dsp.Mix(x, Drum(rng, i % 2 == 0 ? 85 : 120, i % 2 == 0 ? 48 : 70, 0.45, 0.14), at, i % 4 == 0 ? 0.9 : 0.6);
            Dsp.Grains(x, rng, at + 0.02, at + 0.18, t => 260 * Math.Exp(-t / 0.05), 300, 1600, 2, 0.22);
            Dsp.Grains(x, rng, at + 0.02, at + 0.12, t => 60 * Math.Exp(-t / 0.04), 2500, 6000, 1, 0.05);
        }

        Dsp.Shape(x, t => Math.Min(1, t / 0.2) * Math.Max(0.2, 1 - (t / length * 0.8)));
        return Dsp.Reverb(x, room: 0.6, damp: 0.55, wet: 0.16, tail: 0.4);
    }

    private static float[] CampaignCamp(Rng rng, int variant)
    {
        // The field camp is pitched: tent pegs knocked into the ground, canvas shaken out with a flap, and a fire catching with a soft
        // whoosh and crackles.
        double length = 2.8;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 4; i++)
        {
            Dsp.Mix(x, HammerWood(rng, i), i * 0.22, 0.6);
        }

        float[] flap = Dsp.Filter(Dsp.Pink(rng, 0.35), FilterKind.BandPass, 700, 0.9);
        Dsp.Shape(flap, t => Math.Sin(Math.PI * Math.Min(1, t / 0.35)));
        Dsp.Mix(x, flap, 1.0, 0.5);
        float[] whoosh = Dsp.Sweep(Dsp.Brown(rng, 0.6), FilterKind.LowPass, t => 300 + (900 * t / 0.6), 0.8);
        Dsp.Shape(whoosh, t => Math.Min(1, t / 0.2) * Math.Max(0, 1 - (t / 0.6)));
        Dsp.Mix(x, whoosh, 1.6, 0.45);
        Dsp.Grains(x, rng, 1.8, 2.7, t => 40 * Math.Exp(-t / 0.6), 1500, 5500, 1, 0.18);
        return Dsp.Reverb(x, room: 0.5, damp: 0.5, wet: 0.14, tail: 0.3);
    }

    private static float[] CampaignStorm(Rng rng, int variant)
    {
        // «Штурм!»: the war horn rising sharply twice and the roar of the soldiers breaking into a run, drums hammering under it.
        double length = 2.6;
        var x = Dsp.Silence(length);
        Dsp.Mix(x, WarHorn(rng, 110, 0.5, 0.15, 1.15), 0, 0.85);
        Dsp.Mix(x, WarHorn(rng, 131, 0.8, 0.1, 1.2), 0.55, 0.9);
        float[] roar = Dsp.Filter(Dsp.Pink(rng, 1.4), FilterKind.BandPass, 650, 0.7);
        Dsp.Shape(roar, t => Math.Min(1, t / 0.25) * Math.Max(0, 1 - (t / 1.4)));
        Dsp.Mix(x, roar, 1.1, 0.4);
        for (int i = 0; i < 6; i++)
        {
            Dsp.Mix(x, Drum(rng, 100, 58, 0.35, 0.1), 1.1 + (i * 0.2), 0.7);
        }

        return Dsp.Reverb(x, room: 0.7, damp: 0.5, wet: 0.22, tail: 0.5);
    }

    private static float[] CampaignRetreat(Rng rng, int variant)
    {
        // The horn of the withdrawal: one long note falling a fourth, then a short tired one; no drums.
        double length = 2.8;
        var x = Dsp.Silence(length);
        float[] fall = WarHorn(rng, 110, 1.6, 0.0, 0.95);
        Dsp.Mix(x, fall, 0, 0.8);
        float[] low = WarHorn(rng, 82.4, 0.7, 0.03, 0.85);
        Dsp.Mix(x, low, 1.8, 0.6);
        return Dsp.Reverb(x, room: 0.8, damp: 0.55, wet: 0.26, tail: 0.7);
    }

    private static float[] HutCollapse(Rng rng, int variant)
    {
        // A hut pulled down: poles cracking, the frame giving way with a dull crash, thatch and hides sliding down in a rustle of grains.
        double length = 2.4;
        var x = Dsp.Silence(length);
        for (int i = 0; i < 2; i++)
        {
            double at = i * rng.Range(0.15, 0.25);
            Dsp.Mix(x, Dsp.Burst(rng, 0.2, rng.Range(1400, 2200), 1.1, 0.03), at, 0.55);
            Dsp.Mix(x, Dsp.Modal(rng, 0.35, [new(rng.Range(150, 210), 1.0, 0.06), new(rng.Range(420, 520), 0.5, 0.03)]), at, 0.6);
        }

        Dsp.Mix(x, Drum(rng, 70, 38, 0.8, 0.22), 0.5, 0.85);
        Dsp.Grains(x, rng, 0.55, 2.2, t => 160 * Math.Exp(-t / 0.5), 600, 4200, 2, 0.3);
        return Dsp.Reverb(x, room: 0.55, damp: 0.55, wet: 0.16, tail: 0.4);
    }
}
