using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>What happened to the chief, for the game's messages, letters, sounds and chronicle. Append only.</summary>
public enum ChiefEventKind : byte
{
    /// <summary><see cref="ChiefEvent.Amount"/> fame for the deed <see cref="ChiefEvent.Reason"/>.</summary>
    FameGained = 0,

    /// <summary>The chief rose to level <see cref="ChiefEvent.Amount"/> (a talent waits to be chosen).</summary>
    LevelUp = 1,

    /// <summary>The talent <see cref="ChiefEvent.Name"/> was chosen.</summary>
    TalentChosen = 2,

    /// <summary>The gear <see cref="ChiefEvent.Name"/> came (from <see cref="ChiefEvent.Reason"/>); <see cref="ChiefEvent.Amount"/> 1 when the hero put it on.</summary>
    GearFound = 3,

    /// <summary>The chief owns the gear <see cref="ChiefEvent.Name"/> already: <see cref="ChiefEvent.Amount"/> gold instead.</summary>
    GearDuplicate = 4,

    /// <summary>The blueprint of the siege engine <see cref="ChiefEvent.Name"/> was found (from <see cref="ChiefEvent.Reason"/>).</summary>
    BlueprintFound = 5,

    // 6 was the forge's order (the forging of gear, cut in step 2, wave 2.2, CUT-09); the number stays free.

    /// <summary>The hero put on or took off gear by hand (<see cref="ChiefEvent.Name"/>, <see cref="ChiefEvent.Reason"/> the slot).</summary>
    GearChanged = 7,

    // 8 was a freed captive of a place of power waiting for a house (cut in step 2, wave 2.4a, CUT-25); the number stays free.

    /// <summary>A chief's command was refused: <see cref="ChiefEvent.Name"/> the command kind, <see cref="ChiefEvent.Reason"/> why.</summary>
    Refused = 9,

    /// <summary>Wave 5b: the decree <see cref="ChiefEvent.Name"/> is in force for <see cref="ChiefEvent.Amount"/> hours.</summary>
    EdictIssued = 10,

    /// <summary>Wave 5b: the decree <see cref="ChiefEvent.Name"/> ended (it rests now).</summary>
    EdictEnded = 11,

    // 12 was the party's goal chosen (one arc for every party since step 2, wave 2.5, CUT-27); the number stays free.

    /// <summary>Wave 5b: the party's mode is now <see cref="ChiefEvent.Name"/>.</summary>
    ModeChosen = 13,

    /// <summary>
    /// Wave 5b (step 2 wave 2.5: the arc): the milestone <see cref="ChiefEvent.Name"/> of the act <see cref="ChiefEvent.Reason"/> is
    /// reached; it is milestone <see cref="ChiefEvent.Amount"/> (from 1) of the arc.
    /// </summary>
    MilestoneReached = 14,

    /// <summary>
    /// Wave 5b (step 2 wave 2.5): the arc is played through — the party is won and goes on as free play (<see cref="ChiefEvent.Name"/> the
    /// last act, <see cref="ChiefEvent.Amount"/> the day).
    /// </summary>
    Victory = 15,

    /// <summary>
    /// Wave 5b: the party is lost (<see cref="ChiefEvent.Reason"/>: <see cref="PartyRules.RuinReason"/>, <see cref="PartyRules.FallenReason"/>,
    /// <see cref="PartyRules.HeroReason"/> or the console's; <see cref="ChiefEvent.Amount"/> the day).
    /// </summary>
    Defeat = 16,

    /// <summary>
    /// Wave 5b: the settlement's center fell with nobody left and the soft mode set it back: <see cref="ChiefEvent.Amount"/> buildings
    /// fell, <see cref="ChiefEvent.Name"/> the gold lost (as text), <see cref="ChiefEvent.Reason"/> the items lost (as text).
    /// </summary>
    Setback = 17,

    /// <summary>Wave 5b: the settlement has no resident left; the party ends if none comes in <see cref="ChiefEvent.Amount"/> days.</summary>
    Deserted = 18,

    // 19 and 20 were the town hall's charter chosen and in force (cut in step 2, wave 2.2, CUT-26); the numbers stay free.

