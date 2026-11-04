using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Core.Content;

/// <summary>
/// The guarded places of power on the map's lairs (wave 4, owner's decision Q9, MOT-016, CON-005; <c>data/balance/loot.json</c>
/// <c>lairs</c>; HoMM3 mines with their guards, <c>docs/audit/02_research.md</c> part 7). Every lair of the generated map is one:
/// what it is follows from what lies around it (<see cref="Kinds"/>, the first that fits), its guard grows with the calendar,
/// taking it pays a cache once and an income every morning, and the orcs come back for it now and then. Nothing of it is saved
/// beyond the opened flag of the point (<see cref="Loot.PoiStates"/>) and the fighters on the map. All numbers are provisional.
/// </summary>
/// <param name="Faction">Race id of the faction whose fighters guard and attack the places (the orcs).</param>
/// <param name="MaterializeTiles">A fighter of the player within this many tiles (Chebyshev) of a lair not taken brings its guard onto the map.</param>
/// <param name="DematerializeTiles">The guard leaves the map again once no fighter of the player is within this many tiles and it is quiet.</param>
/// <param name="QuietTicks">Ticks without damage after which a guard counts as quiet.</param>
/// <param name="GuardRings">Rings around the lair the guard stands on; a fighter whose post is within them belongs to the lair.</param>
/// <param name="ApproachRange">Chebyshev distance in tiles the hero sent to a lair walks up to.</param>
/// <param name="Guards">The kinds of guard (a pack of beasts, a squad of fighters).</param>
/// <param name="Kinds">The kinds of place, tried in order; the last one has no condition and takes every other lair.</param>
/// <param name="Captives">Professions a captive held at a place can have (specialists).</param>
/// <param name="CaptiveReason">Relation reason the people give when a freed captive finds no house and goes back to them.</param>
/// <param name="Assess">How the player's force is weighed against a guard for the words of the estimate.</param>
/// <param name="Attacks">The orcs' attacks on places the player has taken.</param>
public sealed record LairBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Faction,
    [property: Range(1, 256)] int MaterializeTiles,
    [property: Range(1, 512)] int DematerializeTiles,
    [property: Range(0, 100000)] int QuietTicks,
    [property: Range(1, 6)] int GuardRings,
    [property: Range(1, 16)] int ApproachRange,
    IReadOnlyList<LairGuardDef> Guards,
    IReadOnlyList<LairKindDef> Kinds,
    IReadOnlyList<string> Captives,
    [property: RegularExpression(ContentId.Pattern)] string CaptiveReason,
    LairAssessDef Assess,
    LairAttackDef Attacks) : IContentSection
{
    /// <summary>The condition of the kind that takes every lair no other kind fits.</summary>
    public const string AnyNear = "none";

    /// <summary>Pattern of what a kind looks for around its lair: a resource node or nothing.</summary>
    public const string NearPattern = "^(none|tree|stone|ore_vein|berry_bush)$";

    /// <summary>The guard with id <paramref name="id"/>, or null.</summary>
    public LairGuardDef? GuardOf(string id) => Guards.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.Ordinal));

    /// <summary>Checks the ranges, the ids and the order of the kinds.</summary>
    /// <returns>(JSON path below <c>lairs</c>, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (DematerializeTiles < MaterializeTiles)
        {
            yield return ("dematerializeTiles", "dematerializeTiles must not be below materializeTiles.");
        }

        if (Guards.Count == 0)
        {
            yield return ("guards", "At least one guard is required.");
        }

        for (int i = 0; i < Guards.Count; i++)
        {
            LairGuardDef guard = Guards[i];
            if (Guards.Take(i).Any(g => g.Id == guard.Id))
            {
                yield return ($"guards[{i}].id", $"Guard '{guard.Id}' is defined twice.");
            }

            if (guard.Units.Count == 0)
            {
                yield return ($"guards[{i}].units", $"Guard '{guard.Id}' has no units.");
            }

            if (guard.MaxPoints < guard.BasePoints)
            {
                yield return ($"guards[{i}].maxPoints", "maxPoints must not be below basePoints.");
            }
        }

        if (Kinds.Count == 0 || !string.Equals(Kinds[^1].Near, AnyNear, StringComparison.Ordinal))
        {
            yield return ("kinds", $"The last kind must be the one near '{AnyNear}', which takes every other lair.");
        }

        for (int i = 0; i < Kinds.Count; i++)
        {
            LairKindDef kind = Kinds[i];
            if (Kinds.Take(i).Any(k => k.Id == kind.Id))
            {
                yield return ($"kinds[{i}].id", $"Kind '{kind.Id}' is defined twice.");
            }

            if (i < Kinds.Count - 1 && string.Equals(kind.Near, AnyNear, StringComparison.Ordinal))
            {
                yield return ($"kinds[{i}].near", $"Only the last kind may be near '{AnyNear}'.");
            }

            if (GuardOf(kind.Guard) is null)
            {
                yield return ($"kinds[{i}].guard", $"Kind '{kind.Id}' names guard '{kind.Guard}', which is not defined.");
            }

            if (kind.CaptivePermille > 0 && Captives.Count == 0)
            {
                yield return ($"kinds[{i}].captivePermille", $"Kind '{kind.Id}' holds captives but no captive profession is listed.");
            }

            if (kind.Cache.GoldMax < kind.Cache.GoldMin)
            {
                yield return ($"kinds[{i}].cache.goldMax", "goldMax must not be below goldMin.");
            }

            if (kind.Cache.Items.Count == 0 && kind.Cache.GoldMax == 0)
            {
                yield return ($"kinds[{i}].cache", $"The cache of '{kind.Id}' is empty: a taken place always pays something (MOT-016).");
            }

            for (int k = 0; k < kind.Cache.Items.Count; k++)
            {
                if (kind.Cache.Items[k].Max < kind.Cache.Items[k].Min)
                {
                    yield return ($"kinds[{i}].cache.items[{k}].max", "max must not be below min.");
                }
            }

            if (kind.IncomeGold == 0 && kind.ArrivalPoints == 0)
            {
                yield return ($"kinds[{i}]", $"A taken '{kind.Id}' gives nothing: neither an income nor a bonus.");
            }
        }

        for (int i = 0; i < Captives.Count; i++)
        {
            if (Captives.Take(i).Contains(Captives[i]))
            {
                yield return ($"captives[{i}]", $"Profession '{Captives[i]}' is listed twice.");
            }
        }

        if (Attacks.HoldHours < 1 || Attacks.WarnHours > Attacks.Hour)
        {
            yield return ("attacks.warnHours", "The warning comes on the day of the attack: warnHours must not exceed hour, holdHours at least 1.");
        }
    }
}

