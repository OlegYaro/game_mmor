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
    [property: RegularExpression("^(ram|catapult|tower|wagon|mantlet|ballista)$")]
    [property: Description("Siege engine kind: ram, catapult, tower, wagon, mantlet or ballista; omitted for a fighter (frame K-2; mantlet and ballista added in wave 4a, step 0).")]
    string? Engine = null,
    [property: Range(0, 16)] [property: Description("Fighters an engine needs beside it to work (frame K-2; 0: none).")] int CrewMin = 0,
    [property: Range(0, 64)] [property: Description("Least reach of a shooter, in tiles (frame K-2; 0: none).")] int MinRange = 0,
    [property: Range(0, 8)] [property: Description("Tiles around the struck tile a shot hits (frame K-2; 0: one target).")] int SplashTiles = 0,
    [property: Range(0, 100000)] [property: Description("Ticks to set up or pack an engine (frame K-2; 0: none).")] int PackTicks = 0,
    [property: Range(0, 1000)] [property: Description("Share of the arrows a roof stops, in thousandths (frame K-2; 0: none).")] int ArrowCoverPermille = 0,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Wave 3 (К10): item a player's shooter of this unit uses up as arrows, out of the main storages; without any it cannot shoot. Omitted: none.")]
    string? AmmoItem = null,
    [property: Range(0, 10000)] [property: Description("Wave 3 (К10): shots per ammo item on average (a shot uses one with a chance of 1 in this, from a hash of the shooter and the tick). 0: none.")]
    int ShotsPerAmmo = 0) : IContentDef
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
/// <param name="TrainCycleTicks">Ticks of one training cycle of a soldier at its garrison building (job <c>train</c>, 24.10.2026).</param>
/// <param name="TrainCyclesPerLevel">Training cycles of a melee soldier (barracks) for one level of its profession's skill.</param>
/// <param name="PostCyclesPerLevel">Cycles a shooter stands at its post (tower) for one level of its profession's skill (slower than drill).</param>
/// <param name="TrainSkillCap">Training raises the skill up to this level, no higher.</param>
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
    [property: Range(1, 100000)] [property: Description("Ticks of one training cycle of a soldier at its garrison building (job train).")] int TrainCycleTicks,
    [property: Range(1, 1000)] [property: Description("Training cycles of a melee soldier for one level of its skill.")] int TrainCyclesPerLevel,
    [property: Range(1, 1000)] [property: Description("Cycles a shooter stands at its post for one level of its skill.")] int PostCyclesPerLevel,
    [property: Range(0, 20)] [property: Description("Training raises the skill up to this level, no higher.")] int TrainSkillCap,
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
    [property: Description("Wave 4b (Г5, 05_progression §3.2): the stable's simplified cavalry: places, price and keep of a rider; omitted: no riders.")]
    RidersDef? Riders = null) : IContentDef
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
    }
}

/// <summary>
/// The stable's riders (wave 4b, Г5, 05_progression §3.2, 06_plan Г5; owner's question 8 = (а): simplified cavalry, no fodder and no
/// draught teams), section <c>riders</c> of <c>data/balance/combat.json</c>: a finished <paramref name="Building"/> holds
/// <paramref name="Places"/> riders; a swordsman (<paramref name="From"/>) becomes a <paramref name="Unit"/> for <paramref name="GoldCost"/>
/// and the rider costs <paramref name="UpkeepGoldPerDay"/> gold a day. All numbers are provisional.
/// </summary>
/// <param name="Building">The building that holds the riders (the stable).</param>
/// <param name="Unit">The rider's unit.</param>
/// <param name="From">The unit of the swordsman who becomes the rider.</param>
/// <param name="Places">Riders the building holds.</param>
/// <param name="GoldCost">Gold paid once for turning a swordsman into a rider.</param>
/// <param name="UpkeepGoldPerDay">Gold a rider costs the treasury every day.</param>
public sealed record RidersDef(
    [property: RegularExpression(ContentId.Pattern)] string Building,
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: RegularExpression(ContentId.Pattern)] string From,
    [property: Range(1, 64)] int Places,
    [property: Range(0, 100000)] int GoldCost,
    [property: Range(0, 100000)] int UpkeepGoldPerDay) : IContentSection;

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
    [property: Range(0, 16)] [property: Description("Most orders queued behind a squad's order (Shift).")] int QueueMax) : IContentSection
{
    /// <summary>True when the unit <paramref name="id"/> charges.</summary>
    public bool Charges(string id) => ChargeUnits.Contains(id, StringComparer.Ordinal);

    /// <summary>True when the unit <paramref name="id"/> pursues fleeing fighters.</summary>
    public bool Pursues(string id) => PursueUnits.Contains(id, StringComparer.Ordinal);
}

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
/// <param name="DrillCycles">A barracks soldier drills this many training cycles of every <c>drillCycles + patrolCycles</c>...</param>
/// <param name="PatrolCycles">...and patrols the rest of them (the soldiers of a garrison take turns, by their place in the crew).</param>
/// <param name="PatrolStopTicks">Ticks a patrolling soldier stands at each waypoint.</param>
/// <param name="PatrolStopsPerCycle">Waypoint stops that count as one training cycle towards the skill (patrol trains more slowly than drill).</param>
/// <param name="PatrolInsetTiles">The patrol's points on the territory border lie this many tiles inside it.</param>
/// <param name="PatrolBorderPoints">
/// Points on the territory border the patrol visits (evenly around it), besides the gates, towers and outposts; with walls
/// the patrol walks this many points along the wall tops instead (25.10.2026).
/// </param>
public sealed record SoldierRulesDef(
    [property: Description("The roles a resident is recruited for: the soldier's profession and the weapon an ordinary resident is given for it (taken out of a storage, never given back).")]
    IReadOnlyList<RecruitDef> Recruits,
    [property: Range(1, 1000)] [property: Description("A barracks soldier drills this many cycles of every drillCycles + patrolCycles...")] int DrillCycles,
    [property: Range(0, 1000)] [property: Description("...and patrols the rest (0: no patrol).")] int PatrolCycles,
    [property: Range(1, 100000)] [property: Description("Ticks a patrolling soldier stands at each waypoint.")] int PatrolStopTicks,
    [property: Range(1, 100)] [property: Description("Waypoint stops that count as one training cycle towards the skill.")] int PatrolStopsPerCycle,
    [property: Range(0, 64)] [property: Description("The patrol's border points lie this many tiles inside the territory.")] int PatrolInsetTiles,
    [property: Range(0, 32)] [property: Description("Points on the territory border (or along the wall tops) the patrol visits, besides the gates, towers and outposts.")] int PatrolBorderPoints)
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
    BallistaFitDef? BallistaFit = null) : IContentDef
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
    }
}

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
    IReadOnlyList<ItemAmountDef>? ShotCost = null) : IContentSection;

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
/// <param name="FitTicks">Ticks until a fitted ballista is ready (the Крепкие стены charter halves it).</param>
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