    // 21 and 22 were the tavern's rumour bought and veteran hired (cut in step 2, wave 2.2, CUT-07); the numbers stay free.

    /// <summary>
    /// Wave 4b (Г7): the chief of faction <see cref="ChiefEvent.Name"/> (its race id) declared the Great Horde from its stronghold
    /// <see cref="ChiefEvent.Reason"/> (the settlement number as text); it marches in <see cref="ChiefEvent.Amount"/> days (the letter).
    /// </summary>
    HordeDeclared = 23,

    /// <summary>Wave 4b (Г7): the Horde of <see cref="ChiefEvent.Name"/> marches with <see cref="ChiefEvent.Amount"/> fighters.</summary>
    HordeMarched = 24,

    /// <summary>
    /// Wave 4b (Г7): the Horde of <see cref="ChiefEvent.Name"/> is beaten off; its stronghold <see cref="ChiefEvent.Reason"/> is weakened for
    /// <see cref="ChiefEvent.Amount"/> days.
    /// </summary>
    HordeBeaten = 25,

    /// <summary>Wave 4b (Г7): the Horde of <see cref="ChiefEvent.Name"/> was not beaten off: the soft defeat (a <see cref="Setback"/> follows).</summary>
    HordeNotBeaten = 26,

    /// <summary>
    /// Step 4, wave 4.18 (A3-30): a trophy came into the hall — <see cref="ChiefEvent.Name"/> its kind (<see cref="WarTrophyRules.CampBanner"/>,
    /// <see cref="WarTrophyRules.ChiefBanner"/>, <see cref="WarTrophyRules.Engine"/>, <see cref="WarTrophyRules.Tech"/>), <see cref="ChiefEvent.Reason"/>
    /// the camp's faction, the stronghold's number, the engine's unit or the technology, <see cref="ChiefEvent.Amount"/> how many of the kind now.
    /// </summary>
    TrophyTaken = 27,
}

/// <summary>
/// An event of the chief (wave 5a; <see cref="GameWorld.ChiefEvents"/>). Presentation only: not saved, not hashed, the latest 32 kept.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Name">A talent, gear or profession id, or empty.</param>
/// <param name="Reason">The deed, the source or the slot, or empty.</param>
/// <param name="Amount">A number of the kind (see <see cref="ChiefEventKind"/>).</param>
public sealed record ChiefEvent(long Sequence, long Tick, ChiefEventKind Kind, string Name, string Reason, int Amount);

/// <summary>Deeds that bring fame (wave 5a, <see cref="FameDef"/>); the names are the events' reasons and the translation keys.</summary>
public static class ChiefDeeds
{
    /// <summary>A newcomer joined.</summary>
    public const string Resident = "resident";

    /// <summary>A raid was repelled.</summary>
    public const string Raid = "raid";

    /// <summary>A place of power was taken.</summary>
    public const string Place = "place";

    /// <summary>A chest or ruins was opened.</summary>
    public const string Point = "point";

    /// <summary>An enemy settlement was plundered.</summary>
    public const string CampPlundered = "camp_plundered";

    /// <summary>An enemy settlement was destroyed.</summary>
    public const string CampDestroyed = "camp_destroyed";

    /// <summary>A big deal with a caravan or a town.</summary>
    public const string Deal = "deal";

    /// <summary>Step 3a, wave 3а.3 (A1-10): a request of the townsfolk came true (its fame is the request's own, <c>city_requests.json</c>).</summary>
    public const string Request = "request";

    /// <summary>Step 3b, wave 3б.9 (A2-17): a raid's forward stand was plundered or burnt (its fame is <see cref="Content.StandDef.StandGlory"/>).</summary>
    public const string StandTaken = "stand_taken";

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): a stage of the player's campaign met (its fame is the stage's own, <see cref="Content.CampaignStagesDef"/>;
    /// <see cref="Raids.CampaignPlanRules"/>).
    /// </summary>
    public const string CampaignStage = "campaign_stage";
}

