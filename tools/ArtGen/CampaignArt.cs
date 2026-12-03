namespace ArtGen;

/// <summary>
/// The art of the thin campaign (wave 5b-2, ADR 0029; 06_siege_research §5.1 «полевой лагерь: шатры, костёр, знамя»): two tents of the
/// field camp, its fire, the campaign's war banner flapping on its pole (the muster at home and the camp before the target) and the rubble
/// a hut of a burnt camp leaves. Objects cells of 32×32, the ground point at the cell's bottom middle like the other objects.
/// </summary>
public static class CampaignArt
{
    /// <summary>Tent variants.</summary>
    public const int TentVariants = 2;

    /// <summary>Frames of the camp fire's flicker.</summary>
    public const int FireFrames = 4;

    /// <summary>Milliseconds per fire frame.</summary>
    public const int FireMs = 140;

    /// <summary>Frames of the banner's flapping.</summary>
    public const int BannerFrames = 4;

    /// <summary>Milliseconds per banner frame.</summary>
    public const int BannerMs = 200;

    private static readonly Rgba Black = new(20, 20, 24);

    /// <summary>
    /// A tent of the field camp: an A-frame of pale canvas on two poles with a dark doorway, guy ropes pegged out; variant 1 is a smaller
    /// one with a blue stripe (the player's colours).
    /// </summary>
    public static Canvas Tent(int variant)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        bool small = variant == 1;
        int w = small ? 18 : 24;
        int h = small ? 12 : 15;
        int left = 16 - (w / 2);
        int baseY = 25;
        Rgba canvas = small ? Rgba.Hex(0xD8CDB0) : Rgba.Hex(0xE6DCC2);
        Rgba shadow = canvas.Scale(72);
        // Shadow on the ground.
        c.FillEllipse(left - 1, baseY - 2, w + 2, 5, new Rgba(20, 20, 24, 60));
        // The two slopes: the lit one and the one in shade.
        Pt top = new(16, baseY - h);
        c.FillAndOutline([top, new Pt(left + w, baseY), new Pt(16, baseY)], shadow, Black);
        c.FillAndOutline([top, new Pt(16, baseY), new Pt(left, baseY)], canvas, Black);
        if (small)
        {
            c.Line(left + 3, baseY - 3, 16, top.Y + 3, Rgba.Hex(0x3C64A0));
            c.Line(left + 4, baseY - 3, 16, top.Y + 4, Rgba.Hex(0x3C64A0));
        }

