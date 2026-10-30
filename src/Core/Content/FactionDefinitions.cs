using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Relations between factions and the strategic layer of the faction settlements (M4, ADR 0014 a, GDD §9),
/// <c>data/balance/factions.json</c>. Relations run from <see cref="RelationMin"/> to <see cref="RelationMax"/>.
/// Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="HostileRelation">A relation at or below this is hostile: the factions fight and evil ones raid.</param>
/// <param name="NeutralMin">Lowest neutral relation.</param>
/// <param name="NeutralMax">Highest neutral relation.</param>
/// <param name="FriendlyMin">Lowest friendly relation.</param>
/// <param name="AllianceMin">Lowest relation of an alliance.</param>
/// <param name="EvilFriendshipPenaltyPermille">
/// A positive modifier with an evil faction gives every good faction a modifier of minus this share of it (P-27).
/// </param>
/// <param name="MaxModifiersPerPair">Most modifiers a pair of factions keeps; beyond it the two oldest of one reason merge.</param>
/// <param name="GraceDays">No raid before this day (FR-WAR-05).</param>
/// <param name="GraceResidents">No raid while the settlement has fewer residents than this.</param>
/// <param name="LoadGraceDays">
/// A save from before the factions (format v9 and older, C0 builds) gets its table at load with a grace period of at least
/// this many days from the load (ADR 0014 е).
/// </param>
/// <param name="PlunderRecoveryDays">A plundered faction settlement sends no raid for this many days.</param>
/// <param name="TreasuryCapDays">A faction settlement's treasury grows up to this many days of its level's income.</param>
/// <param name="MaterializeTiles">A faction settlement within this many tiles of the hero becomes buildings on the map.</param>
/// <param name="DematerializeTiles">A materialized settlement farther than this from the hero goes back to the strategic layer...</param>
/// <param name="DematerializeQuietTicks">...once it has seen no fight for this many ticks.</param>
/// <param name="FriendOfEvilReason">Relation reason of the good factions' answer to a friendship with an evil one.</param>
/// <param name="DebugReason">Relation reason of the developer console's changes.</param>
/// <param name="PlayerRaidFighters">Most fighters (besides the hero) in the player's own raid party (FR-WAR-09, slice C6).</param>
/// <param name="PlunderReason">Relation reason of a plundered settlement (slice C6).</param>
/// <param name="DestroyReason">Relation reason of a destroyed settlement (slice C6).</param>
/// <param name="PlayerRaidMaxEngagedHours">
/// The player's raid that has been at its camp this many game hours without reaching its aim ends as timed out (AE1,
/// P-126); a running plunder finishes first.
/// </param>
/// <param name="PlayerRaidAloneHours">
/// The player's raid in which only the hero is left ends as beaten once the hero has kept away from the camp (beyond the
/// plunder radius) this many game hours (AE1, P-126).
/// </param>
public sealed record FactionBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int HostileRelation,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int NeutralMin,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int NeutralMax,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int FriendlyMin,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int AllianceMin,
    [property: Range(0, 1000)] int EvilFriendshipPenaltyPermille,
    [property: Range(2, 1024)] int MaxModifiersPerPair,
    [property: Range(0, 10000)] int GraceDays,
    [property: Range(0, 1000)] int GraceResidents,
    [property: Range(0, 10000)] int LoadGraceDays,
    [property: Range(0, 10000)] int PlunderRecoveryDays,
    [property: Range(0, 10000)] int TreasuryCapDays,
    [property: Range(1, 4096)] int MaterializeTiles,
    [property: Range(1, 4096)] int DematerializeTiles,
    [property: Range(0, 1000000)] int DematerializeQuietTicks,
    [property: RegularExpression(ContentId.Pattern)] string FriendOfEvilReason,
    [property: RegularExpression(ContentId.Pattern)] string DebugReason,
    [property: Range(0, 64)] int PlayerRaidFighters,
    [property: RegularExpression(ContentId.Pattern)] string PlunderReason,
    [property: RegularExpression(ContentId.Pattern)] string DestroyReason,
    [property: Range(1, 1000)] int PlayerRaidMaxEngagedHours,
    [property: Range(1, 1000)] int PlayerRaidAloneHours) : IContentDef
{
    /// <summary>Lowest relation.</summary>
    public const int RelationMin = -100;

    /// <summary>Highest relation.</summary>
    public const int RelationMax = 100;

    /// <summary>Checks that the relation bands are in order and that a settlement leaves the map farther than it comes.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (!(HostileRelation < NeutralMin && NeutralMin <= NeutralMax && NeutralMax <= FriendlyMin && FriendlyMin <= AllianceMin))
        {
            yield return ("hostileRelation", "Relation bands must be in order: hostileRelation < neutralMin <= neutralMax <= friendlyMin <= allianceMin.");
        }

        if (DematerializeTiles <= MaterializeTiles)
        {
            yield return ("dematerializeTiles", "dematerializeTiles must be above materializeTiles.");
        }
    }
}