/// <summary>What the chief adds to the hero: the levels, the talents and the worn gear together.</summary>
/// <param name="Attack">Attack.</param>
/// <param name="Defense">Defense.</param>
/// <param name="Health">Maximum health.</param>
/// <param name="Sight">Tiles of sight.</param>
/// <param name="SpeedPermille">Walking speed in thousandths.</param>
public readonly record struct HeroBonus(int Attack, int Defense, int Health, int Sight, int SpeedPermille);

/// <summary>
/// The hero as chief (wave 5a, ADR 0026; 03_plan §2.H, раздел 7 К19, К32): one scale, fame (= experience), grows with the deeds of
/// the settlement and its chief (<see cref="FameDef"/>) and never falls; its thresholds (<see cref="ChiefBalanceDef.LevelFame"/>) give
/// the hero's level; each level past the first adds <see cref="ChiefBalanceDef.PerLevel"/> and lets the player choose one talent of
/// two (<see cref="Offer"/>: the next untaken talent of two branches in turn). The title is the era. Talents act through
/// parameters Core already has (<see cref="TalentEffects"/>); <see cref="Effect"/> answers them for the systems.
/// </summary>
public static class ChiefRules
{
    /// <summary>Log category of the chief.</summary>
    public const string LogCategory = "chief";

    private const int Permille = 1000;

    // How a kind of effect combines over the chosen talents, and its value without any.
    private enum Combine : byte
    {
        Sum,
        Max,
        Min,
    }

    private static readonly (string Kind, Combine Combine, int Default)[] _kinds =
    [
        (TalentEffects.HeroAttack, Combine.Sum, 0),
        (TalentEffects.HeroDefense, Combine.Sum, 0),
        (TalentEffects.HeroHealth, Combine.Sum, 0),
        (TalentEffects.HeroSight, Combine.Sum, 0),
        (TalentEffects.HeroSpeed, Combine.Sum, 0),
        (TalentEffects.BannerAttack, Combine.Sum, 0),
        (TalentEffects.BannerDefense, Combine.Sum, 0),
        (TalentEffects.BannerRadius, Combine.Max, 0),
        (TalentEffects.StandInAlarm, Combine.Max, 0),
        (TalentEffects.RegimentStars, Combine.Sum, 0),
        (TalentEffects.MilitiaShare, Combine.Sum, 0),
        (TalentEffects.MilitiaAttack, Combine.Sum, 0),
        (TalentEffects.MilitiaDefense, Combine.Sum, 0),
        (TalentEffects.TaxPerResident, Combine.Sum, 0),
        (TalentEffects.BuildPermille, Combine.Sum, 0),
        (TalentEffects.FirewoodPermille, Combine.Min, Permille),
        (TalentEffects.ArrivalPeople, Combine.Sum, 0),
        (TalentEffects.TravelPermille, Combine.Min, Permille),
        (TalentEffects.BuyPermille, Combine.Min, Permille),
        (TalentEffects.SellPermille, Combine.Max, Permille),
        (TalentEffects.FindPermille, Combine.Max, Permille),
        (TalentEffects.PlaceCachePermille, Combine.Max, Permille),
    ];

    /// <summary>The chief's fame; 0 without a world.</summary>
    public static int Fame(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Chief.Fame ?? 0;
    }

    /// <summary>The chief's level (1 without fame or without a world).</summary>
    public static int Level(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        // Step 4, wave 4.18 (A3-30): every banner of a stronghold's chief adds its levels, up to the top.
        int bonus = WarTrophyRules.LevelBonus(sim);
        int level = sim.Content.Chief.LevelOf(Fame(sim));
        return bonus == 0 ? level : Math.Min(sim.Content.Chief.LevelFame.Count, level + bonus);
    }

    /// <summary>Talents the chief may still choose: one per level past the first, less those chosen, at most the untaken ones.</summary>
    public static int PendingChoices(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int owed = Level(sim) - 1 - world.Chief.Talents.Count;
        return Math.Clamp(owed, 0, sim.Content.Talents.Count - world.Chief.Talents.Count);
    }

