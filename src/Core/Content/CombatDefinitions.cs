using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// A fighter type (M4, ADR 0014), <c>data/combat/units.json</c>: the player's soldiers (by profession), the hero and
/// the faction fighters. Attack, Defense and the damage are the unit's own; a unit with a <paramref name="Weapon"/>
/// takes the damage of the weapon's tier instead and adds its attack bonus (ADR 0014 b). All numbers are provisional
/// (<c>docs/research/raid-decision.md</c>, <c>siege-walls.md</c>).
/// </summary>
/// <param name="Id">Definition id. Content ids share one namespace, so the player's units are prefixed (<c>unit_guard</c>: <c>guard</c> is the profession).</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Hp">Maximum health; 0 only for the hero's unit, whose maximum is <see cref="HeroBalanceDef.Health"/>.</param>
/// <param name="Attack">Attack without the weapon's bonus.</param>
/// <param name="Defense">Defense.</param>
/// <param name="DamageMin">Least damage of a blow without a weapon.</param>
/// <param name="DamageMax">Most damage of a blow without a weapon.</param>
/// <param name="CooldownTicks">Ticks between two blows or shots.</param>
/// <param name="Range">Reach in tiles (Chebyshev); 1 is melee, more shoots projectiles.</param>
/// <param name="SightTiles">Radius in tiles within which it picks a target.</param>
/// <param name="StepTicks">Ticks to cross one tile walking.</param>
/// <param name="Power">Raid points the unit costs a faction (0 for the player's units).</param>
/// <param name="CanClimb">True when it climbs assault ladders.</param>
/// <param name="PlacesLadders">True when it carries and sets up assault ladders.</param>
/// <param name="StructuresOnly">True when it attacks only structures (a ram).</param>
/// <param name="Flees">True when it never fights, not even back (no unit of today's data; villagers fight with a club since 24.10.2026).</param>
/// <param name="AttackTag">
/// Iteration 2 (Б19, ADR 0033): the kind of its blows for the counters table (<see cref="CountersDef"/>, rows), one of
/// <see cref="CountersDef.AttackTags"/>.
/// </param>
/// <param name="TargetTag">
/// Iteration 2 (Б19): what it is as a target for the counters table (columns), one of <see cref="CountersDef.TargetTags"/>.
/// </param>
/// <param name="Profession">Resident profession whose residents fight as this unit; null for the others.</param>
/// <param name="Weapon">Weapon (<see cref="WeaponDef"/>) the unit fights with; null to fight with the unit's own damage.</param>
/// <param name="WeaponTier">Fixed weapon tier 0..3 (the hero's sword); null when the tier follows the best forge of the settlement.</param>
/// <param name="Engine">
/// What siege engine the unit is (wave 2, frame K-2, 06_siege_research §6.2 п. 1): <c>ram</c>, <c>catapult</c>, <c>tower</c>,
/// <c>wagon</c>,<c>mantlet</c> or <c>ballista</c> (the last two: wave 4a, step 0); null for a fighter. Descriptive until the engines of
/// waves 5b-1, 4a and v1 read it.
/// </param>
/// <param name="CrewMin">Fighters an engine needs beside it to work (frame K-2; 0: none).</param>
/// <param name="MinRange">Least reach of a shooter, in tiles (frame K-2: the catapult; 0: none).</param>
/// <param name="SplashTiles">Tiles around the struck tile a shot hits (frame K-2: the catapult; 0: one target).</param>
/// <param name="PackTicks">Ticks to set up or pack an engine (frame K-2; 0: none).</param>
/// <param name="ArrowCoverPermille">Share of the arrows that a roof stops, in thousandths (frame K-2: the ram's roof; 0: none).</param>
public sealed record UnitDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 100000)] [property: Description("Maximum health; 0 only for the hero's unit (combat.json heroUnit), whose maximum is hero.json health.")] int Hp,
    [property: Range(0, 100)] int Attack,
    [property: Range(0, 100)] int Defense,
    [property: Range(1, 100000)] int DamageMin,
    [property: Range(1, 100000)] int DamageMax,
    [property: Range(1, 1000)] [property: Description("Ticks between two blows or shots.")] int CooldownTicks,
    [property: Range(1, 64)] [property: Description("Reach in tiles (Chebyshev); 1 is melee, more shoots projectiles.")] int Range,
    [property: Range(1, 64)] int SightTiles,
    [property: Range(1, 100)] int StepTicks,
    [property: Range(0, 10000)] [property: Description("Raid points the unit costs its faction; 0 for the player's units.")] int Power,
    bool CanClimb,
    bool PlacesLadders,
    bool StructuresOnly,
    bool Flees,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Iteration 2 (Б19): the kind of its blows for combat.json counters (a row), one of counters.attackTags.")]
    string AttackTag,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Iteration 2 (Б19): what it is as a target for combat.json counters (a column), one of counters.targetTags.")]
    string TargetTag,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Resident profession whose residents fight as this unit; omitted for units no resident becomes.")]
    string? Profession = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Weapon the unit fights with (its tier gives the damage and an attack bonus); omitted to use the unit's own damage.")]
    string? Weapon = null,
    [property: Range(0, WeaponDef.TierCount - 1)]
    [property: Description("Fixed weapon tier (the hero's sword); omitted when the tier is the level of the settlement's best forge.")]
    int? WeaponTier = null,
    [property: RegularExpression("^(ram|catapult|tower|wagon|mantlet|ballista|trebuchet)$")]
    [property: Description("Siege engine kind: ram, catapult, tower, wagon, mantlet, ballista or trebuchet; omitted for a fighter (frame K-2; mantlet and ballista added in wave 4a, step 0; trebuchet in step 4, wave 4.12).")]
    string? Engine = null,
    [property: Range(0, 16)] [property: Description("Fighters an engine needs beside it to work (frame K-2; 0: none).")] int CrewMin = 0,
    [property: Range(0, 64)] [property: Description("Least reach of a shooter, in tiles (frame K-2; 0: none).")] int MinRange = 0,
    [property: Range(0, 8)] [property: Description("Tiles around the struck tile a shot hits (frame K-2; 0: one target).")] int SplashTiles = 0,
    [property: Range(0, 100000)] [property: Description("Ticks to set up or pack an engine (frame K-2; 0: none).")] int PackTicks = 0,
    [property: Range(0, 1000)] [property: Description("Share of the arrows a roof stops, in thousandths (frame K-2; 0: none).")] int ArrowCoverPermille = 0) : IContentDef
{
    /// <summary>True for a ranged unit: it shoots projectiles instead of striking.</summary>
    [JsonIgnore]
    public bool IsRanged => Range > 1;

    /// <summary>Checks the damage range and that a fixed tier comes with a weapon.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (DamageMax < DamageMin)
        {
            yield return ("damageMax", $"Unit '{Id}' has damageMax below damageMin.");
        }

        if (MinRange > 0 && MinRange >= Range)
        {
            yield return ("minRange", $"Unit '{Id}' has minRange at or above its range.");
        }

        if (Engine is null && (CrewMin > 0 || PackTicks > 0))
        {
            yield return ("engine", $"Unit '{Id}' has a crew or a set-up time but is no engine.");
        }

        if (WeaponTier is not null && Weapon is null)
        {
            yield return ("weaponTier", $"Unit '{Id}' has a weapon tier but no weapon.");
        }
    }
}

/// <summary>
/// A weapon of the player's fighters (M4, decision b2), <c>data/combat/weapons.json</c>: its damage and attack bonus
/// per tier; the tier is the level of the settlement's best finished forge (0 without one). Weapons are not used up and
/// are not items (the <c>sword</c> item stays a trade good, question R6).
/// </summary>
/// <param name="Id">Definition id (<c>weapon_*</c>: content ids share one namespace with the items).</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Ranged">True for a bow: it shoots projectiles.</param>
/// <param name="ProjectileTicksPerTile">Flight time of a projectile per tile of Chebyshev distance; 0 for a melee weapon.</param>
/// <param name="Tiers">Exactly <see cref="TierCount"/> tiers, tier 0 first.</param>
public sealed record WeaponDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    bool Ranged,
    [property: Range(0, 100)] [property: Description("Flight ticks of a projectile per tile; 0 for a melee weapon, above 0 for a ranged one.")] int ProjectileTicksPerTile,
    [property: Description("Exactly four tiers (0..3): tier 0 without a forge, then one per forge level.")] IReadOnlyList<WeaponTierDef> Tiers) : IContentDef
{
    /// <summary>Number of weapon tiers: 0 without a forge, 1..3 by the forge level.</summary>
    public const int TierCount = 4;

    /// <summary>Checks the tier count, the damage ranges and the projectile time.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Tiers.Count != TierCount)
        {
            yield return ("tiers", $"Weapon '{Id}' needs exactly {TierCount} tiers, not {Tiers.Count}.");
        }

        for (int i = 0; i < Tiers.Count; i++)
        {
            if (Tiers[i].DamageMax < Tiers[i].DamageMin)
            {
                yield return ($"tiers[{i}].damageMax", $"Weapon '{Id}' tier {i} has damageMax below damageMin.");
            }
        }

        if (Ranged != (ProjectileTicksPerTile > 0))
        {
            yield return ("projectileTicksPerTile", $"Weapon '{Id}': a ranged weapon needs projectileTicksPerTile above 0, a melee one 0.");
        }
    }
}

/// <summary>One tier of a weapon.</summary>
/// <param name="DamageMin">Least damage of a blow or shot.</param>
/// <param name="DamageMax">Most damage of a blow or shot.</param>
/// <param name="AttackBonus">Added to the fighter's Attack.</param>
public sealed record WeaponTierDef(
    [property: Range(1, 100000)] int DamageMin,
    [property: Range(1, 100000)] int DamageMax,
    [property: Range(0, 100)] int AttackBonus) : IContentSection;

