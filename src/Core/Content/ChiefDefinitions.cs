using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The hero as chief (wave 5a, frame K-3, ADR 0026; <c>docs/audit/03_plan.md</c> §2.H, раздел 7 К19, К32), <c>data/balance/chief.json</c>:
/// one scale of progress, fame (= the hero's experience), whose thresholds give the hero's levels; a level brings its gains and the
/// choice of one talent of two; the title is the era (no third scale). Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Fame">Fame for each deed.</param>
/// <param name="LevelFame">Fame needed for each level, from level 1 (always 0) upwards; strictly rising.</param>
/// <param name="PerLevel">What each level past the first adds to the hero.</param>
/// <param name="Branches">The talent branches in the order the offers rotate through them (each level offers the next talent of two branches).</param>
/// <param name="GearScore">Weights that rank two pieces of gear for one slot (the better one is worn when found).</param>
/// <param name="CaptiveWaitDays">Days a freed captive waits at its place for a free house before it goes to the people (AP6).</param>
/// <param name="PlaceRecoverDays">Days a place of power's guard needs to make up the fighters the player killed (AP5).</param>
/// <param name="ForgeSmith">True: the forge works a blueprint only with a smith in its crew (wave 4, ECO-039).</param>
/// <param name="Trophies">Gear a repelled raid leaves for the chief, one piece per repelled raid in this order (the trophies of the raid).</param>
/// <param name="DuplicateGearGold">Gold into the treasury for a piece of gear the chief owns already (no clutter in the armory).</param>
/// <param name="EdictsInForce">Wave 5b (К28): decrees that may be in force at once.</param>
/// <param name="Edicts">Wave 5b (К28): the chief's decrees, each with its price, duration, rest and effects.</param>
/// <param name="DefaultGoal">Wave 5b (Q1): the goal of a party that chose none.</param>
/// <param name="Goals">Wave 5b (Q1, plan §2.K): the goals of the party with their milestones.</param>
/// <param name="Modes">Wave 5b (Q2): the party's modes (what a fallen settlement costs).</param>
/// <param name="Defeat">Wave 5b (Q2): when a settlement falls, what the setback takes and when the ruin ends the party.</param>
/// <param name="Horde">Wave 4b (Г7): the final «Великая орда»; null: none.</param>
public sealed record ChiefBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    FameDef Fame,
    [property: Description("Fame for levels 1, 2, …: the first is 0, each next is higher (provisional).")]
    IReadOnlyList<int> LevelFame,
    LevelGainDef PerLevel,
    [property: Description("Talent branches in offer order: a level offers the next talent of two branches in turn.")]
    IReadOnlyList<string> Branches,
    GearScoreDef GearScore,
    [property: Range(0, 365)] [property: Description("Days a freed captive waits at its place for a free house (AP6).")] int CaptiveWaitDays,
    [property: Range(0, 365)] [property: Description("Days a place of power's guard needs to make up the fighters it lost (AP5).")] int PlaceRecoverDays,
    [property: Description("True: the forge works a blueprint only with a smith in its crew.")] bool ForgeSmith,
    [property: Description("Gear a repelled raid leaves for the chief, one piece per repelled raid in this order.")] IReadOnlyList<string> Trophies,
    [property: Range(0, 100000)] [property: Description("Gold for a piece of gear the chief owns already.")] int DuplicateGearGold,
    [property: Range(1, 8)] [property: Description("Decrees that may be in force at once (wave 5b, К28).")] int EdictsInForce,
    [property: Description("The chief's decrees (wave 5b, К28): price from the treasury, hours in force, hours of rest, effects.")] IReadOnlyList<EdictDef> Edicts,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The goal of a party that chose none (wave 5b, Q1).")] string DefaultGoal,
    [property: Description("Goals of the party with their milestones in order; the last one wins it (wave 5b, Q1).")] IReadOnlyList<PartyGoalDef> Goals,
    [property: Description("Modes of the party (wave 5b, Q2); 'soft' is the default.")] IReadOnlyList<PartyModeDef> Modes,
    DefeatDef Defeat,
    [property: Description("Wave 4b (Г7, AR3, 05_progression §4.4): the final «Великая орда»: when the chief of a hostile faction declares it, how big it is, what follows; omitted: no Horde.")]
    HordeDef? Horde = null) : IContentDef
{
    /// <summary>The highest level (one per <see cref="LevelFame"/> entry).</summary>
    [JsonIgnore]
    public int MaxLevel => LevelFame.Count;

    /// <summary>The decree <paramref name="id"/>, or null.</summary>
    public EdictDef? EdictOf(string? id) => Edicts.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    /// <summary>The goal <paramref name="id"/> (empty: <see cref="DefaultGoal"/>), or null.</summary>
    public PartyGoalDef? GoalOf(string? id)
    {
        string wanted = string.IsNullOrEmpty(id) ? DefaultGoal : id;
        return Goals.FirstOrDefault(g => string.Equals(g.Id, wanted, StringComparison.Ordinal));
    }

    /// <summary>The mode <paramref name="id"/>, or null.</summary>
    public PartyModeDef? ModeOf(string? id) => Modes.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.Ordinal));

    /// <summary>The level of <paramref name="fame"/>: the last level whose threshold it reaches (1 at least).</summary>
    public int LevelOf(int fame)
    {
        int level = 1;
        for (int i = 1; i < LevelFame.Count; i++)
        {
            if (fame >= LevelFame[i])
            {
                level = i + 1;
            }
        }

        return level;
    }

    /// <summary>The fame needed for the level after <paramref name="level"/>, or -1 at the top.</summary>
    public int FameForNext(int level) => level >= 1 && level < LevelFame.Count ? LevelFame[level] : -1;

    /// <summary>Shape checks: the first threshold is 0 and they rise; the branches are distinct and at least two.</summary>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (LevelFame.Count == 0 || LevelFame[0] != 0)
        {
            yield return ("levelFame", "The first level needs no fame: levelFame[0] must be 0.");
        }

        for (int i = 1; i < LevelFame.Count; i++)
        {
            if (LevelFame[i] <= LevelFame[i - 1])
            {
                yield return ($"levelFame[{i}]", "Fame thresholds must rise strictly.");
            }
        }

        if (Branches.Count < 2)
        {
            yield return ("branches", "A level offers a choice of two branches: at least two are needed.");
        }

        for (int i = 0; i < Branches.Count; i++)
        {
            if (Branches.Take(i).Contains(Branches[i]))
            {
                yield return ($"branches[{i}]", $"Duplicate branch '{Branches[i]}'.");
            }
        }

        // Wave 5b: decrees, goals and modes are named uniquely; a decree changes something; the default goal and mode exist;
        // every milestone names what its kind needs.
        for (int i = 0; i < Edicts.Count; i++)
        {
            if (Edicts.Take(i).Any(e => e.Id == Edicts[i].Id))
            {
                yield return ($"edicts[{i}].id", $"Duplicate decree '{Edicts[i].Id}'.");
            }

            if (Edicts[i].Effects.Count == 0)
            {
                yield return ($"edicts[{i}].effects", $"Decree '{Edicts[i].Id}' changes nothing.");
            }
        }

        if (GoalOf(DefaultGoal) is null)
        {
            yield return ("defaultGoal", $"The default goal '{DefaultGoal}' is not one of the goals.");
        }

        for (int i = 0; i < Goals.Count; i++)
        {
            if (Goals.Take(i).Any(g => g.Id == Goals[i].Id))
            {
                yield return ($"goals[{i}].id", $"Duplicate goal '{Goals[i].Id}'.");
            }

            IReadOnlyList<MilestoneDef> milestones = Goals[i].Milestones;
            for (int k = 0; k < milestones.Count; k++)
            {
                if (milestones.Take(k).Any(m => m.Id == milestones[k].Id))
                {
                    yield return ($"goals[{i}].milestones[{k}].id", $"Duplicate milestone '{milestones[k].Id}'.");
                }

                if (milestones[k].Problem() is { } problem)
                {
                    yield return ($"goals[{i}].milestones[{k}]", problem);
                }
            }
        }

        if (ModeOf(PartyModeDef.DefaultId) is null)
        {
            yield return ("modes", $"The default mode '{PartyModeDef.DefaultId}' is missing.");
        }

        for (int i = 0; i < Modes.Count; i++)
        {
            if (Modes.Take(i).Any(m => m.Id == Modes[i].Id))
            {
                yield return ($"modes[{i}].id", $"Duplicate mode '{Modes[i].Id}'.");
            }
        }
    }
}