    /// <summary>
    /// The talents offered now (empty without a pending choice): the untaken talent of the lowest rank of the first two branches,
    /// in the rotation that starts at the choice's number (<see cref="ChiefBalanceDef.Branches"/>), that still have one; one
    /// talent when a single branch has any left. Deterministic: the same chosen talents give the same offer.
    /// </summary>
    public static IReadOnlyList<TalentDef> Offer(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (PendingChoices(sim) == 0)
        {
            return [];
        }

        ChiefState chief = sim.World!.Chief;
        IReadOnlyList<string> branches = sim.Content.Chief.Branches;
        int choice = chief.Talents.Count;
        var offer = new List<TalentDef>(2);
        for (int k = 0; k < branches.Count && offer.Count < 2; k++)
        {
            string branch = branches[(choice + k) % branches.Count];
            TalentDef? next = NextOf(sim, chief, branch);
            if (next is not null)
            {
                offer.Add(next);
            }
        }

        return offer;
    }

    /// <summary>The untaken talent of the lowest rank of <paramref name="branch"/>, or null when the chief has them all.</summary>
    public static TalentDef? NextOf(Simulation sim, ChiefState chief, string branch)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(chief);
        foreach (TalentDef talent in sim.Content.Talents)
        {
            if (string.Equals(talent.Branch, branch, StringComparison.Ordinal) && !Has(sim, chief, talent.Id))
            {
                return talent;
            }
        }

