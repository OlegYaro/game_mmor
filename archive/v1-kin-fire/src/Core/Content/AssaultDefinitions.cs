using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The assault commander (iteration 2, Б4, 03_combat_design §7 and §16, ADR 0033), <c>data/balance/assault.json</c>: how the
/// commander of a raid (and of the player's own «Штурм!») rates the fronts of a settlement, picks its tactics and changes them,
/// and the camps' personalities that replace the coin of the raid habit. The score of a tactic at a front is
/// <c>capacity × 1000 / (eta + risk × riskTicks + dist × distanceWeight + 1) × personality[tactic] / 1000</c>, with
/// <c>risk = (defenders × defenderPoints + towers × towerPoints + cauldron × cauldronPoints) × personality.riskPermille / 1000</c>.
/// The withdrawal by power is <c>raids.json retreatPowerPermille</c>, by time <c>raids.json maxSiegeTicks</c>. Exactly one
/// definition; all numbers are provisional (calibrated by the stands of step 3a-4).
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="EvaluateTicks">The commander looks at its fronts once in this many ticks (and on its events).</param>
/// <param name="SwitchGainPermille">A new tactic is taken only when its score beats the current one by this share, in thousandths.</param>
/// <param name="MinHoldTicks">...and only when the current one has been held this many ticks.</param>
/// <param name="ReviewLossPermille">Losses of this share of the power since the last look make a look at once (an event).</param>
/// <param name="FrontSegmentTiles">Length in tiles of one stretch of wall that is a front of its own.</param>
/// <param name="FrontDefenderTiles">The defenders of a front are those within this many tiles of it (Chebyshev).</param>
/// <param name="MultiFrontPowerPermille">With its power at least this share of the defenders' the commander strikes at more than one front.</param>
/// <param name="MaxFronts">Most fronts struck at once (with the advantage above).</param>
/// <param name="ReservePermille">Share of the power kept back as the reserve, sent into the first front that opens (tactic Storm).</param>
/// <param name="CarriersPerLadder">Ladder carriers per ladder (the second in case the first falls).</param>
/// <param name="MaxLaddersPerFront">Most ladders set up at one stretch of wall.</param>
/// <param name="RamEscortTiles">The ram's escort fights within this many tiles of it (Chebyshev).</param>
/// <param name="Risk">The points of the risk of a front.</param>
/// <param name="Capacity">How many fighters a second each kind of front lets through.</param>
/// <param name="Withdraw">The withdrawal by flight.</param>
/// <param name="Personalities">The camps' personalities: the weights of the tactics; one is chosen by seed when the camp is made.</param>
/// <param name="PlayerPersonality">The personality of the commander of the player's own assault.</param>
public sealed record AssaultBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("True while the numbers are placeholders.")] bool Provisional,
    [property: Range(1, 1000)] [property: Description("The commander looks at its fronts once in this many ticks (and on its events).")] int EvaluateTicks,
    [property: Range(0, 10000)] [property: Description("A new tactic is taken only when its score beats the current one by this share, in thousandths (hysteresis).")] int SwitchGainPermille,
    [property: Range(0, 100000)] [property: Description("...and only when the current tactic has been held this many ticks.")] int MinHoldTicks,
    [property: Range(1, 1000)] [property: Description("Losses of this share of the power since the last look make a look at once, in thousandths.")] int ReviewLossPermille,
    [property: Range(1, 16)] [property: Description("Length in tiles of one stretch of wall that is a front of its own.")] int FrontSegmentTiles,
    [property: Range(1, 32)] [property: Description("The defenders of a front are those within this many tiles of it (Chebyshev).")] int FrontDefenderTiles,
    [property: Range(1000, 100000)] [property: Description("With its power at least this share of the defenders' (thousandths) the commander strikes at more than one front.")] int MultiFrontPowerPermille,
    [property: Range(1, 8)] [property: Description("Most fronts struck at once.")] int MaxFronts,
    [property: Range(0, 1000)] [property: Description("Share of the power kept back as the reserve, in thousandths.")] int ReservePermille,
    [property: Range(1, 8)] [property: Description("Ladder carriers per ladder.")] int CarriersPerLadder,
    [property: Range(1, 8)] [property: Description("Most ladders set up at one stretch of wall.")] int MaxLaddersPerFront,
    [property: Range(1, 16)] [property: Description("The ram's escort fights within this many tiles of it (Chebyshev).")] int RamEscortTiles,
    [property: Description("The points of the risk of a front.")] AssaultRiskDef Risk,
    [property: Description("How many fighters a second each kind of front lets through.")] AssaultCapacityDef Capacity,
    [property: Description("The withdrawal by flight (by power: raids.json retreatPowerPermille; by time: raids.json maxSiegeTicks).")] AssaultWithdrawDef Withdraw,
    [property: Description("The camps' personalities (weights of the tactics, in thousandths); one is chosen by seed when the camp is made.")]
    IReadOnlyList<AssaultPersonalityDef> Personalities,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The personality of the commander of the player's own assault.")]
    string PlayerPersonality) : IContentDef
{
    /// <summary>The personality with id <paramref name="id"/>, or null.</summary>
    public AssaultPersonalityDef? PersonalityOf(string id)
    {
        foreach (AssaultPersonalityDef personality in Personalities)
        {
            if (string.Equals(personality.Id, id, StringComparison.Ordinal))
            {
                return personality;
            }
        }

        return null;
    }

    /// <summary>The personality that takes the place of the old raid habit <paramref name="habit"/> (<see cref="AssaultPersonalityDef.Habit"/>), or null.</summary>
    public AssaultPersonalityDef? PersonalityOfHabit(string habit)
    {
        foreach (AssaultPersonalityDef personality in Personalities)
        {
            if (string.Equals(personality.Habit, habit, StringComparison.Ordinal))
            {
                return personality;
            }
        }

        return null;
    }

    /// <summary>Checks the personalities (at least one, ids and old habits once each, one with a weight) and the player's personality.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Personalities.Count == 0)
        {
            yield return ("personalities", "At least one personality is needed.");
        }
        else if (Personalities.All(p => p.Weight == 0))
        {
            yield return ("personalities", "At least one personality needs a weight above 0.");
        }

        for (int i = 0; i < Personalities.Count; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(Personalities[j].Id, Personalities[i].Id, StringComparison.Ordinal))
                {
                    yield return ($"personalities[{i}].id", $"The personality '{Personalities[i].Id}' is listed twice.");
                }

                if (Personalities[i].Habit is { } habit && string.Equals(Personalities[j].Habit, habit, StringComparison.Ordinal))
                {
                    yield return ($"personalities[{i}].habit", $"The old habit '{habit}' is taken by two personalities.");
                }
            }

            // The old habits are the fixed names of the raid's habit (raids.json habits), "none" being no habit.
            if (Personalities[i].Habit is { } old && !(Raids.RaidHabits.TryParse(old, out Raids.RaidHabit parsed) && parsed != Raids.RaidHabit.None))
            {
                yield return ($"personalities[{i}].habit", $"'{old}' is no old habit ({string.Join(", ", Raids.RaidHabits.Names.Skip(1))}).");
            }
        }

        if (PersonalityOf(PlayerPersonality) is null)
        {
            yield return ("playerPersonality", $"'{PlayerPersonality}' is not one of the personalities.");
        }
    }
}