/// <summary>
/// A decree of the chief (wave 5b, `04_critic.md` К28: the ruler's levers with a visible price; plan раздел 7 К26–К31). Issued with
/// <c>issue_edict</c>, paid at once from the treasury, in force for <see cref="Hours"/>, then it rests for <see cref="RestHours"/>
/// before it can be issued again. Its effects act through the parameters the talents use (<see cref="TalentEffects"/>): no new
/// system, no random numbers. The militia stays its own command (wave 2b, ADR 0023) and is shown with the decrees.
/// </summary>
/// <param name="Id">Decree id; its texts are <c>edict.{id}.name</c> and <c>.desc</c>.</param>
/// <param name="Gold">Gold paid from the treasury when it is issued.</param>
/// <param name="Hours">Game hours it stays in force.</param>
/// <param name="RestHours">Game hours after it ends before it can be issued again.</param>
/// <param name="Effects">What it changes while in force.</param>
/// <param name="EraFeast">
/// Wave 4b (Г9, «пир эпохи»): true for the feast of a new era — once the settlement reaches a new era it may be issued out of turn, past
/// its rest and the limit of decrees in force (<see cref="Heroes.EdictRules.EraFeastOpen"/>).
/// </param>
public sealed record EdictDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 100000)] int Gold,
    [property: Range(1, 720)] int Hours,
    [property: Range(0, 2400)] int RestHours,
    IReadOnlyList<TalentEffectDef> Effects,
    [property: Description("Wave 4b (Г9): true for the feast of a new era — once a new era is reached it may be issued out of turn, past its rest and the limit of decrees in force.")]
    bool EraFeast = false) : IContentSection;