/// <summary>
/// The raid decision, the raid party, its march, its retreat and the retaliation (M4, ADR 0014,
/// <c>docs/research/raid-decision.md</c>), <c>data/balance/raids.json</c>. Every hour an evil faction whose relation is
/// at or below <see cref="FactionBalanceDef.HostileRelation"/> gains anger
/// <c>(baseAngerPerHour + (hostile − relation) × relationAngerPermille / 1000 + wealth / wealthPerAnger) × difficulty / 1000</c>;
/// a raid sets out when the anger reaches the cycle's threshold. Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="BaseAngerPerHour">Anger gained every hour by a hostile evil faction.</param>
/// <param name="RelationAngerPermille">Extra anger per point of relation below the hostile line, in thousandths.</param>
/// <param name="WealthPerAnger">Wealth points that give one point of anger per hour.</param>
/// <param name="AngerDecayPerHour">Anger lost every hour while the relation is above the hostile line.</param>
/// <param name="AngerThreshold">Anger at which a raid sets out (before the spread).</param>
/// <param name="ThresholdSpreadPermille">The threshold of each cycle is moved by up to this share either way (factions stream).</param>
/// <param name="CooldownTicks">After a raid ends the faction's anger stays 0 for this many ticks.</param>
/// <param name="MinArrivalGapTicks">Least ticks between the arrivals of two raids.</param>
/// <param name="PeacefulPermille">Anger and strength multiplier on the peaceful difficulty, in thousandths (0: no raids).</param>
/// <param name="NormalPermille">Multiplier on the normal difficulty.</param>
/// <param name="HardPermille">Multiplier on the hard difficulty.</param>
/// <param name="WealthPerPoint">Wealth points that give one raid point.</param>
/// <param name="PointsPerResident">Raid points per resident of the player.</param>
/// <param name="MinPoints">Least raid points.</param>
/// <param name="CapBase">Raid point cap on day 0...</param>
/// <param name="CapPerDay">...growing by this much every day...</param>
/// <param name="CapMax">...up to this.</param>
/// <param name="MaxGarrisonSharePermille">Most of the source settlement's garrison one raid takes, in thousandths.</param>
/// <param name="MinSourceGarrison">A settlement with a smaller garrison sends no raid.</param>
/// <param name="MaxFighters">Most fighters in one raid.</param>
/// <param name="GatherTicks">Ticks a raid gathers in its settlement before it marches.</param>
/// <param name="StrategicTicksPerTile">March time per tile of straight distance on the strategic layer.</param>
/// <param name="EntryMarginTiles">The raid enters the map this many tiles outside the player's territory.</param>
/// <param name="WarningTicks">The player is warned at least this many ticks before the raid arrives.</param>
/// <param name="RetreatAtPermille">A raid retreats once its living fighters are at most this share of those that came.</param>
/// <param name="MaxSiegeTicks">A raid retreats after this many ticks on the map.</param>
/// <param name="LootRadiusTiles">A retreating fighter takes a stack from a storage within this many tiles.</param>
/// <param name="StacksPerFighter">Stacks one retreating fighter carries off.</param>
/// <param name="RetaliationMinDays">The retaliation for a destroyed settlement comes after at least this many days...</param>
/// <param name="RetaliationMaxDays">...and at most this many.</param>
/// <param name="RetaliationPermille">Strength and cap of a retaliation, in thousandths of a raid's.</param>
/// <param name="WealthPerResident">Wealth points per resident.</param>
/// <param name="WealthWeights">Wealth points per item of each category, for the stored items and the paid building costs.</param>
/// <param name="Garrison">How the player's soldiers change a raid's strength (24.10.2026, P-67): an empty town lures stronger raids.</param>
/// <param name="TestRaid">The console's test raid (<c>raidtest</c>, 24.10.2026, P-68).</param>
/// <param name="Scaling">How the enemies grow with the player's strength (27.10.2026, <see cref="EnemyScalingDef"/>).</param>
public sealed record RaidBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int BaseAngerPerHour,
    [property: Range(0, 100000)] int RelationAngerPermille,
    [property: Range(1, 10000000)] int WealthPerAnger,
    [property: Range(0, 1000)] int AngerDecayPerHour,
    [property: Range(1, 1000000)] int AngerThreshold,
    [property: Range(0, 999)] int ThresholdSpreadPermille,
    [property: Range(0, 10000000)] int CooldownTicks,
    [property: Range(0, 10000000)] int MinArrivalGapTicks,
    [property: Range(0, 10000)] int PeacefulPermille,
    [property: Range(0, 10000)] int NormalPermille,
    [property: Range(0, 10000)] int HardPermille,
    [property: Range(1, 1000000)] int WealthPerPoint,
    [property: Range(0, 10000)] int PointsPerResident,
    [property: Range(0, 100000)] int MinPoints,
    [property: Range(0, 100000)] int CapBase,
    [property: Range(0, 100000)] int CapPerDay,
    [property: Range(0, 100000)] int CapMax,
    [property: Range(0, 1000)] int MaxGarrisonSharePermille,
    [property: Range(0, 100000)] int MinSourceGarrison,
    [property: Range(1, 1000)] int MaxFighters,
    [property: Range(0, 1000000)] int GatherTicks,
    [property: Range(1, 1000)] int StrategicTicksPerTile,
    [property: Range(0, 1024)] int EntryMarginTiles,
    [property: Range(0, 1000000)] int WarningTicks,
    [property: Range(0, 1000)] int RetreatAtPermille,
    [property: Range(1, 10000000)] int MaxSiegeTicks,
    [property: Range(0, 1024)] int LootRadiusTiles,
    [property: Range(0, 100)] int StacksPerFighter,
    [property: Range(0, 1000)] int RetaliationMinDays,
    [property: Range(0, 1000)] int RetaliationMaxDays,
    [property: Range(0, 100000)] int RetaliationPermille,
    [property: Range(0, 100000)] int WealthPerResident,
    WealthWeightsDef WealthWeights,
    [property: Description("How the player's soldiers change a raid's strength: an empty town lures stronger raids (24.10.2026).")]
    RaidGarrisonDef? Garrison = null,
    [property: Description("The console's test raid, raidtest (24.10.2026).")]
    TestRaidDef? TestRaid = null,
    [property: Description("How the enemies grow with the player's strength: the player's strength in raid points, the share of it the enemies stay behind, the source's rest and the regrowth of a beaten garrison (27.10.2026).")]
    EnemyScalingDef? Scaling = null) : IContentDef
{
    /// <summary>The garrison's weight in a raid's strength (<see cref="Garrison"/>); the content check makes sure the data gives it.</summary>
    /// <exception cref="InvalidOperationException">The definition has no garrison section (only one built in code can lack it).</exception>
    public RaidGarrisonDef GarrisonWeight => Garrison ?? throw new InvalidOperationException($"Raid balance '{Id}' has no 'garrison' section.");

    /// <summary>The test raid's numbers (<see cref="TestRaid"/>); the content check makes sure the data gives them.</summary>
    /// <exception cref="InvalidOperationException">The definition has no test raid section (only one built in code can lack it).</exception>
    public TestRaidDef TestRaidRules => TestRaid ?? throw new InvalidOperationException($"Raid balance '{Id}' has no 'testRaid' section.");

    /// <summary>The enemies' growth with the player (<see cref="Scaling"/>); the content check makes sure the data gives it.</summary>
    /// <exception cref="InvalidOperationException">The definition has no scaling section (only one built in code can lack it).</exception>
    public EnemyScalingDef ScalingRules => Scaling ?? throw new InvalidOperationException($"Raid balance '{Id}' has no 'scaling' section.");

    /// <summary>The anger and strength multiplier of <paramref name="difficulty"/>, in thousandths.</summary>
    public int DifficultyPermille(Sim.Difficulty difficulty) => difficulty switch
    {
        Sim.Difficulty.Peaceful => PeacefulPermille,
        Sim.Difficulty.Hard => HardPermille,
        _ => NormalPermille,
    };

    /// <summary>Checks the ordered pairs (points, cap, retaliation window).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (MinPoints > CapMax)
        {
            yield return ("minPoints", "minPoints must not be above capMax.");
        }

        if (CapBase > CapMax)
        {
            yield return ("capBase", "capBase must not be above capMax.");
        }

        if (RetaliationMinDays > RetaliationMaxDays)
        {
            yield return ("retaliationMinDays", "retaliationMinDays must not be above retaliationMaxDays.");
        }

        if (Garrison is null)
        {
            yield return ("garrison", "The raid balance needs a 'garrison' section.");
        }
        else if (Garrison.MinPermille > Garrison.EmptyPermille)
        {
            yield return ("garrison.minPermille", "garrison.minPermille must not be above garrison.emptyPermille.");
        }

        if (TestRaid is null)
        {
            yield return ("testRaid", "The raid balance needs a 'testRaid' section.");
        }

        if (Scaling is null)
        {
            yield return ("scaling", "The raid balance needs a 'scaling' section.");
        }
        else
        {
            foreach ((string path, string message) in Scaling.CheckConsistency())
            {
                yield return ($"scaling.{path}", message);
            }
        }
    }
}

