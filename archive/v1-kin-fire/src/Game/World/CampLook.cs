using Core.Siege.Assault;
using Core.Sim;

namespace Game.World;

/// <summary>The character of a camp as its palisade shows it (step 3b, wave 3б.18, VIS-26): the camp's <c>assault.json</c> personality.</summary>
public enum CampCharacter
{
    /// <summary>The furious (<c>furious</c>): skulls on stakes along the palisade.</summary>
    Furious = 0,

    /// <summary>The cunning (<c>cunning</c>): brush, snares and feathers on the palisade.</summary>
    Cunning = 1,

    /// <summary>The cautious (<c>cautious</c>): a second row of sharpened stakes outside the palisade.</summary>
    Cautious = 2,
}

/// <summary>
/// Step 3b, wave 3б.18 «Кланы в лицо» (VIS-26), only the view: how a camp looks by its character and its clan. The palisade of a camp has three
/// looks (<see cref="CampCharacter"/>), and a totem pole of the clan's sign stands at every camp and stand. Nothing is stored: the character is the
/// camp's personality (<see cref="AssaultCommander.PersonalityOf"/>, the same on every load) and the sign its arms' totem (<see cref="ClanCrest"/>).
/// Godot-free, so the tests read the same plan the layer draws. The numbers here are the view's ([на глаз], not balance).
/// </summary>
public static class CampLook
{
    /// <summary>[на глаз] Every this-many-th tile of a furious camp's walls carries a stake with skulls.</summary>
    public const int FuriousStride = 3;

    /// <summary>[на глаз] Every this-many-th tile of a cunning camp's walls carries brush.</summary>
    public const int CunningStride = 2;

    /// <summary>The share of a camp's totem pole a stand's totem has (a stand is told from its camp, as its shield is).</summary>
    public const float StandScale = 0.7f;

    /// <summary>Art ids of the palisade looks, by <see cref="CampCharacter"/>.</summary>
    public static readonly IReadOnlyList<string> StakeArtIds = ["camp_stakes_furious", "camp_stakes_cunning", "camp_stakes_cautious"];

    /// <summary>Prefix of the art ids of the totem poles (the number is the <see cref="ClanTotem"/>).</summary>
    public const string TotemArtPrefix = "camp_totem_";

    /// <summary>
    /// Tile offsets from a camp's centre the totem pole is looked for at, in order: the first with nothing on it is taken (the camp's huts,
    /// bonfire and the stand's loot stand elsewhere).
    /// </summary>
    public static readonly IReadOnlyList<(int Dx, int Dy)> TotemPlaces = [(-2, 2), (2, -2), (-2, -2), (3, 0), (0, 3), (-3, 0), (0, -3), (4, 4), (-4, 4)];

    /// <summary>The character of <paramref name="personality"/> (an <c>assault.json</c> personality id); the furious for any other.</summary>
    public static CampCharacter CharacterOfId(string personality) => personality switch
    {
        "cunning" => CampCharacter.Cunning,
        "cautious" => CampCharacter.Cautious,
        _ => CampCharacter.Furious,
    };

    /// <summary>The character of settlement <paramref name="settlement"/> (a stand has its camp's).</summary>
    public static CampCharacter CharacterOf(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return CharacterOfId(AssaultCommander.PersonalityOf(sim, settlement).Id);
    }

    /// <summary>The art id of the palisade look of <paramref name="character"/>.</summary>
    public static string StakeArtId(CampCharacter character) => StakeArtIds[(int)character];

    /// <summary>The art id of the totem pole of <paramref name="totem"/>.</summary>
    public static string TotemArtId(ClanTotem totem) => TotemArtPrefix + (int)totem;

    /// <summary>
    /// The tiles that carry the look of <paramref name="character"/> among the wall tiles <paramref name="walls"/> of a camp centred on
    /// (<paramref name="centerX"/>, <paramref name="centerY"/>), in row order: every <see cref="FuriousStride"/>-th for the furious and every
    /// <see cref="CunningStride"/>-th for the cunning (on the wall itself), the tile just outside every wall for the cautious (their second
    /// row; a tile for which <paramref name="free"/> says no is left out, and so is one that is another wall's own tile).
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> StakeTiles(CampCharacter character, IReadOnlyCollection<(int X, int Y)> walls, int centerX, int centerY, Func<int, int, bool> free)
    {
        ArgumentNullException.ThrowIfNull(walls);
        ArgumentNullException.ThrowIfNull(free);
        List<(int X, int Y)> ordered = [.. walls.OrderBy(w => w.Y).ThenBy(w => w.X)];
        List<(int X, int Y)> tiles = [];
        switch (character)
        {
            case CampCharacter.Furious:
                for (int i = 0; i < ordered.Count; i += FuriousStride)
                {
                    tiles.Add(ordered[i]);
                }

                break;
            case CampCharacter.Cunning:
                for (int i = 1; i < ordered.Count; i += CunningStride)
                {
                    tiles.Add(ordered[i]);
                }

                break;
            default:
                HashSet<(int X, int Y)> own = [.. ordered];
                foreach ((int x, int y) in ordered)
                {
                    int dx = x - centerX;
                    int dy = y - centerY;
                    (int ox, int oy) = Math.Abs(dx) >= Math.Abs(dy) ? (x + Math.Sign(dx), y) : (x, y + Math.Sign(dy));
                    if (!own.Contains((ox, oy)) && free(ox, oy) && !tiles.Contains((ox, oy)))
                    {
                        tiles.Add((ox, oy));
                    }
                }

                break;
        }

        return tiles;
    }

    /// <summary>The first of <see cref="TotemPlaces"/> from (<paramref name="centerX"/>, <paramref name="centerY"/>) that <paramref name="free"/> accepts, or the centre's first place when none is.</summary>
    public static (int X, int Y) TotemTile(int centerX, int centerY, Func<int, int, bool> free)
    {
        ArgumentNullException.ThrowIfNull(free);
        foreach ((int dx, int dy) in TotemPlaces)
        {
            if (free(centerX + dx, centerY + dy))
            {
                return (centerX + dx, centerY + dy);
            }
        }

        return (centerX + TotemPlaces[0].Dx, centerY + TotemPlaces[0].Dy);
    }
}
