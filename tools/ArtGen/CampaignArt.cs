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

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): the heap of loot of a raid's stand — a crate, two sacks, a red pelt thrown over them and two spears leaning on
    /// the pile; what a stand has that a camp's huts do not show.
    /// </summary>
    public static Canvas StandLoot()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(3, 21, 26, 7, new Rgba(20, 20, 24, 70));
        // The crate with its band.
        c.FillAndOutline([new Pt(5, 24), new Pt(5, 16), new Pt(14, 16), new Pt(14, 24)], Rgba.Hex(0x8A6A3C), Black);
        c.Line(5, 20, 13, 20, Rgba.Hex(0x5A3B22));
        c.Line(9, 16, 9, 23, Rgba.Hex(0x5A3B22));
        // Two sacks, one behind the other, tied at the neck.
        c.FillEllipse(14, 15, 9, 10, Rgba.Hex(0xB89A58));
        c.FillEllipse(18, 18, 9, 8, Rgba.Hex(0xA68848));
        c.Line(18, 15, 20, 15, Rgba.Hex(0x5A3B22));
        c.Line(22, 18, 24, 18, Rgba.Hex(0x5A3B22));
        // The pelt over the crate and a few coins spilled in front.
        c.FillAndOutline([new Pt(4, 17), new Pt(12, 14), new Pt(16, 18), new Pt(10, 20)], Rgba.Hex(0x9A3A2A), Black);
        c.Set(11, 26, Rgba.Hex(0xE2B93A));
        c.Set(13, 27, Rgba.Hex(0xE2B93A));
        c.Set(15, 26, Rgba.Hex(0xF2D060));
        // Two spears leaning on the pile, their heads up.
        Rgba shaft = Rgba.Hex(0x6A4A2A);
        c.Line(24, 25, 28, 6, shaft);
        c.Line(27, 25, 29, 9, shaft.Scale(80));
        c.FillAndOutline([new Pt(27, 7), new Pt(28, 2), new Pt(30, 7)], Rgba.Hex(0xB8BCC4), Black);
        c.FillAndOutline([new Pt(28, 10), new Pt(29, 5), new Pt(31, 10)], Rgba.Hex(0xB8BCC4), Black);
        return c;
    }

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): a tent of a stand burnt or left — two charred poles leaning together over a blackened heap of canvas, a ring of
    /// soot on the ground; the abandoned stand's tents.
    /// </summary>
    public static Canvas StandTentBurnt()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(3, 18, 26, 9, new Rgba(26, 24, 22, 170));
        Rgba char1 = Rgba.Hex(0x2A2420);
        Rgba char2 = Rgba.Hex(0x3C342C);
        // The burnt canvas heap with a torn edge.
        c.FillAndOutline([new Pt(6, 25), new Pt(10, 20), new Pt(15, 22), new Pt(20, 19), new Pt(26, 25)], char2, Black);
        c.FillAndOutline([new Pt(10, 25), new Pt(14, 22), new Pt(19, 23), new Pt(22, 25)], char1, Black);
        // The poles, burnt to stumps, leaning together.
        c.Line(9, 24, 14, 8, char1);
        c.Line(10, 24, 15, 9, char2);
        c.Line(23, 24, 17, 10, char1);
        c.Line(22, 24, 16, 11, char2);
        c.Set(14, 7, Rgba.Hex(0x6A4A2A));
        // Embers still red in the heap and a wisp of ash.
        c.Set(13, 23, Rgba.Hex(0xC4521E));
        c.Set(18, 22, Rgba.Hex(0xE8742A));
        c.Set(16, 24, Rgba.Hex(0xC4521E));
        c.FillEllipse(14, 14, 6, 4, new Rgba(150, 146, 140, 70));
        return c;
    }

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): the cold fire place of a stand left or burnt — a ring of blackened stones round grey ash, a half-burnt log
    /// and a last ember; it stands where the stand's bonfire stood.
    /// </summary>
    public static Canvas StandAshes()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(5, 17, 22, 10, new Rgba(34, 32, 30, 190));
        c.FillEllipse(8, 19, 16, 6, new Rgba(120, 116, 110, 230));
        Rgba stone = Rgba.Hex(0x4A4844);
        for (int k = 0; k < 8; k++)
        {
            int x = 16 + (k switch { 0 => -9, 1 => -6, 2 => 0, 3 => 6, 4 => 9, 5 => 6, 6 => 0, _ => -6 });
            int y = 23 + (k switch { 0 => 0, 1 => 3, 2 => 4, 3 => 3, 4 => 0, 5 => -3, 6 => -4, _ => -3 });
            c.FillEllipse(x - 1, y - 1, 3, 2, stone);
        }

        Rgba log = Rgba.Hex(0x2A2420);
        c.Line(11, 24, 20, 21, log);
        c.Line(12, 21, 19, 24, log.Shift(14));
        c.Set(16, 22, Rgba.Hex(0xC4521E));
        c.FillEllipse(13, 12, 6, 4, new Rgba(160, 156, 150, 60));
        return c;
    }
}
