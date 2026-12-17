using Game.Ui;

namespace ArtGen;

// UI v2 wave 1: the frames of the two interface styles (FINAL-SPEC §2, §4, §5; docs/ui-redesign/v2/styles/*/style.css), drawn at
// the atlas's density (two atlas pixels per layout pixel) with anti-aliased rounded rectangles, so a hairline stays one layout
// pixel wide at 100 %. All measures below are layout pixels of the 1920×1080 canvas; the colours are the tokens of the style
// (UiPalette) or the values the mockups' CSS gives for the same part.
public static partial class UiArt
{
    private const double D = UiAtlasLayout.Density;

    private static readonly Rgba White = new(255, 255, 255, 255);
    private static readonly Rgba Black = new(0, 0, 0, 255);

    // A rounded box in layout pixels.
    private readonly record struct Box(double X0, double Y0, double X1, double Y1, double R)
    {
        public Box Inset(double d) => new(X0 + d, Y0 + d, X1 - d, Y1 - d, Math.Max(0, R - d));

        public double Height => Y1 - Y0;
    }

    // One frame piece of the style, filling the whole canvas (atlas pixels).
    private static void DrawFine(UiPalette p, string id, Canvas c)
    {
        double w = c.Width / D;
        double h = c.Height / D;
        var all = new Box(0, 0, w, h, 0);
        switch (id)
        {
            case "panel":
                Panel(p, c, all, ticks: 12, stud: 3, corner: 12);
                break;
            case "window":
                Panel(p, c, all, ticks: 28, stud: 4, corner: 36);
                Ring(c, all.Inset(p.Parchment ? 7 : 6), 1, p.Parchment ? Rgba.Hex(0x6E502D) with { A = 70 } : Rgba.Hex(0xD9B35C) with { A = 30 });
                break;
            case "inset":
                Inset(p, c, all);
                break;
            case "alarm_panel":
                AlarmPanel(p, c, all);
                break;
            case "hud_strip":
                HudStrip(p, c, w, h);
                break;
            case "hud_panel":
                HudPanel(p, c, all);
                break;
            case "hud_alarm":
                // The urgent plate of the HUD (FINAL-SPEC §5.3, «Набег»): the bar's surface with a ring of the HUD's red.
                HudPanel(p, c, all);
                Fill(c, all.Inset(2) with { R = 3 }, p["hud.bad"] with { A = 26 });
                Ring(c, all.Inset(2) with { R = 3 }, 1, p["hud.bad"] with { A = 140 });
                break;
            case "hud_inset":
                Fill(c, all.Inset(0.5) with { R = 3 }, p["hud.well"]);
                break;
            case "parchment":
                Sheet(p, c, all, rules: 0);
                break;
            case "letter":
                Sheet(p, c, all, rules: p.Parchment ? 10 : 6);
                break;
            case "scroll":
                Tooltip(p, c, all);
                break;
            case "toast":
                Toast(p, c, all);
                break;
            case "button" or "button_hover" or "button_pressed" or "button_disabled":
                Button(p, c, all, id[6..].TrimStart('_'));
                break;
            case "button_gold" or "button_gold_hover" or "button_gold_pressed":
                Primary(p, c, all, id["button_gold".Length..].TrimStart('_'));
                break;
            case "button_danger" or "button_danger_hover":
                Danger(p, c, all, hover: id.EndsWith("hover", StringComparison.Ordinal));
                break;
            case "tab" or "tab_hover" or "tab_pressed":
                Tab(p, c, all, id[3..].TrimStart('_'));
                break;
            case "card" or "card_hover" or "card_chosen":
                Card(p, c, all, id[4..].TrimStart('_'));
                break;
            case "tile" or "tile_hover":
                Tile(p, c, all, hover: id == "tile_hover");
                break;
            case "slot" or "slot_low" or "slot_none":
                Slot(p, c, all, id[4..].TrimStart('_'));
                break;
            case "bar_bg":
                BarTrack(p, c, all);
                break;
            case "bar_good" or "bar_warn" or "bar_bad":
                BarFill(p, c, all, id[4..]);
                break;
            case "field":
                Field(p, c, all);
                break;
            case "divider":
                Divider(p, c, w, h);
                break;
            case "keycap":
                KeyCap(p, c, all);
                break;
            case "badge":
                // White under a dark ring: the theme tints it (accent, bad, muted) with the style box's modulate.
                Fill(c, all with { R = h / 2 }, p["hud.badgeRing"]);
                Fill(c, all.Inset(1.5) with { R = (h / 2) - 1.5 }, White);
                break;
            case "hud_button" or "hud_button_hover" or "hud_button_on":
                HudButton(p, c, all.Inset(0.5) with { R = 3 }, id["hud_button".Length..].TrimStart('_'));
                break;
            case "dock_button" or "dock_button_hover" or "dock_button_on":
                HudButton(p, c, all.Inset(0.5) with { R = 3 }, "dock" + id["dock_button".Length..]);
                break;
            case "check_off" or "check_on":
                Check(p, c, all, on: id == "check_on");
                break;
            case "toggle_off" or "toggle_on":
                Toggle(p, c, all, on: id == "toggle_on");
                break;
            default:
                throw new InvalidOperationException($"UiArt has no frame for '{id}'.");
        }
    }

    // A panel: glass with a gold hairline, ticks and studs in the corners (crystal); paper with a dark edge, an inner rule and
    // leather corners crossed by a gold line (parchment).
    private static void Panel(UiPalette p, Canvas c, Box all, double ticks, double stud, double corner)
    {
        if (p.Parchment)
        {
            Paper(p, c, all with { R = 3 }, edge: 2, Rgba.Hex(0x24150B));
            Ring(c, all.Inset(5) with { R = 1 }, 1, p["line.hair"]);
            LeatherCorners(c, all.Inset(2), corner);
            return;
        }

        Glass(p, c, all, p["surface.panel"], p["surface.panelEnd"], p["line.hair"]);
        Ticks(c, all.Inset(1), ticks, stud, p["accent.gold"], p["accent.goldLight"]);
    }