/// <summary>Kinds of a milestone of the party's goal (<see cref="MilestoneDef.Kind"/>).</summary>
public static class MilestoneKinds
{
    /// <summary>Pattern of a milestone kind.</summary>
    public const string Pattern = "^(raid_repelled|camp_plundered|camps_destroyed|camps_all_destroyed|era|chief_level|population|relation_at_least|camp_subjugated|camps_all_pacified|horde_beaten|stronghold_taken)$";

    /// <summary>A raid on the settlement is repelled (a deed: counted when it happens).</summary>
    public const string RaidRepelled = "raid_repelled";

    /// <summary>The player's raid plunders (or destroys) a camp of <see cref="MilestoneDef.Side"/> (a deed).</summary>
    public const string CampPlundered = "camp_plundered";

    /// <summary>At least <see cref="MilestoneDef.Count"/> camps of <see cref="MilestoneDef.Side"/> are destroyed (the state).</summary>
    public const string CampsDestroyed = "camps_destroyed";

    /// <summary>Every camp of <see cref="MilestoneDef.Side"/> on the map is destroyed, and there was one (the state).</summary>
    public const string CampsAllDestroyed = "camps_all_destroyed";

    /// <summary>The settlement reached the era <see cref="MilestoneDef.Era"/> (the state; the title is the era).</summary>
    public const string Era = "era";

    /// <summary>The chief reached level <see cref="MilestoneDef.Count"/> (the state).</summary>
    public const string ChiefLevel = "chief_level";