/// <summary>
/// The combat formula and the fighters' behaviour (M4, ADR 0014 b, GDD 11.1), <c>data/balance/combat.json</c>. Damage
/// is <c>max(1, roll × clamp(1000 + slope × (Attack − Defense), min, max) / 1000)</c>. Exactly one definition; all
/// numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="AttackSlopePermille">Damage change per point of Attack over Defense, in thousandths.</param>
/// <param name="MinMultiplierPermille">Lowest damage multiplier, in thousandths.</param>
/// <param name="MaxMultiplierPermille">Highest damage multiplier, in thousandths.</param>
/// <param name="ThinkIntervalTicks">A fighter picks a target once in this many ticks (offset by its entity index).</param>
/// <param name="BucketTiles">Side of a cell of the fighters' spatial index, in tiles.</param>
/// <param name="MaxProjectiles">Most projectiles in flight at once; a shooter waits while the limit is reached.</param>
/// <param name="HealDelayTicks">Ticks without damage before a fighter starts to heal.</param>
/// <param name="HealPermillePerHour">Health regained per game hour, in thousandths of the maximum.</param>
/// <param name="RestHealPermille">
/// Healing of a resting fighter, in thousandths of <paramref name="HealPermillePerHour"/> (24.10.2026): one in a shelter,
/// or a resident within <paramref name="RestRadiusTiles"/> of its home or of the garrison building it is assigned to.
/// </param>
/// <param name="RestRadiusTiles">How near (Chebyshev, to the footprint) to its home or garrison building a resident rests.</param>
/// <param name="HeroDownedTicks">Ticks the hero lies downed before it rises at the settlement center (FR-HERO-09).</param>
/// <param name="HeroLossPermille">Share of the backpack stacks the downed hero loses, in thousandths.</param>
/// <param name="SkillDivisor">A resident's fighting skill (melee or shooting) divided by this is added to its Attack.</param>
/// <param name="LeashTiles">A defender in the Defend stance fights within this many tiles of its post.</param>
/// <param name="FollowTiles">Distance to the hero kept by fighters told to follow.</param>
/// <param name="FollowSpeedPermille">
/// Pace of a fighter told to follow, in thousandths of the hero's sprint (27.10.2026): it walks at least that fast (its own
/// pace when that is faster), so it keeps up with a sprinting hero.
/// </param>
/// <param name="FollowRepathTiles">
/// A follower picks its cell around the hero anew once the hero is more than this many tiles (Chebyshev) from where the cell
/// was picked (27.10.2026).
/// </param>
/// <param name="ContactTiles">Raiders fight whatever comes within this many tiles.</param>
/// <param name="ApproachRepathTicks">A melee fighter re-plans its way to a moving target at most once in this many ticks.</param>
/// <param name="AlarmQuietTicks">The alarm ends after this many ticks without a living enemy in the settlement.</param>
/// <param name="MaxCommandUnits">Most fighters one order may name (command mode).</param>
/// <param name="ServiceTicks">
/// Step 4, wave 4.6 (CUT-16): ticks of one round of a soldier's service at its garrison building (job <c>train</c>: it stands at its place
/// by the barracks or on its tower and looks at its place again after each round). The service teaches nothing: a soldier grows in battles
/// (<see cref="VeteransDef"/>).
/// </param>
/// <param name="HeroUnit">Unit the hero fights as.</param>
/// <param name="VillagerUnit">Unit of residents whose profession has no unit of its own.</param>
/// <param name="MaxMeleePerTarget">
/// Iteration 2 (Б1): most melee fighters that stand at one target at once (on free tiles next to it, the front ones first); the
/// others look for another target or wait.
/// </param>
/// <param name="Counters">
/// Iteration 2 (Б19, ADR 0033): the one table of multipliers by the kind of the blow and the kind of the target (it replaced the
/// units' <c>structureDamagePermille</c> in step 3a-1 and takes every "×N" of the engines); the final multiplier is clamped to
/// <paramref name="MinMultiplierPermille"/>..<paramref name="MaxMultiplierPermille"/>.
/// </param>
/// <param name="ForgeBuilding">
/// Building whose best finished level in the settlement is the weapon tier of its fighters (decision b2, slice C2); a
/// missing building gives tier 0.
/// </param>
/// <param name="Soldiers">How soldiers are recruited, promoted, disbanded and spend their peace (24.10.2026, P-64…P-68).</param>
/// <param name="Militia">The militia (wave 2b).</param>
/// <param name="Formations">The formations (wave 2b).</param>
/// <param name="Specialists">
/// Wave 4 (ECO-039, ECO-046, SIM-007): the smith whose presence at a forge lets its level raise the weapon tier, and the healer
/// who treats the wounded; null: the forge's level alone gives the tier and nobody treats, as before the wave.
/// </param>
public sealed record CombatBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int AttackSlopePermille,
    [property: Range(1, 1000)] int MinMultiplierPermille,
    [property: Range(1000, 100000)] int MaxMultiplierPermille,
    [property: Range(1, 100)] int ThinkIntervalTicks,
    [property: Range(1, 64)] int BucketTiles,
    [property: Range(1, 4096)] int MaxProjectiles,
    [property: Range(1, 1000000)] int HealDelayTicks,
    [property: Range(0, 1000)] int HealPermillePerHour,
    [property: Range(1000, 10000)]
    [property: Description("Healing of a resting fighter (in a shelter, or a resident near its home or garrison building), in thousandths of healPermillePerHour.")]
    int RestHealPermille,
    [property: Range(0, 16)] int RestRadiusTiles,
    [property: Range(1, 1000000)] int HeroDownedTicks,
    [property: Range(0, 1000)] int HeroLossPermille,
    [property: Range(1, 100)] int SkillDivisor,
    [property: Range(1, 64)] int LeashTiles,
    [property: Range(1, 64)] int FollowTiles,
    [property: Range(1000, 4000)]
    [property: Description("Pace of a fighter told to follow, in thousandths of the hero's sprint (its own pace when faster).")]
    int FollowSpeedPermille,
    [property: Range(1, 64)]
    [property: Description("A follower picks its cell around the hero anew once the hero is more than this many tiles from where it was picked.")]
    int FollowRepathTiles,
    [property: Range(1, 64)] int ContactTiles,
    [property: Range(1, 1000)] int ApproachRepathTicks,
    [property: Range(1, 1000000)] int AlarmQuietTicks,
    [property: Range(1, 1024)] int MaxCommandUnits,
    [property: Range(1, 100000)] [property: Description("Step 4, wave 4.6 (CUT-16): ticks of one round of a soldier's service at its garrison building; the service teaches nothing.")] int ServiceTicks,
    [property: RegularExpression(ContentId.Pattern)] string HeroUnit,
    [property: RegularExpression(ContentId.Pattern)] string VillagerUnit,
    [property: Range(1, 8)] [property: Description("Iteration 2 (Б1): most melee fighters at one target at once, on free tiles next to it.")]
    int MaxMeleePerTarget,
    [property: Description("Iteration 2 (Б19): the one table of multipliers, attack tag of the unit × target tag, in thousandths; clamped to min/maxMultiplierPermille.")]
    CountersDef Counters,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Building whose best finished level in the settlement is its fighters' weapon tier (0 without one).")]
    string ForgeBuilding = "forge",
    [property: Description("Recruiting, promotion, disbanding and the peacetime duties of soldiers (24.10.2026).")]
    SoldierRulesDef? Soldiers = null,
    [property: Description("The militia (wave 2b, V5 = A): villagers called to the posts for a while, with a price shown before the call.")]
    MilitiaDef? Militia = null,
    [property: Description("The formations of the player's fighters (wave 2b): the shape a move and a march behind the hero take.")]
    FormationsDef? Formations = null,
    [property: Description("Wave 4 (ECO-039): the specialists' work in war: the smith at the forge, the healer at the wounded.")]
    SpecialistWorkDef? Specialists = null,
    [property: Description("Iteration 2 (Б7, 03_combat_design §3.2, §16 п. 2): the squads as entities: their size, the flank and rear, the turn, the charge, who pursues.")]
    SquadsDef? Squads = null,
    [property: Description("Iteration 2 (Б8, 03_combat_design §3.4, §16 п. 1): the morale of a squad, its states and what moves it.")]
    MoraleDef? Morale = null,
    [property: Description("Step 4, wave 4.5 (A3-22): the levy of the countryside — recruits who are no residents; omitted: no levy, the army comes only out of the residents.")]
    LevyDef? Levy = null,
    [property: Description("Step 4, wave 4.17 (A3-29): a share of the player's fallen fighters is carried off wounded and rises again; omitted: every fallen fighter dies.")]
    WoundedDef? Wounded = null) : IContentDef
{
    /// <summary>The soldiers' rules (<see cref="Soldiers"/>); the content check makes sure the data gives them.</summary>
    /// <exception cref="InvalidOperationException">The definition has no soldiers' rules (only a definition built in code can lack them).</exception>
    public SoldierRulesDef SoldierRules => Soldiers ?? throw new InvalidOperationException($"Combat balance '{Id}' has no 'soldiers' section.");

    /// <summary>The squads' rules (<see cref="Squads"/>); the content check makes sure the data gives them.</summary>
    /// <exception cref="InvalidOperationException">The definition has no squads' rules (only a definition built in code can lack them).</exception>
    public SquadsDef SquadRules => Squads ?? throw new InvalidOperationException($"Combat balance '{Id}' has no 'squads' section.");

    /// <summary>The morale rules (<see cref="Morale"/>); the content check makes sure the data gives them.</summary>
    /// <exception cref="InvalidOperationException">The definition has no morale rules (only a definition built in code can lack them).</exception>
    public MoraleDef MoraleRules => Morale ?? throw new InvalidOperationException($"Combat balance '{Id}' has no 'morale' section.");

    /// <summary>The militia's rules (<see cref="Militia"/>); the content check makes sure the data gives them.</summary>
    /// <exception cref="InvalidOperationException">The definition has no militia (only a definition built in code can lack it).</exception>
    public MilitiaDef MilitiaRules => Militia ?? throw new InvalidOperationException($"Combat balance '{Id}' has no 'militia' section.");

    /// <summary>The formations (<see cref="Formations"/>); without the section every order keeps the compact blob of before.</summary>
    public FormationsDef FormationRules => Formations ?? FormationsDef.Blob;

    /// <summary>Checks that the lowest multiplier is not above the highest, and the counters table.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (MinMultiplierPermille > MaxMultiplierPermille)
        {
            yield return ("minMultiplierPermille", "minMultiplierPermille must not be above maxMultiplierPermille.");
        }

        foreach ((string path, string message) in Counters.CheckConsistency())
        {
            yield return ($"counters.{path}", message);
        }

        if (Morale is { } morale)
        {
            foreach ((string path, string message) in morale.CheckConsistency())
            {
                yield return ($"morale.{path}", message);
            }
        }

        if (Levy is { } levy)
        {
            foreach ((string path, string message) in levy.CheckConsistency())
            {
                yield return ($"levy.{path}", message);
            }
        }

        if (Squads is { } squads)
        {
            foreach ((string path, string message) in squads.CheckConsistency())
            {
                yield return ($"squads.{path}", message);
            }
        }

        if (Wounded is { MinDays: var min, MaxDays: var max } && min > max)
        {
            yield return ("wounded.minDays", "minDays must not be above maxDays.");
        }
    }
}