        return null;
    }

    /// <summary>True when the chief has chosen the talent <paramref name="talentId"/>.</summary>
    public static bool Has(Simulation sim, ChiefState chief, string talentId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(chief);
        return sim.Content.TryGetId(talentId, out DefId id) && chief.Talents.Contains(id);
    }

    /// <summary>
    /// The value of the effect <paramref name="kind"/> (<see cref="TalentEffects"/>) of the chosen talents, the decrees that are on and
    /// the era's feast in force (wave 5b): summed, or the largest or smallest one by the kind (see <see cref="TalentEffects"/>); its neutral value (0, or 1000
    /// for a share) without one.
    /// </summary>
    public static int Effect(Simulation sim, string kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = IndexOf(kind);
        if (sim.World is not { } world)
        {
            return _kinds[index].Default;
        }

        return Effects(sim, world.Chief)[index];
    }

    /// <summary>True when the effect <paramref name="kind"/> is above its neutral value (e.g. <see cref="TalentEffects.StandInAlarm"/>).</summary>
    public static bool HasEffect(Simulation sim, string kind) => Effect(sim, kind) != _kinds[IndexOf(kind)].Default;

    /// <summary>
    /// <paramref name="value"/> scaled by the share effect <paramref name="kind"/> (a thousandths effect such as
    /// <see cref="TalentEffects.BuyPermille"/>), rounded <paramref name="up"/> or down.
    /// </summary>
    public static long Scale(Simulation sim, string kind, long value, bool up)
    {
        int permille = Effect(sim, kind);
        if (permille == Permille)
        {
            return value;
        }

        long scaled = value * permille;
        return up ? (scaled + Permille - 1) / Permille : scaled / Permille;
    }

    /// <summary>What the chief adds to the hero: <see cref="ChiefBalanceDef.PerLevel"/> per level past the first, the talents and the worn gear.</summary>
    public static HeroBonus Bonus(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return default;
        }

        int[] effects = Effects(sim, world.Chief);
        LevelGainDef gain = sim.Content.Chief.PerLevel;
        int levels = Level(sim) - 1;
        int attack = (gain.Attack * levels) + effects[IndexOf(TalentEffects.HeroAttack)];
        int defense = (gain.Defense * levels) + effects[IndexOf(TalentEffects.HeroDefense)];
        int health = (gain.Health * levels) + effects[IndexOf(TalentEffects.HeroHealth)];
        int sight = effects[IndexOf(TalentEffects.HeroSight)];
        int speed = effects[IndexOf(TalentEffects.HeroSpeed)];
        // The worn gear, without allocating (the fight and the squad strip ask every frame).
        if (world.HeroEntity != EntityId.None && world.Inventories.TryGet(world.HeroEntity, out Inventory inventory))
        {
            IReadOnlyList<ItemSlot> equipment = inventory.Equipment;
            for (int i = 0; i < equipment.Count; i++)
            {
                if (!equipment[i].IsEmpty && sim.Content.Get(equipment[i].Item) is GearDef gear)
                {
                    attack += gear.Attack;
                    defense += gear.Defense;
                    health += gear.Health;
                    sight += gear.Sight;
                    speed += gear.SpeedPermille;
                }
            }
        }

        return new HeroBonus(attack, defense, health, sight, speed);
    }

    /// <summary>The hero's maximum health: its own (<see cref="Hero.Health"/>) and the chief's (<see cref="Bonus"/>).</summary>
    public static int HeroMaxHealth(Simulation sim, in Hero hero)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return hero.Health + Bonus(sim).Health;
    }

    /// <summary>
    /// The banner's bonus to a fighter of the player at (<paramref name="x"/>, <paramref name="y"/>): the banner's Attack and Defense
    /// while the hero stands within <see cref="TalentEffects.BannerRadius"/> tiles and can fight (not down, not sheltered, not away).
    /// </summary>
    public static (int Attack, int Defense) BannerOf(Simulation sim, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int radius = Effect(sim, TalentEffects.BannerRadius);
        if (radius <= 0 || sim.World is not { } world || world.HeroEntity == EntityId.None
            || !sim.Positions.TryGet(world.HeroEntity, out Entities.Position hero)
            || world.Heroes.Get(world.HeroEntity).Activity is HeroActivity.Downed or HeroActivity.Sheltered or HeroActivity.Travelling
            || Math.Max(Math.Abs(hero.TileX - x), Math.Abs(hero.TileY - y)) > radius)
        {
            return (0, 0);
        }

        return (Effect(sim, TalentEffects.BannerAttack), Effect(sim, TalentEffects.BannerDefense));
    }

    /// <summary>
    /// Adds the fame of a deed (<see cref="ChiefDeeds"/>) to the chief: an event, and a level-up event (with a log line) for each
    /// threshold crossed. Nothing without a world or for 0.
    /// </summary>
    internal static void AddFame(Simulation sim, int amount, string deed)
    {
        if (sim.World is not { } world || amount <= 0)
        {
            return;
        }

        int before = Level(sim);
        world.Chief.Fame = (int)Math.Min(int.MaxValue, (long)world.Chief.Fame + amount);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.FameGained, string.Empty, deed, amount);
        int after = Level(sim);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Fame +{amount} for {deed}: {fame} (level {level})", LogField.Of("amount", amount),
            LogField.Of("deed", deed), LogField.Of("fame", world.Chief.Fame), LogField.Of("level", after));
        for (int level = before + 1; level <= after; level++)
        {
            world.AddChiefEvent(sim.Tick, ChiefEventKind.LevelUp, string.Empty, deed, level);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The chief rises to level {level}", LogField.Of("level", level));
        }
    }

    /// <summary>The fame of a deed from the data (<see cref="FameDef"/>) for <paramref name="deed"/>.</summary>
    internal static void OnDeed(Simulation sim, string deed) => AddFame(sim, FameOf(sim.Content, deed), deed);

    /// <summary>
    /// The fame of deed <paramref name="deed"/> in the data (<see cref="FameDef"/>; step 3b, wave 3б.9: a stand taken,
    /// <see cref="StandDef.StandGlory"/>, 0 without the stands' data). Throws for a deed with no fame of its own.
    /// </summary>
    internal static int FameOf(ContentCatalog content, string deed)
    {
        FameDef fame = content.Chief.Fame;
        return deed switch
        {
            ChiefDeeds.Resident => fame.ResidentArrived,
            ChiefDeeds.Raid => fame.RaidRepelled,
            ChiefDeeds.Place => fame.PlaceTaken,
            ChiefDeeds.Point => fame.PointOpened,
            ChiefDeeds.CampPlundered => fame.CampPlundered,
            ChiefDeeds.CampDestroyed => fame.CampDestroyed,
            ChiefDeeds.StandTaken => content.Raids.Stands?.StandGlory ?? 0,
            _ => throw new ArgumentOutOfRangeException(nameof(deed), deed, "Unknown deed."),
        };
    }

    /// <summary>
    /// A deal of <paramref name="gold"/> with a caravan or a town: from <see cref="FameDef.BigDealGold"/> it brings
    /// <see cref="FameDef.BigDeal"/> fame, at most <see cref="FameDef.BigDealsPerDay"/> times a game day (К11).
    /// </summary>
    internal static void OnDeal(Simulation sim, int gold)
    {
        FameDef fame = sim.Content.Chief.Fame;
        if (sim.World is not { } world || gold < fame.BigDealGold || fame.BigDeal <= 0)
        {
            return;
        }

        ChiefState chief = world.Chief;
        long day = sim.Now.Day;
        if (chief.BigDealDay != day)
        {
            chief.BigDealDay = day;
            chief.BigDeals = 0;
        }

        if (chief.BigDeals >= fame.BigDealsPerDay)
        {
            return;
        }

        chief.BigDeals++;
        AddFame(sim, fame.BigDeal, ChiefDeeds.Deal);
    }

    /// <summary>
    /// Executes <see cref="ChooseTalentCommand"/>: the talent must be one of <see cref="Offer"/>; it is added to the chosen ones
    /// (an event and a log line). False with a reason otherwise.
    /// </summary>
    internal static bool Choose(Simulation sim, string talentId, out string? refusal)
    {
        refusal = null;
        if (sim.World is not { } world)
        {
            refusal = "there is no world";
            return false;
        }

        IReadOnlyList<TalentDef> offer = Offer(sim);
        TalentDef? talent = offer.FirstOrDefault(t => string.Equals(t.Id, talentId, StringComparison.Ordinal));
        if (talent is null)
        {
            refusal = offer.Count == 0 ? "no talent to choose: the next one comes with the next level" : $"'{talentId}' is not offered";
            return false;
        }

        sim.Content.TryGetId(talent.Id, out DefId id);
        world.Chief.TalentList.Add(id);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.TalentChosen, talent.Id, talent.Branch, world.Chief.Talents.Count);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The chief takes the talent {talent} ({branch})", LogField.Of("talent", talent.Id),
            LogField.Of("branch", talent.Branch));
        return true;
    }

    /// <summary>Logs a refused chief's command and reports it (an event for the game).</summary>
    internal static void Refuse(Simulation sim, string kind, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Info, "commands", "{kind} ignored: {why}", LogField.Of("kind", kind), LogField.Of("why", why));
        sim.World?.AddChiefEvent(sim.Tick, ChiefEventKind.Refused, kind, why, 0);
    }

    /// <summary>The title of the chief: the era the settlement reached (the title is the era, К32).</summary>
    public static EraDef Title(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.ReachedEra.IsValid ? sim.Content.Get<EraDef>(world.ReachedEra) : sim.Content.Eras[0];
    }

    /// <summary>The fame the next level needs, or -1 at the top.</summary>
    public static int FameForNext(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        // Step 4, wave 4.18: the next level comes with the fame of the next level of fame (the chiefs' banners add on top), none at the top.
        return Level(sim) >= sim.Content.Chief.LevelFame.Count ? -1 : sim.Content.Chief.FameForNext(sim.Content.Chief.LevelOf(Fame(sim)));
    }

    /// <summary>
    /// Loads the saved chief (format v24; the defaults without one), validating it: the talents are distinct talents, no more than
    /// the levels gave; the armory, the blueprints (ascending, distinct) and the forge's orders (ready after the save's tick) name gear;
    /// the wounds name places, ascending; the counts are not negative;
    /// the decrees, the goal, the mode and the outcome of wave 5b are consistent.
    /// </summary>
    /// <exception cref="ArgumentException">The saved chief is inconsistent.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        ChiefSnapshot? saved = state.Chief;
        GameWorld world = sim.World!;
        if (saved is null)
        {
            return;
        }

        ContentCatalog content = sim.Content;
        bool Is<T>(DefId id) where T : class, IContentDef => id.Value >= 1 && id.Value <= content.Count && content.Get(id) is T;
        if (saved.Fame < 0 || saved.BigDeals < 0 || saved.TrophiesGiven < 0 || saved.TrophiesGiven > content.Chief.Trophies.Count || saved.Milestone < 0
            || saved.Mode is null || saved.Outcome is null)
        {
            throw new ArgumentException("The chief's fame, counts or names are invalid.", nameof(state));
        }

        if (!saved.Talents.All(Is<TalentDef>) || saved.Talents.Distinct().Count() != saved.Talents.Count
            || saved.Talents.Count > content.Chief.LevelOf(saved.Fame) + WarTrophyRules.LevelBonus(content, saved.Trophies?.ChiefBanners ?? 0) - 1)
        {
            throw new ArgumentException("The chief's talents are unknown, repeated or more than the levels give.", nameof(state));
        }

        if (!saved.Armory.All(Is<GearDef>))
        {
            throw new ArgumentException("The chief's armory is invalid.", nameof(state));
        }

        int points = world.Pois.Count;
        if (!saved.Wounds.All(w => w.Point >= 0 && w.Point < points && w.LostPoints > 0)
            || saved.Wounds.Zip(saved.Wounds.Skip(1)).Any(p => p.First.Point >= p.Second.Point))
        {
            throw new ArgumentException("The places' wounds are invalid.", nameof(state));
        }

        // Wave 5b (step 2 wave 2.4b): the decrees that are on are known and in data order (so none twice); the feast in force ends
        // after the save's tick and no later than its hours from it; the mode and the outcome are known, the milestones within the
        // arc of the party's difficulty (step 2 wave 2.5), the outcome's tick set with it; the ruin clock is past.
        ChiefBalanceDef rules = content.Chief;
        int Order(string id) => rules.Edicts.ToList().FindIndex(e => string.Equals(e.Id, id, StringComparison.Ordinal));
        if (saved.Edicts is null || !saved.Edicts.All(e => Order(e) >= 0)
            || saved.Edicts.Zip(saved.Edicts.Skip(1)).Any(p => Order(p.First) >= Order(p.Second))
            || (saved.FeastUntilTick != -1
                && (saved.FeastUntilTick <= sim.Tick || saved.FeastUntilTick > sim.Tick + (rules.EraFeast.Hours * EdictRules.TicksPerHour(sim)))))
        {
            throw new ArgumentException("The chief's decrees are unknown, repeated or out of order, or the feast's end is invalid.", nameof(state));
        }

        if (rules.ModeOf(saved.Mode) is null || saved.Milestone > PartyRules.Arc(sim).Count
            || saved.Outcome is not (PartyRules.None or PartyRules.Victory or PartyRules.Defeat)
            || (saved.Outcome == PartyRules.None) != (saved.OutcomeTick == -1) || saved.OutcomeTick > sim.Tick
            || saved.RuinSinceTick < -1 || saved.RuinSinceTick > sim.Tick || saved.Setbacks < 0)
        {
            throw new ArgumentException("The party's mode, milestones, outcome or ruin clock are invalid.", nameof(state));
        }

        // Step 4, wave 4.18 (A3-30): the camps' banners are distinct, the arsenal holds engines, the technologies are the masters' and distinct.
        if (saved.Trophies is { } trophies
            && (trophies.CampBanners.Distinct().Count() != trophies.CampBanners.Count || trophies.CampBanners.Any(c => c <= 0) || trophies.ChiefBanners < 0
                || !trophies.FreeEngines.All(e => Is<UnitDef>(e) && content.Get<UnitDef>(e).Engine is not null)
                || trophies.Techs.Distinct(StringComparer.Ordinal).Count() != trophies.Techs.Count
                || !trophies.Techs.All(t => content.WarTrophies?.Tech(t) is not null)))
        {
            throw new ArgumentException("The chief's trophies are invalid.", nameof(state));
        }

        world.Chief.Load(saved);
    }

    /// <summary>
    /// The value of the effect <paramref name="kind"/> of the decrees that are on and the era's feast in force alone (wave 5b; the neutral
    /// value without one): what the screens show apart from the talents (e.g. the newcomers the decrees call,
    /// <see cref="Residents.ArrivalOdds.EdictPeople"/>).
    /// </summary>
    public static int EdictEffect(Simulation sim, string kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = IndexOf(kind);
        if (sim.World is not { } world)
        {
            return _kinds[index].Default;
        }

        int[] values = Defaults(out bool[] seen);
        ApplyEdicts(sim, world.Chief, values, seen);
        return values[index];
    }

    /// <summary>
    /// Step 4 wave 4.1 (AX29 (а), P-325): the newcomers (<see cref="TalentEffects.ArrivalPeople"/>, a sum) the decrees that are on
    /// do not call this morning, because their <see cref="EdictDef.ArrivalEveryDays"/> skips today. A pure function of the decrees and
    /// the day; 0 without a game.
    /// </summary>
    public static int RestingEdictArrivals(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int resting = 0;
        foreach (string id in world.Chief.Edicts)
        {
            if (sim.Content.Chief.EdictOf(id) is { ArrivalEveryDays: > 1 } edict && sim.Now.Day % edict.ArrivalEveryDays != 0)
            {
                foreach (TalentEffectDef effect in edict.Effects)
                {
                    resting += effect.Kind == TalentEffects.ArrivalPeople ? effect.Value : 0;
                }
            }
        }

        return resting;
    }

    // The effects of the chosen talents, of the decrees that are on and of the era's feast in force (wave 5b), cached on the state until
    // the talents or the decrees change or the feast ends: a pure function of the saved state and the tick, so a loaded game sees the
    // same effects.
    private static int[] Effects(Simulation sim, ChiefState chief)
    {
        if (chief.EffectCache is { } cached && chief.EffectCacheCount == chief.Talents.Count && chief.EffectCacheEdicts == chief.EdictVersion
            && sim.Tick < chief.EffectCacheUntil)
        {
            return cached;
        }

        int[] values = Defaults(out bool[] seen);
        foreach (DefId id in chief.Talents)
        {
            Apply(values, seen, sim.Content.Get<TalentDef>(id).Effects);
        }

        ApplyEdicts(sim, chief, values, seen);
        chief.EffectCache = values;
        chief.EffectCacheCount = chief.Talents.Count;
        chief.EffectCacheEdicts = chief.EdictVersion;
        chief.EffectCacheUntil = chief.FeastUntilTick > sim.Tick ? chief.FeastUntilTick : long.MaxValue;
        return values;
    }

    // Step 2 wave 2.4b: the decrees that are on, then the era's feast while it is in force.
    private static void ApplyEdicts(Simulation sim, ChiefState chief, int[] values, bool[] seen)
    {
        foreach (string id in chief.Edicts)
        {
            if (sim.Content.Chief.EdictOf(id) is { } edict)
            {
                Apply(values, seen, edict.Effects);
            }
        }

        if (chief.FeastUntilTick > sim.Tick)
        {
            Apply(values, seen, sim.Content.Chief.EraFeast.Effects);
        }
    }

    private static int[] Defaults(out bool[] seen)
    {
        int[] values = new int[_kinds.Length];
        seen = new bool[_kinds.Length];
        for (int i = 0; i < _kinds.Length; i++)
        {
            values[i] = _kinds[i].Default;
        }

        return values;
    }

    private static void Apply(int[] values, bool[] seen, IReadOnlyList<TalentEffectDef> effects)
    {
        foreach (TalentEffectDef effect in effects)
        {
            int i = IndexOf(effect.Kind);
            values[i] = _kinds[i].Combine switch
            {
                Combine.Sum => values[i] + effect.Value,
                Combine.Max => seen[i] ? Math.Max(values[i], effect.Value) : effect.Value,
                _ => seen[i] ? Math.Min(values[i], effect.Value) : effect.Value,
            };
            seen[i] = true;
        }
    }

    private static int IndexOf(string kind)
    {
        for (int i = 0; i < _kinds.Length; i++)
        {
            if (string.Equals(_kinds[i].Kind, kind, StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown talent effect.");
    }
}