    /// <summary>The settlement has at least <see cref="MilestoneDef.Count"/> residents (the state).</summary>
    public const string Population = "population";

    /// <summary>The relation with <see cref="MilestoneDef.Side"/> (a side or a race) is at least <see cref="MilestoneDef.Count"/> (the state; wave 6).</summary>
    public const string RelationAtLeast = "relation_at_least";

    /// <summary>At least <see cref="MilestoneDef.Count"/> camps (of <see cref="MilestoneDef.Side"/> when named) are subjugated (the state; wave 6).</summary>
    public const string CampSubjugated = "camp_subjugated";

    /// <summary>Every camp of <see cref="MilestoneDef.Side"/> is subjugated or destroyed, and there was one (the state; wave 6).</summary>
    public const string CampsAllPacified = "camps_all_pacified";

    /// <summary>The Great Horde was beaten off (the state; wave 4b, Г7, <see cref="Factions.HordeRules"/>).</summary>
    public const string HordeBeaten = "horde_beaten";

    /// <summary>
    /// The stronghold of the chief who led the beaten Horde is destroyed or subjugated, or no camp of <see cref="MilestoneDef.Side"/> is left
    /// to call one (every one destroyed, and there was one) (the state; wave 4b, Г7).
    /// </summary>
    public const string StrongholdTaken = "stronghold_taken";

    /// <summary>True for the kinds counted when their deed happens (they are never true of the state alone).</summary>
    public static bool IsDeed(string kind) => kind is RaidRepelled or CampPlundered;
}

/// <summary>A goal of the party (wave 5b, Q1, plan §2.K): milestones in order; reaching the last one wins the party.</summary>
/// <param name="Id">Goal id; its texts are <c>goal.party.{id}.*</c>.</param>
/// <param name="Milestones">The milestones in order (at least one).</param>
public sealed record PartyGoalDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: MinLength(1)] IReadOnlyList<MilestoneDef> Milestones) : IContentSection;

/// <summary>
/// One milestone of a goal. A later milestone reached first marks the earlier ones reached (the player found his own way); a
/// milestone reached stays reached.
/// </summary>
/// <param name="Id">Milestone id; its texts are <c>goal.{id}.title</c>, <c>.why</c> and <c>.opens</c>.</param>
/// <param name="Kind">One of <see cref="MilestoneKinds"/>.</param>
/// <param name="Count">The number the kind counts to (camps, level, residents); 1 for the deeds and the era.</param>
/// <param name="Side">For the camp kinds: the side of the races whose camps count (e.g. <c>evil</c>); for <see cref="MilestoneKinds.RelationAtLeast"/> also a race id.</param>
/// <param name="Era">For <see cref="MilestoneKinds.Era"/>: the era id.</param>
public sealed record MilestoneDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression(MilestoneKinds.Pattern)] string Kind,
    [property: Range(1, 100000)] int Count = 1,
    [property: RegularExpression(ContentId.Pattern)] string? Side = null,
    [property: RegularExpression(ContentId.Pattern)] string? Era = null) : IContentSection
{
    /// <summary>What is wrong with the milestone's fields for its kind, or null.</summary>
    public string? Problem() => Kind switch
    {
        MilestoneKinds.CampPlundered or MilestoneKinds.CampsDestroyed or MilestoneKinds.CampsAllDestroyed
            or MilestoneKinds.RelationAtLeast or MilestoneKinds.CampsAllPacified or MilestoneKinds.StrongholdTaken when Side is null =>
            $"Milestone '{Id}' ({Kind}) needs a side.",
        MilestoneKinds.Era when Era is null => $"Milestone '{Id}' (era) needs an era.",
        _ when Kind is not MilestoneKinds.Era && Era is not null => $"Milestone '{Id}' ({Kind}) names an era it does not use.",
        MilestoneKinds.RelationAtLeast when Count > 100 => $"Milestone '{Id}' (relation_at_least) asks for a relation above 100.",
        _ when Kind is not (MilestoneKinds.CampPlundered or MilestoneKinds.CampsDestroyed or MilestoneKinds.CampsAllDestroyed
            or MilestoneKinds.RelationAtLeast or MilestoneKinds.CampSubjugated or MilestoneKinds.CampsAllPacified or MilestoneKinds.StrongholdTaken) && Side is not null =>
            $"Milestone '{Id}' ({Kind}) names a side it does not use.",
        _ => null,
    };
}

