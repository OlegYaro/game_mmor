namespace Core.Raids;

/// <summary>
/// How a raid storms the player's settlement (wave 2, 03_plan §C п. 3, 07_critic_siege С12: one system of habits, used by the
/// raids and later by the siege). Chosen by seed when the raid is decided (<c>raids.json habits</c>), announced in the
/// warning, kept in <see cref="Factions.PartyRecord.Habit"/>. Values are hashed and saved by name; append only (v1 adds
/// «barrage» with the catapult).
/// </summary>
public enum RaidHabit : byte
{
    /// <summary>No habit: the player's own raid, a test raid of the console, a party of a save from before format v23.</summary>
    None = 0,

    /// <summary>Straight at the gate nearest to the entry; ladders on the wall nearest to the entry.</summary>
    Direct = 1,

    /// <summary>The ladders go up where the wall is defended least (<see cref="Content.WeakWallDef"/>); no gate first.</summary>
    WeakWall = 2,
}

/// <summary>Save and data names of <see cref="RaidHabit"/> (snake_case, indexed by value, append only).</summary>
public static class RaidHabits
{
    /// <summary>The names by value.</summary>
    public static IReadOnlyList<string> Names { get; } = ["none", "direct", "weak_wall"];

    /// <summary>The name of <paramref name="habit"/>.</summary>
    public static string NameOf(RaidHabit habit) => (int)habit < Names.Count ? Names[(int)habit] : Names[0];

    /// <summary>The habit named <paramref name="name"/>; false for an unknown name.</summary>
    public static bool TryParse(string? name, out RaidHabit habit)
    {
        for (int i = 0; i < Names.Count; i++)
        {
            if (string.Equals(Names[i], name, StringComparison.Ordinal))
            {
                habit = (RaidHabit)i;
                return true;
            }
        }

        habit = RaidHabit.None;
        return false;
    }
}