/// <summary>
/// The wounded (concept rework step 4, wave 4.17, A3-29), section <c>wounded</c> of <c>data/balance/combat.json</c>: a fighter of the player (a
/// soldier, a serviceman of the levy, a villager called to arms or marching with a campaign) who falls in a battle of the player is carried off
/// wounded with the chance <paramref name="ShareOfFallenPermille"/> instead of dying. It leaves the field like the fallen and needs
/// <paramref name="MinDays"/> to <paramref name="MaxDays"/> days of care: in a bed of an infirmary (<see cref="BuildingLevelDef.Beds"/>), twice as
/// fast with a healer at work (<paramref name="HealerSpeedPermille"/>), or in the wagon train of a campaign (<paramref name="PlacesPerWagon"/> a
/// wagon; a campaign without room leaves its fallen to die, as before). Without a free bed it lies at home <paramref name="HomeDays"/> days and
/// dies of its wounds with the chance <paramref name="HomeDeathPermille"/>. All numbers are provisional ([предложение], P-346).
/// </summary>
/// <param name="ShareOfFallenPermille">Thousandths of the player's fallen fighters carried off wounded.</param>
/// <param name="MinDays">Fewest days of care in a bed or a wagon.</param>
/// <param name="MaxDays">Most days of care in a bed or a wagon.</param>
/// <param name="HomeDays">Days of care at home, without a bed.</param>
/// <param name="HomeDeathPermille">Thousandths of the wounded at home who die of their wounds.</param>
/// <param name="HealerSpeedPermille">Pace of the care in an infirmary while a healer is at work in the town, in thousandths (2000: twice as fast).</param>
/// <param name="PlacesPerWagon">Wounded one wagon of a campaign's train carries home.</param>
public sealed record WoundedDef(
    [property: Range(0, 1000)] [property: Description("Thousandths of the player's fallen fighters carried off wounded.")] int ShareOfFallenPermille,
    [property: Range(1, 30)] [property: Description("Fewest days of care in a bed or a wagon.")] int MinDays,
    [property: Range(1, 30)] [property: Description("Most days of care in a bed or a wagon.")] int MaxDays,
    [property: Range(1, 60)] [property: Description("Days of care at home, without a bed.")] int HomeDays,
    [property: Range(0, 1000)] [property: Description("Thousandths of the wounded at home who die of their wounds.")] int HomeDeathPermille,
    [property: Range(1000, 10000)] [property: Description("Pace of the care in an infirmary while a healer is at work, in thousandths (2000: twice as fast).")] int HealerSpeedPermille,
    [property: Range(0, 100)] [property: Description("Wounded one wagon of a campaign's train carries home; 0: a campaign carries none.")] int PlacesPerWagon)
    : IContentSection;

/// <summary>
/// The levy of the countryside (concept rework step 4, wave 4.5, A3-22, owner's decision Р1: the army grows out of a levy, not out of a town of
/// 500), section <c>levy</c> of <c>data/balance/combat.json</c>. Every Monday morning the countryside sends recruits into the levy's pool: so many
/// by the level of the town hall (<paramref name="WeeklyByHall"/>, hall I first), <paramref name="PerTakenCamp"/> for every camp the player holds
/// and <paramref name="PerAllyVillage"/> for every village of the good side in alliance with it; the pool holds at most
/// <paramref name="PoolMaxWeeks"/> weeks of that. A barracks trains a recruit of the pool in <paramref name="TrainDays"/> days into a serviceman: a
/// soldier who is no resident (no house, no tax, outside the residents' limit and the arrivals), eats from the storages and draws a soldier's
/// pay. A recruit comes with a spear (<paramref name="Profession"/>); a guard or an archer still takes a sword or a bow out of the storage.
/// All numbers are provisional ([предложение], P-333).
/// </summary>
/// <param name="WeeklyByHall">Recruits a week by the level of the town hall: the first entry for hall I (a campfire sends none).</param>
/// <param name="PerTakenCamp">Recruits a week for every camp the player took (wave 4.13, <c>TakeRules</c>).</param>
/// <param name="PerAllyVillage">Recruits a week for every village of the good side whose faction is in alliance with the player.</param>
/// <param name="PoolMaxWeeks">The pool holds at most this many weeks of recruits (the weekly gain now times this).</param>
/// <param name="TrainDays">Days a barracks trains a recruit of the pool before it serves.</param>
/// <param name="Profession">The soldier's profession a recruit serves as without a weapon of the storage: the spearman.</param>
public sealed record LevyDef(
    [property: Description("Recruits a week by the level of the town hall: the first entry for hall I (a campfire sends none).")] IReadOnlyList<int> WeeklyByHall,
    [property: Range(0, 100)] [property: Description("Recruits a week for every camp the player holds.")] int PerTakenCamp,
    [property: Range(0, 100)] [property: Description("Recruits a week for every village of the good side in alliance with the player.")] int PerAllyVillage,
    [property: Range(1, 52)] [property: Description("The pool holds at most this many weeks of recruits.")] int PoolMaxWeeks,
    [property: Range(0, 30)] [property: Description("Days a barracks trains a recruit of the pool before it serves.")] int TrainDays,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The soldier's profession of a recruit without a weapon of the storage (the spearman).")] string Profession)
    : IContentSection
{
    /// <summary>Checks the weekly list: at least one entry, none below 0 or above 1000, not falling with the hall.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        IReadOnlyList<int> weekly = WeeklyByHall ?? [];
        if (weekly.Count == 0)
        {
            yield return ("weeklyByHall", "the levy needs at least one weekly number (hall I).");
        }

        for (int i = 0; i < weekly.Count; i++)
        {
            if (weekly[i] is < 0 or > 1000)
            {
                yield return ($"weeklyByHall[{i}]", "a weekly number is 0..1000.");
            }
            else if (i > 0 && weekly[i] < weekly[i - 1])
            {
                yield return ($"weeklyByHall[{i}]", "a higher hall must not send fewer recruits.");
            }
        }
    }
}

/// <summary>
/// The squads as entities (iteration 2, Б7, 03_combat_design §3.1, §3.2 and §16 п. 2, ADR 0034), section <c>squads</c> of
/// <c>data/balance/combat.json</c>: a squad holds up to <see cref="SquadMax"/> fighters of one unit; a blow from the side or the back of
/// a squad's facing hits harder and shakes its morale; a squad without a frontal contact turns to its attacker in <see cref="TurnTicks"/>;
/// a rider of <see cref="ChargeUnits"/> that ran at least <see cref="ChargeTiles"/> tiles strikes a charge, which a squad that holds
/// shrugs off; only the units of <see cref="PursueUnits"/> go after the fighters that flee, and no further than <see cref="PursueTiles"/>.
/// </summary>
/// <param name="SquadMax">Most fighters in one squad.</param>
/// <param name="TurnTicks">Ticks a squad needs to turn its facing to an attacker it has no frontal contact with.</param>
/// <param name="FlankAttackBonus">Attack added to a blow from the side of the target's squad.</param>
/// <param name="FlankMoralePenalty">Morale the target's squad loses per blow from the side.</param>
/// <param name="RearAttackBonus">Attack added to a blow from the back of the target's squad.</param>
/// <param name="RearMoralePenalty">Morale the target's squad loses per blow from the back.</param>
/// <param name="ChargeTiles">Tiles a charging unit must have run before the blow for it to be a charge.</param>
/// <param name="ChargePermille">Multiplier of the charge's damage, in thousandths.</param>
/// <param name="ChargeMoralePenalty">Morale the squad charged into loses, once per contact.</param>
/// <param name="ChargeContactTicks">Ticks after a charge within which another charge into the same squad shakes it no more.</param>
/// <param name="ChargeUnits">The units whose first blow after a run is a charge (the riders).</param>
/// <param name="PursueUnits">The units that go after fleeing fighters (the wolves, the riders, the hero).</param>
/// <param name="PursueTiles">How far from itself a pursuer still goes after a fleeing fighter.</param>
/// <param name="PursueTicks">Ticks after a squad broke during which a pursuer still goes after its fighters.</param>
/// <param name="SlotLeashTiles">How far from its slot a member of a holding squad fights.</param>
/// <param name="RetreatMoralePenalty">Morale a squad loses once when ordered to fall back.</param>
/// <param name="FlankOffsetTiles">How far beside the target squad the waypoint of a flank lies.</param>
/// <param name="QueueMax">Most orders queued behind a squad's order (Shift).</param>
public sealed record SquadsDef(
    [property: Range(1, 32)] [property: Description("Most fighters in one squad.")] int SquadMax,
    [property: Range(1, 1000)] [property: Description("Ticks a squad without a frontal contact needs to turn to its attacker.")] int TurnTicks,
    [property: Range(0, 100)] [property: Description("Attack added to a blow from the side of the target's squad.")] int FlankAttackBonus,
    [property: Range(0, 1000)] [property: Description("Morale the target's squad loses per blow from the side.")] int FlankMoralePenalty,
    [property: Range(0, 100)] [property: Description("Attack added to a blow from the back of the target's squad.")] int RearAttackBonus,
    [property: Range(0, 1000)] [property: Description("Morale the target's squad loses per blow from the back.")] int RearMoralePenalty,
    [property: Range(1, 64)] [property: Description("Tiles a charging unit must have run before the blow.")] int ChargeTiles,
    [property: Range(1000, 10000)] [property: Description("Multiplier of the charge's damage, in thousandths.")] int ChargePermille,
    [property: Range(0, 1000)] [property: Description("Morale the squad charged into loses, once per contact.")] int ChargeMoralePenalty,
    [property: Range(1, 100000)] [property: Description("Ticks after a charge within which another charge into the same squad shakes it no more.")] int ChargeContactTicks,
    [property: Description("The units whose first blow after a run is a charge (the riders).")] IReadOnlyList<string> ChargeUnits,
    [property: Description("The units that go after fleeing fighters (the wolves, the riders, the hero).")] IReadOnlyList<string> PursueUnits,
    [property: Range(1, 64)] [property: Description("How far from itself a pursuer still goes after a fleeing fighter.")] int PursueTiles,
    [property: Range(1, 100000)] [property: Description("Ticks after a squad broke during which a pursuer still goes after its fighters.")] int PursueTicks,
    [property: Range(0, 16)] [property: Description("How far from its slot a member of a holding squad fights.")] int SlotLeashTiles,
    [property: Range(0, 1000)] [property: Description("Morale a squad loses once when ordered to fall back.")] int RetreatMoralePenalty,
    [property: Range(1, 32)] [property: Description("How far beside the target squad the waypoint of a flank lies.")] int FlankOffsetTiles,
    [property: Range(0, 16)] [property: Description("Most orders queued behind a squad's order (Shift).")] int QueueMax,
    [property: Description("Step 4, wave 4.6 (A3-28, CUT-16): the stars of a regiment of the player, earned in battles; omitted: no stars.")]
    VeteransDef? Veterans = null,
    [property: Description("Step 4, wave 4.6 (A3-25): how a deployed army of the player falls into wings; omitted: no wings.")]
    WingsDef? Wings = null) : IContentSection
{
    /// <summary>True when the unit <paramref name="id"/> charges.</summary>
    public bool Charges(string id) => ChargeUnits.Contains(id, StringComparer.Ordinal);

    /// <summary>True when the unit <paramref name="id"/> pursues fleeing fighters.</summary>
    public bool Pursues(string id) => PursueUnits.Contains(id, StringComparer.Ordinal);

    /// <summary>Checks the stars' thresholds.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Veterans is { } veterans)
        {
            foreach ((string path, string message) in veterans.CheckConsistency())
            {
                yield return ($"veterans.{path}", message);
            }
        }
    }
}

