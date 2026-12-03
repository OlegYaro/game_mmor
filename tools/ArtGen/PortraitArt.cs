using Game.Ui;
using static ArtGen.Ramps;
using static ArtGen.Shape;

namespace ArtGen;

/// <summary>
/// Resident portraits (UI v2 wave 2, FINAL-SPEC §6): a 24×24 bust per entry of <see cref="PortraitAtlasLayout"/>, drawn with the
/// mockup rasteriser (<see cref="Pix"/>) and laid out ×4 in <c>src/Game/art/atlas_portraits.png</c>. The 23 named faces are the
/// mockup's (<c>docs/ui-redesign/v2/shared/sprites.js</c>, <c>PEOPLE</c>); the generated ones keep their profession's dress and
/// vary skin, hair, hair style and beard by their number. Deterministic: no random generator.
/// </summary>
public static class PortraitArt
{
    /// <summary>Repo-relative path of the atlas.</summary>
    public const string AtlasPath = "src/Game/" + PortraitAtlasLayout.ResourcePath;

    private static readonly Rgba Eye = Rgba.Hex(0x24160e);
    private static readonly Rgba EyeWhite = Rgba.Hex(0xf6f0e4);

    private static readonly Dictionary<string, Look> Named = new(StringComparer.Ordinal)
    {
        ["cedric"] = new() { Hair = HairBlack, Beard = "full", Hat = "bandana", HatC = Red, Cloth = Slate, Top = "apron", Soot = true },
        ["hale"] = new() { Hair = HairRed, Beard = "full", Hat = "beanie", HatC = Leaf, Cloth = Red, Top = "plaid" },
        ["varek"] = new() { Skin = SkinT, Beard = "goatee", Hat = "beanie", HatC = Navy, Cloth = Green, Top = "plaid", Scar = true },
        ["maren"] = new() { Hair = HairBlond, Beard = "stubble", Cloth = Blue, Top = "plaid" },
        ["emmett"] = new() { Skin = SkinT, Hair = HairGrey, Beard = "mustache", Hat = "straw", HatC = Red, Cloth = Linen, Top = "shirt", Old = true },
        ["nolan"] = new() { Hair = HairBlond, Beard = "stubble", Hat = "straw", HatC = Blue, Cloth = Linen, Top = "shirt" },
        ["petra"] = new() { Hair = HairRed, Hs = "kerch", Fem = true, Hat = "kerch", HatC = White, Cloth = Linen, Top = "miller" },
        ["fenna"] = new() { Hair = HairBlond, Hs = "braid", Fem = true, Hat = "cap", HatC = White, Cloth = Sack, Top = "miller" },
        ["gwen"] = new() { Skin = SkinT, Hair = HairBlack, Hs = "bun", Fem = true, Hat = "goggles", Cloth = Slate, Top = "apron", Soot = true },
        ["orla"] = new() { Hs = "short", Fem = true, Hat = "cap", HatC = Stone, Cloth = Stone, Top = "apron" },
        ["brina"] = new() { Hair = HairBlond, Hs = "long", Fem = true, Hat = "hood", HatC = Green, Cloth = Green, Top = "robe" },
        ["delia"] = new() { Skin = SkinT, Hs = "long", Fem = true, Hat = "bandage", Cloth = Cloth, Top = "patched" },
        ["edric"] = new() { Beard = "mustache", Hat = "helmet", Plume = true, Cloth = Iron, Top = "mail", Tabard = Blue },
        ["garrick"] = new() { Skin = SkinT, Hair = HairGrey, Beard = "full", Hat = "helmet", Cloth = Iron, Top = "mail", Tabard = Blue, Old = true },
        ["tobin"] = new() { Hair = HairBlond, Hat = "helmet", Cloth = Iron, Top = "mail", Tabard = Blue },
        ["silas"] = new() { Skin = SkinD, Hair = HairBlack, Beard = "goatee", Hat = "helmet", Cloth = Iron, Top = "mail", Tabard = Blue },
        ["wistan"] = new() { Beard = "stubble", Hat = "feather", HatC = Olive, Cloth = Green, Top = "quiver" },
        ["rowen"] = new() { Skin = SkinT, Hair = HairRed, Hat = "feather", HatC = Green, Cloth = Olive, Top = "quiver" },
        ["joren"] = new() { Skin = SkinD, Hair = HairBlack, Beard = "mustache", Hat = "feather", HatC = Olive, Cloth = Green, Top = "quiver" },
        ["alden"] = new() { Hs = "curly", Beard = "stubble", Cloth = Cloth, Top = "patched" },
        ["kira"] = new() { Hair = HairBlack, Hs = "long", Fem = true, Hat = "hood", HatC = Wine, Cloth = Cloth, Top = "cloak", Cloak = Wine },
        ["builder"] = new() { Skin = SkinT, Beard = "mustache", Hat = "cap", HatC = Amber, Cloth = Cloth, Top = "vest" },
        ["hero"] = new() { Beard = "full", Hat = "crown", Cloth = Iron, Top = "hero" },
    };

