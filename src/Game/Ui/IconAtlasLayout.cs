namespace Game.Ui;

/// <summary>
/// The layout of the icon atlas <c>src/Game/art/atlas_icons.png</c> (iteration 2, wave 2, docs/iteration2/04_ui_design.md A7),
/// shared by <c>tools/ArtGen</c> (which draws it) and the game (which cuts the icons from it). Plain C# without Godot: ArtGen and
/// the tests compile this file. Every icon is drawn on a 16×16 grid and enlarged ×4 (nearest) into a 64×64 cell; the cells are
/// in the order of <see cref="Ids"/>, <see cref="Columns"/> to a row, so adding an id at the end never moves the others.
/// Which game id (item, building, profession...) shows which icon is data: <c>data/ui/icons.json</c>.
/// </summary>
public static class IconAtlasLayout
{
    /// <summary>Path of the atlas under <c>src/Game/</c>.</summary>
    public const string ResourcePath = "art/atlas_icons.png";

    /// <summary>Icons per row.</summary>
    public const int Columns = 16;

    /// <summary>Side of an icon in logical pixels.</summary>
    public const int Logical = 16;

    /// <summary>Enlargement of a logical pixel.</summary>
    public const int Scale = 4;

    /// <summary>Side of a cell in the atlas.</summary>
    public const int Cell = Logical * Scale;

    /// <summary>Width of the atlas.</summary>
    public const int Width = Columns * Cell;

    /// <summary>Every icon id, in cell order.</summary>
    public static IReadOnlyList<string> Ids { get; } =
    [
        // Items (14).
        "item_wheat", "item_berries", "item_vegetable", "item_flour", "item_bread", "item_wood", "item_lumber", "item_stone",
        "item_stone_block", "item_ore", "item_ingot", "item_sword", "item_bow", "item_gold",

        // Top bar groups (7) and the residents.
        "group_food", "group_wood", "group_stone", "group_metal", "group_weapon", "group_money", "group_storage", "group_residents",

        // Professions (12).
        "prof_builder", "prof_lumberjack", "prof_stonemason", "prof_miner", "prof_farmer", "prof_hunter", "prof_guard",
        "prof_archer", "prof_craftsman", "prof_blacksmith", "prof_healer", "prof_armorer",

        // Jobs (8).
        "job_farm", "job_craft", "job_forage", "job_chop", "job_quarry", "job_mine", "job_plant", "job_train",

        // Build menu categories (7) and windows (9).
        "cat_housing", "cat_food", "cat_mining", "cat_crafts", "cat_military", "cat_defense", "cat_other",
        "win_build", "win_stocks", "win_residents", "win_production", "win_trade", "win_map", "win_hero", "win_factions", "win_chronicle",

        // Orders (10).
        "order_hold", "order_follow", "order_release", "order_shelter", "order_alarm", "order_attack", "order_retreat",
        "order_patrol", "order_rally", "order_march",

        // States (14), relations (2: hostile is order_attack) and map layers (7).
        "state_lock", "state_alert", "state_check", "state_clock", "state_worker", "state_home", "state_health", "state_enter",
        "state_exit", "state_rise", "state_fall", "state_pause", "state_shield", "state_sword",
        "rel_ally", "rel_neutral",
        "layer_settlement", "layer_camp", "layer_chest", "layer_ruins", "layer_power", "layer_raid", "layer_view",

        // Building symbols that nothing else stands for (10).
        "bld_hall", "bld_mill", "bld_tower", "bld_wall", "bld_tavern", "bld_chapel", "bld_well",
        "bld_siege", "bld_lodge", "bld_stable",

        // UI v2 (FINAL-SPEC §6): the orders «На стену» and «К башне», and the settings gear.
        "order_wall", "order_tower", "ui_gear",
    ];

    /// <summary>Rows of the atlas.</summary>
    public static int Rows => (Ids.Count + Columns - 1) / Columns;

    /// <summary>Height of the atlas.</summary>
    public static int Height => Rows * Cell;

    /// <summary>The cell index of <paramref name="id"/>; throws when there is none (a typo is a bug, not data).</summary>
    public static int IndexOf(string id)
    {
        for (int i = 0; i < Ids.Count; i++)
        {
            if (Ids[i] == id)
            {
                return i;
            }
        }

        throw new KeyNotFoundException($"No icon '{id}' in the icon atlas.");
    }

    /// <summary>True when the atlas has an icon <paramref name="id"/>.</summary>
    public static bool Has(string id) => Ids.Contains(id);

    /// <summary>The left edge of the cell of <paramref name="id"/> in the atlas.</summary>
    public static int CellX(string id) => IndexOf(id) % Columns * Cell;

    /// <summary>The top edge of the cell of <paramref name="id"/> in the atlas.</summary>
    public static int CellY(string id) => IndexOf(id) / Columns * Cell;
}