/// <summary>
/// How the enemies grow with the player (27.10.2026, owner's decision "enemies develop too, but stay a little behind the
/// player"; <c>docs/gdd-change-proposals.md</c>). The player's strength is counted in raid points once per game hour
/// (<see cref="Raids.PlayerStrength"/>): <c>(soldiers + fortifications + economy) × (1000 + eraPermille × (era order − 1)) / 1000</c>,
/// where a soldier is worth <c>pointsPerSoldier × (1000 + skillPermille × skill + weaponTierPermille × forge level) / 1000</c>,
/// a finished wall tile, gate or tower <c>wallPoints</c>, <c>gatePoints</c> or <c>towerPoints</c> per level, and the economy
/// <c>wealth / wealthPerPoint + pointsPerResident × residents</c>. A raid carries at least
/// <c>strength × raidPermille / 1000</c> points (the difficulty applied, never above the cap's top); a faction settlement
/// grows to the level whose garrison fits <c>strength × settlementPermille / 1000</c> and regrows its garrison up to that
/// (never above its top level's garrison, the level never falls). All numbers are provisional.
/// </summary>
/// <param name="PointsPerSoldier">Raid points of a soldier (guard, archer) without skill and forge.</param>
/// <param name="SkillPermille">Added to a soldier's points per level of its fighting skill, in thousandths.</param>
/// <param name="WeaponTierPermille">Added to a soldier's points per level of the best forge, in thousandths.</param>
/// <param name="WallPoints">Points of a finished wall tile per level.</param>
/// <param name="GatePoints">Points of a finished gate per level.</param>
/// <param name="TowerPoints">Points of a finished tower per level.</param>
/// <param name="WealthPerPoint">Wealth points (<see cref="Raids.RaidDecision.Wealth"/>) that give one point of strength.</param>
/// <param name="PointsPerResident">Points of strength per resident.</param>
/// <param name="EraPermille">The strength grows by this share per era above the first, in thousandths.</param>
/// <param name="RaidPermille">A raid carries at least this share of the player's strength, in thousandths (below 1000: a little weaker than the player).</param>
/// <param name="SettlementPermille">A faction settlement grows to fit this share of the player's strength as its garrison, in thousandths.</param>
/// <param name="MinSourceGarrisonPermille">A settlement sends no raid while its garrison is below this share of its level's, in thousandths (its rest after a raid).</param>
/// <param name="GarrisonRegenDepletedPermille">A garrison regrows faster the emptier it is: the daily regrowth is multiplied by <c>1 + this × missing share / 1000</c>.</param>
public sealed record EnemyScalingDef(
    [property: Range(0, 100000)] [property: Description("Raid points of a soldier without skill and forge.")] int PointsPerSoldier,
    [property: Range(0, 10000)] [property: Description("Added to a soldier's points per level of its fighting skill, in thousandths.")] int SkillPermille,
    [property: Range(0, 10000)] [property: Description("Added to a soldier's points per level of the best forge, in thousandths.")] int WeaponTierPermille,
    [property: Range(0, 100000)] [property: Description("Points of a finished wall tile per level.")] int WallPoints,
    [property: Range(0, 100000)] [property: Description("Points of a finished gate per level.")] int GatePoints,
    [property: Range(0, 100000)] [property: Description("Points of a finished tower per level.")] int TowerPoints,
    [property: Range(1, 10000000)] [property: Description("Wealth points that give one point of strength.")] int WealthPerPoint,
    [property: Range(0, 10000)] [property: Description("Points of strength per resident.")] int PointsPerResident,
    [property: Range(0, 10000)] [property: Description("The strength grows by this share per era above the first, in thousandths.")] int EraPermille,
    [property: Range(0, 1000)] [property: Description("A raid carries at least this share of the player's strength, in thousandths.")] int RaidPermille,
    [property: Range(0, 1000)] [property: Description("A faction settlement grows to fit this share of the player's strength as its garrison, in thousandths.")] int SettlementPermille,
    [property: Range(0, 1000)] [property: Description("A settlement sends no raid while its garrison is below this share of its level's, in thousandths.")] int MinSourceGarrisonPermille,
    [property: Range(0, 10000)] [property: Description("The daily garrison regrowth is multiplied by 1 + this × missing share / 1000.")] int GarrisonRegenDepletedPermille) : IContentSection
{
    /// <summary>Checks that the enemies stay behind the player (both shares below 1000).</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (RaidPermille >= 1000)
        {
            yield return ("raidPermille", "raidPermille must be below 1000: a raid stays a little weaker than the player.");
        }

        if (SettlementPermille >= 1000)
        {
            yield return ("settlementPermille", "settlementPermille must be below 1000: a settlement stays a little behind the player.");
        }
    }
}