/// <summary>The points of the risk of a front (03_combat_design §7.1), section <c>risk</c> of <c>assault.json</c>.</summary>
/// <param name="DefenderPoints">Points per defender within the front's reach.</param>
/// <param name="TowerPoints">Points per tower that reaches the front.</param>
/// <param name="CauldronPoints">Points of a cauldron at the front.</param>
/// <param name="RiskTicks">Ticks of the score's denominator one point of risk is worth.</param>
/// <param name="DistanceWeight">Ticks of the score's denominator one tile of the way from the raid's entry is worth.</param>
public sealed record AssaultRiskDef(
    [property: Range(0, 1000)] [property: Description("Points per defender within the front's reach.")] int DefenderPoints,
    [property: Range(0, 1000)] [property: Description("Points per tower that reaches the front.")] int TowerPoints,
    [property: Range(0, 1000)] [property: Description("Points of a cauldron at the front.")] int CauldronPoints,
    [property: Range(0, 10000)] [property: Description("Ticks of the score's denominator one point of risk is worth.")] int RiskTicks,
    [property: Range(0, 1000)] [property: Description("Ticks of the score's denominator one tile of the way from the entry is worth.")] int DistanceWeight) : IContentSection;

/// <summary>How many fighters a second a front lets through (03_combat_design §7.1), section <c>capacity</c> of <c>assault.json</c>.</summary>
/// <param name="Ladder">A ladder (one climbs at a time).</param>
/// <param name="Breach">A breach in a wall.</param>
/// <param name="Gate">A broken gate (two abreast, the gate is 2×1).</param>
public sealed record AssaultCapacityDef(
    [property: Range(1, 16)] [property: Description("Fighters a second a ladder lets through.")] int Ladder,
    [property: Range(1, 16)] [property: Description("Fighters a second a breach lets through.")] int Breach,
    [property: Range(1, 16)] [property: Description("Fighters a second a broken gate lets through.")] int Gate) : IContentSection;