/// <summary>A mode of the party (wave 5b, Q2: chosen at the start, the soft catastrophe by default).</summary>
/// <param name="Id">Mode id (<c>soft</c>, <c>hard</c>); its texts are <c>party.mode.{id}.*</c>.</param>
/// <param name="Setback">
/// True: a settlement whose center fell with nobody left is set back (<see cref="DefeatDef"/>) and the party goes on; false: the
/// party ends there.
/// </param>
/// <param name="HeroFallEnds">True: the chief falling in a fight ends the party (the iron mode: no heir).</param>
public sealed record PartyModeDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Setback,
    bool HeroFallEnds) : IContentSection
{
    /// <summary>The mode of a party that chose none (Q2: the soft catastrophe).</summary>
    public const string DefaultId = "soft";
}

/// <summary>
/// The fall of the settlement (wave 5b, Q2, plan §2.K п. 2). The center falls when a raid stands at it with no defender left; with
/// no resident left either, the soft mode sets the settlement back (the shares below are lost, the hero rises as always) and the
/// hard mode ends the party. A settlement without a single resident for <see cref="RuinDays"/> days, after the first
/// <see cref="GraceDays"/> of the founding, is ruined: the party ends in any mode.
/// </summary>
/// <param name="GraceDays">Days of the founding during which an empty settlement is not counted as ruined.</param>
/// <param name="RuinDays">Days in a row without a resident that end the party.</param>
/// <param name="SetbackStockPermille">Thousandths of every storage stack the setback takes (rounded up).</param>
/// <param name="SetbackGoldPermille">Thousandths of the treasury the setback takes (rounded up).</param>
/// <param name="SetbackBuildingsPermille">Thousandths of the buildings (but the center) that fall in the setback, the farthest first.</param>
public sealed record DefeatDef(
    [property: Range(0, 365)] int GraceDays,
    [property: Range(1, 365)] int RuinDays,
    [property: Range(0, 1000)] int SetbackStockPermille,
    [property: Range(0, 1000)] int SetbackGoldPermille,
    [property: Range(0, 1000)] int SetbackBuildingsPermille) : IContentSection;

/// <summary>
/// The final «Великая орда» (wave 4b, Г7, AR3, 05_progression §4.4 and §9 п. 11, 03_combat_design §16 п. 14): the chief of a hostile
/// faction with a stronghold declares it; the player has <see cref="WarnDays"/> days; its size is the garrisons of the free camps and of the
/// subjects who are still hostile times <see cref="GarrisonSharePermille"/> plus the stronghold's engines, never above <see cref="Cap"/>.
/// A Horde that is beaten weakens the stronghold by <see cref="WeakenPermille"/> for <see cref="WeakenDays"/> days; one that is not ends
/// in the soft defeat of <see cref="ChiefBalanceDef.Defeat"/>. All numbers are provisional.
/// </summary>
/// <param name="Cap">Most fighters of the Horde, whatever the garrisons add up to (the benchmark runs 80 against 80 on a 2048 map with a town).</param>
/// <param name="DeclareRelationAtMost">The faction declares it only while its relation to the player is at or below this, -100..100.</param>
/// <param name="MinDay">The earliest day of the declaration (only the lower bound; the chief's own conditions decide).</param>
/// <param name="WarnDays">Days between the letter and the Horde's march.</param>
/// <param name="GarrisonSharePermille">Share of a joining camp's garrison that marches, in thousandths.</param>
/// <param name="SubjectRelationBelow">A subjected camp joins while its relation to the player is below this.</param>
/// <param name="WeakenPermille">How much a beaten Horde weakens the stronghold, in thousandths.</param>
/// <param name="WeakenDays">Days the stronghold stays weakened.</param>
public sealed record HordeDef(
    [property: Range(1, 1000)] int Cap,
    [property: Range(-100, 100)] int DeclareRelationAtMost,
    [property: Range(0, 100000)] int MinDay,
    [property: Range(0, 365)] int WarnDays,
    [property: Range(0, 1000)] int GarrisonSharePermille,
    [property: Range(-100, 100)] int SubjectRelationBelow,
    [property: Range(0, 1000)] int WeakenPermille,
    [property: Range(0, 365)] int WeakenDays) : IContentSection;