/// <summary>
/// How the player's soldiers change the strength of a raid (24.10.2026, P-67): the formula's raid points are multiplied by
/// <c>clamp(emptyPermille − soldierPermille × soldiers − skillPermille × their skill levels, minPermille, emptyPermille) / 1000</c>,
/// so a town without soldiers lures stronger raids and a strong garrison weaker ones. Soldiers are the residents of a
/// soldier's profession (guard, archer), their skill is their profession's. All numbers are provisional.
/// </summary>
/// <param name="EmptyPermille">Multiplier of a town without soldiers, in thousandths.</param>
/// <param name="SoldierPermille">Taken off the multiplier per soldier.</param>
/// <param name="SkillPermille">Taken off the multiplier per level of a soldier's fighting skill.</param>
/// <param name="MinPermille">Lowest multiplier, however strong the garrison.</param>
public sealed record RaidGarrisonDef(
    [property: Range(0, 10000)] [property: Description("Raid strength multiplier of a town without soldiers, in thousandths.")] int EmptyPermille,
    [property: Range(0, 10000)] [property: Description("Taken off the multiplier per soldier.")] int SoldierPermille,
    [property: Range(0, 10000)] [property: Description("Taken off the multiplier per level of a soldier's fighting skill.")] int SkillPermille,
    [property: Range(0, 10000)] [property: Description("Lowest multiplier, however strong the garrison.")] int MinPermille) : IContentSection;

