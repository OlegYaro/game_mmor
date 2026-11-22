using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Sim;

namespace Core.Raids;

/// <summary>How the strength of a campaign against its target is told in words (06_siege_research §3.5). Append only.</summary>
public enum StrengthBand : byte
{
    /// <summary>«Безнадёжно».</summary>
    Hopeless = 0,

    /// <summary>«Опасно».</summary>
    Risky = 1,

    /// <summary>«Равные силы».</summary>
    Even = 2,

    /// <summary>«Перевес».</summary>
    Advantage = 3,
}

/// <summary>
/// What the campaign window tells before the march and while it is out (wave 5b-2, 06_siege_research §3.5: an estimate, not an exact
/// number — no ratio is printed; С19: what stays at home). Read only, computed on demand; never rolls and never changes the state.
/// </summary>
/// <param name="Band">The strength in words.</param>
/// <param name="GarrisonLow">The garrison told as a range: its low end.</param>
/// <param name="GarrisonHigh">Its high end (the same as the low end when <paramref name="Seen"/>).</param>
/// <param name="Seen">True when the camp stands on the map in sight now: the garrison is counted, not guessed.</param>
/// <param name="Walled">True when the camp's layout has a gate (a wall to get over).</param>
/// <param name="Towers">Towers of the camp's layout.</param>
/// <param name="Cauldron">True when the camp's gate has a cauldron of boiling oil.</param>
/// <param name="Fighters">Fighters that go (or went: the living ones while out).</param>
/// <param name="Ram">True when an engine goes with them.</param>
/// <param name="FoodDays">Days of food they carry (or would carry).</param>
/// <param name="StayHome">The player's soldiers that stay at home.</param>
/// <param name="RaidPossible">True when a raid on the settlement may come while the campaign is out (С19).</param>
/// <param name="ArmyAway">True when the camp's own war party is out (a raid of it on its way or on the map): «лагерь ушёл в набег».</param>
/// <param name="Razed">True while the camp's huts are razed (its garrison regrows slower).</param>
/// <param name="IntelAgeTicks">
/// Iteration 2 (Б10): ticks since the garrison was seen (0 while in sight); -1 when nothing is known of it — the range is then the garrison
/// usual for a camp of its level, not its true one.
/// </param>
/// <param name="Hints">Iteration 2 (Б9): «что поможет», as <see cref="CampaignEstimate"/>'s hint keys (<see cref="ScoutHint"/> and the others), most useful first.</param>
/// <param name="FoodNeed">Iteration 2 (Б9): food units the campaign takes for its supply days («72 еды на 3 дня»).</param>
/// <param name="GateLevel">Iteration 2 (Б9): the level of the camp's gate (0 without one).</param>
public sealed record CampaignEstimate(StrengthBand Band, int GarrisonLow, int GarrisonHigh, bool Seen, bool Walled, int Towers, bool Cauldron, int Fighters,
    bool Ram, int FoodDays, int StayHome, bool RaidPossible, bool ArmyAway, bool Razed, long IntelAgeTicks = -1, IReadOnlyList<string>? Hints = null,
    long FoodNeed = 0, int GateLevel = 0)
{
    /// <summary>Hint: what is known of the camp is old or nothing is — scout it first.</summary>
    public const string ScoutHint = "scout";

    /// <summary>Hint: the camp has a gate and no engine goes — a ram (or a catapult) is needed.</summary>
    public const string RamHint = "ram";

    /// <summary>Hint: the camp has many shooters on its walls — shields against the arrows (mantlets, wave 4a).</summary>
    public const string ShootersHint = "shooters";

    /// <summary>Hint: the campaign is too weak — more fighters.</summary>
    public const string MoreFightersHint = "more_fighters";

    private const int Permille = 1000;

    /// <summary>
    /// The estimate of a campaign on <paramref name="settlement"/> with <paramref name="fighters"/> (the hero goes too); null when the
    /// settlement is unknown or has no camp layout. Iteration 2 (Б10): without cheats — the garrison in sight now is counted; else what the
    /// player's intel saw, aged (<see cref="Intel.GarrisonNow"/>); else the garrison usual for a camp of its level, as a range.
    /// </summary>
    public static CampaignEstimate? Of(Simulation sim, int settlement, IReadOnlyList<EntityId> fighters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp)
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return null;
        }

        ContentCatalog content = sim.Content;
        CampaignEstimateDef rules = content.Campaign.Estimate;

        // The camp's side: the garrison in sight now; else the intel's, aged; else the usual one of its level.
        bool seen = camp.State == SettlementState.Active && world.Fog.GetState(camp.X, camp.Y) == FogState.Visible;
        List<EntityId> garrison = seen ? SettlementMaterializer.GarrisonOf(sim, world, camp) : [];
        long campPower;
        int low;
        int high;
        int shooters;
        long age;
        if (seen)
        {
            campPower = garrison.Sum(f => (long)CampPowerOf(sim, world, f));
            low = high = garrison.Count;
            shooters = garrison.Count(f => content.Get<UnitDef>(world.Combatants.Get(f).Unit).IsRanged);
            age = 0;
        }
        else
        {
            bool known = world.Factions.Intel.TryGet(FactionIds.Player, settlement, out IntelRecord record) && record.GarrisonKnown;
            int usual = Intel.FightersOfPoints(content, camp, StrategicSettlements.LevelOf(content, camp).Garrison);
            (low, high) = known ? Intel.GarrisonNow(sim, record)
                : ((int)((long)usual * (Permille - rules.SpreadPermille) / Permille), (int)((((long)usual * (Permille + rules.SpreadPermille)) + Permille - 1) / Permille));
            shooters = known ? record.Shooters : 0;
            age = known ? sim.Tick - record.SeenTick : -1;
            campPower = (long)((low + high) / 2) * MeanUnitPower(content, camp);
        }

        (byte gate, _, byte towerCount) = LayoutOf(content, template);
        bool walled = gate > 0;
        int towers = towerCount;
        bool ram = fighters.Any(f => Siege.SiegeWorks.IsEngine(sim, f));
        long walls = walled ? (ram ? rules.RamWallPermille : rules.WallPermille) : Permille;
        long factor = walls + ((long)towers * rules.TowerPermille) + (template.GateCauldrons ? rules.CauldronPermille : 0);
        long defended = campPower * factor / Permille;

        long ours = world.HeroEntity != EntityId.None && world.Combatants.Has(world.HeroEntity) ? OurPowerOf(sim, world, world.HeroEntity) : rules.PowerOf(content.Combat.HeroUnit);
        int residents = 0;
        foreach (EntityId fighter in fighters)
        {
            if (world.Combatants.Has(fighter))
            {
                ours += OurPowerOf(sim, world, fighter);
            }

            residents += world.Residents.Has(fighter) ? 1 : 0;
        }

        long ratio = defended <= 0 ? long.MaxValue : ours * Permille / defended;
        StrengthBand band = ratio >= rules.AdvantagePermille ? StrengthBand.Advantage
            : ratio >= rules.EvenPermille ? StrengthBand.Even
            : ratio >= rules.RiskyPermille ? StrengthBand.Risky
            : StrengthBand.Hopeless;

        int foodDays = CampaignRules.TryGet(world, out PartyRecord party) && party.Target == settlement && party.Phase != CampaignPhase.Muster
            ? DaysLeft(sim, party, residents)
            : CampaignRules.FoodDays(sim, residents);
        bool armyAway = world.Factions.Parties.Any(p => p.Source == settlement && p.Kind != PartyKind.Player && p.State != PartyState.Scheduled);
        bool razed = camp.RazedUntilTick != FactionTable.Never && sim.Tick < camp.RazedUntilTick;
        var hints = new List<string>();
        long stale = (long)rules.StaleIntelDays * sim.Calendar.TicksPerDay;
        if (age < 0 || (rules.StaleIntelDays > 0 && age > stale))
        {
            hints.Add(ScoutHint);
        }

        if (walled && !ram)
        {
            hints.Add(RamHint);
        }

        if (rules.HintShooters > 0 && shooters >= rules.HintShooters)
        {
            hints.Add(ShootersHint);
        }

        if (band <= StrengthBand.Risky)
        {
            hints.Add(MoreFightersHint);
        }

        return new CampaignEstimate(band, low, high, seen, walled, towers, template.GateCauldrons, fighters.Count, ram, foodDays,
            CampaignRules.StayHome(sim, [.. fighters]), RaidPossibleWhileAway(sim), armyAway, razed, age, hints, CampaignRules.FoodNeed(sim, residents), gate);
    }

    /// <summary>
    /// The power of a fighter with these numbers by the one formula (iteration 2, Б19, 03_combat_design §11.1, integers only):
    /// <c>ReferencePower × isqrt(DPS × EHP) / isqrt(DPS × EHP of the reference unit)</c>, where DPS is the mean damage times
    /// <c>mult(Attack, ref)</c> per cooldown and EHP the health over <c>mult(ref, Defense)</c>. 0 without a formula in the data, without
    /// health or damage.
    /// </summary>
    public static int Power(ContentCatalog content, int attack, int defense, int damageMin, int damageMax, int cooldownTicks, int hp)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Campaign.Estimate.Formula is not { } formula || !content.TryGetId(formula.ReferenceUnit, out DefId referenceId)
            || content.Get(referenceId) is not UnitDef reference)
        {
            return 0;
        }

        long product = Product(content, formula, attack, defense, damageMin, damageMax, cooldownTicks, hp);
        long unit = Product(content, formula, reference.Attack, reference.Defense, reference.DamageMin, reference.DamageMax, reference.CooldownTicks, reference.Hp);
        long root = CampaignRules.ISqrt(unit);
        return product <= 0 || root <= 0 ? 0 : (int)Math.Min(int.MaxValue, (long)formula.ReferencePower * CampaignRules.ISqrt(product) / root);
    }

    /// <summary>
    /// The power of <paramref name="unit"/> fighting with its weapon at <paramref name="tier"/> (no hero, skill or banner), shooters times
    /// <see cref="PowerFormulaDef.RangedPermille"/>; an engine that strikes only buildings has none, and neither has a unit without health.
    /// </summary>
    public static int UnitPower(ContentCatalog content, UnitDef unit, int tier)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.StructuresOnly || content.Campaign.Estimate.Formula is not { } formula)
        {
            return 0;
        }

        (int attack, int min, int max) = (unit.Attack, unit.DamageMin, unit.DamageMax);
        if (unit.Weapon is { } weaponId && content.TryGet(weaponId, out WeaponDef weapon))
        {
            WeaponTierDef at = weapon.Tiers[Math.Clamp(tier, 0, weapon.Tiers.Count - 1)];
            (attack, min, max) = (attack + at.AttackBonus, at.DamageMin, at.DamageMax);
        }

        int power = Power(content, attack, unit.Defense, min, max, unit.CooldownTicks, unit.Hp);
        return unit.IsRanged ? (int)((long)power * formula.RangedPermille / Permille) : power;
    }

    /// <summary>
    /// The power of <paramref name="fighter"/> as it fights now (its weapon tier, skill, the hero's characteristics, its maximum health):
    /// a shooter times <see cref="PowerFormulaDef.RangedPermille"/>; with <paramref name="onWalls"/>, one standing on a wall or tower times
    /// <see cref="PowerFormulaDef.WallRangedPermille"/> (a shooter) or <see cref="PowerFormulaDef.WallMeleePermille"/>. 0 for an engine, a
    /// fighter without a formula in the data, or anything that is no fighter.
    /// </summary>
    public static int FighterPower(Simulation sim, EntityId fighter, bool onWalls)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(fighter, out Combatant c) || sim.Content.Campaign.Estimate.Formula is not { } formula
            || sim.Content.Get<UnitDef>(c.Unit).StructuresOnly)
        {
            return 0;
        }

        int forge = c.Faction == FactionIds.Player ? WeaponTiers.ForgeLevel(sim, Buildings.Building.PlayerSettlement) : 0;
        FighterStats stats = WeaponTiers.StatsOf(sim, fighter, c, forge);
        int power = Power(sim.Content, stats.Attack, stats.Defense, stats.DamageMin, stats.DamageMax, stats.CooldownTicks, Combatants.MaxHp(sim, fighter));
        bool up = onWalls && sim.Positions.TryGet(fighter, out Position p) && world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX) > 0;
        int role = up ? (stats.IsRanged ? formula.WallRangedPermille : formula.WallMeleePermille) : stats.IsRanged ? formula.RangedPermille : Permille;
        return (int)((long)power * role / Permille);
    }

    /// <summary>
    /// The strength of a squad of fighters of <paramref name="powers"/> at <paramref name="morale"/> (0..1000): <c>Σ power × (500 + morale / 2)
    /// / 1000</c> (03_combat_design §11.1).
    /// </summary>
    public static long SquadPower(IEnumerable<int> powers, int morale)
    {
        ArgumentNullException.ThrowIfNull(powers);
        long sum = 0;
        foreach (int power in powers)
        {
            sum += Math.Max(0, power);
        }

        return sum * (500 + (Math.Clamp(morale, 0, Permille) / 2)) / Permille;
    }

    /// <summary>The level of the gate, of the walls and the towers of <paramref name="template"/>'s layout (0 without one).</summary>
    public static (byte Gate, byte Wall, byte Towers) LayoutOf(ContentCatalog content, SettlementTemplateDef template)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(template);
        int gate = 0;
        int wall = 0;
        int towers = 0;
        foreach (TemplateBuildingDef entry in template.Buildings)
        {
            if (!content.TryGetId(entry.Building, out DefId id) || content.Get(id) is not BuildingDef def || entry.Level < 1 || entry.Level > def.Levels.Count)
            {
                continue;
            }

            string? kind = def.Levels[entry.Level - 1].Defense?.Kind;
            gate = kind == "gate" ? Math.Max(gate, entry.Level) : gate;
            wall = kind == "wall" ? Math.Max(wall, entry.Level) : wall;
            towers += kind == "tower" ? 1 : 0;
        }

        return ((byte)Math.Min(byte.MaxValue, gate), (byte)Math.Min(byte.MaxValue, wall), (byte)Math.Min(byte.MaxValue, towers));
    }

    // DPS × EHP of a fighter, scaled: (min + max) × mult(A, ref) × 10 / cooldown × HP × 1000 / mult(ref, D), in one division.
    private static long Product(ContentCatalog content, PowerFormulaDef formula, int attack, int defense, int min, int max, int cooldown, int hp)
    {
        if (hp <= 0 || cooldown <= 0 || max <= 0)
        {
            return 0;
        }

        CombatBalanceDef balance = content.Combat;
        long dealt = (long)DamageFormula.MultiplierPermille(balance, attack, formula.ReferenceAttack);
        long taken = DamageFormula.MultiplierPermille(balance, formula.ReferenceAttack, defense);
        return (min + max) * dealt * 10 * hp * Permille / ((long)cooldown * taken);
    }

    // A camp fighter's power for the estimate: the formula's when the data have one (no wall roles: the walls' factor counts them), else its raid points.
    private static int CampPowerOf(Simulation sim, GameWorld world, EntityId fighter) =>
        sim.Content.Campaign.Estimate.Formula is not null ? FighterPower(sim, fighter, onWalls: false) : sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).Power;

    // One of the player's fighters for the estimate: the formula's when the data have one, else the estimate's list.
    private static int OurPowerOf(Simulation sim, GameWorld world, EntityId fighter) =>
        sim.Content.Campaign.Estimate.Formula is not null ? FighterPower(sim, fighter, onWalls: false)
            : sim.Content.Campaign.Estimate.PowerOf(sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).Id);

    // The mean power of the units a camp of this level fields (by the formula, else their raid points).
    private static int MeanUnitPower(ContentCatalog content, SettlementRecord camp)
    {
        bool formula = content.Campaign.Estimate.Formula is not null;
        RaceDef race = FactionIds.RaceOf(content, camp.Faction);
        long sum = 0;
        int units = 0;
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (entry.MinLevel <= camp.Level + 1 && content.TryGetId(entry.Unit, out DefId unit) && content.Get(unit) is UnitDef { Power: > 0, StructuresOnly: false, Engine: null } def)
            {
                sum += formula ? UnitPower(content, def, 0) : def.Power;
                units++;
            }
        }

        return units == 0 ? 0 : (int)(sum / units);
    }

    /// <summary>
    /// True when a raid may reach the settlement while a campaign is out (С19: «Пока вас нет, набег возможен»): one is coming or on the
    /// map, or the anger would send one within the campaign's supply days at this hour's pace.
    /// </summary>
    public static bool RaidPossibleWhileAway(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        RaidForecast forecast = RaidForecast.Of(sim);
        long horizon = (long)sim.Content.Campaign.SupplyDays * sim.Calendar.TicksPerDay;
        return forecast.Outlook is RaidOutlook.Coming or RaidOutlook.OnMap
            || (forecast.Outlook == RaidOutlook.Brewing && forecast.ArrivalTick >= 0 && forecast.ArrivalTick - sim.Tick <= horizon);
    }

    // Days the campaign's food lasts for its living residents.
    private static int DaysLeft(Simulation sim, PartyRecord party, int residents)
    {
        long perDay = (long)residents * sim.Content.Campaign.FoodPerFighterPerDay;
        return perDay <= 0 ? sim.Content.Campaign.SupplyDays : (int)(CampaignRules.FoodLeft(sim.Content, party) / perDay);
    }
}
