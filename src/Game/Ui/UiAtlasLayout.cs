namespace Game.Ui;

/// <summary>
/// One piece of the interface atlas <c>src/Game/art/atlas_ui.png</c> (ADR 0019): its place in the atlas and, for a frame, the
/// 9-slice margins (the corners keep their size, the edges and the centre stretch). Sizes are atlas pixels: the art is drawn
/// at art size and enlarged ×<see cref="UiAtlasLayout.Scale"/>, so one art pixel is 4×4 here; the game shows the atlas at
/// <see cref="UiAtlasLayout.LogicalScale"/> layout pixels per art pixel (2×2 on a 1920×1080 screen, as before), the extra
/// density and the mipmaps keep the frames sharp at an interface scale of 0.83 and 1.33 (iteration 2, ADR 0032).
/// </summary>
/// <param name="Id">Piece id.</param>
/// <param name="X">Left edge in the atlas.</param>
/// <param name="Y">Top edge in the atlas.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
/// <param name="Left">Left 9-slice margin (0 for a picture that is not stretched).</param>
/// <param name="Top">Top margin.</param>
/// <param name="Right">Right margin.</param>
/// <param name="Bottom">Bottom margin.</param>
public readonly record struct UiPiece(string Id, int X, int Y, int Width, int Height, int Left, int Top, int Right, int Bottom);

/// <summary>
/// The layout of the interface atlas, shared by <c>tools/ArtGen</c> (which draws it) and the game (which cuts its style boxes,
/// cursors and seals from it). Plain C# without Godot: ArtGen and the tests compile this file. The pieces are packed in
/// shelves in the order of <see cref="Pieces"/>, so adding one never moves the ones before it on an earlier shelf.
/// </summary>
public static class UiAtlasLayout
{
    /// <summary>Path of the atlas under <c>src/Game/</c>.</summary>
    public const string ResourcePath = "art/atlas_ui.png";

    /// <summary>Width of the atlas.</summary>
    public const int Width = 512;

    /// <summary>Atlas pixels per art pixel (iteration 2: ×4, was ×2).</summary>
    public const int Scale = 4;

    /// <summary>Layout pixels (1920×1080) per art pixel: the game shows the atlas at this size.</summary>
    public const int LogicalScale = 2;

    /// <summary>Atlas pixels per layout pixel.</summary>
    public const int Density = Scale / LogicalScale;

    /// <summary>Gap between pieces: one art pixel, so the coarser mipmaps do not bleed one piece into the next.</summary>
    public const int Gap = Scale;

    // Id, art size (half of the atlas size), 9-slice margins in art pixels (left, top, right, bottom).
    private static readonly (string Id, int W, int H, int L, int T, int R, int B)[] _art =
    [
        ("wood_panel", 24, 24, 8, 8, 8, 8),
        ("wood_inset", 16, 16, 5, 5, 5, 5),
        ("alarm_panel", 24, 24, 8, 8, 8, 8),
        ("hud_strip", 32, 24, 8, 6, 8, 9),
        ("parchment", 32, 32, 10, 10, 10, 10),
        ("letter", 48, 48, 14, 14, 14, 14),
        ("scroll", 32, 20, 9, 5, 9, 5),
        ("toast", 24, 16, 8, 5, 5, 5),
        ("button", 16, 16, 5, 5, 5, 5),
        ("button_hover", 16, 16, 5, 5, 5, 5),
        ("button_pressed", 16, 16, 5, 5, 5, 5),
        ("button_disabled", 16, 16, 5, 5, 5, 5),
        ("button_gold", 16, 16, 5, 5, 5, 5),
        ("button_gold_hover", 16, 16, 5, 5, 5, 5),
        ("button_gold_pressed", 16, 16, 5, 5, 5, 5),
        ("button_danger", 16, 16, 5, 5, 5, 5),
        ("button_danger_hover", 16, 16, 5, 5, 5, 5),
        ("tab", 16, 16, 5, 5, 5, 5),
        ("tab_pressed", 16, 16, 5, 5, 5, 5),
        ("card", 16, 16, 5, 5, 5, 5),
        ("card_hover", 16, 16, 5, 5, 5, 5),
        ("card_chosen", 16, 16, 5, 5, 5, 5),
        ("slot", 12, 12, 4, 4, 4, 4),
        ("slot_low", 12, 12, 4, 4, 4, 4),
        ("slot_none", 12, 12, 4, 4, 4, 4),
        ("bar_bg", 12, 8, 3, 3, 3, 3),
        ("bar_good", 12, 8, 3, 3, 3, 3),
        ("bar_warn", 12, 8, 3, 3, 3, 3),
        ("bar_bad", 12, 8, 3, 3, 3, 3),
        ("field", 16, 12, 4, 4, 4, 4),
        ("divider", 32, 4, 6, 0, 6, 0),
        ("cursor_gauntlet", 16, 16, 0, 0, 0, 0),
        ("cursor_hand", 16, 16, 0, 0, 0, 0),
        ("seal_threat", 16, 16, 0, 0, 0, 0),
        ("seal_good", 16, 16, 0, 0, 0, 0),
        ("seal_diplomacy", 16, 16, 0, 0, 0, 0),
        ("horn", 16, 16, 0, 0, 0, 0),
        ("arrow", 16, 16, 0, 0, 0, 0),
        ("mark_sword", 12, 12, 0, 0, 0, 0),
        ("mark_crown", 12, 12, 0, 0, 0, 0),
        ("mark_cross", 12, 12, 0, 0, 0, 0),
        ("mark_sack", 12, 12, 0, 0, 0, 0),
        ("mark_fire", 12, 12, 0, 0, 0, 0),

        // Wave 2b: the squads' banners over their formation (the squad's colour and number).
        ("banner_1", 12, 20, 0, 0, 0, 0),
        ("banner_2", 12, 20, 0, 0, 0, 0),
        ("banner_3", 12, 20, 0, 0, 0, 0),
        ("banner_4", 12, 20, 0, 0, 0, 0),
        ("banner_5", 12, 20, 0, 0, 0, 0),
        ("banner_6", 12, 20, 0, 0, 0, 0),
        ("banner_7", 12, 20, 0, 0, 0, 0),
        ("banner_8", 12, 20, 0, 0, 0, 0),
        ("banner_9", 12, 20, 0, 0, 0, 0),

        // Wave 5a: the hero's gear (one icon per piece of data/heroes/gear.json, «icon_» + its id) and an empty slot of the hero window.
        ("icon_gear_boar_spear", 16, 16, 0, 0, 0, 0),
        ("icon_gear_chief_sword", 16, 16, 0, 0, 0, 0),
        ("icon_gear_fur_hat", 16, 16, 0, 0, 0, 0),
        ("icon_gear_grove_charm", 16, 16, 0, 0, 0, 0),
        ("icon_gear_iron_helm", 16, 16, 0, 0, 0, 0),
        ("icon_gear_leather_gloves", 16, 16, 0, 0, 0, 0),
        ("icon_gear_mail_shirt", 16, 16, 0, 0, 0, 0),
        ("icon_gear_oak_shield", 16, 16, 0, 0, 0, 0),
        ("icon_gear_orc_cleaver", 16, 16, 0, 0, 0, 0),
        ("icon_gear_orc_fang", 16, 16, 0, 0, 0, 0),
        ("icon_gear_road_boots", 16, 16, 0, 0, 0, 0),
        ("icon_gear_seal_ring", 16, 16, 0, 0, 0, 0),
        ("icon_gear_silver_ring", 16, 16, 0, 0, 0, 0),
        ("icon_gear_wolf_cloak", 16, 16, 0, 0, 0, 0),
    ];