/// <summary>
/// The console's test raid (<c>raidtest [n] [side] [ram]</c>, 24.10.2026, P-68): <see cref="Count"/> fighters by default,
/// <see cref="ArcherPermille"/> of them archers, appear <see cref="DistanceTiles"/> from the settlement center
/// <see cref="WarningTicks"/> after the warning and the alarm (25.10.2026, P-91; no gathering or march) and storm it.
/// </summary>
/// <param name="Count">Fighters when the console names no number.</param>
/// <param name="DistanceTiles">Distance of the entry tile from the settlement center.</param>
/// <param name="ArcherPermille">Share of archers among the fighters, in thousandths (rounded down).</param>
/// <param name="Warrior">Unit of the melee fighters.</param>
/// <param name="Archer">Unit of the archers.</param>
/// <param name="Ram">Unit added by the console's <c>ram</c>.</param>
/// <param name="WarningTicks">Ticks from the warning (and the alarm) to the fighters' appearing; 0: at once.</param>
public sealed record TestRaidDef(
    [property: Range(1, 100)] [property: Description("Fighters of a test raid when the console names no number.")] int Count,
    [property: Range(1, 1024)] [property: Description("Distance of the test raid's entry tile from the settlement center.")] int DistanceTiles,
    [property: Range(0, 1000)] [property: Description("Share of archers among the fighters, in thousandths.")] int ArcherPermille,
    [property: RegularExpression(ContentId.Pattern)] string Warrior,
    [property: RegularExpression(ContentId.Pattern)] string Archer,
    [property: RegularExpression(ContentId.Pattern)] string Ram,
    [property: Range(0, 9000)] [property: Description("Ticks from the warning and the alarm to the test raid's appearing (0: at once).")] int WarningTicks) : IContentSection;