/// <summary>
/// The stars of a regiment (concept rework step 4, wave 4.6, A3-28 «звёзды ветеранов», CUT-16 «солдат растёт в боях»), section
/// <c>squads.veterans</c> of <c>data/balance/combat.json</c>: a squad of the player earns star <c>n</c> (1 to <see cref="MaxStars"/>) once it
/// fought <c>Battles[n − 1]</c> battles and its members killed <c>Kills[n − 1]</c> enemies; every star adds <see cref="AttackPermille"/> to the
/// damage of its members' blows and shots and <see cref="MoralePermille"/> to its start morale. All numbers are provisional ([предложение], P-334).
/// </summary>
/// <param name="Battles">Battles a squad must have fought for each star, the first star first; ascending.</param>
/// <param name="Kills">Enemies its members must have killed for each star; ascending, as many as <paramref name="Battles"/>.</param>
/// <param name="AttackPermille">Damage added per star, in thousandths of the blow's.</param>
/// <param name="MoralePermille">Start morale added per star, in thousandths of the unit's start.</param>
public sealed record VeteransDef(
    [property: Description("Battles a squad must have fought for each star, the first star first; ascending.")] IReadOnlyList<int> Battles,
    [property: Description("Enemies its members must have killed for each star; ascending, as many as battles.")] IReadOnlyList<int> Kills,
    [property: Range(0, 1000)] [property: Description("Damage added per star, in thousandths of the blow's.")] int AttackPermille,
    [property: Range(0, 1000)] [property: Description("Start morale added per star, in thousandths of the unit's start.")] int MoralePermille) : IContentSection
{
    /// <summary>The most stars a squad can earn.</summary>
    public int MaxStars => Math.Min(Battles?.Count ?? 0, Kills?.Count ?? 0);

    /// <summary>The stars earned by <paramref name="battles"/> battles and <paramref name="kills"/> kills (0 to <see cref="MaxStars"/>).</summary>
    public int StarsFor(int battles, int kills)
    {
        int stars = 0;
        while (stars < MaxStars && battles >= Battles[stars] && kills >= Kills[stars])
        {
            stars++;
        }

        return stars;
    }

    /// <summary>Checks the thresholds: 1 to 3 stars, both lists as long, ascending, none below 1.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        IReadOnlyList<int> battles = Battles ?? [];
        IReadOnlyList<int> kills = Kills ?? [];
        if (battles.Count is < 1 or > SquadRecordLimits.MaxStars || kills.Count != battles.Count)
        {
            yield return ("battles", $"1 to {SquadRecordLimits.MaxStars} stars, with as many kill thresholds as battle thresholds.");
            yield break;
        }

        for (int i = 0; i < battles.Count; i++)
        {
            if (battles[i] < 1 || kills[i] < 0 || (i > 0 && (battles[i] < battles[i - 1] || kills[i] < kills[i - 1])))
            {
                yield return ($"battles[{i}]", "the thresholds start at 1 battle and do not fall from star to star.");
            }
        }
    }
}

/// <summary>Limits of a squad's saved fields (step 4, wave 4.6).</summary>
public static class SquadRecordLimits
{
    /// <summary>The most stars any data may give (A3-28: 0–3).</summary>
    public const int MaxStars = 3;
}

/// <summary>
/// The wings of a deployed army (concept rework step 4, wave 4.6, A3-25), section <c>squads.wings</c> of <c>data/balance/combat.json</c>: when a
/// battle of the player begins, its squads fall into the left wing, the center, the right wing, the reserve and the engines by where their
/// leaders stand against the axis from the army's camp (the city in a defence) to the target. Seen from the target, a squad within the angle
/// whose cosine is <see cref="CenterCosPermille"/> of the axis is the center; one more than <see cref="ReserveTiles"/> behind the camp is the
/// reserve; the others are the wings by their side. An army of at least <see cref="MinSquads"/> squads in one heap (no wing by position) is
/// cut into thirds by its squads' side. Integers only (dot and cross products). All numbers are provisional ([предложение], P-334).
/// </summary>
/// <param name="CenterCosPermille">Cosine (thousandths) of the half-angle of the center, seen from the target.</param>
/// <param name="ReserveTiles">A squad farther than this behind the camp, along the axis, is the reserve.</param>
/// <param name="MinSquads">An army of at least this many squads of the line is cut into thirds when no squad stands on a wing.</param>
public sealed record WingsDef(
    [property: Range(0, 1000)] [property: Description("Cosine (thousandths) of the half-angle of the center, seen from the target.")] int CenterCosPermille,
    [property: Range(0, 256)] [property: Description("A squad farther than this behind the camp, along the axis, is the reserve.")] int ReserveTiles,
    [property: Range(2, 64)] [property: Description("An army of at least this many squads of the line is cut into thirds when no squad stands on a wing.")] int MinSquads) : IContentSection;

/// <summary>
/// The morale of a squad (iteration 2, Б8, 03_combat_design §3.4 and §16 п. 1, ADR 0034), section <c>morale</c> of
/// <c>data/balance/combat.json</c>: an integer 0…1000 per squad, judged once in <see cref="RecalcTicks"/> ticks. A squad stands at
/// <see cref="SteadyMin"/> and above, wavers below it, breaks below <see cref="RoutBelow"/> and flees for <see cref="RoutTicks"/> at
/// <see cref="FleeSpeedPermille"/> of its pace; at its rally point without a contact it rallies to <see cref="RallyMorale"/> and breaks
/// again below <see cref="RoutAgainBelow"/>. A fallen member costs <see cref="LossPenalty"/> divided by the squad's size at the start,
/// the leader <see cref="LeaderPenalty"/> more. The slow modifiers run once in <see cref="SlowTicks"/>.
/// </summary>
/// <param name="RecalcTicks">Ticks between two judgements of a squad (shifted by its id).</param>
/// <param name="SteadyMin">Morale from which a squad stands.</param>
/// <param name="RoutBelow">Morale below which a squad breaks.</param>
/// <param name="RallyMorale">Morale of a squad that has just rallied.</param>
/// <param name="RoutAgainBelow">Morale below which a rallied squad breaks again.</param>
/// <param name="RoutTicks">Ticks a broken squad flees before it may rally, and ignores orders.</param>
/// <param name="RallyReachTiles">Tiles from its rally tile within which a broken squad counts as arrived and may rally.</param>
/// <param name="CornerTicks">
/// Ticks after <see cref="RoutTicks"/> a broken squad standing at its rally point waits for the enemies near it to go before it rallies anyway:
/// it has nowhere further to run (25.11.2026, ADR 0034 «Возврат на пост»).
/// </param>
/// <param name="ReturnMorale">Morale from which a rallied squad of the player may go back to its posts (25.11.2026, ADR 0034 «Возврат на пост»).</param>
/// <param name="ReturnOddsPermille">
/// The most enemy power within <see cref="OddsRadiusTiles"/> of its post, in thousandths of the power the squad brings there (its members and
/// the friends standing there), with which a rallied squad of the player goes back to its posts; above it, it holds where it rallied.
/// </param>
/// <param name="FleeSpeedPermille">Pace of a fleeing fighter, in thousandths of its own.</param>
/// <param name="LossPenalty">Morale a squad of one would lose with its only member; divided by the size at the start.</param>
/// <param name="LeaderPenalty">Morale lost on top when the leader (the first member) falls.</param>
/// <param name="SlowTicks">Ticks between two applications of the slow modifiers (the odds, the hero, the quiet).</param>
/// <param name="HeroBonus">Morale a squad of the player gains per slow step with the hero within <see cref="HeroRadiusTiles"/>.</param>
/// <param name="HeroRadiusTiles">Tiles around the squad's leader within which the hero counts.</param>
/// <param name="OddsRadiusTiles">Tiles around the leader within which the powers of both sides are weighed.</param>
/// <param name="OutnumberedPermille">Enemy power over own power, in thousandths, from which the squad loses <see cref="OutnumberedPenalty"/> per slow step.</param>
/// <param name="OutnumberedPenalty">Morale lost per slow step when outnumbered.</param>
/// <param name="OutnumberingPermille">Enemy power over own power, in thousandths, below which the squad gains <see cref="OutnumberingBonus"/> per slow step.</param>
/// <param name="OutnumberingBonus">Morale gained per slow step when outnumbering.</param>
/// <param name="FriendRoutPenalty">Morale lost once when a friendly squad within <see cref="RoutNearTiles"/> breaks.</param>
/// <param name="EnemyRoutBonus">Morale gained once when an enemy squad within <see cref="RoutNearTiles"/> breaks.</param>
/// <param name="RoutNearTiles">Tiles within which a squad's rout is seen by the others.</param>
/// <param name="QuietTicks">Ticks without a contact after which the squad recovers <see cref="QuietBonus"/> per slow step, up to its start.</param>
/// <param name="QuietBonus">Morale recovered per slow step in the quiet.</param>
/// <param name="WaveringAttackPenalty">Attack a wavering squad's blows lose.</param>
/// <param name="WallStartBonus">Start morale added to a squad that forms on a wall or a tower (a garrison behind its wall).</param>
/// <param name="WallBonus">Morale gained per slow step by a squad whose leader stands on a wall or a tower, up to <see cref="WallMoraleCap"/>.</param>
/// <param name="WallMoraleCap">The highest morale the wall's bonus brings.</param>
/// <param name="DebtStartPenalty">
/// Start morale a squad of the player's paid soldiers loses while the army is in debt (step 2 wave 2.4a, CUT-15 «одна мораль»: unpaid
/// wages or no food, <see cref="Economy.ArmyMorale"/>): a fight begins with at most its start less this, and the quiet brings it back only
/// up to that until the debt is paid.
/// </param>
/// <param name="DefaultStart">Start morale of a unit not in <see cref="Starts"/>.</param>
/// <param name="Starts">Start morale per unit.</param>
public sealed record MoraleDef(
    [property: Range(1, 100)] [property: Description("Ticks between two judgements of a squad (shifted by its id).")] int RecalcTicks,
    [property: Range(0, 1000)] [property: Description("Morale from which a squad stands.")] int SteadyMin,
    [property: Range(0, 1000)] [property: Description("Morale below which a squad breaks.")] int RoutBelow,
    [property: Range(0, 1000)] [property: Description("Morale of a squad that has just rallied.")] int RallyMorale,
    [property: Range(0, 1000)] [property: Description("Morale below which a rallied squad breaks again.")] int RoutAgainBelow,
    [property: Range(1, 100000)] [property: Description("Ticks a broken squad flees before it may rally, and ignores orders.")] int RoutTicks,
    [property: Range(0, 64)] [property: Description("Tiles from its rally tile within which a broken squad counts as arrived and may rally.")] int RallyReachTiles,
    [property: Range(0, 100000)] [property: Description("Ticks after routTicks a broken squad at its rally point waits for the enemies near it to go before it rallies anyway.")] int CornerTicks,
    [property: Range(0, 1000)] [property: Description("Morale from which a rallied squad of the player may go back to its posts.")] int ReturnMorale,
    [property: Range(0, 100000)] [property: Description("The most enemy power at its post, in thousandths of the squad's and its friends' there, with which a rallied squad of the player goes back to its posts.")] int ReturnOddsPermille,
    [property: Range(1000, 4000)] [property: Description("Pace of a fleeing fighter, in thousandths of its own.")] int FleeSpeedPermille,
    [property: Range(0, 100000)] [property: Description("Morale a squad of one loses with its only member; divided by the size at the start.")] int LossPenalty,
    [property: Range(0, 1000)] [property: Description("Morale lost on top when the leader falls.")] int LeaderPenalty,
    [property: Range(1, 100000)] [property: Description("Ticks between two applications of the slow modifiers.")] int SlowTicks,
    [property: Range(0, 1000)] [property: Description("Morale a squad of the player gains per slow step with the hero near.")] int HeroBonus,
    [property: Range(0, 64)] [property: Description("Tiles around the leader within which the hero counts.")] int HeroRadiusTiles,
    [property: Range(0, 64)] [property: Description("Tiles around the leader within which the powers of both sides are weighed.")] int OddsRadiusTiles,
    [property: Range(1000, 100000)] [property: Description("Enemy over own power, in thousandths, from which the squad is outnumbered.")] int OutnumberedPermille,
    [property: Range(0, 1000)] [property: Description("Morale lost per slow step when outnumbered.")] int OutnumberedPenalty,
    [property: Range(0, 1000)] [property: Description("Enemy over own power, in thousandths, below which the squad outnumbers.")] int OutnumberingPermille,
    [property: Range(0, 1000)] [property: Description("Morale gained per slow step when outnumbering.")] int OutnumberingBonus,
    [property: Range(0, 1000)] [property: Description("Morale lost once when a friendly squad near breaks.")] int FriendRoutPenalty,
    [property: Range(0, 1000)] [property: Description("Morale gained once when an enemy squad near breaks.")] int EnemyRoutBonus,
    [property: Range(0, 64)] [property: Description("Tiles within which a squad's rout is seen by the others.")] int RoutNearTiles,
    [property: Range(0, 100000)] [property: Description("Ticks without a contact after which the squad recovers.")] int QuietTicks,
    [property: Range(0, 1000)] [property: Description("Morale recovered per slow step in the quiet, up to the start.")] int QuietBonus,
    [property: Range(0, 100)] [property: Description("Attack a wavering squad's blows lose.")] int WaveringAttackPenalty,
    [property: Range(0, 1000)] [property: Description("Start morale added to a squad that forms on a wall or a tower.")] int WallStartBonus,
    [property: Range(0, 1000)] [property: Description("Morale gained per slow step on a wall or a tower, up to wallMoraleCap.")] int WallBonus,
    [property: Range(0, 1000)] [property: Description("The highest morale the wall's bonus brings.")] int WallMoraleCap,
    [property: Range(0, 1000)] [property: Description("Start morale a squad of the player's paid soldiers loses while the army is in debt (unpaid wages or no food).")] int DebtStartPenalty,
    [property: Range(0, 1000)] [property: Description("Start morale of a unit not listed in starts.")] int DefaultStart,
    [property: Description("Start morale per unit.")] IReadOnlyList<MoraleStartDef> Starts) : IContentSection
{
    /// <summary>The highest morale.</summary>
    public const int Max = 1000;

    /// <summary>The start morale of the unit <paramref name="id"/>.</summary>
    public int StartOf(string id)
    {
        foreach (MoraleStartDef start in Starts)
        {
            if (string.Equals(start.Unit, id, StringComparison.Ordinal))
            {
                return start.Morale;
            }
        }

        return DefaultStart;
    }

    /// <summary>Checks the order of the thresholds and that no unit is listed twice.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (RoutBelow > RoutAgainBelow || RoutAgainBelow > RallyMorale || RallyMorale > SteadyMin)
        {
            yield return ("routBelow", "The thresholds must go routBelow <= routAgainBelow <= rallyMorale <= steadyMin.");
        }

        if (OutnumberingPermille > OutnumberedPermille)
        {
            yield return ("outnumberingPermille", "outnumberingPermille must not be above outnumberedPermille.");
        }

        if (ReturnMorale < RallyMorale)
        {
            yield return ("returnMorale", "returnMorale must not be below rallyMorale (a rallied squad starts at rallyMorale).");
        }

        for (int i = 0; i < Starts.Count; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(Starts[j].Unit, Starts[i].Unit, StringComparison.Ordinal))
                {
                    yield return ($"starts[{i}].unit", $"The unit '{Starts[i].Unit}' is listed twice.");
                }
            }
        }
    }
}

