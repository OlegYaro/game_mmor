namespace Game.Ui;

/// <summary>
/// UX-37: who keeps a plate where the town crowds (<see cref="ResidentPlates"/>). Out of a crowd every resident that needs a look keeps its
/// plate; «Плашки жителей у всех» (the player's own choice) thins nothing; by default in a crowd — <see cref="CrowdSize"/> residents or more in one cell of
/// <see cref="CellTiles"/>×<see cref="CellTiles"/> tiles — only the ones the player must know of, by rank (the selected and the hovered always,
/// then the hurt, the idle, the soldiers), at most <see cref="MaxPerCrowd"/>; the rest stand without plates. Godot-free for the tests and
/// deterministic: ties go to the lower index.
/// </summary>
public static class PlateCrowd
{
    /// <summary>Residents in one cell from which it is a crowd.</summary>
    public const int CrowdSize = 5;

    /// <summary>Most plates in one crowd (the named ones come on top).</summary>
    public const int MaxPerCrowd = 4;

    /// <summary>The side of a crowd's cell, in tiles.</summary>
    public const int CellTiles = 2;

    /// <summary>Rank of a resident that shows a plate only with «Плашки жителей у всех».</summary>
    public const int ForAll = 0;

    /// <summary>Rank of a healthy soldier.</summary>
    public const int Soldier = 1;

    /// <summary>Rank of a resident standing with nothing to do.</summary>
    public const int Idle = 2;

    /// <summary>Rank of a hurt resident.</summary>
    public const int Hurt = 3;

    /// <summary>Rank of the selected or hovered resident: never loses its plate.</summary>
    public const int Named = 4;

    /// <summary>Rank of a resident that carries no plate at all (it still counts for the crowd).</summary>
    public const int None = -1;

    /// <summary>The rank of a resident (the highest reason it has).</summary>
    public static int RankOf(bool named, bool hurt, bool idle, bool soldier, bool forAll) =>
        named ? Named : hurt ? Hurt : idle ? Idle : soldier ? Soldier : forAll ? ForAll : None;

    /// <summary>
    /// The indices (into <paramref name="residents"/>, ascending) of those who keep a plate; <paramref name="residents"/> holds every resident on
    /// the map with its tile and rank (<see cref="None"/> for one without a plate: it only makes the crowd).
    /// </summary>
    public static List<int> Keep(IReadOnlyList<(int TileX, int TileY, int Rank)> residents) => Keep(residents, thin: true);

    /// <summary>
    /// As <see cref="Keep(IReadOnlyList{ValueTuple{int, int, int}})"/>; without <paramref name="thin"/> (the player chose «Плашки жителей у
    /// всех») no crowd is thinned: everyone with a rank keeps the plate.
    /// </summary>
    public static List<int> Keep(IReadOnlyList<(int TileX, int TileY, int Rank)> residents, bool thin)
    {
        ArgumentNullException.ThrowIfNull(residents);
        if (!thin)
        {
            return [.. Enumerable.Range(0, residents.Count).Where(i => residents[i].Rank >= ForAll)];
        }

        var cells = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < residents.Count; i++)
        {
            (int x, int y, _) = residents[i];
            (int, int) cell = (Math.DivRem(x, CellTiles).Quotient, Math.DivRem(y, CellTiles).Quotient);
            if (!cells.TryGetValue(cell, out List<int>? members))
            {
                members = [];
                cells.Add(cell, members);
            }

            members.Add(i);
        }

        var kept = new List<int>();
        foreach (List<int> members in cells.Values)
        {
            if (members.Count < CrowdSize)
            {
                kept.AddRange(members.Where(i => residents[i].Rank >= ForAll));
                continue;
            }

            int room = MaxPerCrowd;
            foreach (int i in members.Where(i => residents[i].Rank > ForAll).OrderByDescending(i => residents[i].Rank).ThenBy(i => i))
            {
                if (residents[i].Rank == Named || room > 0)
                {
                    kept.Add(i);
                    room--;
                }
            }
        }

        kept.Sort();
        return kept;
    }
}