/// <summary>
/// A kind of guard (wave 4): its fighters, picked by weight round by round (no roll) while their power fits the points, and
/// its points on day 0, the growth every week of the calendar and the cap.
/// </summary>
/// <param name="Id">Guard id (<c>pack</c>, <c>squad</c>); the name the player reads is <c>lair.guard.&lt;id&gt;</c>.</param>
/// <param name="Units">The fighters, by weight.</param>
/// <param name="BasePoints">Points of the guard in the first week.</param>
/// <param name="PointsPerWeek">Points it gains every week of the calendar.</param>
/// <param name="MaxPoints">The most points it reaches.</param>
public sealed record LairGuardDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    IReadOnlyList<LairUnitDef> Units,
    [property: Range(1, 10000)] int BasePoints,
    [property: Range(0, 10000)] int PointsPerWeek,
    [property: Range(1, 10000)] int MaxPoints) : IContentSection;

/// <summary>One fighter of a guard and its weight.</summary>
/// <param name="Unit">Unit id.</param>
/// <param name="Weight">Relative weight.</param>
public sealed record LairUnitDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(1, 100)] int Weight) : IContentSection;

/// <summary>
/// A kind of place of power (wave 4): what lies around the lair (<paramref name="Near"/> within <paramref name="Radius"/>, at
/// least <paramref name="MinCount"/> nodes), its guard, what it pays once taken (the cache) and every morning after (the
/// income, a permanent bonus), and the chance it holds a captive.
/// </summary>
/// <param name="Id">Kind id; the name the player reads is <c>lair.kind.&lt;id&gt;</c>.</param>
/// <param name="Near">A resource node kind looked for around the lair (<c>tree</c>, <c>stone</c>, <c>ore_vein</c>, <c>berry_bush</c>), or <c>none</c>.</param>
/// <param name="Radius">Chebyshev radius of the look.</param>
/// <param name="MinCount">Least nodes in the radius (a vein counts by its centre).</param>
/// <param name="Guard">The guard's id.</param>
/// <param name="IncomeGold">Gold into the treasury every morning while the place is the player's and nobody occupies it.</param>
/// <param name="ArrivalPoints">Points (percent) the place adds to the chance of a wanderer while it is the player's.</param>
/// <param name="CaptivePermille">Chance in thousandths that the place holds a captive specialist.</param>
/// <param name="Cache">What the guard kept: found once, when the place is taken.</param>
public sealed record LairKindDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression(LairBalanceDef.NearPattern)] string Near,
    [property: Range(0, 64)] int Radius,
    [property: Range(0, 10000)] int MinCount,
    [property: RegularExpression(ContentId.Pattern)] string Guard,
    [property: Range(0, 10000)] int IncomeGold,
    [property: Range(0, 100)] int ArrivalPoints,
    [property: Range(0, 1000)] int CaptivePermille,
    LairCacheDef Cache) : IContentSection;