/// <summary>The start morale of one unit (<see cref="MoraleDef.Starts"/>).</summary>
/// <param name="Unit">The unit.</param>
/// <param name="Morale">Its squads' morale at the start.</param>
public sealed record MoraleStartDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(0, 1000)] [property: Description("The squads' morale at the start.")] int Morale) : IContentSection;

/// <summary>
/// The counters table (iteration 2, Б19, 03_combat_design §11.4 and §16 п. 4, ADR 0033), section <c>counters</c> of
/// <c>data/balance/combat.json</c>: the multiplier of a blow by the attacker's <see cref="UnitDef.AttackTag"/> (row) and the
/// target's tag (column: <see cref="UnitDef.TargetTag"/> of a fighter, <see cref="StructureTag"/> of a building), in thousandths.
/// The final multiplier is <c>clamp(mult(A, D) × counter / 1000, minMultiplierPermille, maxMultiplierPermille)</c> ([GDD] 0.3–3.0,
/// MVP.md «Солдаты и боевая модель»); a counter of 0 means the attack does not harm that target at all (no clamp: a wolf does not
/// break a gate). A pair not in <see cref="Table"/> is <see cref="Neutral"/>. All numbers are provisional.
/// </summary>
/// <param name="AttackTags">The kinds of blows (rows), each once.</param>
/// <param name="TargetTags">The kinds of targets (columns), each once; <see cref="StructureTag"/> among them.</param>
/// <param name="StructureTag">The target tag every building (gate, hall, wall, tower) carries.</param>
/// <param name="Table">The pairs that differ from <see cref="Neutral"/>, each pair once.</param>
public sealed record CountersDef(
    [property: Description("The kinds of blows (rows of the table), each once; a unit names one as its attackTag.")]
    IReadOnlyList<string> AttackTags,
    [property: Description("The kinds of targets (columns), each once; a unit names one as its targetTag, buildings carry structureTag.")]
    IReadOnlyList<string> TargetTags,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("The target tag every building (gate, hall, wall, tower) carries; one of targetTags.")]
    string StructureTag,
    [property: Description("The pairs that differ from 1000 (no change), each once: attack tag, target tag, multiplier in thousandths (0: no harm at all).")]
    IReadOnlyList<CounterDef> Table) : IContentSection
{
    /// <summary>The multiplier of a pair the table does not list: one thousandth per thousandth, no change.</summary>
    public const int Neutral = 1000;

    /// <summary>The multiplier of <paramref name="attackTag"/> against <paramref name="targetTag"/>, in thousandths.</summary>
    public int Permille(string attackTag, string targetTag)
    {
        foreach (CounterDef counter in Table)
        {
            if (string.Equals(counter.Attack, attackTag, StringComparison.Ordinal) && string.Equals(counter.Target, targetTag, StringComparison.Ordinal))
            {
                return counter.Permille;
            }
        }

        return Neutral;
    }

    /// <summary>Checks the tags (valid, once each), the structure tag and that every pair names known tags once.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        foreach ((string path, string message) in CheckTags("attackTags", AttackTags))
        {
            yield return (path, message);
        }

        foreach ((string path, string message) in CheckTags("targetTags", TargetTags))
        {
            yield return (path, message);
        }

        if (!TargetTags.Contains(StructureTag, StringComparer.Ordinal))
        {
            yield return ("structureTag", $"The structure tag '{StructureTag}' is not one of the target tags.");
        }

        for (int i = 0; i < Table.Count; i++)
        {
            CounterDef counter = Table[i];
            if (!AttackTags.Contains(counter.Attack, StringComparer.Ordinal))
            {
                yield return ($"table[{i}].attack", $"'{counter.Attack}' is not one of the attack tags.");
            }

            if (!TargetTags.Contains(counter.Target, StringComparer.Ordinal))
            {
                yield return ($"table[{i}].target", $"'{counter.Target}' is not one of the target tags.");
            }

            for (int j = 0; j < i; j++)
            {
                if (string.Equals(Table[j].Attack, counter.Attack, StringComparison.Ordinal) && string.Equals(Table[j].Target, counter.Target, StringComparison.Ordinal))
                {
                    yield return ($"table[{i}]", $"The pair '{counter.Attack}' × '{counter.Target}' is listed twice.");
                }
            }
        }
    }

    private static IEnumerable<(string Path, string Message)> CheckTags(string field, IReadOnlyList<string> tags)
    {
        if (tags.Count == 0)
        {
            yield return (field, $"{field} must not be empty.");
        }

        for (int i = 0; i < tags.Count; i++)
        {
            if (!ContentId.IsValid(tags[i]))
            {
                yield return ($"{field}[{i}]", $"'{tags[i]}' is not a valid tag.");
            }

            for (int j = 0; j < i; j++)
            {
                if (string.Equals(tags[j], tags[i], StringComparison.Ordinal))
                {
                    yield return ($"{field}[{i}]", $"The tag '{tags[i]}' is listed twice.");
                }
            }
        }
    }
}

/// <summary>One pair of the counters table (<see cref="CountersDef"/>).</summary>
/// <param name="Attack">The attack tag (row).</param>
/// <param name="Target">The target tag (column).</param>
/// <param name="Permille">The multiplier, in thousandths; 0: the attack does not harm that target.</param>
public sealed record CounterDef(
    [property: RegularExpression(ContentId.Pattern)] string Attack,
    [property: RegularExpression(ContentId.Pattern)] string Target,
    [property: Range(0, 10000)] [property: Description("The multiplier in thousandths (1000: no change; 0: no harm at all).")] int Permille) : IContentSection;

/// <summary>
/// The soldiers' rules (24.10.2026, owner's notes: soldiers "stand and do nothing", archers without a barracks, archers
/// beside the tower instead of on it; 25.10.2026, owner's decisions: recruited by choice as a swordsman or an archer, never
/// disbanded), section <c>soldiers</c> of <c>data/balance/combat.json</c>. All numbers are provisional.
/// </summary>
/// <param name="Recruits">
/// The roles a resident is recruited for (<see cref="Sim.RecruitSoldierCommand"/>): the soldier's profession and the item an
/// ordinary resident must be given for it (taken out of a storage, never given back): a sword for a guard, a bow for an archer.
/// </param>
/// <remarks>Step 4, wave 4.6 (CUT-16): the drill cycles and the patrol are gone; a soldier serves at its place and grows in battles.</remarks>
public sealed record SoldierRulesDef(
    [property: Description("The roles a resident is recruited for: the soldier's profession and the weapon an ordinary resident is given for it (taken out of a storage, never given back).")]
    IReadOnlyList<RecruitDef> Recruits)
    : IContentSection
{

    /// <summary>The weapon a resident recruited as <paramref name="profession"/> is given; null when no role has that profession.</summary>
    public string? WeaponFor(string profession)
    {
        foreach (RecruitDef recruit in Recruits ?? [])
        {
            if (string.Equals(recruit.Profession, profession, StringComparison.Ordinal))
            {
                return recruit.Weapon;
            }
        }

        return null;
    }
}