/// <summary>Wealth points per item of each item category (<see cref="ItemCategories"/>); an item without a category counts 1.</summary>
/// <param name="Resource">Per resource item.</param>
/// <param name="Food">Per food item.</param>
/// <param name="Material">Per material item.</param>
/// <param name="Currency">Per coin.</param>
public sealed record WealthWeightsDef(
    [property: Range(0, 10000)] int Resource,
    [property: Range(0, 10000)] int Food,
    [property: Range(0, 10000)] int Material,
    [property: Range(0, 10000)] int Currency) : IContentSection;

/// <summary>
/// One level of a race's settlements on the strategic layer (ADR 0014 a, question A10): it grows by the day, holds a
/// garrison in raid points that regrows by the hour and a treasury that grows by the day.
/// </summary>
/// <param name="Id">Level id, unique within the race (saves name the level by it).</param>
/// <param name="FromDay">First day of this level; the first level starts on day 0, later ones later.</param>
/// <param name="Population">Population of a settlement of this level.</param>
/// <param name="Garrison">Most garrison, in raid points.</param>
/// <param name="GarrisonRegenPermillePerDay">Garrison regained per day (credited every hour), in thousandths of the most.</param>
/// <param name="TreasuryPerDay">Gold the treasury gains per day, up to ten days of it.</param>
/// <param name="Technologies">Technology tags this level adds to the race's start technologies.</param>
public sealed record SettlementLevelDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 100000)] int FromDay,
    [property: Range(0, 100000)] int Population,
    [property: Range(0, 1000000)] int Garrison,
    [property: Range(0, 1000)] int GarrisonRegenPermillePerDay,
    [property: Range(0, 1000000)] int TreasuryPerDay,
    IReadOnlyList<string> Technologies) : IContentSection;

