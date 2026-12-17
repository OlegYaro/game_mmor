namespace Game.Ui;

/// <summary>One portrait of the atlas: its id, the profession it shows (<see cref="PortraitAtlasLayout.NoProfession"/> for none) and
/// whether the face is a woman's.</summary>
/// <param name="Id">The portrait id (the named mockup faces keep their names, the others are <c>{profession}_{n}</c>).</param>
/// <param name="Profession">A profession id of <c>data/professions</c>, <c>none</c> or <c>hero</c>.</param>
/// <param name="Feminine">True for a woman's face.</param>
public readonly record struct PortraitEntry(string Id, string Profession, bool Feminine);

/// <summary>
/// The layout of the resident portrait atlas <c>src/Game/art/atlas_portraits.png</c> (UI v2 wave 2, FINAL-SPEC §6), shared by
/// <c>tools/ArtGen</c> (which draws it) and the game (which cuts and picks the portraits). Plain C# without Godot. Every portrait is
/// a 24×24 bust enlarged ×4 (nearest) into a 96×96 cell, in the order of <see cref="Entries"/>, <see cref="Columns"/> to a row:
/// adding an entry at the end never moves the others. Each profession has several faces of both kinds; <see cref="For"/> picks one
/// from a resident's stable number, so the same resident always shows the same face.
/// </summary>
public static class PortraitAtlasLayout
{
    /// <summary>Path of the atlas under <c>src/Game/</c>.</summary>
    public const string ResourcePath = "art/atlas_portraits.png";

    /// <summary>The profession key of a resident without a profession.</summary>
    public const string NoProfession = "none";

    /// <summary>The profession key of the hero (the chief).</summary>
    public const string Hero = "hero";

    /// <summary>Portraits per row.</summary>
    public const int Columns = 12;

    /// <summary>Side of a portrait in logical pixels.</summary>
    public const int Logical = 24;

    /// <summary>Enlargement of a logical pixel.</summary>
    public const int Scale = 4;

    /// <summary>Side of a cell in the atlas.</summary>
    public const int Cell = Logical * Scale;

    /// <summary>Width of the atlas.</summary>
    public const int Width = Columns * Cell;

    private static readonly Dictionary<string, int> _index = [];

    static PortraitAtlasLayout()
    {
        var list = new List<PortraitEntry>();

        // The 23 named faces of the mockups (docs/ui-redesign/v2/shared/sprites.js), in its order.
        list.AddRange(
        [
            new("cedric", "blacksmith", false), new("emmett", "farmer", false), new("fenna", "craftsman", true),
            new("hale", "lumberjack", false), new("edric", "guard", false), new("brina", "healer", true),
            new("nolan", "farmer", false), new("petra", "craftsman", true), new("varek", "lumberjack", false),
            new("maren", "lumberjack", false), new("orla", "stonemason", true), new("gwen", "craftsman", true),
            new("delia", NoProfession, true), new("garrick", "guard", false), new("tobin", "guard", false),
            new("silas", "guard", false), new("wistan", "archer", false), new("rowen", "archer", false),
            new("joren", "archer", false), new("alden", NoProfession, false), new("kira", NoProfession, true),
            new("builder", "builder", false), new("hero", Hero, false),
        ]);

        // Generated faces: every profession gets at least three men and two women.
        (string Profession, int Men, int Women)[] more =
        [
            ("builder", 2, 2), ("lumberjack", 0, 2), ("stonemason", 3, 1), ("miner", 3, 2), ("farmer", 1, 2),
            ("guard", 0, 2), ("archer", 0, 2), ("craftsman", 3, 0), ("blacksmith", 2, 2),
            ("healer", 3, 1), (NoProfession, 2, 0),
            ("levy", 3, 2), // step 4, wave 4.5 (A3-22): the levy's spearman, at the end so no other cell moves
        ];
        foreach ((string profession, int men, int women) in more)
        {
            for (int i = 0; i < men + women; i++)
            {
                list.Add(new($"{profession}_{i + 1}", profession, i >= men));
            }
        }

        Entries = list;
        for (int i = 0; i < list.Count; i++)
        {
            _index.Add(list[i].Id, i);
        }
    }

    /// <summary>Every portrait, in cell order.</summary>
    public static IReadOnlyList<PortraitEntry> Entries { get; }

    /// <summary>Rows of the atlas.</summary>
    public static int Rows => (Entries.Count + Columns - 1) / Columns;

    /// <summary>Height of the atlas.</summary>
    public static int Height => Rows * Cell;

    /// <summary>True when the atlas has a portrait <paramref name="id"/>.</summary>
    public static bool Has(string id) => _index.ContainsKey(id);

    /// <summary>The cell index of <paramref name="id"/>; throws when there is none (a typo is a bug, not data).</summary>
    public static int IndexOf(string id) =>
        _index.TryGetValue(id, out int i) ? i : throw new KeyNotFoundException($"No portrait '{id}' in the portrait atlas.");

    /// <summary>The entry of <paramref name="id"/>.</summary>
    public static PortraitEntry Entry(string id) => Entries[IndexOf(id)];

    /// <summary>The left edge of the cell of <paramref name="id"/> in the atlas.</summary>
    public static int CellX(string id) => IndexOf(id) % Columns * Cell;

    /// <summary>The top edge of the cell of <paramref name="id"/> in the atlas.</summary>
    public static int CellY(string id) => IndexOf(id) / Columns * Cell;

    /// <summary>The portraits of <paramref name="profession"/> (an unknown or empty one counts as none), in atlas order.</summary>
    public static IReadOnlyList<PortraitEntry> Of(string? profession)
    {
        string key = string.IsNullOrEmpty(profession) || !Entries.Any(e => e.Profession == profession) ? NoProfession : profession;
        return Entries.Where(e => e.Profession == key).ToList();
    }

    /// <summary>
    /// The portrait of a resident: one of its profession's faces (of the given kind when <paramref name="feminine"/> is set), chosen
    /// by <paramref name="seed"/> (a stable number of the resident, such as its name index). Pure and deterministic.
    /// </summary>
    public static string For(int seed, string? profession, bool? feminine = null)
    {
        IReadOnlyList<PortraitEntry> all = Of(profession);
        List<PortraitEntry> pool = feminine is bool f && all.Any(e => e.Feminine == f) ? all.Where(e => e.Feminine == f).ToList() : [.. all];
        return pool[(int)(Mix(seed) % (uint)pool.Count)].Id;
    }

    // A 32-bit integer hash (lowbias32), so neighbouring seeds land on unrelated faces.
    private static uint Mix(int seed)
    {
        uint x = unchecked((uint)seed);
        x ^= x >> 16;
        x = unchecked(x * 0x7feb352dU);
        x ^= x >> 15;
        x = unchecked(x * 0x846ca68bU);
        x ^= x >> 16;
        return x;
    }
}