    // The dress of each profession for the generated faces: hat, its colour, clothes, top.
    private static readonly Dictionary<string, Look> Dress = new(StringComparer.Ordinal)
    {
        ["builder"] = new() { Hat = "cap", HatC = Amber, Cloth = Cloth, Top = "vest" },
        ["lumberjack"] = new() { Hat = "beanie", HatC = Red, Cloth = Wine, Top = "plaid" },
        ["stonemason"] = new() { Hat = "brim", HatC = Slate, Cloth = Stone, Top = "apron" },
        ["miner"] = new() { Hat = "lamp", HatC = Leather, Cloth = Slate, Top = "apron", Soot = true },
        ["farmer"] = new() { Hat = "straw", HatC = Green, Cloth = Linen, Top = "shirt" },
        ["hunter"] = new() { Hat = "fur", Cloth = Olive, Top = "cloak", Cloak = Leather },
        ["guard"] = new() { Hat = "helmet", Cloth = Iron, Top = "mail", Tabard = Blue },
        ["armorer"] = new() { Hat = "headband", HatC = Leather, Cloth = Iron, Top = "smith", Soot = true },
        ["archer"] = new() { Hat = "feather", HatC = Green, Cloth = Olive, Top = "quiver" },
        ["rider"] = new() { Hat = "helmet", Plume = true, Cloth = Iron, Top = "cloak", Cloak = Navy },
        ["craftsman"] = new() { Hat = "cap", HatC = White, Cloth = Sack, Top = "miller" },
        ["blacksmith"] = new() { Hat = "bandana", HatC = Wine, Cloth = Slate, Top = "apron", Soot = true },
        ["healer"] = new() { Hat = "hood", HatC = Teal, Cloth = Green, Top = "robe" },
        [PortraitAtlasLayout.NoProfession] = new() { Cloth = Cloth, Top = "patched" },
    };

    private static readonly Ramp[] Skins = [Skin, SkinT, SkinD, Skin, SkinT];
    private static readonly Ramp[] MenHair = [HairBrown, HairBlack, HairBlond, HairRed, HairBrown, HairGrey];
    private static readonly Ramp[] WomenHair = [HairBrown, HairBlond, HairBlack, HairRed];
    private static readonly string?[] Beards = ["full", null, "mustache", "stubble", "goatee"];
    private static readonly string[] MenStyles = ["short", "curly", "short", "bald"];
    private static readonly string[] WomenStyles = ["long", "braid", "bun", "long"];

    /// <summary>Draws the whole atlas.</summary>
    public static Canvas Generate()
    {
        var atlas = new Canvas(PortraitAtlasLayout.Width, PortraitAtlasLayout.Height);
        foreach (PortraitEntry e in PortraitAtlasLayout.Entries)
        {
            Canvas face = Draw(e.Id).ToCanvas();
            int ox = PortraitAtlasLayout.CellX(e.Id), oy = PortraitAtlasLayout.CellY(e.Id);
            for (int y = 0; y < PortraitAtlasLayout.Cell; y++)
            {
                for (int x = 0; x < PortraitAtlasLayout.Cell; x++)
                {
                    atlas.Set(ox + x, oy + y, face.Get(x / PortraitAtlasLayout.Scale, y / PortraitAtlasLayout.Scale));
                }
            }
        }

        return atlas;
    }