/// <summary>One unit of a race's army table: raids pick units by weight among those the source settlement's level allows.</summary>
/// <param name="Unit">Unit definition id.</param>
/// <param name="Weight">Relative weight.</param>
/// <param name="MinLevel">First settlement level (1 is the race's first) that fields the unit.</param>
public sealed record ArmyEntryDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(1, 1000)] int Weight,
    [property: Range(1, 16)] int MinLevel) : IContentSection;

/// <summary>
/// The layout of a faction settlement of one level (M4, ADR 0014 д, FR-WAR-09; human villages, towns and castles since M5
/// slice C3; a layout per level that grows with it since slice 1d), <c>data/settlements/templates.json</c>: buildings,
/// defender posts, the plunder and the peaceful figures, all relative to the settlement's center. The world generator keeps
/// a 17×17 clearing there (<see cref="HalfSite"/>); a layout may reach <see cref="HalfLayout"/> tiles out (a castle's 23×23
/// wall), the materializer fits it to the ground around (ADR 0015, «1d»). The hall stands 3×3 on the center. The layout
/// faces south (positive dy); the materializer turns it so the gate faces the player's start. Provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the layout and numbers are placeholders.</param>
/// <param name="Race">Race whose settlements use the layout.</param>
/// <param name="Level">Settlement level id (<see cref="SettlementLevelDef.Id"/> of the race).</param>
/// <param name="PlunderTicks">Ticks a plunder takes once the garrison has fallen (4 game hours, FR-WAR-10).</param>
/// <param name="PlunderRadiusTiles">The plunder runs while a fighter of the player's raid stands within this many tiles of the site center.</param>
/// <param name="AssaultRadiusTiles">The player's raid party turns to the assault once the hero is within this many tiles of the site center.</param>
/// <param name="Buildings">The buildings.</param>
/// <param name="Posts">Where the garrison stands.</param>
/// <param name="PlunderLoot">What a plunder of the camp yields.</param>
/// <param name="Civilians">Peaceful figures that walk about the houses while the settlement is on the map (M5 slice C3; 0: none).</param>
/// <param name="CivilianUnit">Unit of the peaceful figures: one that flees and never fights (required when <paramref name="Civilians"/> is above 0).</param>
/// <param name="CivilianWanderTicks">A peaceful figure standing still walks to the next spot once in this many ticks.</param>
/// <param name="CivilianHome">Building the peaceful figures live in (houses, huts): they go home now and then and at night (slice 1d; none: the hall).</param>
public sealed record SettlementTemplateDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: RegularExpression(ContentId.Pattern)] string Race,
    [property: RegularExpression(ContentId.Pattern)] string Level,
    [property: Range(1, 1000000)] int PlunderTicks,
    [property: Range(1, 256)] int PlunderRadiusTiles,
    [property: Range(1, 256)] int AssaultRadiusTiles,
    IReadOnlyList<TemplateBuildingDef> Buildings,
    IReadOnlyList<TemplatePostDef> Posts,
    IReadOnlyList<PlunderLootDef> PlunderLoot,
    [property: Range(0, 32)] [property: Description("Peaceful figures walking about the houses while the settlement is on the map (provisional; 0: none).")]
    int Civilians = 0,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Unit of the peaceful figures (one that flees); omitted without them.")]
    string? CivilianUnit = null,
    [property: Range(10, 100000)] [property: Description("A peaceful figure standing still walks on once in this many ticks (provisional).")]
    int CivilianWanderTicks = 200,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Building the peaceful figures live in: they go home now and then and at night (omitted: the hall).")]
    string? CivilianHome = null) : IContentDef
{
    /// <summary>Half the side of the clearing the world generator keeps for a settlement site (17×17).</summary>
    public const int HalfSite = 8;

    /// <summary>Half the side of the largest layout: building and post offsets run from −12 to 12 (a 25×25 square).</summary>
    public const int HalfLayout = 12;

    /// <summary>Most tiles the materializer moves a layout off the site's center to fit it to the ground (slice 1d).</summary>
    public const int MaxShift = 2;

    /// <summary>Half the side of a settlement's land, where the player does not build: the layout and its shift.</summary>
    public const int HalfLand = HalfLayout + MaxShift;

    /// <summary>Checks that every offset lies on the site and that the plunder ranges are ordered.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        for (int i = 0; i < Posts.Count; i++)
        {
            if (Math.Abs(Posts[i].Dx) > HalfLayout || Math.Abs(Posts[i].Dy) > HalfLayout)
            {
                yield return ($"posts[{i}]", $"Post {i} of '{Id}' lies off the 25×25 layout square.");
            }
        }

        for (int i = 0; i < Buildings.Count; i++)
        {
            if (Math.Abs(Buildings[i].Dx) > HalfLayout || Math.Abs(Buildings[i].Dy) > HalfLayout)
            {
                yield return ($"buildings[{i}]", $"Building {i} of '{Id}' lies off the 25×25 layout square.");
            }
        }

        for (int i = 0; i < PlunderLoot.Count; i++)
        {
            if (PlunderLoot[i].Max < PlunderLoot[i].Min)
            {
                yield return ($"plunderLoot[{i}].max", "max must not be below min.");
            }
        }
    }
}