/// <summary>The withdrawal by flight (03_combat_design §7.1), section <c>withdraw</c> of <c>assault.json</c>.</summary>
/// <param name="RoutedPermille">The commander withdraws once this share of its power is routed, in thousandths.</param>
public sealed record AssaultWithdrawDef(
    [property: Range(1, 1000)] [property: Description("The commander withdraws once this share of its power is routed, in thousandths.")] int RoutedPermille) : IContentSection;

/// <summary>
/// A camp's personality (03_combat_design §7.5): the weights of the tactics in thousandths (1000: as rated), how much it fears the
/// risk, how often seed picks it, and the old raid habit (<c>raids.json habits</c>) it takes the place of in older saves.
/// </summary>
/// <param name="Id">The personality's id (also its text key).</param>
/// <param name="Weight">How often the seed picks it for a new camp, against the others.</param>
/// <param name="RiskPermille">How much the risk of a front weighs for it, in thousandths.</param>
/// <param name="Tactics">The weights of the tactics.</param>
/// <param name="Habit">The old raid habit it replaces when an older save is read; omitted: none.</param>
public sealed record AssaultPersonalityDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 1000)] [property: Description("How often the seed picks it for a new camp, against the others.")] int Weight,
    [property: Range(0, 10000)] [property: Description("How much the risk of a front weighs for it, in thousandths.")] int RiskPermille,
    [property: Description("The weights of the tactics, in thousandths (1000: as rated).")] AssaultTacticWeightsDef Tactics,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The old raid habit (raids.json habits) it replaces when an older save is read; omitted: none.")]
    string? Habit = null) : IContentSection;

/// <summary>The weights of the tactics of a personality, in thousandths (03_combat_design §7.1: the tower dock is v1).</summary>
/// <param name="Gate">Break the gate (with a ram and its escort).</param>
/// <param name="Escalade">Climb the walls by ladders.</param>
/// <param name="Breach">Go through a breach (a catapult made it, or a broken wall).</param>
/// <param name="Storm">Send the reserve into the first front that opened.</param>
/// <param name="Reserve">Keep the reserve back.</param>
/// <param name="Withdraw">Withdraw (a weight above 1000: it withdraws sooner).</param>
public sealed record AssaultTacticWeightsDef(
    [property: Range(0, 10000)] int Gate,
    [property: Range(0, 10000)] int Escalade,
    [property: Range(0, 10000)] int Breach,
    [property: Range(0, 10000)] int Storm,
    [property: Range(0, 10000)] int Reserve,
    [property: Range(0, 10000)] int Withdraw) : IContentSection;

/// <summary>File envelope for <c>data/balance/assault.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record AssaultBalanceFile(
    IReadOnlyList<AssaultBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