/// <summary>
/// The militia (wave 2b, owner's V5 = A: the guards stay for good, the militia is for a while; 03_plan §D п. 3; SIM-011),
/// section <c>militia</c> of <c>data/balance/combat.json</c>: <see cref="Sim.CallMilitiaCommand"/> calls up to
/// <paramref name="SharePermille"/> of the residents — villagers only, never a soldier — to the defenders' posts with clubs and
/// whatever comes to hand (<paramref name="AttackBonus"/>, <paramref name="DefenseBonus"/>). The call ends by itself with the
/// alarm or after <paramref name="DurationTicks"/>; a member at <paramref name="WithdrawHpPermille"/> of its health or less
/// leaves for the shelter, so the militia helps and does not die (SIM-011: «Все к оружию» killed about 23 villagers in 60 days).
/// All numbers are provisional.
/// </summary>
/// <param name="SharePermille">Most villagers called, in thousandths of all residents (rounded down).</param>
/// <param name="MinHpPermille">Villagers below this share of their health (thousandths) are not called.</param>
/// <param name="WithdrawHpPermille">A member at or below this share of its health (thousandths) leaves for the shelter.</param>
/// <param name="DurationTicks">The call ends by itself this many ticks after it was made (sooner with the alarm's end).</param>
/// <param name="FightTicks">How long a fight is expected to last once the raid is at the walls (only for the price shown before the call).</param>
/// <param name="AttackBonus">Attack a member adds while called (pitchforks, axes, scythes).</param>
/// <param name="DefenseBonus">Defense a member adds while called (shields of boards, the walls' cover).</param>
/// <param name="ProfessionOrder">
/// Professions called first, in this order (the laborers, then the gatherers); villagers of other professions (craftsmen,
/// specialists) come after them. Within a profession: the healthiest first, then by entity order.
/// </param>
public sealed record MilitiaDef(
    [property: Range(1, 1000)] [property: Description("Most villagers called, in thousandths of all residents (rounded down).")] int SharePermille,
    [property: Range(0, 1000)] [property: Description("Villagers below this share of their health (thousandths) are not called.")] int MinHpPermille,
    [property: Range(0, 1000)] [property: Description("A member at or below this share of its health (thousandths) leaves for the shelter.")] int WithdrawHpPermille,
    [property: Range(1, 1000000)] [property: Description("The call ends by itself this many ticks after it was made (sooner with the alarm's end).")] int DurationTicks,
    [property: Range(0, 1000000)] [property: Description("Expected length of a fight at the walls, for the price shown before the call.")] int FightTicks,
    [property: Range(0, 20)] [property: Description("Attack a member adds while called.")] int AttackBonus,
    [property: Range(0, 20)] [property: Description("Defense a member adds while called.")] int DefenseBonus,
    [property: Description("Professions called first, in this order; villagers of other professions come after them.")] IReadOnlyList<string> ProfessionOrder)
    : IContentSection
{
    /// <summary>Checks that a member is never called below the health at which it would leave at once.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (MinHpPermille <= WithdrawHpPermille)
        {
            yield return ("minHpPermille", "minHpPermille must be above withdrawHpPermille, or a member called would leave at once.");
        }
    }
}

/// <summary>
/// The formations of the player's fighters (wave 2b, 07_critic_siege С20: no new modes, the shape follows the order), section
/// <c>formations</c> of <c>data/balance/combat.json</c>: a move to a point takes <paramref name="Move"/> facing the way it goes,
/// fighters told to follow the hero take <paramref name="Follow"/> behind it. Kinds: <c>blob</c> (the compact ring of before),
/// <c>line</c> (ranks of at most <paramref name="LineWidth"/>), <c>column</c> (<paramref name="ColumnWidth"/> abreast),
/// <c>wedge</c> (a point ahead, each rank one wider on both sides). With <paramref name="RangedBehind"/> the shooters take the
/// back ranks.
/// </summary>
/// <param name="Move">Formation of a move to a point.</param>
/// <param name="Follow">Formation of the fighters following the hero.</param>
/// <param name="LineWidth">Most fighters in one rank of a line.</param>
/// <param name="ColumnWidth">Fighters abreast in a column.</param>
/// <param name="RangedBehind">True: the shooters take the back ranks, the melee fighters the front ones.</param>
public sealed record FormationsDef(
    [property: RegularExpression(FormationsDef.KindPattern)] [property: Description("Formation of a move to a point: blob, line, column or wedge.")] string Move,
    [property: RegularExpression(FormationsDef.KindPattern)] [property: Description("Formation of the fighters following the hero: blob, line, column or wedge.")] string Follow,
    [property: Range(1, 16)] [property: Description("Most fighters in one rank of a line.")] int LineWidth,
    [property: Range(1, 8)] [property: Description("Fighters abreast in a column.")] int ColumnWidth,
    [property: Description("True: the shooters take the back ranks.")] bool RangedBehind) : IContentSection
{
    /// <summary>The kinds a formation may name.</summary>
    public const string KindPattern = "^(blob|line|column|wedge)$";

    /// <summary>
    /// Every order keeps the compact blob of before (a definition built in code without the section). A field, not a property:
    /// the content check walks the properties of a section.
    /// </summary>
    internal static readonly FormationsDef Blob = new("blob", "blob", 1, 1, false);
}

/// <summary>A role a resident is recruited for (25.10.2026): «Мечник» (guard, a sword) or «Лучник» (archer, a bow).</summary>
/// <param name="Profession">The soldier's profession the resident takes.</param>
/// <param name="Weapon">The item an ordinary resident is given for it.</param>
public sealed record RecruitDef(
    [property: RegularExpression(ContentId.Pattern)] string Profession,
    [property: RegularExpression(ContentId.Pattern)] string Weapon) : IContentSection;

/// <summary>
/// Assault ladders, height, breach and repair (M4, ADR 0014, <c>docs/research/siege-walls.md</c>),
/// <c>data/balance/siege.json</c>. The cover of a wall and the strength of a gate are in the buildings' <c>defense</c>
/// sections. Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="LadderHp">Health of an assault ladder.</param>
/// <param name="LadderPlaceTicks">Ticks to set a ladder up against a wall.</param>
/// <param name="ClimbStepPermille">Cost of a step onto a ladder tile, in thousandths of a normal step.</param>
/// <param name="FightersPerLadder">A raid brings one ladder per this many fighters.</param>
/// <param name="MinLadders">Least ladders a raid with ladder carriers brings.</param>
/// <param name="MaxLadders">Most ladders a raid brings.</param>
/// <param name="LadderSpacingTiles">Least Chebyshev distance between two ladders.</param>
/// <param name="PushTicks">Ticks a defender next to an empty ladder needs to push it off.</param>
/// <param name="FallDamagePermille">
/// Damage to whoever stood on a ladder that fell, in thousandths of its maximum health; since iteration 2 (Б5) also the damage of
/// a drop from a wall (<paramref name="MaxDropTiles"/>), for both sides.
/// </param>
/// <param name="HeightDefenseBonus">Defense added to a target standing higher than its melee attacker.</param>
/// <param name="ClimbDefensePenalty">Defense taken from a fighter climbing a ladder.</param>
/// <param name="BreachBaseCost">Path cost of an enemy gate tile before its health is added.</param>
/// <param name="BreachHpDivisor">The gate's health divided by this is added to the path cost.</param>
/// <param name="BreachMaxCost">Highest path cost of a gate tile.</param>
/// <param name="GateRestoreTicks">A damaged or broken gate is whole again after this many ticks without damage.</param>
/// <param name="MaxDropTiles">
/// Iteration 2 (Б5, 03_combat_design §7.3): the most height steps a fighter of either side may jump down (off a wall inside or
/// out) at the cost of <paramref name="FallDamagePermille"/>; climbing up stays one step.
/// </param>
/// <param name="DropStepPermille">Iteration 2 (Б5): path cost of such a jump down, in thousandths of a normal step.</param>
/// <param name="WallDurability">
/// True: the walls and towers keep their health (<see cref="DefenseDef.Hp"/>) in the durability store like the gates, filled
/// lazily for those finished before (frame K-2, 06_siege_research §6.2 п. 3; v1 breaks them with the catapult). False
/// (today): only gates and halls have it.
/// </param>
/// <param name="Fire">Fire on the buildings (frame K-2, «огонь-lite» of v1); switched off today.</param>
/// <param name="Stones">Wave 5b-1: stones a defender on a wall drops on whoever climbs a ladder below it; omitted: none.</param>
/// <param name="LadderCost">
/// Wave 5b-1: what one assault ladder of the player costs (out of the storages when it is set up, <see cref="Siege.LadderOrders"/>);
/// omitted: the player's fighters set no ladders.
/// </param>
/// <param name="Oil">Wave 5b-1: the cauldron of boiling oil a gate can be fitted with; omitted: no cauldrons.</param>
/// <param name="Engines">Wave 5b-1: the siege engines the player builds (where, for what, how long); omitted or empty: none.</param>
/// <param name="Sortie">Wave 5b-1: how a faction camp sorties against an engine at its gate; omitted: no sorties.</param>
/// <param name="Mantlet">Wave 4a (Б14): the mantlet's cover arc and the slowdown of the squad that pushes it; omitted: no mantlets.</param>
/// <param name="BallistaFit">Wave 4a (Б15): the ballista fitted to a tower of the second level (cost, time, reach); omitted: no fits.</param>
public sealed record SiegeBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(1, 100000)] int LadderHp,
    [property: Range(1, 10000)] int LadderPlaceTicks,
    [property: Range(1000, 100000)] int ClimbStepPermille,
    [property: Range(1, 100)] int FightersPerLadder,
    [property: Range(0, 64)] int MinLadders,
    [property: Range(0, 64)] int MaxLadders,
    [property: Range(1, 64)] int LadderSpacingTiles,
    [property: Range(1, 10000)] int PushTicks,
    [property: Range(0, 1000)] int FallDamagePermille,
    [property: Range(0, 100)] int HeightDefenseBonus,
    [property: Range(0, 100)] int ClimbDefensePenalty,
    [property: Range(1, 1000)] int BreachBaseCost,
    [property: Range(1, 100000)] int BreachHpDivisor,
    [property: Range(1, 1000)] int BreachMaxCost,
    [property: Range(1, 1000000)] int GateRestoreTicks,
    [property: Range(1, 4)] [property: Description("Iteration 2 (Б5): most height steps a fighter of either side may jump down, taking fallDamagePermille; climbing up stays one step.")]
    int MaxDropTiles,
    [property: Range(1000, 100000)] [property: Description("Iteration 2 (Б5): path cost of a jump down, in thousandths of a normal step.")]
    int DropStepPermille,
    [property: Description("Walls and towers keep their health like the gates (frame K-2; false: only gates and halls, v1 breaks walls).")]
    bool WallDurability = false,
    [property: Description("Fire on the buildings (frame K-2, v1 «огонь-lite»); omitted or enabled false: nothing burns.")]
    FireDef? Fire = null,
    [property: Description("Wave 5b-1: stones dropped from a wall on a climber; omitted or enabled false: none.")]
    StonesDef? Stones = null,
    [property: Description("Wave 5b-1: the cost of one assault ladder of the player, taken from the storages when it is set up; omitted: the player sets no ladders.")]
    IReadOnlyList<ItemAmountDef>? LadderCost = null,
    [property: Description("Wave 5b-1: the cauldron of boiling oil over a gate; omitted: no cauldrons.")]
    OilDef? Oil = null,
    [property: Description("Wave 5b-1: the siege engines the player builds; omitted or empty: none.")]
    IReadOnlyList<EngineDef>? Engines = null,
    [property: Description("Wave 5b-1: a faction camp's sortie against an engine at its gate; omitted: no sorties.")]
    SortieDef? Sortie = null,
    [property: Description("Wave 4a (Б14): the mantlet's cover arc and the push slowdown; omitted: no mantlets.")]
    MantletDef? Mantlet = null,
    [property: Description("Wave 4a (Б15): the ballista a tower of the second level is fitted with; omitted: no fits.")]
    BallistaFitDef? BallistaFit = null,
    [property: Description("Step 4, wave 4.12 (A3-09): the siege platform by the field camp of a campaign (trebuchet, siege tower) built from the train's stock; omitted: none.")]
    PlatformDef? Platform = null) : IContentDef
{
    /// <summary>True when fire is switched on by the data (never today).</summary>
    public bool FireEnabled => Fire is { Enabled: true };

    /// <summary>True when the defenders drop stones on the climbers (wave 5b-1).</summary>
    public bool StonesEnabled => Stones is { Enabled: true };

    /// <summary>True when the player's fighters set assault ladders (wave 5b-1).</summary>
    public bool PlayerLadders => LadderCost is { Count: > 0 };

    /// <summary>The engines the player builds, never null.</summary>
    public IReadOnlyList<EngineDef> EngineList => Engines ?? [];

    /// <summary>Checks the ladder count range, the breach cost range and the ranges of the wave 5b-1 sections.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (MinLadders > MaxLadders)
        {
            yield return ("minLadders", "minLadders must not be above maxLadders.");
        }

        if (BreachBaseCost > BreachMaxCost)
        {
            yield return ("breachBaseCost", "breachBaseCost must not be above breachMaxCost.");
        }

        if (Stones is { } stones && stones.DamageMax < stones.DamageMin)
        {
            yield return ("stones.damageMax", "stones.damageMax must not be below stones.damageMin.");
        }

        if (Oil is { } oil && oil.DamageMax < oil.DamageMin)
        {
            yield return ("oil.damageMax", "oil.damageMax must not be below oil.damageMin.");
        }

        for (int i = 0; i < EngineList.Count; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(EngineList[i].Building, EngineList[j].Building, StringComparison.Ordinal)
                    && string.Equals(EngineList[i].Unit, EngineList[j].Unit, StringComparison.Ordinal))
                {
                    yield return ($"engines[{i}]", $"Engine '{EngineList[i].Unit}' at '{EngineList[i].Building}' is listed twice.");
                }
            }
        }

        if (Platform is { } platform)
        {
            if (platform.SiteTiles > platform.RadiusTiles)
            {
                yield return ("platform.siteTiles", "platform.siteTiles must not be above platform.radiusTiles.");
            }

            for (int i = 0; i < platform.Engines.Count; i++)
            {
                if (platform.Engines.Take(i).Any(e => string.Equals(e.Unit, platform.Engines[i].Unit, StringComparison.Ordinal)))
                {
                    yield return ($"platform.engines[{i}]", $"Platform engine '{platform.Engines[i].Unit}' is listed twice.");
                }
            }
        }
    }
}