/// <summary>A building of a camp layout.</summary>
/// <param name="Building">Building definition id.</param>
/// <param name="Level">Building level, from 1.</param>
/// <param name="Dx">Column of the footprint's top-left tile relative to the site center.</param>
/// <param name="Dy">Row of the footprint's top-left tile relative to the site center.</param>
/// <param name="Rotation">Quarter turns.</param>
public sealed record TemplateBuildingDef(
    [property: RegularExpression(ContentId.Pattern)] string Building,
    [property: Range(1, 16)] int Level,
    [property: Range(-16, 16)] int Dx,
    [property: Range(-16, 16)] int Dy,
    [property: Range(0, 3)] int Rotation) : IContentSection;

/// <summary>A garrison post of a camp layout.</summary>
/// <param name="Dx">Column relative to the site center.</param>
/// <param name="Dy">Row relative to the site center.</param>
/// <param name="Role"><c>melee</c> (at the gate and in the camp) or <c>ranged</c> (on the wall).</param>
public sealed record TemplatePostDef(
    [property: Range(-16, 16)] int Dx,
    [property: Range(-16, 16)] int Dy,
    [property: RegularExpression("^(melee|ranged)$")] string Role) : IContentSection;

/// <summary>What a plunder of a camp yields of one item (a uniform count in the range).</summary>
/// <param name="Item">Item definition id.</param>
/// <param name="Min">Least count (inclusive).</param>
/// <param name="Max">Most count (inclusive).</param>
public sealed record PlunderLootDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(0, 100000)] int Min,
    [property: Range(0, 100000)] int Max) : IContentSection;

/// <summary>File envelope for <c>data/balance/factions.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record FactionBalanceFile(
    IReadOnlyList<FactionBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/raids.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RaidBalanceFile(
    IReadOnlyList<RaidBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/settlements/templates.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record SettlementTemplateFile(
    IReadOnlyList<SettlementTemplateDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
