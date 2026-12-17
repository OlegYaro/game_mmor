using System.Globalization;
using System.Text.Json;
using Core.Determinism;

namespace Game.World;

/// <summary>How the shield of the player's family is divided between its field and its second colour (VIS-15).</summary>
public enum FamilyDivision
{
    /// <summary>One colour, the second only as a rim.</summary>
    Plain = 0,

    /// <summary>Split down the middle.</summary>
    PerPale = 1,

    /// <summary>Split across.</summary>
    PerFess = 2,

    /// <summary>A chevron of the second colour.</summary>
    Chevron = 3,

    /// <summary>A diagonal band from the upper left.</summary>
    Bend = 4,
}

/// <summary>The figure on the shield of the player's family (VIS-15).</summary>
public enum FamilyFigure
{
    /// <summary>A tower.</summary>
    Tower = 0,

    /// <summary>An oak.</summary>
    Oak = 1,

    /// <summary>A sun.</summary>
    Sun = 2,

    /// <summary>An ear of wheat.</summary>
    Wheat = 3,

    /// <summary>A hammer.</summary>
    Hammer = 4,

    /// <summary>A star.</summary>
    Star = 5,

    /// <summary>A stag's head.</summary>
    Stag = 6,

    /// <summary>A key.</summary>
    Key = 7,

    /// <summary>A crown.</summary>
    Crown = 8,

    /// <summary>A fish.</summary>
    Fish = 9,
}

/// <summary>
/// The arms of the player's family (step 4 wave 4.8, VIS-15): a field tincture (one of six), a division (five), a figure (ten) and a
/// second colour (one of the eight of the player's family in <see cref="SquadColors"/>). Pure look: nothing of it is in the simulation, a
/// save or a hash.
/// </summary>
/// <param name="Field">Index of the field tincture (<see cref="FamilyCrest.FieldOf"/>).</param>
/// <param name="Division">How the shield is divided.</param>
/// <param name="Figure">The figure in the middle.</param>
/// <param name="Second">Index of the second colour in the player's family of <see cref="SquadColors"/>.</param>
public readonly record struct FamilyArms(int Field, FamilyDivision Division, FamilyFigure Figure, int Second);

/// <summary>
/// The look of the player's family (VIS-15, VIS-20): arms by the game's seed unless the player chose others in the new-game panel, the
/// colours the garrison (the field tincture), the regiments (the palette of eight, starting at the second colour) and the militia (linen)
/// wear. Godot-free (tested).
/// </summary>
public static class FamilyCrest
{
    /// <summary>Number of field tinctures.</summary>
    public const int FieldCount = 6;

    /// <summary>Number of divisions.</summary>
    public const int DivisionCount = 5;

    /// <summary>Number of figures.</summary>
    public const int FigureCount = 10;

    // Salts of the hashes (odd constants, fixed so a seed keeps its arms).
    private const ulong FieldSalt = 0xA24B_AED4_963E_E407UL;
    private const ulong DivisionSalt = 0x9FB2_1C65_1E98_DF25UL;
    private const ulong FigureSalt = 0xC6A4_A793_5BD1_E995UL;
    private const ulong SecondSalt = 0x1B87_3593_CC9E_2D51UL;

    /// <summary>Colour index of the garrison (the player's fighters of no regiment): the family's field tincture.</summary>
    public const int PrimaryColour = -1;

    /// <summary>Colour index of the militia: linen.</summary>
    public const int LinenColour = -2;

    /// <summary>How much lighter than a human's the skin of an orc is drawn (the shader multiplies it by this): 15 % (VIS-20).</summary>
    public const float OrcSkinLift = 1.15f;

    /// <summary>
    /// The colour of a fighter of <paramref name="side"/> with colour index <paramref name="colour"/> (VIS-20): the player's special indices
    /// (<see cref="PrimaryColour"/>, <see cref="LinenColour"/>) are the family's tincture and the militia's linen, any other index is the
    /// side's palette (<see cref="SquadColors.Of"/>).
    /// </summary>
    public static (float R, float G, float B) ColourOf(FamilyArms? arms, int side, int colour)
    {
        if (side == SquadColors.PlayerSide)
        {
            if (colour == LinenColour)
            {
                return Linen;
            }

            if (colour == PrimaryColour)
            {
                return arms is { } a ? PrimaryOf(a) : SquadColors.Of(side, 0);
            }
        }

        return SquadColors.Of(side, Math.Max(0, colour));
    }

