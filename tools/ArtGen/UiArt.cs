using Game.Ui;

namespace ArtGen;

/// <summary>
/// The interface atlases <c>src/Game/art/atlas_ui_&lt;style&gt;.png</c>, one per interface style (UI v2 wave 1, FINAL-SPEC §4):
/// «Хрусталь и золото» (dark glass, gold hairlines and corner ticks) and «Пергамент и чернила» (paper with leather corners, a
/// tooled leather bar, wax buttons). The frames (<see cref="UiPiece.Fine"/>: panels, sheets, the HUD, buttons, tabs, cards,
/// tiles, slots, bars, fields, key caps, badges, the dock's buttons, check boxes and toggles) are drawn at the atlas's density
/// with anti-aliased rounded rectangles in the colours of <c>data/ui/theme.json</c> (<see cref="UiPalette"/>); the pictures
/// (cursors, wax seals, the herald's horn, the raid arrow, the chronicle's margin marks, the squads' banners, the hero's gear) are
/// pixel art drawn at art size and enlarged ×4. Places and 9-slice margins come from <see cref="UiAtlasLayout"/>, which the game
/// reads too. Deterministic: noise comes from <see cref="TileArt.Hash"/>, never from a random generator.
/// </summary>
public static partial class UiArt
{
    private static readonly Rgba Outline = Rgba.Hex(0x140D08);
    private static readonly Rgba Plank = Rgba.Hex(0x4A3423);
    private static readonly Rgba Brass = Rgba.Hex(0x7A5A34);
    private static readonly Rgba Gold = Rgba.Hex(0xC8963A);
    private static readonly Rgba GoldLight = Rgba.Hex(0xE8C070);
    private static readonly Rgba Burnt = Rgba.Hex(0x5A3A1A);
    private static readonly Rgba Good = Rgba.Hex(0x8FBF5A);
    private static readonly Rgba Bad = Rgba.Hex(0xE8806A);
    private static readonly Rgba Steel = Rgba.Hex(0xB8BCC4);
    private static readonly Rgba SteelDark = Rgba.Hex(0x6E747E);

    /// <summary>Repo-relative path of the atlas of <paramref name="style"/>.</summary>
    public static string AtlasPath(string style) => "src/Game/" + UiAtlasLayout.ResourcePath(style);

    /// <summary>Draws the whole atlas of <paramref name="style"/>.</summary>
    public static Canvas Generate(string style)
    {
        UiPalette palette = UiPalette.Load(style);
        var atlas = new Canvas(UiAtlasLayout.Width, UiAtlasLayout.Height);
        foreach (UiPiece piece in UiAtlasLayout.Pieces)
        {
            if (piece.Fine)
            {
                var fine = new Canvas(piece.Width, piece.Height);
                DrawFine(palette, piece.Id, fine);
                atlas.Blit(fine, 0, 0, piece.Width, piece.Height, piece.X, piece.Y);
                continue;
            }

            Canvas art = Draw(palette, piece.Id, piece.Width / UiAtlasLayout.Scale, piece.Height / UiAtlasLayout.Scale);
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

    /// <summary>The PNG bytes of the atlas of <paramref name="style"/>.</summary>
    public static byte[] Png(string style) => PngWriter.Encode(Generate(style));

    // One pixel-art piece at art size.
    private static Canvas Draw(UiPalette p, string id, int w, int h)
    {
        var c = new Canvas(w, h);
        switch (id)
        {
            case "cursor_arrow":
                if (p.Parchment)
                {
                    Cursor(c, Rgba.Hex(0xF2E8D0), Rgba.Hex(0xB89B68), cuff: Rgba.Hex(0x8E2D21), Rgba.Hex(0x24150B));
                }
                else
                {
                    Cursor(c, Rgba.Hex(0x1B2029), Rgba.Hex(0x3A4252), cuff: Rgba.Hex(0xD9B35C), Rgba.Hex(0xF0D48A));
                }

                break;
            case "cursor_hand":
                if (p.Parchment)
                {
                    Cursor(c, Rgba.Hex(0xF2D68E), Rgba.Hex(0xC9A052), cuff: Rgba.Hex(0x5A3A1A), Rgba.Hex(0x24150B));
                }
                else
                {
                    Cursor(c, Rgba.Hex(0xF0D48A), Rgba.Hex(0xB48D3E), cuff: Rgba.Hex(0x1B1508), Rgba.Hex(0x06080C));
                }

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
            case "mark_hammer":
                Hammer(c);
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

    // The pointer of the style: an arrow with a cuff band and a rim that reads over any world; hot spot at (0, 0).
    private static void Cursor(Canvas c, Rgba fill, Rgba shade, Rgba cuff, Rgba rim)
    {
        Pt[] arrow = [new(0, 0), new(0, 12), new(3, 9), new(6, 15), new(9, 14), new(6, 8), new(10, 8)];
        c.FillPolygon(arrow, fill);
        c.Line(1, 4, 4, 7, shade);
        c.Line(1, 7, 3, 9, shade);
        c.Line(5, 11, 7, 10, cuff);
        c.Line(6, 12, 8, 11, cuff);
        c.Outline(arrow, rim);
        c.Set(1, 2, fill.Shift(50));
        c.Set(1, 3, fill.Shift(40));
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

    // The builder's hammer (a siege engine built, a hut razed): a steel head with a light top and a dark rim over a wooden handle.
    private static void Hammer(Canvas c)
    {
        c.FillRect(5, 5, 2, 7, Rgba.Hex(0x9C7A4A));
        c.Set(5, 11, Burnt);
        c.Set(6, 11, Burnt);
        c.FillRect(2, 1, 8, 3, Steel);
        c.FillRect(2, 1, 8, 1, Steel.Shift(40));
        c.Line(1, 1, 1, 3, Outline);
        c.Line(10, 1, 10, 3, Outline);
        c.Line(2, 4, 9, 4, Outline);
    }

    private static void Flame(Canvas c)
    {
        Pt[] flame = [new(6, 0), new(10, 6), new(9, 11), new(3, 11), new(2, 6), new(4, 4)];
        c.FillPolygon(flame, Rgba.Hex(0xE07A2A));
        Pt[] core = [new(6, 4), new(8, 8), new(7, 11), new(5, 11), new(4, 8)];
        c.FillPolygon(core, GoldLight);
    }
}