/// <summary>Fame for each deed of the chief (wave 5a). Deeds of the settlement count for its chief.</summary>
/// <param name="ResidentArrived">A newcomer (a wanderer, a freed captive, a hire) joins the settlement: its growth.</param>
/// <param name="RaidRepelled">A raid is repelled (the event of wave 2a).</param>
/// <param name="PlaceTaken">A place of power is cleared and taken.</param>
/// <param name="PlaceDefended">A band on a held place is beaten.</param>
/// <param name="PointOpened">A chest or ruins is opened: exploration.</param>
/// <param name="CampPlundered">The player's raid plunders an enemy settlement.</param>
/// <param name="CampDestroyed">The player's raid destroys an enemy settlement.</param>
/// <param name="BigDealGold">A deal with a caravan or a town for at least this much gold is a big one...</param>
/// <param name="BigDeal">...and brings this much fame...</param>
/// <param name="BigDealsPerDay">...at most this many times a day (К11: no fame mill from trading back and forth).</param>
public sealed record FameDef(
    [property: Range(0, 10000)] int ResidentArrived,
    [property: Range(0, 10000)] int RaidRepelled,
    [property: Range(0, 10000)] int PlaceTaken,
    [property: Range(0, 10000)] int PlaceDefended,
    [property: Range(0, 10000)] int PointOpened,
    [property: Range(0, 10000)] int CampPlundered,
    [property: Range(0, 10000)] int CampDestroyed,
    [property: Range(1, 1000000)] int BigDealGold,
    [property: Range(0, 10000)] int BigDeal,
    [property: Range(0, 100)] int BigDealsPerDay) : IContentSection;

/// <summary>What one level past the first adds to the hero (HoMM's primary skills).</summary>
/// <param name="Attack">Attack per level.</param>
/// <param name="Defense">Defense per level.</param>
/// <param name="Health">Maximum health per level (FR-HERO-05).</param>
public sealed record LevelGainDef(
    [property: Range(0, 100)] int Attack,
    [property: Range(0, 100)] int Defense,
    [property: Range(0, 10000)] int Health) : IContentSection;

/// <summary>Weights of a piece of gear's score: the better piece for a slot is the one with the higher score.</summary>
/// <param name="Attack">Per point of Attack.</param>
/// <param name="Defense">Per point of Defense.</param>
/// <param name="Health">Per point of health.</param>
/// <param name="Sight">Per tile of sight.</param>
/// <param name="SpeedPermille">Per thousandth of walking speed.</param>
public sealed record GearScoreDef(
    [property: Range(0, 1000)] int Attack,
    [property: Range(0, 1000)] int Defense,
    [property: Range(0, 1000)] int Health,
    [property: Range(0, 1000)] int Sight,
    [property: Range(0, 1000)] int SpeedPermille) : IContentSection;

/// <summary>Names of the talent effects (<see cref="TalentEffectDef.Kind"/>); each acts through a parameter Core already has.</summary>
public static class TalentEffects
{
    /// <summary>Pattern of an effect kind.</summary>
    public const string Pattern = "^(hero_attack|hero_defense|hero_health|hero_sight|hero_speed|banner_attack|banner_defense|banner_radius|stand_in_alarm|train_cycles|militia_share|militia_attack|militia_defense|tax_per_resident|build_permille|spoil_permille|firewood_permille|arrival_points|travel_permille|buy_permille|sell_permille|find_permille|place_cache_permille)$";

