using Core.Content;

namespace Core.Siege.Assault;

/// <summary>How the commander of an assault takes a front (iteration 2, Б4, 03_combat_design §7.1; the tower dock is v1). Saved by name; append only.</summary>
public enum AssaultTactic : byte
{
    /// <summary>No tactic yet (the commander has not looked).</summary>
    None = 0,

    /// <summary>Break a whole gate: the ram and its escort, or the fighters alone without one.</summary>
    Gate = 1,

    /// <summary>Climb a stretch of wall by ladders and go down inside.</summary>
    Escalade = 2,

    /// <summary>Go through a breach (a broken gate today; a wall knocked down with the catapult, 4a).</summary>
    Breach = 3,

    /// <summary>The reserve goes into the first front that opened.</summary>
    Storm = 4,

    /// <summary>The reserve waits at the entry.</summary>
    Reserve = 5,

    /// <summary>The assault turns back.</summary>
    Withdraw = 6,
}

/// <summary>The rating of the tactics (03_combat_design §7.1 with the «+ 1» of §16 п. 14) and their save names.</summary>
public static class AssaultTactics
{
    /// <summary>
    /// Fixed-point scale of a score: <c>capacity × 1000 / (…)</c> of the plan is a few units for a few hundred ticks, so the score is
    /// kept in thousandths of it, and a gain of 25 % is told apart (an engine precision, not balance).
    /// </summary>
    public const long ScoreScale = 1000;

    private const int Permille = 1000;

    /// <summary>The names by value (snake_case, append only).</summary>
    public static IReadOnlyList<string> Names { get; } = ["none", "gate", "escalade", "breach", "storm", "reserve", "withdraw"];

    /// <summary>The name of <paramref name="tactic"/>.</summary>
    public static string NameOf(AssaultTactic tactic) => (int)tactic < Names.Count ? Names[(int)tactic] : Names[0];

    /// <summary>The tactic named <paramref name="name"/>; false for an unknown name.</summary>
    public static bool TryParse(string? name, out AssaultTactic tactic)
    {
        for (int i = 0; i < Names.Count; i++)
        {
            if (string.Equals(Names[i], name, StringComparison.Ordinal))
            {
                tactic = (AssaultTactic)i;
                return true;
            }
        }

        tactic = AssaultTactic.None;
        return false;
    }

    /// <summary>
    /// The power of a fighter of <paramref name="unit"/> for the comparison of forces: the AI's raid points, else the player's unit's power
    /// of <c>campaign.json estimate</c> (as the battle theatre counts it).
    /// </summary>
    public static int PowerOf(ContentCatalog content, UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(unit);
        return unit.Power > 0 ? unit.Power : content.Campaign.Estimate.PowerOf(unit.Id);
    }

    /// <summary>The weight of <paramref name="tactic"/> in <paramref name="personality"/>, in thousandths (1000 for none).</summary>
    public static int WeightOf(AssaultPersonalityDef personality, AssaultTactic tactic)
    {
        ArgumentNullException.ThrowIfNull(personality);
        AssaultTacticWeightsDef w = personality.Tactics;
        return tactic switch
        {
            AssaultTactic.Gate => w.Gate,
            AssaultTactic.Escalade => w.Escalade,
            AssaultTactic.Breach => w.Breach,
            AssaultTactic.Storm => w.Storm,
            AssaultTactic.Reserve => w.Reserve,
            AssaultTactic.Withdraw => w.Withdraw,
            _ => Permille,
        };
    }

    /// <summary>
    /// The risk of <paramref name="front"/>: <c>(defenders × defenderPoints + towers × towerPoints + cauldron × cauldronPoints) × riskPermille
    /// / 1000</c> (03 §7.1).
    /// </summary>
    public static long RiskOf(AssaultBalanceDef rules, AssaultPersonalityDef personality, AssaultFront front)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(personality);
        ArgumentNullException.ThrowIfNull(front);
        AssaultRiskDef risk = rules.Risk;
        long points = ((long)front.Defenders * risk.DefenderPoints) + ((long)front.Towers * risk.TowerPoints) + ((long)front.Cauldron * risk.CauldronPoints);
        return points * personality.RiskPermille / Permille;
    }

    /// <summary>
    /// The score of taking <paramref name="front"/> by <paramref name="tactic"/> in <paramref name="eta"/> ticks (03 §7.1, §16 п. 14):
    /// <c>capacity × 1000 / (eta + risk × riskTicks + dist × distanceWeight + 1) × weight / 1000</c>, in <see cref="ScoreScale"/>.
    /// </summary>
    public static long Score(AssaultBalanceDef rules, AssaultPersonalityDef personality, AssaultFront front, AssaultTactic tactic, long eta)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(front);
        long denominator = Math.Max(0, eta) + (RiskOf(rules, personality, front) * rules.Risk.RiskTicks) + ((long)front.Dist * rules.Risk.DistanceWeight) + 1;
        long score = (long)front.Capacity * Permille * ScoreScale / denominator;
        return score * WeightOf(personality, tactic) / Permille;
    }
}
