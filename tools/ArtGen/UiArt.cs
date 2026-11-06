using Game.Ui;

namespace ArtGen;

/// <summary>
/// The interface atlas <c>src/Game/art/atlas_ui.png</c> (ADR 0019, direction A of <c>docs/research/ui-style.md</c>): walnut
/// panels with brass rims, a tapestry strip for the top bar, parchment sheets for letters and the chronicle, a scroll for
/// tooltips, buttons, tabs, cards, slots and bars in their states, cursors, wax seals, the herald's horn, the raid arrow and the
/// chronicle's margin marks. Every piece is drawn at art size and enlarged ×4 (iteration 2, ADR 0032: the game shows it at ×2 with
/// mipmaps, sharp at every interface scale); its place and 9-slice
/// margins come from <see cref="UiAtlasLayout"/>, which the game reads too. Deterministic: noise comes from
/// <see cref="TileArt.Hash"/>, never from a random generator.
/// </summary>
public static partial class UiArt
{
    /// <summary>Repo-relative path of the atlas.</summary>
    public const string AtlasPath = "src/Game/" + UiAtlasLayout.ResourcePath;

    private static readonly Rgba Clear = new(0, 0, 0, 0);
    private static readonly Rgba Outline = Rgba.Hex(0x140D08);
    private static readonly Rgba Walnut = Rgba.Hex(0x2A1D14);
    private static readonly Rgba WalnutLight = Rgba.Hex(0x3A2A1C);
    private static readonly Rgba Plank = Rgba.Hex(0x4A3423);
    private static readonly Rgba Brass = Rgba.Hex(0x7A5A34);
    private static readonly Rgba Gold = Rgba.Hex(0xC8963A);
    private static readonly Rgba GoldLight = Rgba.Hex(0xE8C070);
    private static readonly Rgba Parchment = Rgba.Hex(0xD9C59A);
    private static readonly Rgba ParchmentDark = Rgba.Hex(0xB89B68);
    private static readonly Rgba Burnt = Rgba.Hex(0x5A3A1A);
    private static readonly Rgba InkBrown = Rgba.Hex(0x7A5230);
    private static readonly Rgba TapestryRed = Rgba.Hex(0x5A1F1A);
    private static readonly Rgba TapestryDark = Rgba.Hex(0x34110E);
    private static readonly Rgba AlarmRed = Rgba.Hex(0x5E1A14);
    private static readonly Rgba Good = Rgba.Hex(0x8FBF5A);
    private static readonly Rgba Warn = Rgba.Hex(0xE3A83A);
    private static readonly Rgba Bad = Rgba.Hex(0xE8806A);
    private static readonly Rgba Steel = Rgba.Hex(0xB8BCC4);
    private static readonly Rgba SteelDark = Rgba.Hex(0x6E747E);

    /// <summary>Draws the whole atlas.</summary>
    public static Canvas Generate()
    {
        var atlas = new Canvas(UiAtlasLayout.Width, UiAtlasLayout.Height);
        foreach (UiPiece piece in UiAtlasLayout.Pieces)
        {
            Canvas art = Draw(piece.Id, piece.Width / UiAtlasLayout.Scale, piece.Height / UiAtlasLayout.Scale);
            for (int y = 0; y < piece.Height; y++)
            {
                for (int x = 0; x < piece.Width; x++)
                {
                    atlas.Set(piece.X + x, piece.Y + y, art.Get(x / UiAtlasLayout.Scale, y / UiAtlasLayout.Scale));
                }
            }
        }

        return atlas;
    }

    /// <summary>The PNG bytes of the atlas.</summary>
    public static byte[] Png() => PngWriter.Encode(Generate());

