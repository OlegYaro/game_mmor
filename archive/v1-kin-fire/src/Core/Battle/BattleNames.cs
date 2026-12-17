namespace Core.Battle;

/// <summary>Save, event and log names of the battle theatre's enums (snake_case, indexed by value, append only).</summary>
public static class BattleNames
{
    /// <summary>Names of <see cref="BattleKind"/>.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["defense", "assault", "field"];

    /// <summary>Names of <see cref="BattlePhase"/>.</summary>
    public static IReadOnlyList<string> Phases { get; } = ["threat", "deploy", "fight", "result", "approach", "assault", "withdraw"];

    /// <summary>Names of <see cref="BattleOutcome"/>.</summary>
    public static IReadOnlyList<string> Outcomes { get; } = ["held", "taken", "attackers_withdrew", "attackers_routed", "defenders_routed", "time_out"];

    /// <summary>Names of <see cref="BattleScale"/> (step 4, wave 4.3).</summary>
    public static IReadOnlyList<string> Scales { get; } = ["full", "small"];

    /// <summary>Names of <see cref="BattleSide"/>.</summary>
    public static IReadOnlyList<string> Sides { get; } = ["attacker", "defender"];

    /// <summary>Names of <see cref="BattleLedgerKind"/>.</summary>
    public static IReadOnlyList<string> LedgerKinds { get; } =
    [
        "joined", "fell", "loot_taken", "loot_returned", "gold_taken", "spent", "supplies_taken", "supplies_returned", "delivered", "shelter",
        "drafted", "released", "building_hit", "building_lost", "captive", "rout_cause", "taken", "first_on_wall",
    ];

    /// <summary>Names of <see cref="Combat.HitKind"/>.</summary>
    public static IReadOnlyList<string> HitKinds { get; } = ["melee", "arrow", "stone", "bolt", "ram", "oil", "fall", "covered"];

    /// <summary>The value of <paramref name="name"/> in <paramref name="names"/>, or -1.</summary>
    public static int IndexOf(IReadOnlyList<string> names, string? name)
    {
        ArgumentNullException.ThrowIfNull(names);
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