    /// <summary>Prefix of the hero's gear icons: <c>icon_</c> + the gear id (wave 5a).</summary>
    public const string GearPrefix = "icon_";

    /// <summary>The atlas piece of the icon of gear <paramref name="gearId"/>.</summary>
    public static string GearIconId(string gearId) => GearPrefix + gearId;

    /// <summary>
    /// The colours of the squads 1 to 9 as 0xRRGGBB (wave 2b): the banner over the formation (drawn by ArtGen), the badge in the
    /// strip by the minimap and the rings of the army overlay use the same.
    /// </summary>
    public static IReadOnlyList<int> SquadColors { get; } =
    [
        0xFFCC4D, 0x73CCFF, 0xFF8CBF, 0x99FF80, 0xCCA6FF, 0xFF9959, 0x66FFE6, 0xF2F28C, 0xD9D9D9,
    ];

    /// <summary>The id of the banner piece of squad <paramref name="number"/> (1 to 9).</summary>
    public static string BannerId(int number) => "banner_" + Math.Clamp(number, 1, 9).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static readonly Lazy<(IReadOnlyList<UiPiece> Pieces, int Height)> _packed = new(Pack);

    /// <summary>Every piece, in drawing order.</summary>
    public static IReadOnlyList<UiPiece> Pieces => _packed.Value.Pieces;

    /// <summary>Height of the atlas.</summary>
    public static int Height => _packed.Value.Height;

    /// <summary>The piece <paramref name="id"/>; throws when there is none (a typo is a bug, not data).</summary>
    public static UiPiece Get(string id) =>
        Pieces.FirstOrDefault(p => p.Id == id) is { Id: not null } piece ? piece : throw new KeyNotFoundException($"No UI atlas piece '{id}'.");

    // Shelf packing: left to right, a new shelf when the row is full; the height is rounded up to a multiple of 8.
    private static (IReadOnlyList<UiPiece>, int) Pack()
    {
        var pieces = new List<UiPiece>(_art.Length);
        int x = Gap;
        int y = Gap;
        int shelf = 0;
        foreach ((string id, int w, int h, int l, int t, int r, int b) in _art)
        {
            int width = w * Scale;
            int height = h * Scale;
            if (x + width + Gap > Width)
            {
                x = Gap;
                y += shelf + Gap;
                shelf = 0;
            }

            pieces.Add(new UiPiece(id, x, y, width, height, l * Scale, t * Scale, r * Scale, b * Scale));
            x += width + Gap;
            shelf = Math.Max(shelf, height);
        }

        int total = y + shelf + Gap;
        return (pieces, (total + 7) / 8 * 8);
    }
}
