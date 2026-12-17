namespace ArtGen;

// Wave 5a (MOT-009): the icons of the hero's gear, 16×16, one per piece of data/heroes/gear.json, in the palette of the UI theme:
// iron and steel, leather, fur, oak, silver and gold, a wolf's grey and an orc's bone.
public static partial class UiArt
{
    private static readonly Rgba Leather = Rgba.Hex(0x7A4E2C);
    private static readonly Rgba LeatherDark = Rgba.Hex(0x553420);
    private static readonly Rgba Fur = Rgba.Hex(0x9C7A52);
    private static readonly Rgba Oak = Rgba.Hex(0x8A5E34);
    private static readonly Rgba Silver = Rgba.Hex(0xD8DCE4);
    private static readonly Rgba Bone = Rgba.Hex(0xE8DDB8);
    private static readonly Rgba WolfGrey = Rgba.Hex(0x8C8C92);
    private static readonly Rgba Leaf = Rgba.Hex(0x5E8E3E);
    private static readonly Rgba Ruby = Rgba.Hex(0xB23A33);

    private static void Gear(Canvas c, string id)
    {
        switch (id)
        {
            case "gear_boar_spear":
                c.Line(2, 14, 11, 5, Oak);
                c.Line(3, 14, 12, 5, Oak.Scale(80));
                c.FillAndOutline([new(10, 3), new(14, 1), new(13, 6), new(11, 6)], Steel, Outline);
                c.Line(8, 9, 10, 7, Brass);
                break;
            case "gear_chief_sword":
                c.FillAndOutline([new(3, 11), new(11, 3), new(14, 1), new(13, 5), new(5, 13)], Steel, Outline);
                c.Line(5, 11, 12, 4, Silver);
                c.FillAndOutline([new(1, 9), new(3, 8), new(8, 13), new(7, 15)], Gold, Outline);
                c.FillAndOutline([new(0, 13), new(2, 11), new(4, 13), new(2, 15)], Leather, Outline);
                c.Set(5, 11, Ruby);
                break;
            case "gear_orc_cleaver":
                c.FillAndOutline([new(5, 2), new(13, 2), new(13, 8), new(7, 9)], SteelDark, Outline);
                c.Line(6, 3, 12, 3, Steel);
                c.Line(6, 9, 3, 14, Bone.Scale(70));
                c.Line(7, 9, 4, 14, Bone.Scale(60));
                break;
            case "gear_fur_hat":
                c.FillEllipse(2, 6, 12, 7, Fur);
                c.FillRect(2, 10, 12, 3, Fur.Scale(75));
                c.Line(3, 11, 12, 11, Fur.Shift(20));
                c.Set(8, 5, Ruby);
                c.OutlineShape(Outline);
                break;
            case "gear_iron_helm":
                c.FillEllipse(3, 3, 10, 10, SteelDark);
                c.FillRect(3, 8, 10, 4, SteelDark);
                c.Line(8, 3, 8, 12, Steel);
                c.FillRect(6, 9, 1, 3, Outline);
                c.FillRect(9, 9, 1, 3, Outline);
                c.OutlineShape(Outline);
                break;
            case "gear_leather_gloves":
                c.FillAndOutline([new(3, 13), new(3, 6), new(5, 3), new(7, 3), new(7, 6), new(8, 6), new(8, 13)], Leather, Outline);
                c.FillAndOutline([new(9, 13), new(9, 5), new(11, 3), new(13, 4), new(13, 13)], LeatherDark, Outline);
                c.Line(3, 11, 8, 11, Brass);
                break;
            case "gear_mail_shirt":
                c.FillAndOutline([new(2, 4), new(5, 2), new(11, 2), new(14, 4), new(12, 7), new(12, 14), new(4, 14), new(4, 7)], SteelDark, Outline);
                for (int y = 4; y < 14; y += 2)
                {
                    for (int x = 5 + (y % 4 == 0 ? 0 : 1); x < 12; x += 2)
                    {
                        c.Set(x, y, Steel);
                    }
                }

                break;
            case "gear_wolf_cloak":
                c.FillAndOutline([new(4, 2), new(12, 2), new(14, 14), new(2, 14)], WolfGrey, Outline);
                c.Line(5, 4, 3, 13, WolfGrey.Shift(22));
                c.Line(10, 4, 12, 13, WolfGrey.Scale(80));
                c.FillRect(6, 2, 4, 2, Bone);
                break;
            case "gear_oak_shield":
                c.FillAndOutline([new(3, 2), new(13, 2), new(13, 8), new(8, 14), new(3, 8)], Oak, Outline);
                c.Line(8, 3, 8, 12, Oak.Scale(75));
                c.Line(4, 5, 12, 5, Brass);
                c.Set(8, 7, GoldLight);
                break;
            case "gear_road_boots":
                c.FillAndOutline([new(3, 2), new(7, 2), new(7, 11), new(9, 12), new(9, 14), new(2, 14), new(2, 11)], Leather, Outline);
                c.FillAndOutline([new(9, 3), new(13, 3), new(13, 11), new(15, 12), new(15, 14), new(9, 14)], LeatherDark, Outline);
                c.Line(2, 5, 7, 5, Brass);
                break;
            case "gear_seal_ring":
                c.FillEllipse(4, 5, 9, 9, Gold);
                c.FillEllipse(6, 7, 5, 5, new Rgba(0, 0, 0, 0));
                c.FillRect(6, 2, 5, 4, Gold.Scale(85));
                c.Set(8, 3, Burnt);
                c.OutlineShape(Outline);
                break;
            case "gear_silver_ring":
                c.FillEllipse(4, 5, 9, 9, Silver);
                c.FillEllipse(6, 7, 5, 5, new Rgba(0, 0, 0, 0));
                c.FillEllipse(7, 2, 3, 3, Rgba.Hex(0x5A8ED8));
                c.OutlineShape(Outline);
                break;
            case "gear_orc_fang":
                c.Line(2, 1, 7, 6, Leather);
                c.Line(3, 1, 8, 6, LeatherDark);
                c.Line(14, 1, 9, 6, Leather);
                c.Line(13, 1, 8, 6, LeatherDark);
                c.FillAndOutline([new(5, 6), new(11, 6), new(10, 10), new(8, 15), new(6, 10)], Bone, Outline);
                c.Line(7, 7, 8, 12, Bone.Scale(80));
                c.FillRect(6, 5, 5, 2, Brass);
                break;
            case "gear_grove_charm":
                c.Line(3, 2, 8, 6, Leather);
                c.Line(13, 2, 8, 6, Leather);
                c.FillEllipse(5, 6, 7, 8, Leaf);
                c.Line(8, 7, 8, 13, Leaf.Scale(70));
                c.Set(7, 9, Good);
                c.OutlineShape(Outline);
                break;
            default:
                throw new InvalidOperationException($"UiArt has no icon for gear '{id}'.");
        }
    }
}