    /// <summary>
    /// The colour index the player's fighter wears (VIS-20): a regiment of the militia is linen, any other regiment its colour of the palette of
    /// eight (<see cref="RegimentIndex"/>), a fighter of no regiment the garrison's primary colour when a soldier and linen when militia.
    /// </summary>
    public static int WornIndex(FamilyArms? arms, int regiment, bool militia, bool soldier)
    {
        if (militia)
        {
            return LinenColour;
        }

        if (regiment > 0)
        {
            return arms is { } a ? RegimentIndex(a, regiment) : SquadColors.IndexOf(SquadColors.PlayerSide, regiment);
        }

        return soldier ? PrimaryColour : 0;
    }

    /// <summary>The luma two colours of one shield must differ by, so the second colour and the figure read on the field.</summary>
    public const float MinContrast = 0.15f;

    // The tinctures of the field (linear RGB, 0 to 1): clear of the greens of the towns and the reds and browns of the orcs.
    private static readonly (float R, float G, float B)[] _fields =
    [
        (0.16f, 0.32f, 0.72f), // azure
        (0.1f, 0.46f, 0.5f), // teal
        (0.42f, 0.2f, 0.58f), // purpure
        (0.88f, 0.7f, 0.2f), // gold
        (0.82f, 0.84f, 0.86f), // silver
        (0.8f, 0.36f, 0.56f), // rose
    ];

    /// <summary>The linen of the militia: undyed cloth, the same for every family.</summary>
    public static readonly (float R, float G, float B) Linen = (0.86f, 0.8f, 0.64f);

    /// <summary>The arms of a game of <paramref name="seed"/> when nobody chose others.</summary>
    public static FamilyArms Of(ulong seed) => Variant(seed, 0);

    /// <summary>
    /// The <paramref name="index"/>-th arms of <paramref name="seed"/>: variant 0 is <see cref="Of"/>, the others are what the panel of a new
    /// game cycles through. The second colour is never too close to the field in brightness.
    /// </summary>
    public static FamilyArms Variant(ulong seed, int index)
    {
        ulong n = (uint)Math.Max(0, index);
        ulong mixed = seed + (n * 0x9E37_79B9_7F4A_7C15UL);
        int field = (int)(SplitMix64.Mix(mixed ^ FieldSalt) % FieldCount);
        var division = (FamilyDivision)(int)(SplitMix64.Mix(mixed ^ DivisionSalt) % DivisionCount);
        var figure = (FamilyFigure)(int)(SplitMix64.Mix(mixed ^ FigureSalt) % FigureCount);
        int second = (int)(SplitMix64.Mix(mixed ^ SecondSalt) % (ulong)SquadColors.CountOf(SquadColors.PlayerSide));
        for (int i = 0; i < SquadColors.CountOf(SquadColors.PlayerSide); i++)
        {
            int candidate = (second + i) % SquadColors.CountOf(SquadColors.PlayerSide);
            if (MathF.Abs(Luma(SecondOf(candidate)) - Luma(FieldOf(field))) >= MinContrast)
            {
                second = candidate;
                break;
            }
        }

        return new FamilyArms(field, division, figure, second);
    }

    /// <summary>The field tincture at <paramref name="index"/> (wrapped): the colour of the garrison.</summary>
    public static (float R, float G, float B) FieldOf(int index) => _fields[((index % FieldCount) + FieldCount) % FieldCount];

    /// <summary>The colour at <paramref name="index"/> of the player's palette of eight (wrapped).</summary>
    public static (float R, float G, float B) SecondOf(int index) => SquadColors.Of(SquadColors.PlayerSide, index);

    /// <summary>The first colour of the family: the field tincture, the tunic of the garrison.</summary>
    public static (float R, float G, float B) PrimaryOf(FamilyArms arms) => FieldOf(arms.Field);

    /// <summary>The second colour of the family (the division, the rim, the first regiment).</summary>
    public static (float R, float G, float B) SecondOf(FamilyArms arms) => SecondOf(arms.Second);

    /// <summary>The colour of the figure: the second colour, or the dark ink or the bone when it is too close to the field.</summary>
    public static (float R, float G, float B) FigureColourOf(FamilyArms arms)
    {
        (float R, float G, float B) second = SecondOf(arms);
        (float R, float G, float B) field = PrimaryOf(arms);
        if (arms.Division == FamilyDivision.Plain && MathF.Abs(Luma(second) - Luma(field)) >= MinContrast)
        {
            return second;
        }

        // On a divided shield the figure must stand out from both halves: take the darker or the lighter of the two extremes.
        return Luma(field) > 0.5f ? (0.1f, 0.09f, 0.12f) : (0.95f, 0.93f, 0.85f);
    }