        // The doorway and the pole tip.
        c.FillAndOutline([new Pt(16, baseY - (h / 2)), new Pt(19, baseY), new Pt(13, baseY)], Rgba.Hex(0x2A2218), Black);
        c.Line(16, top.Y - 3, 16, top.Y, Rgba.Hex(0x6A4A2A));
        // Guy ropes and pegs.
        c.Line(left, baseY, left - 3, baseY + 2, Rgba.Hex(0x8A7A5A));
        c.Line(left + w, baseY, left + w + 3, baseY + 2, Rgba.Hex(0x8A7A5A));
        return c;
    }

    /// <summary>One frame of the camp fire: logs crossed in a ring of stones, the flames flickering, sparks rising.</summary>
    public static Canvas Fire(int frame)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba stone = Rgba.Hex(0x7C7A74);
        for (int k = 0; k < 8; k++)
        {
            int x = 16 + (k switch { 0 => -7, 1 => -5, 2 => 0, 3 => 5, 4 => 7, 5 => 5, 6 => 0, _ => -5 });
            int y = 23 + (k switch { 0 => 0, 1 => 2, 2 => 3, 3 => 2, 4 => 0, 5 => -2, 6 => -3, _ => -2 });
            c.FillEllipse(x - 1, y - 1, 3, 2, stone);
        }

        Rgba log = Rgba.Hex(0x5A3B22);
        c.Line(11, 24, 21, 21, log);
        c.Line(11, 21, 21, 24, log);
        int lick = frame % 2;
        c.FillAndOutline([new Pt(12, 22), new Pt(16, 12 + lick), new Pt(20, 22)], Rgba.Hex(0xE8742A), Rgba.Hex(0xB04A1A));
        c.FillAndOutline([new Pt(14, 22), new Pt(16 + (frame == 2 ? 1 : 0), 15 + lick), new Pt(18, 22)], Rgba.Hex(0xF2C230), Rgba.Hex(0xF29A2E));
        c.Set(16, 20, Rgba.Hex(0xFFF2B0));
        for (int k = 0; k < 3; k++)
        {
            int step = (frame + k) % FireFrames;
            c.Set(13 + (k * 3), 10 - (step * 2), new Rgba(255, 210, 120, (byte)(220 - (step * 50))));
        }

        return c;
    }

    /// <summary>
    /// One frame of the war banner: a tall pole with a crossbar and a long swallow-tailed cloth in the player's blue with a white sword,
    /// the cloth's tail swinging as it flaps.
    /// </summary>
    public static Canvas Banner(int frame)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba pole = Rgba.Hex(0x6A4A2A);
        c.Line(12, 2, 12, 24, pole);
        c.Line(13, 2, 13, 24, pole.Scale(70));
        c.FillRect(10, 24, 6, 2, Rgba.Hex(0x4A3420));
        c.Line(12, 3, 26, 3, pole);
        Rgba blue = Rgba.Hex(0x2E5A9A);
        int[] sway = [0, 1, 3, 2];
        int s = sway[frame % BannerFrames];
        var cloth = new List<Pt>
        {
            new(13, 4), new(26, 4), new(26 + s, 14), new(22 + s, 11 + (s / 2)), new(19 + s, 16), new(13, 15),
        };
        c.FillAndOutline(cloth, blue, Black);
        c.Line(14, 5, 25, 5, blue.Shift(40));
        // The white sword: the blade down the middle of the cloth, the crossguard.
        c.Line(19, 6, 19 + (s / 2), 12, Rgba.Hex(0xF0F0EA));
        c.Line(17, 8, 21, 8, Rgba.Hex(0xF0F0EA));
        c.Set(12, 1, Rgba.Hex(0xD8B040));
        return c;
    }

    /// <summary>
    /// One frame of the banner of a subjugated camp (wave 6): a shorter pole than the war banner with a swallow-tailed cloth of tribute gold
    /// edged in the player's blue and a blue coin on it, so a camp that pays reads as ours (blue) and as paying (gold) at a glance;
    /// the tail swings as the cloth flaps.
    /// </summary>
    public static Canvas TributeBanner(int frame)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba pole = Rgba.Hex(0x6A4A2A);
        // A few stones piled at the foot of the pole, then the pole with its finial.
        c.FillEllipse(8, 23, 10, 4, new Rgba(20, 20, 24, 70));
        c.FillEllipse(9, 22, 4, 3, Rgba.Hex(0x7C7A74));
        c.FillEllipse(12, 23, 4, 2, Rgba.Hex(0x6A6862));
        c.Line(12, 5, 12, 24, pole);
        c.Line(13, 5, 13, 24, pole.Scale(70));
        c.Set(12, 3, Rgba.Hex(0xD8B040));
        c.Set(12, 4, Rgba.Hex(0xD8B040));
        Rgba gold = Rgba.Hex(0xE2B93A);
        Rgba blue = Rgba.Hex(0x2E5A9A);
        int[] sway = [0, 1, 3, 2];
        int s = sway[frame % BannerFrames];
        var cloth = new List<Pt>
        {
            new(13, 5), new(25, 5), new(25 + s, 12), new(21 + s, 10 + (s / 2)), new(18 + s, 14), new(13, 14),
        };
        c.FillAndOutline(cloth, gold, Black);
        // The blue edge along the top and a blue coin with a gold hole on the cloth.
        c.Line(14, 6, 24, 6, blue);
        c.FillEllipse(15, 8, 4, 4, blue);
        c.Set(16, 9, gold);
        c.Set(17, 10, gold);
        return c;
    }

    /// <summary>The rubble a burnt hut leaves: broken poles, a torn hide, scattered thatch and a wisp of dust.</summary>
    public static Canvas HutRubble()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(4, 19, 24, 8, new Rgba(90, 76, 58, 140));
        Rgba wood = Rgba.Hex(0x5A3B22);
        c.Line(7, 24, 18, 18, wood);
        c.Line(9, 25, 22, 22, wood.Shift(20));
        c.Line(14, 25, 25, 19, wood.Scale(80));
        c.FillAndOutline([new Pt(15, 20), new Pt(24, 21), new Pt(21, 25), new Pt(13, 24)], Rgba.Hex(0x7A5C3C), Black);
        Rgba thatch = Rgba.Hex(0xB89A58);
        for (int k = 0; k < 9; k++)
        {
            int x = 6 + (k * 2) + (k % 3);
            int y = 21 + (k % 4);
            c.Line(x, y, x + 2, y - 1, thatch);
        }

        c.FillEllipse(18, 12, 7, 5, new Rgba(170, 160, 140, 90));
        c.FillEllipse(14, 9, 5, 4, new Rgba(170, 160, 140, 60));
        return c;
    }
}