    /// <summary>The hero's Attack (+value).</summary>
    public const string HeroAttack = "hero_attack";

    /// <summary>The hero's Defense (+value).</summary>
    public const string HeroDefense = "hero_defense";

    /// <summary>The hero's maximum health (+value).</summary>
    public const string HeroHealth = "hero_health";

    /// <summary>The hero's sight in tiles (+value).</summary>
    public const string HeroSight = "hero_sight";

    /// <summary>The hero's walking speed in thousandths (+value).</summary>
    public const string HeroSpeed = "hero_speed";

    /// <summary>The player's soldiers and militia near the hero: Attack (+value).</summary>
    public const string BannerAttack = "banner_attack";

    /// <summary>The player's soldiers and militia near the hero: Defense (+value).</summary>
    public const string BannerDefense = "banner_defense";

    /// <summary>Tiles (Chebyshev) around the hero the banner reaches (the largest value counts).</summary>
    public const string BannerRadius = "banner_radius";

    /// <summary>Any value above 0: on the alarm the hero stays where it stands instead of taking shelter.</summary>
    public const string StandInAlarm = "stand_in_alarm";

    /// <summary>Extra training cycles a soldier gets from each drill (+value).</summary>
    public const string TrainCycles = "train_cycles";

    /// <summary>The militia's share of the residents in thousandths (+value).</summary>
    public const string MilitiaShare = "militia_share";

    /// <summary>The militia's Attack (+value).</summary>
    public const string MilitiaAttack = "militia_attack";

    /// <summary>The militia's Defense (+value).</summary>
    public const string MilitiaDefense = "militia_defense";

    /// <summary>Tax: thousandths of a gold coin per paying resident a day (+value; the sum is rounded down over all payers).</summary>
    public const string TaxPerResident = "tax_per_resident";

    /// <summary>Construction, upgrade and move speed of the player's buildings in thousandths of the normal (+value).</summary>
    public const string BuildPermille = "build_permille";

    /// <summary>What the season's spoilage takes, in thousandths of the data's share (the smallest value counts).</summary>
    public const string SpoilPermille = "spoil_permille";

    /// <summary>The houses' firewood in winter, in thousandths of the data's (the smallest value counts).</summary>
    public const string FirewoodPermille = "firewood_permille";

    /// <summary>Points to the wanderer's chance (+value).</summary>
    public const string ArrivalPoints = "arrival_points";

    /// <summary>Time of a travel across the world map in thousandths of the normal (the smallest value counts).</summary>
    public const string TravelPermille = "travel_permille";

    /// <summary>Prices the player pays caravans and towns, in thousandths (the smallest value counts).</summary>
    public const string BuyPermille = "buy_permille";

    /// <summary>Gold the player gets selling to caravans and towns, in thousandths (the largest value counts).</summary>
    public const string SellPermille = "sell_permille";

    /// <summary>Gold found in chests and ruins, in thousandths of the roll (the largest value counts).</summary>
    public const string FindPermille = "find_permille";

    /// <summary>Gold of a place of power's cache, in thousandths of the roll (the largest value counts).</summary>
    public const string PlaceCachePermille = "place_cache_permille";
}

/// <summary>
/// A talent of the chief (wave 5a, <c>data/heroes/talents.json</c>): a branch, its rank in the branch (offered in rank order) and
/// what it changes. Talents change the style of play, not only a percentage (03_plan §H п. 2): each acts through a parameter Core
/// already has (the fighters' stats and the alarm, the tax, construction and the seasons, the hero's sight, speed and trade).
/// </summary>
/// <param name="Id">Talent id; its name and description are <c>talent.{id}.name</c> and <c>.desc</c>.</param>
/// <param name="Branch">Branch id (one of <see cref="ChiefBalanceDef.Branches"/>).</param>
/// <param name="Rank">Order in the branch, from 1: the branch offers its untaken talent of the lowest rank.</param>
/// <param name="Effects">What it changes.</param>
public sealed record TalentDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression(ContentId.Pattern)] string Branch,
    [property: Range(1, 16)] int Rank,
    IReadOnlyList<TalentEffectDef> Effects) : IContentDef;