    // One piece at art size.
    private static Canvas Draw(string id, int w, int h)
    {
        var c = new Canvas(w, h);
        switch (id)
        {
            case "wood_panel":
                Frame(c, Walnut, Brass, rivets: true);
                break;
            case "wood_inset":
                Inset(c, WalnutLight, Brass.Scale(80));
                break;
            case "alarm_panel":
                Frame(c, AlarmRed, Bad, rivets: true);
                break;
            case "hud_strip":
                Tapestry(c);
                break;
            case "parchment":
                Sheet(c, rule: 0);
                break;
            case "letter":
                Sheet(c, rule: 6);
                break;
            case "scroll":
                Scroll(c);
                break;
            case "toast":
                Frame(c, Walnut, Brass, rivets: false);
                c.FillRect(1, 1, 3, h - 2, Gold);
                c.FillRect(1, 1, 1, h - 2, GoldLight);
                break;
            case "button":
                Button(c, Plank, Brass, highlight: true);
                break;
            case "button_hover":
                Button(c, Plank.Shift(14), GoldLight, highlight: true);
                break;
            case "button_pressed":
                Button(c, Walnut, Gold, highlight: false);
                break;
            case "button_disabled":
                Button(c, Walnut.Shift(8), Brass.Scale(70), highlight: false);
                Fade(c, 170);
                break;
            case "button_gold":
                Button(c, Gold, Burnt, highlight: true);
                break;
            case "button_gold_hover":
                Button(c, GoldLight, Burnt, highlight: true);
                break;
            case "button_gold_pressed":
                Button(c, Gold.Scale(80), Burnt, highlight: false);
                break;
            case "button_danger":
                Button(c, Plank, Bad.Scale(80), highlight: true);
                break;
            case "button_danger_hover":
                Button(c, AlarmRed.Shift(20), Bad, highlight: true);
                break;
            case "tab":
                Tab(c, Walnut.Shift(6), Brass.Scale(85), pressed: false);
                break;
            case "tab_pressed":
                Tab(c, Plank.Shift(10), Gold, pressed: true);
                break;
            case "card":
                Inset(c, Walnut.Shift(4), Brass.Scale(85));
                break;
            case "card_hover":
                Inset(c, WalnutLight.Shift(6), GoldLight);
                break;
            case "card_chosen":
                Inset(c, WalnutLight.Shift(6), GoldLight);
                Border(c, 1, GoldLight);
                break;
            case "slot":
                Inset(c, new Rgba(0x1E, 0x14, 0x0D, 210), Brass.Scale(70));
                break;
            case "slot_low":
                Inset(c, new Rgba(0x3A, 0x26, 0x0C, 225), Warn);
                break;
            case "slot_none":
                Inset(c, new Rgba(0x3E, 0x14, 0x10, 230), Bad);
                Border(c, 1, Bad);
                break;
            case "bar_bg":
                Inset(c, new Rgba(0x10, 0x0A, 0x06, 200), Brass.Scale(60));
                break;
            case "bar_good":
                Bar(c, Good);
                break;
            case "bar_warn":
                Bar(c, Warn);
                break;
            case "bar_bad":
                Bar(c, Bad);
                break;
            case "field":
                Inset(c, new Rgba(0x1A, 0x11, 0x0B, 235), Brass);
                break;
            case "divider":
                Divider(c);
                break;
            case "cursor_gauntlet":
                Cursor(c, Steel, SteelDark, cuff: Brass);
                break;
            case "cursor_hand":
                Cursor(c, GoldLight, Gold.Scale(70), cuff: Burnt);
                break;
            case "seal_threat":
                Seal(c, Rgba.Hex(0x9A2A20), 0);
                break;
            case "seal_good":
                Seal(c, Rgba.Hex(0x4E7A34), 1);
                break;
            case "seal_diplomacy":
                Seal(c, Rgba.Hex(0x3E5E8E), 2);
                break;
            case "horn":
                Horn(c);
                break;
            case "arrow":
                Arrow(c);
                break;
            case "mark_sword":
                Sword(c);
                break;
            case "mark_crown":
                Crown(c);
                break;
            case "mark_cross":
                GraveCross(c);
                break;
            case "mark_sack":
                Sack(c);
                break;
            case "mark_fire":
                Flame(c);
                break;
            case var gear when gear.StartsWith(UiAtlasLayout.GearPrefix, StringComparison.Ordinal):
                Gear(c, gear[UiAtlasLayout.GearPrefix.Length..]); // wave 5a: the hero's gear
                break;
            case var banner when banner.StartsWith("banner_", StringComparison.Ordinal):
                Banner(c, int.Parse(banner["banner_".Length..], System.Globalization.CultureInfo.InvariantCulture));
                break;
            default:
                throw new InvalidOperationException($"UiArt has no drawing for '{id}'.");
        }

        return c;
    }