/// <summary>
/// Step 4, wave 4.12 (A3-09): the siege platform. While the player's campaign stands in its field camp the player orders a big engine built on a ground
/// tile within <paramref name="RadiusTiles"/> of the camp (<see cref="Sim.BuildEngineCommand"/> with a tile, <see cref="Raids.SiegePlatformRules"/>); its
/// <see cref="PlatformEngineDef.Stock"/> units of the train's siege stock are paid at once, the items of <paramref name="Timber"/> first. The work goes on
/// only while <paramref name="BuildersMin"/> melee fighters of the campaign stand by the site; an enemy within <paramref name="RuinRadiusTiles"/> of it
/// ruins it (the stock is lost). A finished siege tower that reaches the foot of a wall lays a bridge of <paramref name="BridgeWidthTiles"/> ladders that
/// the defenders cannot push off. The engines of the campaign by the field camp below half their health are mended there: <paramref name="RepairHpPerHour"/> health an hour for
/// <paramref name="RepairStockPerHour"/> units of stock.
/// </summary>
/// <param name="RadiusTiles">Chebyshev distance from the field camp within which a site may stand.</param>
/// <param name="SiteTiles">Where the camp's card puts a site: this many tiles behind the field camp (away from the target and its archers).</param>
/// <param name="BuildersMin">Melee fighters of the campaign by the site (Chebyshev 1) the work needs to go on.</param>
/// <param name="RuinRadiusTiles">Chebyshev distance from a site within which an enemy fighter ruins it.</param>
/// <param name="BridgeWidthTiles">Ladders a siege tower lays side by side at the wall.</param>
/// <param name="Timber">The items of the train's stock a platform's work is paid with first (the rest of the stock after them).</param>
/// <param name="Engines">The engines the platform builds.</param>
/// <param name="RepairHpPerHour">Health an engine by the field camp gets back an hour; 0: no repair.</param>
/// <param name="RepairStockPerHour">Units of the train's stock an hour of repair takes.</param>
/// <param name="ReserveStock">Units of the train's stock the platform's guns never shoot away (left for the storm's ladders); 0: they shoot it all.</param>
public sealed record PlatformDef(
    [property: Range(1, 32)] int RadiusTiles,
    [property: Range(0, 32)] int SiteTiles,
    [property: Range(1, 32)] int BuildersMin,
    [property: Range(1, 8)] int RuinRadiusTiles,
    [property: Range(1, 8)] int BridgeWidthTiles,
    [property: Description("The items of the train's stock a work is paid with first (timber), the rest of the stock after them.")] IReadOnlyList<string> Timber,
    [property: Description("The engines the platform builds.")] IReadOnlyList<PlatformEngineDef> Engines,
    [property: Range(0, 100000)] [property: Description("Health an engine of the campaign by the field camp gets back an hour; 0: no repair.")] int RepairHpPerHour = 0,
    [property: Range(0, 1000)] [property: Description("Units of the train's siege stock an hour of repair takes.")] int RepairStockPerHour = 0,
    [property: Range(0, 10000)] [property: Description("Units of the train's siege stock the platform's guns never shoot away: left for the storm's ladders. 0: they shoot it all.")] int ReserveStock = 0) : IContentSection
{
    /// <summary>The entry of <paramref name="unitId"/>, or null.</summary>
    public PlatformEngineDef? EngineOf(string? unitId) => Engines.FirstOrDefault(e => string.Equals(e.Unit, unitId, StringComparison.Ordinal));
}

/// <summary>An engine the siege platform builds (step 4, wave 4.12, A3-09).</summary>
/// <param name="Unit">The engine's unit (one with <see cref="UnitDef.Engine"/>).</param>
/// <param name="Stock">Units of the train's siege stock one costs.</param>
/// <param name="BuildTicks">Ticks of work (with the builders by the site) one takes.</param>
/// <param name="MaxPerCampaign">Most of the unit one campaign builds (ruined sites do not count).</param>
/// <param name="ShotCost">What one shot of the finished engine takes out of the train's stock (the trebuchet: three stones); omitted: free.</param>
/// <param name="AimFirst">The kind of defense the finished engine strikes first when one is in its reach (the trebuchet: towers); omitted: the nearest.</param>
public sealed record PlatformEngineDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(1, 10000)] int Stock,
    [property: Range(1, 1000000)] int BuildTicks,
    [property: Range(1, 16)] int MaxPerCampaign,
    [property: Description("What one shot of the finished engine takes out of the train's stock; omitted: free.")] IReadOnlyList<ItemAmountDef>? ShotCost = null,
    [property: RegularExpression("^(wall|tower|gate)$")]
    [property: Description("The kind of defense the finished engine strikes first when one is in its reach; omitted: the nearest.")] string? AimFirst = null) : IContentSection;

/// <summary>
/// Stones from the wall (wave 5b-1, 06_siege_research §2.2 «Камни со стены»): a melee defender standing on a wall or a tower
/// whose target climbs an assault ladder right below drops a stone instead of a blow — a roll of
/// <paramref name="DamageMin"/>..<paramref name="DamageMax"/> by the common formula (the climber's Defense is already lowered),
/// its cooldown is <paramref name="CooldownTicks"/>, and the ladder loses <paramref name="LadderDamage"/> health. Free: no
/// stone leaves the storages (open question AS3).
/// </summary>
/// <param name="Enabled">True switches the stones on.</param>
/// <param name="DamageMin">Least damage of a stone.</param>
/// <param name="DamageMax">Most damage of a stone.</param>
/// <param name="CooldownTicks">Ticks before the defender drops the next stone or strikes again.</param>
/// <param name="LadderDamage">Health the ladder under the climber loses to every stone (it breaks at 0, even when someone is on it).</param>
public sealed record StonesDef(
    bool Enabled,
    [property: Range(1, 100000)] int DamageMin,
    [property: Range(1, 100000)] int DamageMax,
    [property: Range(1, 1000)] int CooldownTicks,
    [property: Range(0, 100000)] int LadderDamage) : IContentSection;

/// <summary>
/// The cauldron of boiling oil over a gate (wave 5b-1, 06_siege_research §2.2 «Кипящее масло»; 07_critic_siege С2: no ingots,
/// lumber and wood only). The player fits one to a finished gate for <paramref name="FitCost"/> (out of the storages at once); it
/// is ready after <paramref name="FitTicks"/>. A camp's layout may come with cauldrons (<see cref="SettlementTemplateDef.GateCauldrons"/>).
/// A ready cauldron pours once in <paramref name="CooldownTicks"/> while a fighter of the gate's side stands on a wall or tower top
/// within <paramref name="CrewRadiusTiles"/> of the gate and an enemy stands on the <paramref name="DepthTiles"/> rows in front of
/// it (outside, one tile wider than the gate on each side): every enemy there takes a roll of
/// <paramref name="DamageMin"/>..<paramref name="DamageMax"/> (no Defense: boiling oil), an engine
/// <paramref name="RamPermille"/> thousandths of it. A pour of the player burns <paramref name="PourCost"/> (no pour without it).
/// </summary>
/// <param name="FitCost">What fitting a cauldron costs the player.</param>
/// <param name="FitTicks">Ticks until a fitted cauldron is ready.</param>
/// <param name="PourCost">What one pour of the player's cauldron burns (the fire under it).</param>
/// <param name="DamageMin">Least damage of a pour.</param>
/// <param name="DamageMax">Most damage of a pour.</param>
/// <param name="DepthTiles">Rows of tiles in front of the gate the oil reaches.</param>
/// <param name="CooldownTicks">Ticks between two pours.</param>
/// <param name="RamPermille">Damage to an engine (<see cref="UnitDef.Engine"/>), in thousandths of the roll.</param>
/// <param name="CrewRadiusTiles">Chebyshev distance from the gate within which a defender on the wall works the cauldron.</param>
public sealed record OilDef(
    [property: Description("What fitting a cauldron to a gate costs the player (lumber and wood, no ingots).")] IReadOnlyList<ItemAmountDef> FitCost,
    [property: Range(0, 100000)] int FitTicks,
    [property: Description("What one pour of the player's cauldron burns; empty: free.")] IReadOnlyList<ItemAmountDef> PourCost,
    [property: Range(1, 100000)] int DamageMin,
    [property: Range(1, 100000)] int DamageMax,
    [property: Range(1, 8)] int DepthTiles,
    [property: Range(1, 100000)] int CooldownTicks,
    [property: Range(0, 100000)] int RamPermille,
    [property: Range(0, 8)] int CrewRadiusTiles) : IContentSection;