/// <summary>One effect of a talent or a piece of gear.</summary>
/// <param name="Kind">One of <see cref="TalentEffects"/>.</param>
/// <param name="Value">Its value (points, tiles or thousandths, see the kind).</param>
public sealed record TalentEffectDef(
    [property: RegularExpression(TalentEffects.Pattern)] string Kind,
    [property: Range(-100000, 100000)] int Value) : IContentSection;

/// <summary>Slots a piece of gear can be worn in (<c>ring</c> fits ring1 and ring2).</summary>
public static class GearSlots
{
    /// <summary>Pattern of a gear slot.</summary>
    public const string Pattern = "^(head|body|hands|legs|weapon|shield|ring|amulet)$";

    /// <summary>True when gear of <paramref name="gearSlot"/> fits the equipment slot <paramref name="equipmentSlot"/> of the hero balance.</summary>
    public static bool Fits(string gearSlot, string equipmentSlot) =>
        string.Equals(gearSlot, equipmentSlot, StringComparison.Ordinal)
        || (string.Equals(gearSlot, "ring", StringComparison.Ordinal) && equipmentSlot is "ring1" or "ring2");
}

/// <summary>
/// A piece of the hero's gear (wave 5a, MOT-009, CON-015; <c>data/heroes/gear.json</c>): worn in one of the nine slots, it adds to
/// the hero's Attack, Defense, health, sight and walking speed. Gear is the hero's own: it is never a good of the storages.
/// </summary>
/// <param name="Id">Gear id; its name is <c>gear.{id}.name</c>.</param>
/// <param name="Slot">Where it is worn (<see cref="GearSlots"/>).</param>
/// <param name="Attack">Attack it adds.</param>
/// <param name="Defense">Defense it adds.</param>
/// <param name="Health">Maximum health it adds.</param>
/// <param name="Sight">Tiles of sight it adds.</param>
/// <param name="SpeedPermille">Walking speed it adds, in thousandths.</param>
/// <param name="Forge">How the forge makes it from its blueprint; null: found only.</param>
public sealed record GearDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression(GearSlots.Pattern)] string Slot,
    [property: Range(0, 100)] int Attack = 0,
    [property: Range(0, 100)] int Defense = 0,
    [property: Range(0, 10000)] int Health = 0,
    [property: Range(0, 64)] int Sight = 0,
    [property: Range(0, 1000)] int SpeedPermille = 0,
    GearForgeDef? Forge = null) : IContentDef
{
    /// <summary>The score of the piece by <paramref name="weights"/> (higher is better).</summary>
    public long ScoreBy(GearScoreDef weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return ((long)Attack * weights.Attack) + ((long)Defense * weights.Defense) + ((long)Health * weights.Health) + ((long)Sight * weights.Sight)
            + ((long)SpeedPermille * weights.SpeedPermille);
    }
}

/// <summary>How the forge makes a piece of gear from its blueprint (wave 5a, AP11).</summary>
/// <param name="Cost">Items taken from the storages (and gold from the treasury) when the order is given.</param>
/// <param name="Hours">Game hours the smith works on it.</param>
public sealed record GearForgeDef(
    IReadOnlyList<ItemAmountDef> Cost,
    [property: Range(1, 240)] int Hours) : IContentSection;

/// <summary>File envelope for <c>data/balance/chief.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ChiefBalanceFile(
    IReadOnlyList<ChiefBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/heroes/talents.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record TalentFile(
    IReadOnlyList<TalentDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/heroes/gear.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record GearFile(
    IReadOnlyList<GearDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