/// <summary>What a taken place pays once: gold and every item entry (each with its count).</summary>
/// <param name="GoldMin">Least gold.</param>
/// <param name="GoldMax">Most gold.</param>
/// <param name="Items">Every entry is found, its count rolled.</param>
/// <param name="Gear">Wave 5a (MOT-009): a piece of gear the place holds for the hero; null: none.</param>
/// <param name="Blueprint">Wave 5a (AP11): the gear whose blueprint the place holds (learnt once); null: none.</param>
public sealed record LairCacheDef(
    [property: Range(0, 100000)] int GoldMin,
    [property: Range(0, 100000)] int GoldMax,
    IReadOnlyList<LootItemDef> Items,
    [property: RegularExpression(ContentId.Pattern)] string? Gear = null,
    [property: RegularExpression(ContentId.Pattern)] string? Blueprint = null) : IContentSection;

/// <summary>
/// The weights of the estimate in words (wave 4): the guard's points (its units' power) against the player's force near the
/// hero (the hero and the soldiers within <paramref name="ForceTiles"/> of it); the ratio in thousandths at or below each
/// bound names the estimate (easy, even, hard), above the last one deadly.
/// </summary>
/// <param name="HeroPoints">Points the hero counts.</param>
/// <param name="GuardPoints">Points a guard (swordsman) of the player counts.</param>
/// <param name="ArcherPoints">Points an archer of the player counts.</param>
/// <param name="ForceTiles">Chebyshev radius around the hero within which soldiers count.</param>
/// <param name="EasyPermille">Up to this ratio: easy.</param>
/// <param name="EvenPermille">Up to this ratio: an even fight.</param>
/// <param name="HardPermille">Up to this ratio: dangerous; above it: out of reach.</param>
public sealed record LairAssessDef(
    [property: Range(1, 10000)] int HeroPoints,
    [property: Range(1, 10000)] int GuardPoints,
    [property: Range(1, 10000)] int ArcherPoints,
    [property: Range(1, 256)] int ForceTiles,
    [property: Range(1, 100000)] int EasyPermille,
    [property: Range(1, 100000)] int EvenPermille,
    [property: Range(1, 100000)] int HardPermille) : IContentSection;

/// <summary>
/// The orcs' attacks on the places the player holds (wave 4, plan §2.G п. 1: "может быть атаковано орками"): every week of the
/// calendar from <paramref name="FromDay"/>, outside the winter, each place held is attacked with a chance of
/// <paramref name="ChancePermillePerWeek"/> (a hash of the seed, the place and the week: nothing to save), on a day of the week
/// the same hash picks, at <paramref name="Hour"/>; a herald warns <paramref name="WarnHours"/> before. The band is a share of
/// the raid points of the nearest orc camp (the raid model V1-C of wave 2a), it comes out of the wild
/// <paramref name="SpawnTiles"/> away on the side of the camp and holds the place: while it stands there the place pays nothing.
/// Beaten, it leaves nothing but the place; still there <paramref name="HoldHours"/> after the attack and quiet, it goes home
/// with <paramref name="PlunderDaysOfIncome"/> days of the place's income out of the treasury.
/// </summary>
/// <param name="FromDay">First day an attack may come.</param>
/// <param name="ChancePermillePerWeek">Chance per week and place held.</param>
/// <param name="Hour">Hour of the attack.</param>
/// <param name="WarnHours">Hours of warning before it.</param>
/// <param name="HoldHours">Hours the band holds the place before it goes home.</param>
/// <param name="CampPointsPermille">Share of the camp's raid points the band gets.</param>
/// <param name="MinPoints">Least points of a band.</param>
/// <param name="SpawnTiles">How far from the place the band appears.</param>
/// <param name="PlunderDaysOfIncome">Days of income the band carries off from the treasury when it was not beaten.</param>
public sealed record LairAttackDef(
    [property: Range(0, 100000)] int FromDay,
    [property: Range(0, 1000)] int ChancePermillePerWeek,
    [property: Range(0, 23)] int Hour,
    [property: Range(0, 23)] int WarnHours,
    [property: Range(0, 240)] int HoldHours,
    [property: Range(0, 10000)] int CampPointsPermille,
    [property: Range(0, 10000)] int MinPoints,
    [property: Range(1, 64)] int SpawnTiles,
    [property: Range(0, 100)] int PlunderDaysOfIncome) : IContentSection;
