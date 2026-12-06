namespace Game.Ui;

/// <summary>Q13 (UX-06): what the cursor over the world says a click there does.</summary>
public enum CursorVerb
{
    /// <summary>The plain arrow: nothing selected and nothing to pick.</summary>
    Plain = 0,

    /// <summary>A click selects the fighter or the chief there (the pointing hand).</summary>
    Select = 1,

    /// <summary>A right click sends the selection there (the move cross of arrows).</summary>
    Move = 2,

    /// <summary>A right click attacks, storms the gate or razes the hut (the cross-hair).</summary>
    Attack = 3,

    /// <summary>
    /// A right click takes the selection up the wall or tower, to the hero or back to the barracks, or sends the chief to gather or open what
    /// is there (the pointing hand).
    /// </summary>
    Join = 4,

    /// <summary>A right click sets a ladder to the enemy wall (the up-and-down arrow).</summary>
    Climb = 5,

    /// <summary>Fighters are selected but a right click there does nothing or is refused (the «no» sign).</summary>
    Forbidden = 6,
}

/// <summary>
/// Q13 (UX-06): the cursor's verb from the hint at the cursor (<c>CommandMode.HintAt</c>, its translation keys
/// <c>ui.command.hint.*</c>). Plain C# without Godot (the tests link it); the overlay turns the verb into a cursor shape.
/// </summary>
public static class CursorVerbs
{
    private const string Prefix = "ui.command.hint.";

    /// <summary>
    /// The verb for the hint key at the cursor (null: no hint there) while <paramref name="selection"/>: fighters or the chief are selected
    /// (step 2 wave 2.7: the chief's hints — select him, his walk, his gathering and opening, his shelter).
    /// </summary>
    public static CursorVerb Of(string? hintKey, bool selection)
    {
        if (hintKey is null)
        {
            return selection ? CursorVerb.Forbidden : CursorVerb.Plain;
        }

        string hint = hintKey.StartsWith(Prefix, StringComparison.Ordinal) ? hintKey[Prefix.Length..] : hintKey;
        return hint switch
        {
            "fighter" or "fighter_selected" or "fighter_squad" or "chief" => CursorVerb.Select,
            "move" or "move_building" or "chief_move" => CursorVerb.Move,
            "attack" or "sortie" or "breach" or "raze" => CursorVerb.Attack,
            "follow" or "tower" or "wall" or "barracks" or "chief_gather" or "chief_open" => CursorVerb.Join,
            "ladder" => CursorVerb.Climb,
            "raze_refused" or "ladder_refused" or "tower_full" or "wall_full" or "chief_sheltered" => CursorVerb.Forbidden,
            _ => CursorVerb.Plain,
        };
    }
}