    // Dark glass: an outer dark ring, the gradient, grain, a sheen at the top, a light top line, a dark bottom line, the border.
    private static void Glass(UiPalette p, Canvas c, Box all, Rgba top, Rgba bottom, Rgba border)
    {
        _ = p;
        Ring(c, all with { R = 5 }, 1, Black with { A = 140 });
        Box glass = all.Inset(1) with { R = 4 };
        Fill(c, glass, t => Lerp(top, bottom, t));
        Grain(c, glass, 3, White with { A = 9 }, Black with { A = 14 });
        double sheen = Math.Min(10, glass.Height / 3);
        for (int y = (int)(glass.Y0 * D); y < (glass.Y0 + sheen) * D; y++)
        {
            double t = ((y / D) - glass.Y0) / sheen;
            HLine(c, glass.X0 + 1, glass.X1 - 1, y / D, 1 / D, White with { A = (byte)(17 * (1 - t)) });
        }

        HLine(c, glass.X0 + 2, glass.X1 - 2, glass.Y0, 1, White with { A = 26 });
        HLine(c, glass.X0 + 2, glass.X1 - 2, glass.Y1 - 1, 1, Black with { A = 89 });
        Ring(c, glass, 1, border);
    }

    // Gold L-shaped ticks of `length` along the edges from each corner and a stud `stud` pixels in (crystal's corner serifs).
    private static void Ticks(Canvas c, Box b, double length, double stud, Rgba gold, Rgba light)
    {
        foreach ((double x, double y, int sx, int sy) in new[] { (b.X0, b.Y0, 1, 1), (b.X1, b.Y0, -1, 1), (b.X0, b.Y1, 1, -1), (b.X1, b.Y1, -1, -1) })
        {
            double hx = sx > 0 ? x : x - length;
            double vy = sy > 0 ? y : y - length;
            FillRect(c, hx, sy > 0 ? y : y - 1, length, 1, gold);
            FillRect(c, sx > 0 ? x : x - 1, vy, 1, length, gold);
            Dot(c, x + (sx * stud), y + (sy * stud), 1.5, light);
        }
    }

    // Paper: an optional dark edge, the gradient of the panel, fibres and specks, a warm darkening towards the edges.
    private static void Paper(UiPalette p, Canvas c, Box b, double edge, Rgba edgeColor)
    {
        if (edge > 0)
        {
            Fill(c, b, edgeColor);
        }

        Box paper = b.Inset(edge);
        Rgba top = p["surface.panel"];
        Rgba bottom = p["surface.panelEnd"];
        Fill(c, paper, t => Lerp(top, bottom, t));
        Rgba burn = Rgba.Hex(0x785020);
        ForEach(c, paper, (x, y, cov) =>
        {
            double lx = x / D;
            double ly = y / D;
            double toEdge = Math.Min(Math.Min(lx - paper.X0, paper.X1 - lx), Math.Min(ly - paper.Y0, paper.Y1 - ly));
            if (toEdge < 6)
            {
                Put(c, x, y, burn with { A = (byte)(60 * (1 - (toEdge / 6))) }, cov);
            }

            uint n = TileArt.Hash(41, (uint)x, (uint)y) % 100;
            if (n < 5)
            {
                Put(c, x, y, Rgba.Hex(0x5A3A1A) with { A = 22 }, cov);
            }
            else if (n > 96)
            {
                Put(c, x, y, Rgba.Hex(0xFFFBEE) with { A = 60 }, cov);
            }
        });
    }

    // Tooled leather triangles in the corners of a paper box, legs `size`, with a gold line along the long side.
    private static void LeatherCorners(Canvas c, Box b, double size)
    {
        Rgba light = Rgba.Hex(0x5A3824);
        Rgba dark = Rgba.Hex(0x24150B);
        Rgba gold = Rgba.Hex(0xC9A052);
        foreach ((double cx, double cy, int sx, int sy) in new[] { (b.X0, b.Y0, 1, 1), (b.X1, b.Y0, -1, 1), (b.X0, b.Y1, 1, -1), (b.X1, b.Y1, -1, -1) })
        {
            ForEach(c, b, (x, y, cov) =>
            {
                double u = sx * (((x + 0.5) / D) - cx);
                double v = sy * (((y + 0.5) / D) - cy);
                if (u < 0 || v < 0)
                {
                    return;
                }

                double d = (u + v - size) / Math.Sqrt(2);
                double inside = Math.Clamp(0.5 - (d * D), 0, 1);
                if (inside > 0)
                {
                    Rgba leather = Lerp(light, dark, Math.Clamp((u + v) / size, 0, 1));
                    if (TileArt.Hash(53, (uint)x, (uint)y) % 7 == 0)
                    {
                        leather = leather.Shift(-8);
                    }

                    Put(c, x, y, leather, inside * cov);
                }

                double line = Math.Clamp(0.75 - (Math.Abs(d + 2.5) * D / 2), 0, 1);
                if (line > 0)
                {
                    Put(c, x, y, gold, line * cov);
                }
            });
        }
    }