    // Wood grain: streaks along the rows, a few knots; deterministic per pixel.
    private static Rgba Grain(Rgba wood, int x, int y)
    {
        uint row = TileArt.Hash(7, (uint)y, (uint)(x / 5));
        int shade = (int)(row % 7) - 3;
        if (TileArt.Hash(11, (uint)x, (uint)y) % 29 == 0)
        {
            shade -= 5;
        }

        return wood.Shift(shade * 2);
    }

    // A walnut panel: grained fill, dark outline, a brass rim inside it, a shadow line, and brass rivets in the corners.
    private static void Frame(Canvas c, Rgba wood, Rgba rim, bool rivets)
    {
        int w = c.Width;
        int h = c.Height;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                c.Set(x, y, Grain(wood, x, y));
            }
        }

        Border(c, 0, Outline);
        Border(c, 1, rim);
        Border(c, 2, wood.Scale(70));
        c.Set(1, 1, rim.Shift(40));
        if (rivets)
        {
            foreach ((int x, int y) in new[] { (3, 3), (w - 5, 3), (3, h - 5), (w - 5, h - 5) })
            {
                c.FillRect(x, y, 2, 2, Gold);
                c.Set(x, y, GoldLight);
                c.Set(x + 1, y + 1, Burnt);
            }
        }
    }

    // A sunken box: a dark line top and left, a light one bottom and right, a rim colour round it.
    private static void Inset(Canvas c, Rgba fill, Rgba rim)
    {
        int w = c.Width;
        int h = c.Height;
        c.FillRect(0, 0, w, h, fill);
        Border(c, 0, rim);
        Rgba shadow = Outline with { A = Math.Max(fill.A, (byte)200) };
        for (int x = 1; x < w - 1; x++)
        {
            c.Set(x, 1, shadow);
        }

        for (int y = 1; y < h - 1; y++)
        {
            c.Set(1, y, shadow);
        }
    }

    // A raised plank button: grained fill, outline, rim, a top highlight when raised.
    private static void Button(Canvas c, Rgba fill, Rgba rim, bool highlight)
    {
        int w = c.Width;
        int h = c.Height;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                c.Set(x, y, Grain(fill, x, y));
            }
        }

        Border(c, 0, Outline);
        Border(c, 1, rim);
        if (highlight)
        {
            for (int x = 2; x < w - 2; x++)
            {
                c.Set(x, 2, fill.Shift(26));
                c.Set(x, h - 3, fill.Scale(70));
            }
        }
        else
        {
            for (int x = 2; x < w - 2; x++)
            {
                c.Set(x, 2, fill.Scale(60));
            }
        }
    }

    // A tab: a button whose bottom edge is open; the pressed one has a gold line on top.
    private static void Tab(Canvas c, Rgba fill, Rgba rim, bool pressed)
    {
        Button(c, fill, rim, highlight: !pressed);
        int w = c.Width;
        int h = c.Height;
        for (int x = 1; x < w - 1; x++)
        {
            c.Set(x, h - 1, rim);
            c.Set(x, h - 2, Grain(fill, x, h - 2));
        }

        if (pressed)
        {
            c.FillRect(2, 2, w - 4, 2, GoldLight);
        }
    }

    // A progress fill: the colour with a light top line and a dark bottom line.
    private static void Bar(Canvas c, Rgba fill)
    {
        int w = c.Width;
        int h = c.Height;
        c.FillRect(0, 0, w, h, fill);
        for (int x = 0; x < w; x++)
        {
            c.Set(x, 0, fill.Shift(40));
            c.Set(x, 1, fill.Shift(18));
            c.Set(x, h - 1, fill.Scale(60));
        }

        Border(c, 0, fill.Scale(45));
    }

    // The top bar's tapestry: a woven red ground, a gold line on top, a band of gold diamonds and a fringe at the bottom.
    // The diamonds repeat every 8 art pixels, so the tiled edge has no seam.
    private static void Tapestry(Canvas c)
    {
        int w = c.Width;
        int h = c.Height;
        int band = h - 9;
        for (int y = 0; y < h - 3; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Rgba weave = ((x + y) & 1) == 0 ? TapestryRed : TapestryRed.Shift(-8);
                c.Set(x, y, weave);
            }
        }

        for (int x = 0; x < w; x++)
        {
            c.Set(x, 0, Outline);
            c.Set(x, 1, TapestryDark);
            c.Set(x, 2, Gold);
            c.Set(x, band - 1, Gold);
            c.Set(x, band + 6, Gold);
            for (int y = band; y < band + 6; y++)
            {
                c.Set(x, y, TapestryDark);
            }

            // Diamond centred at x = 4 (mod 8), two pixels high each side.
            int dx = Math.Abs((x % 8) - 4);
            for (int dy = -2; dy <= 2; dy++)
            {
                if (dx + Math.Abs(dy) <= 2)
                {
                    c.Set(x, band + 3 + dy, dx + Math.Abs(dy) == 2 ? Gold : GoldLight);
                }
            }

            // The fringe: threads on even columns, two lengths.
            if ((x & 1) == 0)
            {
                c.Set(x, h - 3, Gold.Scale(80));
                c.Set(x, h - 2, Gold.Scale(70));
                if ((x & 3) == 0)
                {
                    c.Set(x, h - 1, Gold.Scale(60));
                }
            }
        }
    }

    // A parchment sheet: fibres, a darker burnt rim with a ragged outer edge, an optional ink rule `rule` pixels inside.
    private static void Sheet(Canvas c, int rule)
    {
        int w = c.Width;
        int h = c.Height;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int edge = Math.Min(Math.Min(x, y), Math.Min(w - 1 - x, h - 1 - y));
                uint n = TileArt.Hash(23, (uint)x, (uint)y);
                if (edge == 0 && n % 3 == 0)
                {
                    continue; // ragged edge
                }

                Rgba paper = Parchment.Shift((int)(n % 9) - 4);
                if (TileArt.Hash(31, (uint)(x / 3), (uint)y) % 11 == 0)
                {
                    paper = paper.Shift(-6); // a fibre
                }

                paper = edge switch
                {
                    0 => Burnt,
                    1 => InkBrown,
                    2 => ParchmentDark,
                    3 => Mix(ParchmentDark, paper),
                    _ => paper,
                };
                c.Set(x, y, paper);
            }
        }

        if (rule > 0)
        {
            Border(c, rule, InkBrown.Shift(10));
            Border(c, rule + 2, InkBrown.Shift(40));
            foreach ((int x, int y) in new[] { (rule, rule), (w - 1 - rule, rule), (rule, h - 1 - rule), (w - 1 - rule, h - 1 - rule) })
            {
                c.FillRect(x - 1, y - 1, 3, 3, Burnt);
                c.Set(x, y, Gold);
            }
        }
    }

    // A tooltip scroll: a parchment strip between two wooden rollers with brass caps.
    private static void Scroll(Canvas c)
    {
        int w = c.Width;
        int h = c.Height;
        var paper = new Canvas(w - 6, h - 2);
        Sheet(paper, rule: 0);
        for (int y = 0; y < paper.Height; y++)
        {
            for (int x = 0; x < paper.Width; x++)
            {
                c.Set(x + 3, y + 1, paper.Get(x, y));
            }
        }

        foreach (int x0 in new[] { 0, w - 4 })
        {
            c.FillRect(x0, 0, 4, h, Plank);
            c.FillRect(x0, 0, 1, h, Outline);
            c.FillRect(x0 + 3, 0, 1, h, Outline);
            c.FillRect(x0 + 1, 1, 1, h - 2, Plank.Shift(24));
            c.FillRect(x0, 0, 4, 1, Gold);
            c.FillRect(x0, h - 1, 4, 1, Gold);
        }
    }

    // A thin brass rule with a diamond at each end (the middle tiles).
    private static void Divider(Canvas c)
    {
        int w = c.Width;
        for (int x = 0; x < w; x++)
        {
            c.Set(x, 1, Brass);
            c.Set(x, 2, Outline);
        }

        foreach (int cx in new[] { 2, w - 3 })
        {
            c.Set(cx, 0, GoldLight);
            c.Set(cx - 1, 1, Gold);
            c.Set(cx + 1, 1, Gold);
            c.Set(cx, 1, GoldLight);
            c.Set(cx, 2, Gold);
        }
    }

    // The pointer: an arrow-shaped plate glove with a cuff band; hot spot at (0, 0).
    private static void Cursor(Canvas c, Rgba plate, Rgba shade, Rgba cuff)
    {
        Pt[] arrow = [new(0, 0), new(0, 12), new(3, 9), new(6, 15), new(9, 14), new(6, 8), new(10, 8)];
        c.FillPolygon(arrow, plate);
        // Plate joints: two darker lines across the glove.
        c.Line(1, 4, 4, 7, shade);
        c.Line(1, 7, 3, 9, shade);
        c.Line(5, 11, 7, 10, cuff);
        c.Line(6, 12, 8, 11, cuff);
        c.Outline(arrow, Outline);
        c.Set(1, 2, plate.Shift(50));
        c.Set(1, 3, plate.Shift(40));
    }

    // A wax seal: a threat is a red triangle, good news a green circle, diplomacy a blue square (shape, not only colour).
    private static void Seal(Canvas c, Rgba wax, int shape)
    {
        Rgba dark = wax.Scale(60);
        Rgba light = wax.Shift(40);
        switch (shape)
        {
            case 0:
                Pt[] triangle = [new(8, 1), new(15, 14), new(1, 14)];
                c.FillPolygon(triangle, wax);
                c.Outline(triangle, dark);
                c.FillRect(7, 5, 2, 5, light); // "!"
                c.FillRect(7, 11, 2, 2, light);
                break;
            case 1:
                c.FillEllipse(1, 1, 14, 14, dark);
                c.FillEllipse(2, 2, 12, 12, wax);
                c.Line(8, 4, 8, 11, light); // a sprout
                c.Line(8, 7, 5, 5, light);
                c.Line(8, 8, 11, 6, light);
                break;
            default:
                c.FillRect(2, 2, 12, 12, dark);
                c.FillRect(3, 3, 10, 10, wax);
                c.Line(5, 8, 11, 8, light); // two hands
                c.Line(8, 5, 8, 11, light);
                break;
        }

        // Drips of wax under the seal.
        c.Set(4, 15, dark);
        c.Set(11, 15, dark);
        c.Set(3, 3, light);
    }

    // The herald's horn: an ivory horn curving up to the right with a brass band and mouthpiece.
    private static void Horn(Canvas c)
    {
        Rgba ivory = Rgba.Hex(0xE6D6AE);
        Pt[] body = [new(1, 11), new(4, 13), new(9, 12), new(13, 8), new(15, 3), new(12, 2), new(10, 6), new(6, 9), new(2, 9)];
        c.FillPolygon(body, ivory);
        c.Outline(body, Outline);
        c.Line(10, 4, 12, 9, Gold);
        c.Line(11, 3, 13, 8, Gold);
        c.FillRect(0, 9, 2, 3, Brass);
        c.Line(3, 10, 8, 10, ivory.Scale(80));
    }

    // Wave 2b: a squad's banner (12×20): a pole with a brass finial, a crossbar and a swallow-tailed cloth of the squad's colour
    // (shaded on its fold side) with the squad's number in pale ink; the game draws it over the formation's bearer.
    private static void Banner(Canvas c, int number)
    {
        int rgb = UiAtlasLayout.SquadColors[Math.Clamp(number - 1, 0, UiAtlasLayout.SquadColors.Count - 1)];
        Rgba cloth = Rgba.Hex(rgb);
        c.FillRect(1, 1, 1, 19, Plank);
        c.Set(1, 0, GoldLight);
        c.Set(0, 1, Gold);
        c.Set(2, 1, Gold);
        c.FillRect(1, 2, 10, 1, Brass);
        Pt[] flag = [new(2, 3), new(11, 3), new(11, 15), new(7, 12), new(2, 15)];
        c.FillPolygon(flag, cloth);
        c.Line(3, 4, 3, 13, cloth.Scale(80));
        c.Line(10, 4, 10, 12, cloth.Scale(115));
        c.Outline(flag, Outline);
        string digit = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        BitmapFont.Draw(c, digit, 4, 5, Rgba.Hex(0x1A120C));
        c.Line(1, 19, 1, 19, Outline);
    }

    // The raid arrow, pointing right (the game turns it): a red-and-gold arrowhead with a short shaft.
    private static void Arrow(Canvas c)
    {
        Pt[] head = [new(15, 8), new(7, 1), new(7, 5), new(1, 5), new(1, 11), new(7, 11), new(7, 15)];
        c.FillPolygon(head, Rgba.Hex(0xB23A2A));
        c.Outline(head, Outline);
        c.Line(8, 3, 13, 8, GoldLight);
        c.Line(2, 6, 7, 6, Bad);
    }

    private static void Sword(Canvas c)
    {
        c.FillRect(5, 0, 2, 8, Steel);
        c.Set(5, 0, Steel.Shift(40));
        c.FillRect(2, 8, 8, 1, Gold);
        c.FillRect(5, 9, 2, 2, Burnt);
        c.Set(5, 11, Gold);
        c.Set(6, 11, Gold);
        c.Line(4, 1, 4, 7, Outline);
        c.Line(7, 1, 7, 7, Outline);
    }

    private static void Crown(Canvas c)
    {
        Pt[] crown = [new(1, 10), new(1, 3), new(4, 6), new(6, 1), new(8, 6), new(11, 3), new(11, 10)];
        c.FillPolygon(crown, Gold);
        c.Outline(crown, Burnt);
        c.FillRect(2, 8, 8, 1, GoldLight);
        c.Set(6, 7, Bad);
    }

    private static void GraveCross(Canvas c)
    {
        c.FillRect(5, 1, 2, 10, Outline.Shift(30));
        c.FillRect(2, 3, 8, 2, Outline.Shift(30));
        c.FillRect(1, 11, 10, 1, Brass);
    }

    private static void Sack(Canvas c)
    {
        c.FillEllipse(1, 3, 10, 9, Rgba.Hex(0x9C7A4A));
        c.FillRect(4, 1, 4, 3, Rgba.Hex(0x9C7A4A));
        c.FillRect(3, 3, 6, 1, Burnt);
        c.Set(4, 6, Rgba.Hex(0xBFA06C));
    }

    private static void Flame(Canvas c)
    {
        Pt[] flame = [new(6, 0), new(10, 6), new(9, 11), new(3, 11), new(2, 6), new(4, 4)];
        c.FillPolygon(flame, Rgba.Hex(0xE07A2A));
        Pt[] core = [new(6, 4), new(8, 8), new(7, 11), new(5, 11), new(4, 8)];
        c.FillPolygon(core, GoldLight);
    }

    // A one-pixel rectangle `inset` pixels inside the canvas edge.
    private static void Border(Canvas c, int inset, Rgba color)
    {
        int w = c.Width;
        int h = c.Height;
        for (int x = inset; x < w - inset; x++)
        {
            c.Set(x, inset, color);
            c.Set(x, h - 1 - inset, color);
        }

        for (int y = inset; y < h - inset; y++)
        {
            c.Set(inset, y, color);
            c.Set(w - 1 - inset, y, color);
        }
    }

    // Lowers the alpha of every drawn pixel to `alpha`.
    private static void Fade(Canvas c, byte alpha)
    {
        for (int y = 0; y < c.Height; y++)
        {
            for (int x = 0; x < c.Width; x++)
            {
                Rgba p = c.Get(x, y);
                if (p.A > alpha)
                {
                    c.Set(x, y, p with { A = alpha });
                }
            }
        }
    }

    private static Rgba Mix(Rgba a, Rgba b) => new((byte)((a.R + b.R) / 2), (byte)((a.G + b.G) / 2), (byte)((a.B + b.B) / 2), (byte)((a.A + b.A) / 2));
}