    /// <summary>The PNG bytes of the atlas.</summary>
    public static byte[] Png() => PngWriter.Encode(Generate());

    /// <summary>The finished 24×24 portrait <paramref name="id"/> (an entry of <see cref="PortraitAtlasLayout"/>).</summary>
    public static Pix Draw(string id)
    {
        var g = new Pix(PortraitAtlasLayout.Logical, PortraitAtlasLayout.Logical);
        Person(g, LookOf(PortraitAtlasLayout.Entry(id)));
        return g.Outline();
    }

    /// <summary>What portrait <paramref name="e"/> wears and looks like.</summary>
    private static Look LookOf(PortraitEntry e)
    {
        if (Named.TryGetValue(e.Id, out Look? named))
        {
            return named;
        }

        // {profession}_{n}: the profession's dress on a face chosen by n and the profession's place in the table.
        int n = int.Parse(e.Id[(e.Id.LastIndexOf('_') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        int p = Dress.Keys.ToList().IndexOf(e.Profession);
        Look d = Dress[e.Profession];
        int v = n + (3 * p);
        bool old = !e.Feminine && v % 5 == 4;
        Ramp hair = e.Feminine ? WomenHair[v % WomenHair.Length] : old ? HairGrey : MenHair[v % MenHair.Length];
        string? hs = e.Feminine ? WomenStyles[(n + p) % WomenStyles.Length] : MenStyles[(n + (2 * p)) % MenStyles.Length];
        return d with
        {
            Skin = Skins[(n + (2 * p)) % Skins.Length],
            Hair = hair,
            Hs = d.Hat == "kerch" ? "kerch" : hs,
            Beard = e.Feminine ? null : Beards[(v + 1) % Beards.Length],
            Fem = e.Feminine,
            Old = old,
            Scar = !e.Feminine && v % 7 == 3,
        };
    }

    private static void Person(Pix g, Look o)
    {
        Ramp s = o.Skin, h = o.Hair;
        double rx = o.Fem ? 4.9 : 5.3, ry = o.Fem ? 5.8 : 6.1;
        Shape faceWindow = P(7.2, 8.3, 9.2, 7.4, 11, 8, 12, 7.4, 13, 8, 14.8, 7.4, 16.8, 8.3, 17.2, 19, 6.8, 19);

        // Back hair.
        if (o.Hs is "long" or "braid" or "kerch")
        {
            g.F(Or(P(5.6, 8.6, 18.4, 8.6, 19, 18.6, 5, 18.6), E(12, 9.6, 6.4, 6.6)), h, b: -0.12);
        }

        Clothes(g, o, s);

        // Neck and ears.
        g.F(R(9.6, 14.4, 4.8, 4.2), s, tone: 0, dz: 0);
        g.Ps(s, 2, 10, 17, 11, 17);
        g.F(E(6.7, 11.4, 1.3, 1.8), s);
        g.F(E(17.3, 11.4, 1.3, 1.8), s, b: -0.12);

        // Head, eyes, brows, nose and mouth.
        g.F(E(12, 10.6, rx, ry), s, ol: true, dz: 0.1);
        const int ey = 11;
        g.P(9, ey, EyeWhite).P(10, ey, Eye).P(13, ey, Eye).P(14, ey, EyeWhite);
        g.P(10, ey - 1, Pix.Mix(s[1], Eye, 0.4)).P(13, ey - 1, Pix.Mix(s[1], Eye, 0.4));
        if (o.Fem)
        {
            g.P(8, ey - 1, Eye).P(15, ey - 1, Eye);
        }

        Rgba brow = ReferenceEquals(h, HairGrey) ? h[2] : h[1];
        g.P(9, ey - 2, brow).P(10, ey - 2, brow).P(13, ey - 2, brow).P(14, ey - 2, brow);
        g.P(11, 13, s[3]).P(12, 13, s[1]).P(12, 12, s[2]);
        Rgba lip = o.Fem ? Rgba.Hex(0xb0463e) : Pix.Mix(s[1], Rgba.Hex(0x6a2418), 0.45);
        g.P(11, 14, lip).P(12, 14, lip).P(10, 14, s[1]).P(13, 14, s[1]);
        if (o.Fem)
        {
            Rgba under = Pix.Mix(s[2], Rgba.Hex(0xc06050), 0.25);
            g.P(11, 15, under).P(12, 15, under);
        }

        Rgba blush = Pix.Mix(s[2], Rgba.Hex(0xe0705c), 0.32);
        g.P(8, 13, blush).P(15, 13, blush);
        if (o.Old)
        {
            g.P(8, 12, s[1]).P(15, 12, s[1]).P(9, 15, s[1]).P(14, 15, s[1]);
        }

        Beard(g, o, s, h);

        // Front hair, unless a helmet or hood covers it.
        string hs = o.Hs ?? "short";
        if (hs != "bald" && o.Hat is not ("helmet" or "hood" or "fur"))
        {
            Shape cap = Cut(E(12, 9.5, 6, 6.2), faceWindow);
            if (hs is "short" or "bun")
            {
                cap = And(cap, Hp((_, y) => y < 12.2));
            }

            if (hs == "curly")
            {
                cap = Or(cap, E(7.2, 6, 2, 2), E(12, 4, 2.4, 2), E(16.8, 6, 2, 2));
            }

            g.F(cap, h, ol: true);
            g.Ps(h, 4, 9, 5, 10, 5, 11, 4);
            if (hs == "bun")
            {
                g.F(E(12, 3.2, 2.4, 2), h, ol: true);
            }

            if (hs == "braid")
            {
                g.F(Or(E(18, 15, 1.4, 1.6), E(18.4, 17.6, 1.3, 1.5), E(18.6, 20, 1.2, 1.4)), h, ol: true);
                g.Ps(Red, 3, 18, 21);
            }
        }
        else if (hs == "bald" && o.Hat is null)
        {
            g.Ps(s, 4, 9, 6, 10, 5, 11, 5);
        }

        Hat(g, o, h);

        if (o.Soot)
        {
            g.P(15, 12, Soot[3]).P(16, 13, Soot[2]).P(8, 15, Soot[3]);
        }

        if (o.Scar)
        {
            g.P(14, 9, s[1]).P(15, 10, s[1]).P(15, 11, s[0]);
        }
    }

    private static void Beard(Pix g, Look o, Ramp s, Ramp h)
    {
        switch (o.Beard)
        {
            case "full":
                g.F(P(6.8, 10.6, 7.4, 14.4, 9.2, 17, 12, 18, 14.8, 17, 16.6, 14.4, 17.2, 10.6, 16.2, 12.8, 14.8, 13.6, 9.2, 13.6, 7.8, 12.8), h, olDown: true);
                g.P(11, 14, Rgba.Hex(0x3a1c12)).P(12, 14, Rgba.Hex(0x3a1c12)).P(10, 13, h[2]).P(13, 13, h[2]).P(11, 13, h[3]);
                break;
            case "mustache":
                g.Ps(h, 2, 10, 13, 11, 13, 12, 13, 13, 13);
                g.Ps(h, 1, 9, 14, 14, 14);
                g.P(11, 13, h[3]);
                break;
            case "goatee":
                g.Ps(h, 2, 10, 13, 11, 13, 12, 13, 13, 13, 11, 15, 12, 15, 11, 16, 12, 16);
                g.P(12, 16, h[1]);
                break;
            case "stubble":
                Rgba st = Pix.Mix(s[1], h[1], 0.45);
                foreach ((int x, int y) in new[] { (8, 14), (9, 15), (10, 16), (13, 16), (14, 15), (15, 14), (11, 16), (12, 16) })
                {
                    g.P(x, y, st);
                }

                break;
        }
    }

    private static Shape Torso() => P(-0.4, 24.4, 0.8, 20.2, 3.8, 18.2, 8.4, 17.2, 15.6, 17.2, 20.2, 18.2, 23.2, 20.2, 24.4, 24.4);

    private static void Clothes(Pix g, Look o, Ramp s)
    {
        Ramp k = o.Cloth;
        string t = o.Top;
        g.F(Torso(), k, g: 0.4);
        switch (t)
        {
            case "apron":
                g.F(P(7.4, 24.4, 8, 19.2, 16, 19.2, 16.6, 24.4), Leather, ol: true);
                g.Ln(8, 19, 9, 17, Leather, 1).Ln(16, 19, 15, 17, Leather, 1);
                g.P(12, 21, Iron, 3).P(11, 21, Iron, 2);
                break;
            case "smith":
                // An armourer: a heavy leather apron with a riveted plate on the chest.
                g.F(P(6.4, 24.4, 7.2, 18.8, 16.8, 18.8, 17.6, 24.4), Leather, ol: true);
                g.Ln(7, 19, 8, 17, Leather, 1).Ln(17, 19, 16, 17, Leather, 1);
                g.F(P(9.4, 19.6, 14.6, 19.6, 14, 23, 12, 24, 10, 23), Iron, ol: true);
                g.Ps(Iron, 4, 10, 20, 11, 20).Ps(Gold, 3, 12, 22);
                break;
            case "shirt":
                g.Ln(8, 18, 8, 23, Leather, 2).Ln(16, 18, 16, 23, Leather, 1);
                g.P(8, 20, Gold, 3).P(16, 20, Gold, 2);
                break;
            case "miller":
                g.F(P(7, 24.4, 7.6, 19.6, 16.4, 19.6, 17, 24.4), White, ol: true);
                g.P(4, 21, Rgba.Hex(0xf4f0e6)).P(19, 20, Rgba.Hex(0xf4f0e6)).P(10, 22, Rgba.Hex(0xffffff));
                break;
            case "plaid":
                g.Each(Torso(), (x, y) =>
                {
                    if (x % 4 == 1 || y % 4 == 2)
                    {
                        g.Tone(x, y, 1);
                    }

                    if (x % 4 == 1 && y % 4 == 2)
                    {
                        g.Tone(x, y, 0);
                    }
                });
                break;
            case "mail":
                g.Each(Torso(), (x, y) =>
                {
                    if ((x + y) % 2 == 0)
                    {
                        g.Tone(x, y, 1);
                    }
                });
                g.F(P(8, 24.4, 8.6, 19.4, 15.4, 19.4, 16, 24.4), o.Tabard ?? Blue, ol: true);
                g.Ps(Gold, 3, 11, 21, 12, 21, 12, 22, 11, 22, 11, 20, 12, 23);
                g.F(E(3.6, 20, 3.2, 2.2), Iron, ol: true);
                g.F(E(20.4, 20, 3.2, 2.2), Iron, ol: true, b: -0.1);
                break;
            case "robe":
                g.Ln(5, 18, 15, 24, Leather, 2);
                g.F(R(13.6, 21, 3, 2.6), Leather, ol: true);
                g.P(3, 18, Leaf, 3).P(4, 17, Leaf, 2).P(2, 17, Leaf, 4);
                break;
            case "quiver":
                g.Ln(4, 18, 16, 24, Leather, 2);
                g.Ps(White, 3, 19, 15, 20, 14, 21, 15).Ps(Red, 3, 20, 16, 21, 16, 19, 16);
                g.Ln(18, 17, 20, 15, Wood, 2);
                break;
            case "cloak":
                g.F(P(-0.4, 24.4, 0.8, 19.6, 6, 17, 18, 17, 23.2, 19.6, 24.4, 24.4), o.Cloak ?? Wine);
                g.F(P(9, 17.4, 15, 17.4, 13.6, 24.4, 10.4, 24.4), k, ol: true);
                g.F(E(12, 18.4, 1.2, 1), Gold);
                break;
            case "hero":
                g.Each(Torso(), (x, y) =>
                {
                    if ((x + y) % 2 == 0)
                    {
                        g.Tone(x, y, 1);
                    }
                });
                g.F(P(-0.4, 24.4, 0.4, 19.4, 4.6, 17.6, 6.4, 24.4), Red, ol: true);
                g.F(P(24.4, 24.4, 23.6, 19.4, 19.4, 17.6, 17.6, 24.4), Red, ol: true, b: -0.1);
                g.F(E(6, 18.6, 1.4, 1.2), Gold).F(E(18, 18.6, 1.4, 1.2), Gold);
                g.Ln(7, 19, 17, 19, Gold, 2);
                break;
            case "vest":
                g.F(P(6, 24.4, 7, 18, 9.6, 17.4, 11, 24.4), Leather, ol: true);
                g.F(P(18, 24.4, 17, 18, 14.4, 17.4, 13, 24.4), Leather, ol: true, b: -0.08);
                break;
            case "patched":
                g.F(R(16, 20, 3, 3), Linen, tone: 1, ol: true);
                g.Ps(Linen, 0, 16, 20, 18, 22);
                g.F(R(4, 21, 2.6, 2.4), Green, tone: 0, ol: true);
                break;
        }

        // The collar opening.
        if (t is not ("mail" or "hero"))
        {
            g.F(P(9.6, 17.2, 14.4, 17.2, 12, 20), s, tone: 0);
        }
    }

    private static void Hat(Pix g, Look o, Ramp h)
    {
        Ramp k = o.HatC ?? Red;
        switch (o.Hat)
        {
            case "straw":
                g.F(Or(E(12, 4.6, 4.8, 3.2), R(7.2, 4.4, 9.6, 2.8)), Straw, ol: true);
                g.F(R(7.2, 5.6, 9.6, 1.4), k, tone: 1);
                g.F(E(12, 7.6, 9.6, 1.9), Straw, ol: true);
                g.Each(E(12, 4.6, 4.8, 3.2), (x, y) =>
                {
                    if ((x + y) % 3 == 0)
                    {
                        g.Tone(x, y, 1);
                    }
                });
                break;
            case "bandana":
                g.F(And(Or(R(6, 5.8, 12, 3.2), E(12, 6.2, 5.8, 2.6)), E(12, 9.4, 6.4, 6.6)), k, ol: true);
                g.F(E(18.4, 8.4, 1.3, 1.1), k, ol: true);
                g.P(19, 10, k, 2).P(20, 11, k, 1).P(18, 10, k, 1);
                g.Ps(k, 4, 9, 6, 10, 6);
                break;
            case "headband":
                // A leather band with goggles pushed up on the forehead.
                g.F(R(6, 6.6, 12, 1.6), k, tone: 1, ol: true);
                g.F(E(9.4, 6.2, 1.8, 1.5), Glass, ol: true);
                g.F(E(14.6, 6.2, 1.8, 1.5), Glass, ol: true);
                g.P(9, 6, Glass, 4).P(14, 6, Glass, 4);
                break;
            case "helmet":
                g.F(And(E(12, 9, 6.4, 6.2), Hp((_, y) => y < 9.2)), Iron, ol: true);
                g.F(R(5.6, 8, 12.8, 1.8), Iron, tone: 1, ol: true);
                g.F(R(11.4, 8.4, 1.2, 4.6), Iron, tone: 2);
                g.Ps(Iron, 4, 8, 4, 9, 4, 7, 5).Ps(Gold, 3, 7, 8, 17, 8);
                if (o.Plume)
                {
                    g.F(Or(E(12, 2, 1.6, 1.6), E(13.6, 1.4, 1.4, 1.2)), Red, ol: true);
                }

                break;
            case "hood":
                g.F(Cut(Or(E(12, 10.4, 7.4, 8.2), P(3.4, 13, 20.6, 13, 22.6, 21, 1.4, 21)), E(12, 11.6, 4.6, 5.6)), k, ol: true);
                g.Each(E(12, 4, 6, 2.4), (x, y) => g.Tone(x, y, 3));
                break;
            case "fur":
                // A hunter's fur cap with ear flaps.
                g.F(Or(R(5.2, 7.2, 2.6, 6.4), R(16.2, 7.2, 2.6, 6.4)), Fur, ol: true, b: -0.06);
                g.F(And(E(12, 7.4, 6.8, 5.4), Hp((_, y) => y < 7.6)), Fur, ol: true);
                g.F(R(5.4, 6.4, 13.2, 2), Fur, tone: 3, ol: true);
                g.Each(E(12, 7.4, 6.8, 5.4), (x, y) =>
                {
                    if (y < 6 && (x + (2 * y)) % 4 == 0)
                    {
                        g.Tone(x, y, 1);
                    }
                });
                g.Ps(Fur, 1, 6, 10, 17, 11, 6, 12, 17, 9);
                break;
            case "lamp":
                // A miner's leather skullcap with an oil lamp on a bracket, its flame burning above the brow.
                g.F(And(E(12, 8.4, 6.2, 5.6), Hp((_, y) => y < 8.6)), k, ol: true);
                g.F(R(5.8, 7.2, 12.4, 1.6), k, tone: 0, ol: true);
                g.F(R(6.6, 3.4, 3.2, 2.6), Iron, ol: true);
                g.F(E(8.2, 3.2, 1.8, 0.9), Gold, tone: 2);
                g.F(P(7.2, 3, 8.2, -0.4, 9.2, 3), Fire, tone: 2);
                g.P(8, 2, Fire, 4, true).P(8, 1, Fire, 3, true).P(5, 1, Fire, 2, true);
                g.Ps(k, 4, 12, 4, 13, 4);
                break;
            case "brim":
                // A stonemason's felt hat: a low crown with a band and a narrow brim.
                g.F(And(E(12, 6.4, 4.8, 4), Hp((_, y) => y < 7)), k, ol: true);
                g.F(R(7.2, 5, 9.6, 1.2), Leather, tone: 1);
                g.F(E(12, 7.4, 8.4, 1.4), k, ol: true, b: -0.08);
                g.Ps(k, 4, 9, 3, 10, 3, 4, 7);
                break;
            case "cap":
                g.F(E(12, 5.4, 6.4, 3.1), k, ol: true);
                g.F(R(6.4, 6.6, 11.2, 1.6), k, tone: 1, ol: true);
                g.Ps(k, 4, 9, 3, 10, 3);
                break;
            case "beanie":
                g.F(And(E(12, 8.2, 6, 5.6), Hp((_, y) => y < 8.4)), k, ol: true);
                g.F(R(6, 6.6, 12, 2), k, tone: 1, ol: true);
                for (int x = 7; x < 18; x += 2)
                {
                    g.Tone(x, 7, 0);
                }

                g.F(E(12, 2.4, 1.6, 1.4), k, ol: true);
                break;
            case "feather":
                g.F(P(6.2, 8.6, 7.6, 4.4, 12, 3, 17, 5.4, 18, 8.6), k, ol: true);
                g.Ln(15, 5, 20, 0, Red, 3).Ln(16, 5, 21, 1, Red, 2);
                break;
            case "crown":
                g.F(R(6.4, 5.8, 11.2, 2), Gold, ol: true);
                g.F(Or(P(6.6, 6, 7.4, 3, 8.6, 6), P(11, 6, 12, 2.2, 13, 6), P(15.4, 6, 16.6, 3, 17.4, 6)), Gold, ol: true);
                g.P(12, 6, Red, 3).P(8, 6, Blue, 3).P(16, 6, Blue, 3);
                break;
            case "kerch":
                g.F(And(E(12, 7.8, 6.6, 5), Hp((_, y) => y < 8.6)), k, ol: true);
                g.F(E(17.6, 9.6, 1.4, 1.2), k, ol: true);
                g.Ps(k, 4, 9, 4, 10, 4);
                break;
            case "bandage":
                g.F(And(R(6, 6.4, 12, 2.2), E(12, 9.6, 6.6, 6.6)), White, ol: true);
                g.P(14, 7, Rgba.Hex(0xb8322a)).P(15, 7, Rgba.Hex(0xd0483a));
                break;
            case "goggles":
                g.F(R(6, 6.8, 12, 1.4), Leather, tone: 1);
                g.F(E(9.6, 7, 1.6, 1.3), Glass, ol: true);
                g.F(E(14.4, 7, 1.6, 1.3), Glass, ol: true);
                break;
        }

        _ = h;
    }

    // What a face looks like and wears (the mockup's person options).
    private sealed record Look
    {
        public Ramp Skin { get; init; } = Ramps.Skin;

        public Ramp Hair { get; init; } = HairBrown;

        public string? Hs { get; init; }

        public string? Beard { get; init; }

        public string? Hat { get; init; }

        public Ramp? HatC { get; init; }

        public Ramp Cloth { get; init; } = Ramps.Cloth;

        public string Top { get; init; } = "tunic";

        public bool Fem { get; init; }

        public bool Old { get; init; }

        public bool Soot { get; init; }

        public bool Scar { get; init; }

        public bool Plume { get; init; }

        public Ramp? Tabard { get; init; }

        public Ramp? Cloak { get; init; }
    }
}