    private static void Inset(UiPalette p, Canvas c, Box all)
    {
        Box b = all.Inset(0.5) with { R = 3 };
        Fill(c, b, p["surface.inset"]);
        HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 0.5, 1, (p.Parchment ? Rgba.Hex(0x3C230A) : Black) with { A = 70 });
        Ring(c, b, 1, p.Parchment ? Rgba.Hex(0x6D4B2B) with { A = 66 } : White with { A = 16 });
    }

    private static void AlarmPanel(UiPalette p, Canvas c, Box all)
    {
        Rgba bad = p["state.bad"];
        if (p.Parchment)
        {
            Fill(c, all with { R = 3 }, bad);
            Fill(c, all.Inset(2) with { R = 2 }, t => Lerp(Rgba.Hex(0xF7E7DC), Rgba.Hex(0xECD0C0), t));
            Ring(c, all.Inset(5) with { R = 1 }, 1, bad with { A = 115 });
            return;
        }

        Glass(p, c, all, p["surface.panel"], p["surface.panelEnd"], bad with { A = 115 });
        Fill(c, all.Inset(2) with { R = 3 }, bad with { A = 30 });
        Ticks(c, all.Inset(1), 12, 3, bad, bad.Shift(40));
    }

    // The top bar: the bar's gradient (glass / leather with a stitched seam), the edge and a dark line under it. The middle
    // tiles across (the stitches repeat every 8 pixels), so the seam keeps its rhythm on a wide screen.
    private static void HudStrip(UiPalette p, Canvas c, double w, double h)
    {
        var bar = new Box(0, 0, w, h - 2, 0);
        Rgba top = p["hud.bg"];
        Rgba bottom = p["hud.bgEnd"];
        Fill(c, bar, t => Lerp(top, bottom, t));
        if (p.Parchment)
        {
            LeatherGrain(c, bar);
            for (double x = 0; x < w; x += 8)
            {
                FillRect(c, x + 2, h - 6, 4, 1, Rgba.Hex(0xDCB46E) with { A = 70 });
            }
        }
        else
        {
            Grain(c, bar, 5, White with { A = 8 }, Black with { A = 12 });
        }

        FillRect(c, 0, h - 2, w, 1, p["hud.edge"]);
        FillRect(c, 0, h - 1, w, 1, p.Parchment ? Rgba.Hex(0x150B04) : Black with { A = 140 });
    }

    // A HUD plate: the dock, the alerts, the HUD's panels.
    private static void HudPanel(UiPalette p, Canvas c, Box all)
    {
        Rgba top = p["hud.bg"];
        Rgba bottom = p["hud.bgEnd"];
        if (p.Parchment)
        {
            Fill(c, all with { R = 4 }, Rgba.Hex(0x150B04));
            Box leather = all.Inset(1) with { R = 3 };
            Fill(c, leather, t => Lerp(top, bottom, t));
            LeatherGrain(c, leather);
            Ring(c, leather, 1, p["hud.edge"]);
            return;
        }

        Ring(c, all with { R = 5 }, 1, Black with { A = 140 });
        Box glass = all.Inset(1) with { R = 4 };
        Fill(c, glass, t => Lerp(top, bottom, t));
        Grain(c, glass, 7, White with { A = 8 }, Black with { A = 12 });
        HLine(c, glass.X0 + 2, glass.X1 - 2, glass.Y0, 1, White with { A = 20 });
        Ring(c, glass, 1, p["hud.edge"]);
    }

    // A sheet: tooltips of the Kit, the chronicle (no rules) and letters (rules): glass (crystal) or paper (parchment).
    private static void Sheet(UiPalette p, Canvas c, Box all, double rules)
    {
        if (p.Parchment)
        {
            Paper(p, c, all with { R = 2 }, edge: 1, Rgba.Hex(0x7A5833));
            if (rules > 0)
            {
                Rgba ink = Rgba.Hex(0x6D4B2B);
                Ring(c, all.Inset(rules), 1, ink with { A = 180 });
                Ring(c, all.Inset(rules + 3), 1, ink with { A = 90 });
                foreach ((double x, double y) in Corners(all.Inset(rules)))
                {
                    Diamond(c, x, y, 3, Rgba.Hex(0xC9A052));
                }
            }

            return;
        }

        Glass(p, c, all, p["surface.paper"], p["surface.paper"], p["line.hair"]);
        if (rules > 0)
        {
            Rgba gold = p["accent.gold"];
            Ring(c, all.Inset(rules), 1, gold with { A = 115 });
            Ring(c, all.Inset(rules + 3), 1, gold with { A = 50 });
            foreach ((double x, double y) in Corners(all.Inset(rules)))
            {
                Dot(c, x, y, 1.5, p["accent.goldLight"]);
            }
        }
        else
        {
            Ticks(c, all.Inset(1), 10, 3, p["accent.gold"], p["accent.goldLight"]);
        }
    }

    // A tooltip: dark glass with a gold rim (crystal); a paper strip between two leather rollers with gold caps (parchment).
    private static void Tooltip(UiPalette p, Canvas c, Box all)
    {
        if (!p.Parchment)
        {
            Ring(c, all with { R = 5 }, 1, Black with { A = 140 });
            Box glass = all.Inset(1) with { R = 4 };
            Fill(c, glass, p["surface.paper"]);
            Grain(c, glass, 11, White with { A = 8 }, Black with { A = 12 });
            Ring(c, glass, 1, p["accent.gold"] with { A = 140 });
            return;
        }

        Box paper = new(5, 1, all.X1 - 5, all.Y1 - 1, 2);
        Paper(p, c, paper, edge: 1, Rgba.Hex(0x6D4B2B));
        foreach (double x0 in new[] { 0.0, all.X1 - 7 })
        {
            var roller = new Box(x0, 0, x0 + 7, all.Y1, 3);
            Fill(c, roller, Rgba.Hex(0x24150B));
            Fill(c, roller.Inset(1), t => Lerp(Rgba.Hex(0x6E4629), Rgba.Hex(0x3B2416), t));
            FillRect(c, x0 + 1, 0, 5, 2, Rgba.Hex(0xC9A052));
            FillRect(c, x0 + 1, all.Y1 - 2, 5, 2, Rgba.Hex(0xC9A052));
        }
    }

    // A note of the news: glass with a gold stripe (crystal); paper with a coloured edge (parchment).
    private static void Toast(UiPalette p, Canvas c, Box all)
    {
        if (p.Parchment)
        {
            Paper(p, c, all with { R = 3 }, edge: 1, Rgba.Hex(0x7A5833));
            FillRect(c, 0, 0, 4, all.Y1, Rgba.Hex(0x8A6C48));
            return;
        }

        Glass(p, c, all, p["hud.bg"], p["hud.bgEnd"], p["hud.edge"]);
        FillRect(c, 1, 2, 2, all.Y1 - 4, p["accent.gold"]);
    }

    // A button of a window: the box leaves a pixel round it for the outer line and two at the bottom for the drop.
    private static Box ButtonBox(Box all) => new(1, 1, all.X1 - 1, all.Y1 - 2, 4);

    private static void Button(UiPalette p, Canvas c, Box all, string state)
    {
        Box b = ButtonBox(all);
        if (p.Parchment)
        {
            b = b with { R = 6 };
            (Rgba top, Rgba bottom) = state switch
            {
                "hover" => (Rgba.Hex(0xFBF3E2), Rgba.Hex(0xEAD8B0)),
                "pressed" => (Rgba.Hex(0xDDC89C), Rgba.Hex(0xEFE2C4)),
                "disabled" => (Rgba.Hex(0xDCCAA4), Rgba.Hex(0xDCCAA4)),
                _ => (Rgba.Hex(0xF6ECD6), Rgba.Hex(0xE1CDA2)),
            };
            if (state is not ("pressed" or "disabled"))
            {
                Shadow(c, b with { Y0 = b.Y0 + 2, Y1 = b.Y1 + 2 }, b, Rgba.Hex(0x8D6B42));
            }

            if (state == "hover")
            {
                Ring(c, b.Inset(-1) with { R = 7 }, 1.5, Rgba.Hex(0xC9A052) with { A = 166 });
            }

            Fill(c, b, t => Lerp(top, bottom, t));
            if (state == "pressed")
            {
                HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 2, Rgba.Hex(0x3C1E0A) with { A = 70 });
            }
            else if (state != "disabled")
            {
                HLine(c, b.X0 + 3, b.X1 - 3, b.Y0 + 1, 1, White with { A = 178 });
            }

            Ring(c, b, 1.5, Rgba.Hex(0x6D4B2B) with { A = state == "disabled" ? (byte)128 : (byte)255 });
            return;
        }

        (byte a0, byte a1, Rgba border, byte hi) = state switch
        {
            "hover" => ((byte)28, (byte)10, Rgba.Hex(0xD9B35C) with { A = 87 }, (byte)23),
            "pressed" => ((byte)0, (byte)0, p["accent.gold"], (byte)46),
            "disabled" => ((byte)5, (byte)5, White with { A = 20 }, (byte)0),
            _ => ((byte)19, (byte)5, p["line.strong"], (byte)23),
        };
        if (state != "disabled")
        {
            Shadow(c, b with { Y0 = b.Y0 + 1, Y1 = b.Y1 + 1 }, b, Black with { A = 128 });
        }

        if (state == "pressed")
        {
            Fill(c, b, t => Lerp(Rgba.Hex(0xF0D48A) with { A = 51 }, Rgba.Hex(0xD9B35C) with { A = 20 }, t));
            Ring(c, b.Inset(-1) with { R = 5 }, 1, Rgba.Hex(0xF0D48A) with { A = 40 });
        }
        else
        {
            Fill(c, b, t => Lerp(White with { A = a0 }, White with { A = a1 }, t));
        }

        if (hi > 0)
        {
            HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 1, (state == "pressed" ? Rgba.Hex(0xFFF0C8) : White) with { A = hi });
        }

        Ring(c, b, 1, border);
    }

    // The main button: gold glass (crystal) or red wax (parchment).
    private static void Primary(UiPalette p, Canvas c, Box all, string state)
    {
        Box b = ButtonBox(all);
        if (p.Parchment)
        {
            b = b with { R = 7 };
            Rgba[] stops = state switch
            {
                "hover" => [Rgba.Hex(0xC45444), Rgba.Hex(0x9A3224), Rgba.Hex(0x82281C)],
                "pressed" => [Rgba.Hex(0x7A2419), Rgba.Hex(0x8E2D21), Rgba.Hex(0x9A3224)],
                _ => [Rgba.Hex(0xB6493A), Rgba.Hex(0x8E2D21), Rgba.Hex(0x7A2419)],
            };
            if (state != "pressed")
            {
                Shadow(c, b with { Y0 = b.Y0 + 2, Y1 = b.Y1 + 2 }, b, Rgba.Hex(0x4C130B));
            }

            if (state == "hover")
            {
                Ring(c, b.Inset(-1) with { R = 8 }, 1.5, Rgba.Hex(0xF2D68E) with { A = 153 });
            }

            Fill(c, b, t => t < 0.6 ? Lerp(stops[0], stops[1], t / 0.6) : Lerp(stops[1], stops[2], (t - 0.6) / 0.4));
            if (state != "pressed")
            {
                HLine(c, b.X0 + 3, b.X1 - 3, b.Y0 + 1, 1, Rgba.Hex(0xFFC8B4) with { A = 90 });
            }

            Ring(c, b, 1.5, Rgba.Hex(0x4C130B));
            return;
        }

        Rgba[] gold = [Rgba.Hex(0xF8E3A6), Rgba.Hex(0xF0D48A), Rgba.Hex(0xD9B35C), Rgba.Hex(0xB48D3E)];
        double lift = state switch { "hover" => 0.14, _ => 0 };
        double sink = state == "pressed" ? 0.14 : 0;
        Ring(c, b.Inset(-1) with { R = 5 }, 1, Black with { A = 128 });
        Fill(c, b, t =>
        {
            Rgba g = t < 0.22 ? Lerp(gold[0], gold[1], t / 0.22) : t < 0.7 ? Lerp(gold[1], gold[2], (t - 0.22) / 0.48) : Lerp(gold[2], gold[3], (t - 0.7) / 0.3);
            return sink > 0 ? Lerp(g, Black, sink) : Lerp(g, White, lift);
        });
        if (state != "pressed")
        {
            HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 1, White with { A = 140 });
        }

        HLine(c, b.X0 + 2, b.X1 - 2, b.Y1 - 3, 2, Rgba.Hex(0x5A3C0A) with { A = 89 });
        Ring(c, b, 1, Rgba.Hex(0xF6E2A8));
    }

    private static void Danger(UiPalette p, Canvas c, Box all, bool hover)
    {
        Box b = ButtonBox(all);
        Rgba bad = p["state.bad"];
        if (p.Parchment)
        {
            b = b with { R = 6 };
            Shadow(c, b with { Y0 = b.Y0 + 2, Y1 = b.Y1 + 2 }, b, Rgba.Hex(0x8D6B42));
            Fill(c, b, t => Lerp(Rgba.Hex(hover ? 0xFBEFE8 : 0xF7E7DC), Rgba.Hex(hover ? 0xF0DACB : 0xECD0C0), t));
            HLine(c, b.X0 + 3, b.X1 - 3, b.Y0 + 1, 1, White with { A = 150 });
            Ring(c, b, hover ? 2 : 1.5, bad);
            return;
        }

        Shadow(c, b with { Y0 = b.Y0 + 1, Y1 = b.Y1 + 1 }, b, Black with { A = 128 });
        Fill(c, b, bad with { A = hover ? (byte)31 : (byte)15 });
        Ring(c, b, 1, bad with { A = hover ? (byte)180 : (byte)115 });
    }

    // A tab or a segment: quiet at rest, lit under the pointer, gold tint and gold rim (crystal) or the blue fill (parchment) when chosen.
    private static void Tab(UiPalette p, Canvas c, Box all, string state)
    {
        Box b = all.Inset(1) with { R = 3 };
        if (p.Parchment)
        {
            switch (state)
            {
                case "pressed":
                    Shadow(c, b with { Y0 = b.Y0 + 1, Y1 = b.Y1 + 1 }, b, Rgba.Hex(0x14284A));
                    Fill(c, b, t => Lerp(Rgba.Hex(0x2D528C), Rgba.Hex(0x1F4277), t));
                    HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 1, White with { A = 64 });
                    Ring(c, b, 1, Rgba.Hex(0x14284A));
                    break;
                case "hover":
                    Fill(c, b, p["surface.hover"]);
                    Ring(c, b, 1, p["line.strong"]);
                    break;
                default:
                    Fill(c, b, p["surface.raised"]);
                    Ring(c, b, 1, Rgba.Hex(0x6D4B2B) with { A = 66 });
                    break;
            }

            return;
        }

        switch (state)
        {
            case "pressed":
                Fill(c, b, t => Lerp(Rgba.Hex(0xF0D48A) with { A = 51 }, Rgba.Hex(0xD9B35C) with { A = 20 }, t));
                HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 1, Rgba.Hex(0xFFF0C8) with { A = 46 });
                Ring(c, b, 1, p["accent.gold"]);
                break;
            case "hover":
                Fill(c, b, White with { A = 16 });
                Ring(c, b, 1, White with { A = 26 });
                break;
            default:
                Fill(c, b, White with { A = 6 });
                break;
        }
    }

    // A card of a window (a building, a recipe): a raised tile that lifts under the pointer and wears the chosen ring.
    private static void Card(UiPalette p, Canvas c, Box all, string state)
    {
        Box b = new(1, 1, all.X1 - 1, all.Y1 - 2, p.Parchment ? 6 : 4);
        if (p.Parchment)
        {
            Shadow(c, b with { Y0 = b.Y0 + 2, Y1 = b.Y1 + 2 }, b, Rgba.Hex(0x281406) with { A = 64 });
            if (state == "chosen")
            {
                Fill(c, b, t => Lerp(Rgba.Hex(0xFBF6E8), Rgba.Hex(0xF0E4C6), t));
                Ring(c, b, 2, p["accent.chosen"]);
                return;
            }

            Fill(c, b, state == "hover" ? Rgba.Hex(0xF7EFDC) : Rgba.Hex(0xEFE3C8));
            HLine(c, b.X0 + 3, b.X1 - 3, b.Y0 + 1, 1, White with { A = 120 });
            Ring(c, b, 1, state == "hover" ? Rgba.Hex(0xC9A052) : Rgba.Hex(0x6D4B2B) with { A = 140 });
            return;
        }

        Shadow(c, b with { Y0 = b.Y0 + 1, Y1 = b.Y1 + 2 }, b, Black with { A = 89 });
        switch (state)
        {
            case "chosen":
                Ring(c, b.Inset(-1) with { R = 5 }, 1, Rgba.Hex(0xF0D48A) with { A = 64 });
                Fill(c, b, t => Lerp(Rgba.Hex(0xF0D48A) with { A = 41 }, Rgba.Hex(0xD9B35C) with { A = 10 }, t));
                Ring(c, b, 1, p["accent.gold"]);
                break;
            case "hover":
                Fill(c, b, t => Lerp(White with { A = 23 }, White with { A = 8 }, t));
                Ring(c, b, 1, Rgba.Hex(0xD9B35C) with { A = 87 });
                break;
            default:
                Fill(c, b, t => Lerp(White with { A = 15 }, White with { A = 4 }, t));
                Ring(c, b, 1, p["line.strong"]);
                break;
        }

        HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 1, White with { A = 18 });
    }

    // A tile of the menus (.m-card): flatter than a card.
    private static void Tile(UiPalette p, Canvas c, Box all, bool hover)
    {
        Box b = all.Inset(1) with { R = p.Parchment ? 3 : 4 };
        Fill(c, b, p[hover ? "surface.hover" : "surface.raised"]);
        Ring(c, b, 1, p.Parchment ? Rgba.Hex(0x6D4B2B) with { A = hover ? (byte)128 : (byte)66 } : White with { A = hover ? (byte)46 : (byte)23 });
    }

    // A resource slot of the top bar: nearly bare; «low» wears the warning diamond in its top right corner, «none» the hatch and a ring.
    private static void Slot(UiPalette p, Canvas c, Box all, string state)
    {
        Box b = all.Inset(0.5) with { R = 3 };
        Fill(c, b, p["hud.button"]);
        if (state == "low")
        {
            Diamond(c, all.X1 - 4.5, 5, 2.5, p["hud.warn"]);
        }
        else if (state == "none")
        {
            Rgba bad = p["hud.bad"];
            Hatch(c, b, bad with { A = 66 }, bad with { A = 15 }, 3, rightLeaning: p.Parchment);
            Ring(c, b, 1, bad);
        }
    }

    private static void BarTrack(UiPalette p, Canvas c, Box all)
    {
        Box b = all.Inset(1) with { R = 3 };
        Fill(c, b, p.Parchment ? Rgba.Hex(0x5A3C1E) with { A = 46 } : White with { A = 23 });
        HLine(c, b.X0 + 1, b.X1 - 1, b.Y0, 1, (p.Parchment ? Rgba.Hex(0x3C230A) : Black) with { A = 110 });
    }

    private static void BarFill(UiPalette p, Canvas c, Box all, string kind)
    {
        Box b = all.Inset(1) with { R = 3 };
        if (p.Parchment)
        {
            if (kind == "bad")
            {
                Fill(c, b, Rgba.Hex(0x8E2A1C));
                Hatch(c, b, Rgba.Hex(0xB44A36), Rgba.Hex(0x8E2A1C), 4, rightLeaning: true);
                return;
            }

            (Rgba top, Rgba bottom) = kind == "good" ? (Rgba.Hex(0x5B8A35), Rgba.Hex(0x33591C)) : (Rgba.Hex(0xC48A2C), Rgba.Hex(0x8A5A10));
            Fill(c, b, t => Lerp(top, bottom, t));
            HLine(c, b.X0 + 1, b.X1 - 1, b.Y0, 1, White with { A = 50 });
            return;
        }

        (Rgba light, Rgba dark) = kind switch
        {
            "good" => (p["state.good"], Rgba.Hex(0x3F8A5A)),
            "warn" => (p["state.warn"], Rgba.Hex(0xA3712A)),
            _ => (p["state.bad"], Rgba.Hex(0xA23A30)),
        };
        Fill(c, b, t => Lerp(light, dark, t * 0.6));
        HLine(c, b.X0 + 1, b.X1 - 1, b.Y0, 1, White with { A = 64 });
    }

    private static void Field(UiPalette p, Canvas c, Box all)
    {
        Box b = all.Inset(1) with { R = p.Parchment ? 4 : 3 };
        Fill(c, b, p.Parchment ? Rgba.Hex(0xF7EFDC) : Black with { A = 89 });
        HLine(c, b.X0 + 2, b.X1 - 2, b.Y0 + 1, 1, (p.Parchment ? Rgba.Hex(0x3C230A) : Black) with { A = 64 });
        Ring(c, b, 1, p.Parchment ? Rgba.Hex(0x6D4B2B) : p["line.strong"]);
    }

    // A hairline that fades in at both ends (crystal's gold hair, parchment's embossed gold rule).
    private static void Divider(UiPalette p, Canvas c, double w, double h)
    {
        double y = Math.Floor(h / 2);
        Rgba gold = p["accent.gold"];
        Rgba dark = p["accent.goldDark"];
        for (int x = 0; x < c.Width; x++)
        {
            double lx = (x + 0.5) / D;
            double fade = Math.Clamp(Math.Min(lx, w - lx) / 14, 0, 1);
            Rgba line = p.Parchment ? Lerp(dark, gold, fade) with { A = (byte)(255 * fade) } : gold with { A = (byte)(87 * fade) };
            // A faint glow of the gold round the line (crystal) or the shade of the embossing under it (parchment).
            FillRect(c, x / D, y - 1, 1 / D, 3, (p.Parchment ? dark : gold) with { A = (byte)(14 * fade) });
            FillRect(c, x / D, y, 1 / D, p.Parchment ? 1.5 : 1, line);
        }
    }

    private static void KeyCap(UiPalette p, Canvas c, Box all)
    {
        Box b = all.Inset(0.5) with { R = 2 };
        if (p.Parchment)
        {
            Fill(c, b, t => Lerp(Rgba.Hex(0x5D3B25), Rgba.Hex(0x2A170D), t));
        }
        else
        {
            Fill(c, b, p["hud.keyBg"]);
        }

        Ring(c, b, 1, p["hud.keyLine"]);
        HLine(c, b.X0 + 1, b.X1 - 1, b.Y1 - 2, 1, p["hud.keyLine"]);
    }

    // A button of the top bar ("rest", "hover", "on") or of the dock ("dock", "dock_hover", "dock_on").
    private static void HudButton(UiPalette p, Canvas c, Box b, string state)
    {
        switch (state)
        {
            case "on":
                Fill(c, b, t => Lerp(p["hud.accentLight"], p["hud.accent"], t));
                HLine(c, b.X0 + 1, b.X1 - 1, b.Y0 + 0.5, 1, (p.Parchment ? Rgba.Hex(0xFFF3CF) : White) with { A = 150 });
                break;
            case "hover" or "dock_hover":
                Fill(c, b, p["hud.hover"]);
                Ring(c, b, 1, p["hud.lineStrong"]);
                break;
            case "dock_on":
                Rgba tint = p["hud.accentTint"];
                Fill(c, b, t => Lerp(tint, tint with { A = (byte)(tint.A / 3) }, t));
                Ring(c, b, 1, p["hud.accent"]);
                break;
            case "dock":
                Fill(c, b, p["hud.button"] with { A = (byte)Math.Max(6, p["hud.button"].A / 2) });
                break;
            default:
                if (p.Parchment)
                {
                    Fill(c, b, t => Lerp(Rgba.Hex(0xFFDCAA) with { A = 23 }, Black with { A = 26 }, t));
                    Ring(c, b, 1, Black with { A = 50 });
                }
                else
                {
                    Fill(c, b, p["hud.button"]);
                    Ring(c, b, 1, p["hud.line"]);
                }

                break;
        }
    }

    private static void Check(UiPalette p, Canvas c, Box all, bool on)
    {
        Box b = all.Inset(2) with { R = 3 };
        if (on)
        {
            if (p.Parchment)
            {
                Fill(c, b, t => Lerp(Rgba.Hex(0x2D528C), Rgba.Hex(0x1F4277), t));
            }
            else
            {
                Fill(c, b, t => Lerp(Rgba.Hex(0xF0D48A), Rgba.Hex(0xD9B35C), t));
            }

            Rgba mark = p.Parchment ? Rgba.Hex(0xFFF7E6) : Rgba.Hex(0x1B1508);
            Segment(c, b.X0 + 3.5, b.Y0 + 8.5, b.X0 + 6.5, b.Y0 + 11.5, 2.2, mark);
            Segment(c, b.X0 + 6.5, b.Y0 + 11.5, b.X0 + 12.5, b.Y0 + 4.5, 2.2, mark);
            return;
        }

        Fill(c, b, p.Parchment ? Rgba.Hex(0xF7EFDC) : Black with { A = 89 });
        Ring(c, b, 1, p.Parchment ? Rgba.Hex(0x6D4B2B) : White with { A = 64 });
    }

    // A toggle 36×20 with a 14-pixel knob.
    private static void Toggle(UiPalette p, Canvas c, Box all, bool on)
    {
        Box track = all.Inset(0.5) with { R = 9.5 };
        if (p.Parchment)
        {
            Fill(c, track, on ? Rgba.Hex(0x1F4277) : Rgba.Hex(0x5A3C1E) with { A = 64 });
            Ring(c, track, 1, on ? Rgba.Hex(0x14284A) : Rgba.Hex(0x6D4B2B) with { A = 128 });
        }
        else
        {
            if (on)
            {
                Fill(c, track, t => Lerp(Rgba.Hex(0xF0D48A), Rgba.Hex(0xD9B35C), t));
            }
            else
            {
                Fill(c, track, White with { A = 20 });
                Ring(c, track, 1, White with { A = 41 });
            }
        }

        double cx = on ? all.X1 - 10 : 10;
        Rgba knob = (p.Parchment, on) switch
        {
            (true, true) => Rgba.Hex(0xFBF6E8),
            (true, false) => Rgba.Hex(0x5A4128),
            (false, true) => Rgba.Hex(0x1B1508),
            _ => Rgba.Hex(0xA9B2BF),
        };
        Fill(c, new Box(cx - 7, 3, cx + 7, 17, 7), knob);
    }

    // ---- painting -------------------------------------------------------------------------------------------------------

    // The coverage of the pixel (x, y) by a rounded box (signed distance, one pixel of anti-aliasing).
    private static double Coverage(Box b, int x, int y)
    {
        if (b.X1 <= b.X0 || b.Y1 <= b.Y0)
        {
            return 0;
        }

        double px = (x + 0.5) / D;
        double py = (y + 0.5) / D;
        double hx = (b.X1 - b.X0) / 2;
        double hy = (b.Y1 - b.Y0) / 2;
        double r = Math.Min(b.R, Math.Min(hx, hy));
        double qx = Math.Abs(px - (b.X0 + hx)) - (hx - r);
        double qy = Math.Abs(py - (b.Y0 + hy)) - (hy - r);
        double d = Math.Sqrt((Math.Max(qx, 0) * Math.Max(qx, 0)) + (Math.Max(qy, 0) * Math.Max(qy, 0))) + Math.Min(Math.Max(qx, qy), 0) - r;
        return Math.Clamp(0.5 - (d * D), 0, 1);
    }

    // Calls `paint` for every pixel the box covers, with its coverage.
    private static void ForEach(Canvas c, Box b, Action<int, int, double> paint)
    {
        int x0 = Math.Max(0, (int)Math.Floor(b.X0 * D) - 1);
        int y0 = Math.Max(0, (int)Math.Floor(b.Y0 * D) - 1);
        int x1 = Math.Min(c.Width, (int)Math.Ceiling(b.X1 * D) + 1);
        int y1 = Math.Min(c.Height, (int)Math.Ceiling(b.Y1 * D) + 1);
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                double cov = Coverage(b, x, y);
                if (cov > 0)
                {
                    paint(x, y, cov);
                }
            }
        }
    }

    private static void Fill(Canvas c, Box b, Rgba color) => ForEach(c, b, (x, y, cov) => Put(c, x, y, color, cov));

    // A vertical gradient: `color` of t from 0 at the top of the box to 1 at its bottom.
    private static void Fill(Canvas c, Box b, Func<double, Rgba> color) =>
        ForEach(c, b, (x, y, cov) => Put(c, x, y, color(Math.Clamp((((y + 0.5) / D) - b.Y0) / Math.Max(0.001, b.Height), 0, 1)), cov));

    // A ring `width` wide along the inside of the box.
    private static void Ring(Canvas c, Box b, double width, Rgba color)
    {
        Box inner = b.Inset(width);
        ForEach(c, b, (x, y, cov) => Put(c, x, y, color, cov - Coverage(inner, x, y)));
    }

    // A shadow box seen only outside the body it falls from (CSS box-shadow).
    private static void Shadow(Canvas c, Box shadow, Box body, Rgba color) =>
        ForEach(c, shadow, (x, y, cov) => Put(c, x, y, color, cov * (1 - Coverage(body, x, y))));

    private static void FillRect(Canvas c, double x, double y, double w, double h, Rgba color) => Fill(c, new Box(x, y, x + w, y + h, 0), color);

    private static void HLine(Canvas c, double x0, double x1, double y, double thick, Rgba color) => FillRect(c, x0, y, x1 - x0, thick, color);

    private static void Dot(Canvas c, double cx, double cy, double r, Rgba color) => Fill(c, new Box(cx - r, cy - r, cx + r, cy + r, r), color);

    // A diamond (a square on its point) of half-diagonal `r`.
    private static void Diamond(Canvas c, double cx, double cy, double r, Rgba color) =>
        ForEach(c, new Box(cx - r, cy - r, cx + r, cy + r, 0), (x, y, _) =>
        {
            double d = Math.Abs(((x + 0.5) / D) - cx) + Math.Abs(((y + 0.5) / D) - cy) - r;
            Put(c, x, y, color, Math.Clamp(0.5 - (d * D / Math.Sqrt(2)), 0, 1));
        });

    // A thick anti-aliased segment.
    private static void Segment(Canvas c, double x0, double y0, double x1, double y1, double width, Rgba color)
    {
        double half = width / 2;
        var bounds = new Box(Math.Min(x0, x1) - half, Math.Min(y0, y1) - half, Math.Max(x0, x1) + half, Math.Max(y0, y1) + half, 0);
        double dx = x1 - x0;
        double dy = y1 - y0;
        double len2 = (dx * dx) + (dy * dy);
        ForEach(c, bounds, (x, y, _) =>
        {
            double px = ((x + 0.5) / D) - x0;
            double py = ((y + 0.5) / D) - y0;
            double t = Math.Clamp(((px * dx) + (py * dy)) / len2, 0, 1);
            double ex = px - (t * dx);
            double ey = py - (t * dy);
            double d = Math.Sqrt((ex * ex) + (ey * ey)) - half;
            Put(c, x, y, color, Math.Clamp(0.5 - (d * D), 0, 1));
        });
    }

    // Diagonal stripes `step` pixels wide, alternating two colours (the «not enough» hatch).
    private static void Hatch(Canvas c, Box b, Rgba a, Rgba other, double step, bool rightLeaning) =>
        ForEach(c, b, (x, y, cov) =>
        {
            double lx = (x + 0.5) / D;
            double ly = (y + 0.5) / D;
            double s = rightLeaning ? lx + ly : lx - ly;
            bool first = ((int)Math.Floor((s + 1000) / step) & 1) == 0;
            Put(c, x, y, first ? a : other, cov);
        });

    // Fine noise over the box: a few light and a few dark pixels.
    private static void Grain(Canvas c, Box b, uint seed, Rgba light, Rgba dark) =>
        ForEach(c, b, (x, y, cov) =>
        {
            uint n = TileArt.Hash(seed, (uint)x, (uint)y) % 100;
            if (n < 18)
            {
                Put(c, x, y, light, cov);
            }
            else if (n > 81)
            {
                Put(c, x, y, dark, cov);
            }
        });

    // The pores and creases of tooled leather.
    private static void LeatherGrain(Canvas c, Box b) =>
        ForEach(c, b, (x, y, cov) =>
        {
            uint n = TileArt.Hash(61, (uint)(x / 2), (uint)(y / 2)) % 100;
            if (n < 14)
            {
                Put(c, x, y, Black with { A = 40 }, cov);
            }
            else if (n > 92)
            {
                Put(c, x, y, Rgba.Hex(0xDCB46E) with { A = 18 }, cov);
            }
        });

    private static IEnumerable<(double X, double Y)> Corners(Box b)
    {
        yield return (b.X0 + 0.5, b.Y0 + 0.5);
        yield return (b.X1 - 0.5, b.Y0 + 0.5);
        yield return (b.X0 + 0.5, b.Y1 - 0.5);
        yield return (b.X1 - 0.5, b.Y1 - 0.5);
    }

    // `color` laid over the pixel with `coverage` (source over; the atlas starts transparent).
    private static void Put(Canvas c, int x, int y, Rgba color, double coverage)
    {
        double a = color.A / 255.0 * Math.Clamp(coverage, 0, 1);
        if (a <= 0)
        {
            return;
        }

        Rgba under = c.Get(x, y);
        double ua = under.A / 255.0;
        double oa = a + (ua * (1 - a));
        byte Mix(byte top, byte bottom) => (byte)Math.Clamp(Math.Round(((top * a) + (bottom * ua * (1 - a))) / oa), 0, 255);
        c.Set(x, y, new Rgba(Mix(color.R, under.R), Mix(color.G, under.G), Mix(color.B, under.B), (byte)Math.Round(oa * 255)));
    }

    private static Rgba Lerp(Rgba a, Rgba b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte L(byte x, byte y) => (byte)Math.Round(x + ((y - x) * t));
        return new Rgba(L(a.R, b.R), L(a.G, b.G), L(a.B, b.B), L(a.A, b.A));
    }
}