    /// <summary>The index in the player's palette of the regiment number <paramref name="number"/> (1 is the first): the second colour, then on.</summary>
    public static int RegimentIndex(FamilyArms arms, int number) =>
        (arms.Second + Math.Max(0, number - 1)) % SquadColors.CountOf(SquadColors.PlayerSide);

    /// <summary>Perceived brightness of a colour, 0 to 1.</summary>
    public static float Luma((float R, float G, float B) c) => (0.299f * c.R) + (0.587f * c.G) + (0.114f * c.B);

    /// <summary>True when every part of <paramref name="arms"/> is in its range.</summary>
    public static bool IsValid(FamilyArms arms) =>
        arms.Field is >= 0 and < FieldCount
        && (int)arms.Division is >= 0 and < DivisionCount
        && (int)arms.Figure is >= 0 and < FigureCount
        && arms.Second >= 0 && arms.Second < SquadColors.CountOf(SquadColors.PlayerSide);

    /// <summary>The companion file of a game: <c>arms_&lt;seed&gt;_&lt;size&gt;.json</c> next to the saves (like the chronicle).</summary>
    public static string FileName(ulong seed, int mapSize) => string.Create(CultureInfo.InvariantCulture, $"arms_{seed}_{mapSize}.json");

    /// <summary>The arms as the JSON of the companion file.</summary>
    public static string ToJson(FamilyArms arms) =>
        string.Create(CultureInfo.InvariantCulture, $"{{\"field\":{arms.Field},\"division\":{(int)arms.Division},\"figure\":{(int)arms.Figure},\"second\":{arms.Second}}}");

    /// <summary>Reads the arms of a companion file; false for a broken file or one with a part out of range.</summary>
    public static bool TryParse(string json, out FamilyArms arms)
    {
        arms = default;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            var read = new FamilyArms(
                root.GetProperty("field").GetInt32(),
                (FamilyDivision)root.GetProperty("division").GetInt32(),
                (FamilyFigure)root.GetProperty("figure").GetInt32(),
                root.GetProperty("second").GetInt32());
            if (!IsValid(read))
            {
                return false;
            }

            arms = read;
            return true;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }
}

/// <summary>
/// Which arms the running game bears (VIS-15): the file next to the save if there is one, else the seed's. A new game's choice waits in
/// <see cref="Pending"/> until the host starts it and then goes into the file. Not simulation state.
/// </summary>
public static class FamilyArmsStore
{
    /// <summary>The arms the new-game panel chose for the game being started, or null (the seed's).</summary>
    public static FamilyArms? Pending { get; set; }

    /// <summary>The arms of the running game, or null before any game opened.</summary>
    public static FamilyArms? Current { get; private set; }

    /// <summary>Opens the arms of the game of <paramref name="seed"/> and <paramref name="mapSize"/>; a new game with a <see cref="Pending"/> choice writes it.</summary>
    public static FamilyArms Open(string directory, ulong seed, int mapSize, bool isNew)
    {
        string path = directory.Length > 0 ? Path.Combine(directory, FamilyCrest.FileName(seed, mapSize)) : string.Empty;
        FamilyArms arms = FamilyCrest.Of(seed);
        if (isNew && Pending is { } chosen && FamilyCrest.IsValid(chosen))
        {
            arms = chosen;
            Write(path, arms);
        }
        else if (isNew)
        {
            // A new game with the seed's own arms: a file of an earlier game of the same seed and size is stale.
            Forget(path);
        }
        else if (path.Length > 0 && File.Exists(path))
        {
            try
            {
                if (FamilyCrest.TryParse(File.ReadAllText(path), out FamilyArms read))
                {
                    arms = read;
                }
            }
            catch (IOException)
            {
                // an unreadable file: the seed's arms
            }
        }

        Pending = null;
        Current = arms;
        return arms;
    }

    /// <summary>Forgets the running game's arms (back to the menu).</summary>
    public static void Close() => Current = null;

    private static void Forget(string path)
    {
        try
        {
            if (path.Length > 0 && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // left as it is
        }
        catch (UnauthorizedAccessException)
        {
            // the same
        }
    }

    private static void Write(string path, FamilyArms arms)
    {
        if (path.Length == 0)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, FamilyCrest.ToJson(arms));
        }
        catch (IOException)
        {
            // the choice is lost, the look stays the seed's next time
        }
        catch (UnauthorizedAccessException)
        {
            // the same
        }
    }
}