/// <summary>
/// A siege engine the player builds (wave 5b-1, 06_siege_research §2.2 «Таран»; 07_critic_siege С2: wood and lumber, no ingots):
/// a finished <paramref name="Building"/> of the player builds one <paramref name="Unit"/> for <paramref name="Cost"/> (out of the
/// storages at once) in <paramref name="BuildTicks"/>, one at a time; the player has at most <paramref name="MaxCount"/> of the unit
/// (standing and on order).
/// </summary>
/// <param name="Unit">The engine's unit (one with <see cref="UnitDef.Engine"/>).</param>
/// <param name="Building">The building that builds it (the barracks).</param>
/// <param name="Cost">What one costs.</param>
/// <param name="BuildTicks">Ticks one takes.</param>
/// <param name="MaxCount">Most of the unit the player has at once (a tick budget, 07_critic_siege С5).</param>
/// <param name="Era">Wave 4a (Б14): the era the settlement must have reached to order the engine (the catapult: <c>fortress</c>, the town hall III); omitted: none beyond the building's own.</param>
/// <param name="RequiresBlueprint">Wave 4a (Б14, 05_progression §9 п. 6): true when the engine can be ordered only once its blueprint is known (<see cref="EngineBlueprintDef"/>).</param>
/// <param name="ShotCost">Wave 4a (Б14): what one shot of the finished engine takes out of the storages (the catapult: one stone); omitted or empty: free.</param>
/// <param name="BlueprintDiscountPermille">
/// Step 4, wave 4.4 (A3-06): the share of <paramref name="Cost"/> a known blueprint takes off, in thousandths (the catapult: 500, half the price;
/// <see cref="Siege.Engines.EngineRules.CostOf"/>); 0: nothing.
/// </param>
public sealed record EngineDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: RegularExpression(ContentId.Pattern)] string Building,
    [property: Description("What one engine costs (wood and lumber, no ingots).")] IReadOnlyList<ItemAmountDef> Cost,
    [property: Range(1, 1000000)] int BuildTicks,
    [property: Range(1, 16)] int MaxCount,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Wave 4a (Б14): the era the settlement must have reached to order the engine; omitted: none beyond the building's own.")]
    string? Era = null,
    [property: Description("Wave 4a (Б14): true when the engine can be ordered only once its blueprint is known (loot.json engineBlueprints).")]
    bool RequiresBlueprint = false,
    [property: Description("Wave 4a (Б14): what one shot of the finished engine takes out of the storages (the catapult: one stone); omitted: free.")]
    IReadOnlyList<ItemAmountDef>? ShotCost = null,
    [property: Range(0, 1000)]
    [property: Description("Step 4 (A3-06): the share of the cost the known blueprint takes off, in thousandths (500: half the price; each amount rounded up); 0: the blueprint gives nothing off (provisional).")]
    int BlueprintDiscountPermille = 0) : IContentSection;

/// <summary>
/// The mantlet (wave 4a, Б14, 03_combat_design §6.2 and §16 п. 7): a shield on wheels covers the tiles in an arc behind it; the squad
/// that pushes it walks slower. The share of the arrows its shield stops is the unit's <see cref="UnitDef.ArrowCoverPermille"/>.
/// </summary>
/// <param name="CoverArcTiles">Width, in tiles, of the arc behind the shield that the cover reaches.</param>
/// <param name="PushSpeedPermille">Speed of the squad that pushes it, in thousandths of its own (700: 30 % slower).</param>
public sealed record MantletDef(
    [property: Range(1, 8)] int CoverArcTiles,
    [property: Range(1, 1000)] int PushSpeedPermille) : IContentSection;

/// <summary>
/// The ballista fitted to a tower (wave 4a, Б15, 03_combat_design §6.4 and §16 п. 5; crit. К3): a finished <paramref name="Tower"/> of at
/// least level <paramref name="TowerLevel"/> is fitted for <paramref name="FitCost"/> (out of the storages at once), ready after
/// <paramref name="FitTicks"/>; the tower's reach grows by <paramref name="RangeBonus"/> and the bolt flies as a <paramref name="Unit"/>'s
/// does, worked by <paramref name="CrewMin"/> archers of the tower's post. How many towers may carry one: <paramref name="EraLimits"/>.
/// </summary>
/// <param name="Tower">The building the ballista is fitted to.</param>
/// <param name="TowerLevel">The lowest level (1-based) of the tower that takes the fit.</param>
/// <param name="Unit">The unit whose bolt (damage, cooldown, range, attack and counter tag) the fitted ballista shoots.</param>
/// <param name="FitCost">What a fit costs.</param>
/// <param name="FitTicks">Ticks until a fitted ballista is ready.</param>
/// <param name="RangeBonus">Tiles added to the tower's reach.</param>
/// <param name="CrewMin">Archers of the post that work it.</param>
/// <param name="EraLimits">Most fits the player's settlement may have in each era, in era order (camp, village, town, fortress).</param>
public sealed record BallistaFitDef(
    [property: RegularExpression(ContentId.Pattern)] string Tower,
    [property: Range(1, 8)] int TowerLevel,
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    IReadOnlyList<ItemAmountDef> FitCost,
    [property: Range(1, 1000000)] int FitTicks,
    [property: Range(0, 16)] int RangeBonus,
    [property: Range(1, 16)] int CrewMin,
    [property: Description("Most fits in each era, in era order (camp, village, town, fortress).")] IReadOnlyList<int> EraLimits) : IContentSection;

/// <summary>
/// A faction camp's sortie against a siege engine (wave 5b-1, 06_siege_research §2.2 «Вылазка»): while an engine of an enemy
/// stands within <paramref name="RadiusTiles"/> of a gate of a camp on the map without its escort (<paramref name="EscortTiles"/>), up
/// to <paramref name="SharePermille"/> of the camp's melee fighters (at most <paramref name="MaxFighters"/>, nearest first) go out
/// after it; when it is gone or escorted they walk back to their posts. The player's own sortie is an order (right click on the engine).
/// </summary>
/// <param name="RadiusTiles">Chebyshev distance from a gate tile within which an engine draws the sortie.</param>
/// <param name="SharePermille">Share of the camp's melee fighters that go out, in thousandths (at least one).</param>
/// <param name="MaxFighters">Most fighters of one sortie.</param>
/// <param name="EscortTiles">
/// The camp sorties only against an engine with fewer enemy fighters within this many tiles of it than the sortie would have (an
/// escorted ram is met at the gate, not outside); a sortie out comes back once the escort is there.
/// </param>
/// <param name="LadderDefenders">
/// The camp's melee fighters at their posts that go up onto the wall tile an enemy ladder leans on (nearest first) and hold it — the
/// same answer the player's alarm gives a ladder (<see cref="Raids.AlarmRules"/>); 0: none.
/// </param>
public sealed record SortieDef(
    [property: Range(1, 32)] int RadiusTiles,
    [property: Range(1, 1000)] int SharePermille,
    [property: Range(1, 64)] int MaxFighters,
    [property: Range(0, 16)] [property: Description("The camp sorties only against an engine with fewer enemies than the sortie within this many tiles (an escorted ram is met at the gate).")]
    int EscortTiles,
    [property: Range(0, 16)] [property: Description("The camp's melee fighters that go up onto the wall tile an enemy ladder leans on and hold it (0: none).")]
    int LadderDefenders = 0) : IContentSection;

/// <summary>
/// Fire on the buildings (frame K-2, 06_siege_research §6.2 п. 6, «огонь-lite» of v1; 07_critic_siege С13: no fire system in
/// the MVP): a burning building loses <paramref name="DamagePermille"/> of its health every <paramref name="IntervalTicks"/>
/// for <paramref name="BurnTicks"/>, without spreading and without a roll. Switched off while <paramref name="Enabled"/> is
/// false; the store <see cref="Combat.CombatState.Burning"/> stays empty.
/// </summary>
/// <param name="Enabled">True switches fire on (a decision of the owner, В9).</param>
/// <param name="BurnTicks">Ticks a fire burns.</param>
/// <param name="IntervalTicks">Ticks between two losses of health.</param>
/// <param name="DamagePermille">Health lost each time, in thousandths of the most.</param>
public sealed record FireDef(
    bool Enabled,
    [property: Range(1, 1000000)] int BurnTicks,
    [property: Range(1, 10000)] int IntervalTicks,
    [property: Range(0, 1000)] int DamagePermille) : IContentSection;

/// <summary>File envelope for <c>data/combat/units.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record UnitFile(
    IReadOnlyList<UnitDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/combat/weapons.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record WeaponFile(
    IReadOnlyList<WeaponDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/combat.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CombatBalanceFile(
    IReadOnlyList<CombatBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/siege.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record SiegeBalanceFile(
    IReadOnlyList<SiegeBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>
/// The specialists' work in war (wave 4, ECO-039, Frostpunk's engineer and Anno's specialist in a building): a forge raises the
/// weapon tier above <see cref="BaseTier"/> only while a <see cref="Smith"/> works at it; a <see cref="Healer"/> walks to the
/// most wounded of the player's people and treats everyone within <see cref="HealRangeTiles"/> of it.
/// </summary>
/// <param name="Smith">Profession id of the smith (a specialist): it may work at the forge (<see cref="CombatBalanceDef.ForgeBuilding"/>).</param>
/// <param name="BaseTier">The weapon tier a forge gives without a smith at it (at most its level).</param>
/// <param name="Healer">Profession id of the healer (a specialist).</param>
/// <param name="HealRangeTiles">Chebyshev distance from a healer within which the wounded are treated.</param>
/// <param name="TreatPermillePerHour">Health a treated fighter regains every hour, in thousandths of its maximum, on top of its own healing.</param>
/// <param name="WoundedPermille">A fighter whose health is below this share (thousandths) of its maximum counts as wounded and draws a healer.</param>
public sealed record SpecialistWorkDef(
    [property: RegularExpression(ContentId.Pattern)] string Smith,
    [property: Range(0, 3)] int BaseTier,
    [property: RegularExpression(ContentId.Pattern)] string Healer,
    [property: Range(0, 16)] int HealRangeTiles,
    [property: Range(0, 1000)] int TreatPermillePerHour,
    [property: Range(1, 1000)] int WoundedPermille) : IContentSection;
