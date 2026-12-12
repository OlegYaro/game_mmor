using System.Text.RegularExpressions;
using Core.Content;
using Core.Raids;
using Core.Tests.Content;
using Game.Cinema;

namespace Core.Tests.Cinema;

/// <summary>
/// The words of the moments (ADR 0019): every key a card can use is in locale/strings.csv in Russian and English, takes the
/// arguments the card gives it, and the ruler is addressed by the title of each era.
/// </summary>
public sealed partial class MomentTextTests
{
    private static readonly Lazy<Dictionary<string, (string Ru, string En)>> _strings = new(Read);

    private static ContentCatalog Content => Core.Tests.Sim.SimTestData.Real;

    // Every variant of every moment: each kind, both raid kinds, the ends of the player's raid, with and without the fallen.
    private static IEnumerable<Moment> Variants()
    {
        // Wave 5a: the chief's moments name a talent or a piece of gear (their own variants below); wave 5b: a decree, a milestone of
        // the arc (step 2 wave 2.5) or the numbers of a setback.
        MomentKind[] chief =
        [
            MomentKind.TalentChosen, MomentKind.GearFound, MomentKind.BlueprintFound, MomentKind.EdictIssued, MomentKind.EdictEnded,
            MomentKind.MilestoneReached, MomentKind.PartyWon, MomentKind.Setback, MomentKind.EngineBuilt, MomentKind.EngineDestroyed,
            MomentKind.StewardReport, // step 3a, wave 3а.6: names a course of the steward (its own variants below)
            MomentKind.RegimentTitled, MomentKind.TrophyTaken, // step 4, wave 4.18: a title, a trophy (their own variants below)
        ];
        foreach (Core.Content.StewardCourseDef course in Content.Steward.Courses)
        {
            yield return new Moment(MomentKind.StewardReport, 10) { Name = course.Id, Amount = 2, Numbers = [3] };
        }

        foreach (Core.Content.RegimentTitleDef title in Content.RegimentTitles!.Titles)
        {
            yield return new Moment(MomentKind.RegimentTitled, 10, 3, 4) { Name = title.Id, Amount = 12 };
        }

        yield return new Moment(MomentKind.TrophyTaken, 10) { Name = Core.Heroes.WarTrophyRules.CampBanner, Reason = "orc", Amount = 2 };
        yield return new Moment(MomentKind.TrophyTaken, 10) { Name = Core.Heroes.WarTrophyRules.ChiefBanner, Reason = "41", Amount = 1 };
        yield return new Moment(MomentKind.TrophyTaken, 10) { Name = Core.Heroes.WarTrophyRules.Engine, Reason = "orc_ram", Amount = 1 };
        foreach (Core.Content.ApprenticeTechDef tech in Content.WarTrophies!.Apprentice.Techs)
        {
            yield return new Moment(MomentKind.TrophyTaken, 10) { Name = Core.Heroes.WarTrophyRules.Tech, Reason = tech.Id, Amount = 1 };
        }

        foreach (MomentKind kind in Enum.GetValues<MomentKind>().Where(k => k != MomentKind.Found && !chief.Contains(k)))
        {
            yield return new Moment(kind, 10, 3, 4) { Faction = "orc", Name = "Bram", Profession = "lumberjack", EraId = "village", Watchman = "Ann", AtTick = 900, Amount = 3 };
        }

        yield return new Moment(MomentKind.RaidWarning, 10) { Faction = "orc", Reason = "retaliation", AtTick = 50 };
        foreach (string habit in RaidHabits.Names)
        {
            // Wave 2: the letter names the force counted and the habit seen.
            yield return new Moment(MomentKind.RaidWarning, 10) { Faction = "orc", Reason = "raid", AtTick = 50, Habit = habit,
                Force = [.. Content.Units.Where(u => u.Id.StartsWith("orc_", StringComparison.Ordinal) || u.Id == "wolf_rider").Select(u => $"3*unit.{u.Id}.name")] };
        }
        // Step 3b wave 3б.5: the chronicle line of an investigation's end, with and without the camp's clan and the scout's name.
        foreach (string reason in new[] { Core.Raids.SearchRules.ClosedFound, Core.Raids.SearchRules.ClosedHunters, Core.Raids.SearchRules.ClosedGone, Core.Raids.SearchRules.ClosedSuperseded })
        {
            yield return new Moment(MomentKind.Investigation, 1000) { Faction = "orc", Reason = reason, AtTick = 50 };
            yield return new Moment(MomentKind.Investigation, 1000, 3, 4) { Faction = "orc", Reason = reason, AtTick = 50, Name = "Bram", Clan = Content.Races.Single(r => r.Id == "orc").ClanList[0], Chief = Content.Races.Single(r => r.Id == "orc").ChiefList[0] };
        }

        yield return new Moment(MomentKind.RaidDefeated, 10) { Faction = "orc", Fallen = ["Ann", "Bram"] };
        yield return new Moment(MomentKind.RaidRetreated, 10) { Faction = "orc", Fallen = ["Ann"], Amount = 2 };
        yield return new Moment(MomentKind.Found, 10) { Name = "gold", Amount = 40 };
        foreach (TalentDef talent in Content.Talents)
        {
            yield return new Moment(MomentKind.TalentChosen, 10) { Name = talent.Id, Reason = talent.Branch };
        }

        foreach (GearDef gear in Content.Gear)
        {
            yield return new Moment(MomentKind.GearFound, 10) { Name = gear.Id, Reason = "chest", Amount = 1 };
            yield return new Moment(MomentKind.GearFound, 10) { Name = gear.Id, Reason = "trophy", Amount = 0 };
        }

        foreach (EngineBlueprintDef blueprint in Content.Loot.EngineBlueprintList)
        {
            yield return new Moment(MomentKind.BlueprintFound, 10) { Name = blueprint.Unit, Reason = "ruins" };
        }
        foreach (EdictDef edict in Content.Chief.Edicts)
        {
            yield return new Moment(MomentKind.EdictIssued, 10) { Name = edict.Id, Amount = edict.GoldPerDay };
            yield return new Moment(MomentKind.EdictEnded, 10) { Name = edict.Id };
            yield return new Moment(MomentKind.EdictEnded, 10) { Name = edict.Id, Reason = Core.Heroes.EdictRules.UnpaidReason }; // step 2 wave 2.4b
        }

        yield return new Moment(MomentKind.EdictIssued, 10) { Name = EraFeastDef.Id, Reason = Core.Heroes.EdictRules.EraFeastReason, Amount = Content.Chief.EraFeast.Hours };
        yield return new Moment(MomentKind.EdictEnded, 10) { Name = EraFeastDef.Id };

        // Step 2 wave 2.5: the arc's milestones name their act (Reason) and their number in the arc; a victory names the last act (the war,
        // or the founding of a peaceful party).
        int number = 0;
        foreach (ArcActDef act in Content.Chief.Arc)
        {
            yield return new Moment(MomentKind.PartyWon, 10) { Name = act.Id, Amount = 40 };
            foreach (MilestoneDef milestone in act.Milestones)
            {
                number++;
                yield return new Moment(MomentKind.MilestoneReached, 10) { Name = milestone.Id, Reason = act.Id, Amount = number };
            }
        }

        yield return new Moment(MomentKind.Setback, 10) { Name = "120", Reason = "340", Amount = 5 };

        // Wave 5b-1: the engine moments name the engine's unit; built or not, the player's or the enemy's.
        foreach (EngineDef engine in Content.Siege.EngineList)
        {
            yield return new Moment(MomentKind.EngineBuilt, 10, 3, 4) { Name = engine.Unit };
            yield return new Moment(MomentKind.EngineBuilt, 10) { Name = engine.Unit, Reason = "cancelled" };
            yield return new Moment(MomentKind.EngineDestroyed, 10, 3, 4) { Name = engine.Unit, Reason = "player" };
            yield return new Moment(MomentKind.EngineDestroyed, 10, 3, 4) { Name = engine.Unit, Reason = "enemy" };
        }
        foreach (string reason in new[] { "plundered", "destroyed", "beaten", "called_off", "gone" })
        {
            yield return new Moment(MomentKind.PlayerRaidEnded, 10) { Faction = "human", Reason = reason };
        }

        foreach (EraDef era in Content.Eras)
        {
            yield return new Moment(MomentKind.EraReached, 10, 5, 5) { EraId = era.Id };
        }

        // Wave 5b-2: the campaign — the camp's letter for every strength in words, guessed and counted; the withdrawal and the report for
        // every outcome.
        foreach (Core.Raids.StrengthBand band in Enum.GetValues<Core.Raids.StrengthBand>())
        {
            string name = Game.Ui.CampaignText.BandName(band);
            yield return new Moment(MomentKind.CampaignCamped, 10, 3, 4) { Faction = "orc", Reason = name, Numbers = [6, 10, 0] };
            yield return new Moment(MomentKind.CampaignCamped, 10, 3, 4) { Faction = "orc", Reason = name, Numbers = [8, 8, 1] };
        }

        foreach (string outcome in Core.Factions.FactionNames.CampaignOutcomes.Skip(1))
        {
            yield return new Moment(MomentKind.CampaignWithdraw, 10) { Faction = "orc", Reason = outcome };
            yield return new Moment(MomentKind.CampaignReport, 10, 3, 4) { Faction = "orc", Reason = outcome, Numbers = [10, 2, 7, 120, 30, 48, 30] };
            yield return new Moment(MomentKind.PlayerRaidEnded, 10) { Faction = "orc", Reason = outcome };
        }

        // Wave 6: a camp is subjugated with its numbers.
        yield return new Moment(MomentKind.CampSubjugated, 10, 3, 4) { Faction = "orc", Amount = 30, Numbers = [30, -20] };
        yield return new Moment(MomentKind.TributePaid, 10, 3, 4) { Faction = "orc", Amount = 45, Numbers = [45, 2] };
        yield return new Moment(MomentKind.CaptiveRansomed, 10, 3, 4) { Faction = "orc", Amount = 20, Numbers = [20, 3] };

        // Concept rework step 1: every step of the raid's track (Р5), by a lodge's scout, a resident on his own and nobody; a raid broken with
        // fugitives (A2-37) with and without our fallen; the warning of a raid of every size naming its clan (A2-15).
        RaceDef orcs = Content.Races.Single(r => r.Id == "orc");
        foreach (string step in new[] { Scouting.TrackSetOut, Scouting.TrackLostTrail, Scouting.TrackFound, Scouting.TrackScoutLost, Scouting.TrackWounded,
            Scouting.TrackNothing, Scouting.TrackCooling, Scouting.TrackHunters, Core.Raids.CampWatch.WatchSetOut, Core.Raids.CampWatch.WatchEnded,
            Core.Raids.CampWatch.WatchAmbushed, Core.Raids.TrackFork.ForkReached, Core.Raids.TrackFork.ForkTaken, Core.Raids.TrackFork.ForkAstraySite,
            Core.Raids.TrackFork.ForkAstrayCamp })
        {
            foreach ((string name, int lodge) in new[] { ("Bram", 1), ("Ann", 0), (string.Empty, 0) })
            {
                yield return new Moment(MomentKind.CampaignReport, 10, 3, 4)
                {
                    Faction = "orc", Reason = MomentText.TrackPrefix + step, Name = name, Amount = lodge, AtTick = 9000, Clan = orcs.ClanList[0], Chief = orcs.ChiefList[0],
                };
            }
        }

        // Step 3b, wave 3б.14 (A2-07): the letter of a fork with its two ways (one light, one with packs).
        yield return new Moment(MomentKind.CampaignReport, 10) { Faction = "orc", Reason = MomentText.TrackPrefix + Core.Raids.TrackFork.ForkReached, Name = "Bram", Amount = 1,
            AtTick = 1510, Numbers = [Core.Raids.TrackFork.Aside, (long)CompassDirection.North, 2, 0, Core.Raids.TrackFork.Onward, (long)CompassDirection.East, 4, 1] };
        yield return new Moment(MomentKind.RaidDefeated, 10) { Faction = "orc", Reason = MomentText.BrokenReason, Numbers = [3, 2], Fallen = ["Ann"], Clan = orcs.ClanList[1], Chief = orcs.ChiefList[1] };
        yield return new Moment(MomentKind.RaidDefeated, 10) { Faction = "orc", Reason = MomentText.BrokenReason, Numbers = [3, 1] };

        // Step 3b, wave 3б.13 (A2-18, A2-24): a raid gone with loads (the heavy trail), the loads taken back, the watch's word with the force counted.
        yield return new Moment(MomentKind.RaidRetreated, 10) { Faction = "orc", Fallen = ["Ann"], Amount = 3, Numbers = [3] };
        yield return new Moment(MomentKind.RaidRetreated, 10) { Faction = "orc", Amount = 3, Numbers = [3] };
        yield return new Moment(MomentKind.LootRecovered, 10, 3, 4) { Faction = "orc", Amount = 3, Numbers = [3, 120], Clan = orcs.ClanList[0], Chief = orcs.ChiefList[0] };
        yield return new Moment(MomentKind.RaidWatched, 10, 3, 4)
        {
            Faction = "orc", AtTick = 900, Amount = 6, Habit = "direct", Tier = Content.Raids.TierList[0].Id, Force = ["4*unit.orc_warrior.name", "2*unit.wolf_rider.name"],
            Clan = orcs.ClanList[0], Chief = orcs.ChiefList[0],
        };
        yield return new Moment(MomentKind.RaidWatched, 10, 3, 4)
        {
            Faction = "orc", AtTick = 900, Amount = 3, Reason = MomentText.ForeseenReason, Force = ["3*unit.orc_warrior.name"], Clan = orcs.ClanList[0], Chief = orcs.ChiefList[0],
        };
        foreach (int count in new[] { 0, 2, 6, 14 })
        {
            yield return new Moment(MomentKind.RaidWarning, 10) { Faction = "orc", Reason = "raid", AtTick = 50, Amount = count, Clan = orcs.ClanList[^1], Chief = orcs.ChiefList[^1] };
        }

        // Step 4, wave 4.3 (A2-28): the lesson's rumour with its side and hour; its letter with everything done, nothing done, and some of each.
        yield return new Moment(MomentKind.RaidRumour, 10) { Faction = "orc", AtTick = 2400, Reason = MomentWatcher.LessonReason, Direction = CompassDirection.West,
            Force = ["2*unit.orc_warrior.name", "1*unit.orc_archer.name"], Numbers = [3, 10] };
        yield return new Moment(MomentKind.FirstRaidLesson, 10) { Faction = "orc", Reason = "held", Numbers = [2, 3, 1, 1, 2, 0] };
        yield return new Moment(MomentKind.FirstRaidLesson, 10) { Faction = "orc", Reason = "carried", Numbers = [0, 0, 0, 0, 0, 1] };
        yield return new Moment(MomentKind.FirstRaidLesson, 10) { Faction = "orc", Reason = "carried", Numbers = [1, 0, 1, 0, 1, 1] };

        // Step 4, wave 4.4 (A3-01): every step of the readiness for war has its letter.
        foreach (ReadinessStepDef step in Content.Raids.WarReadiness!.Steps)
        {
            yield return new Moment(MomentKind.WarReadiness, 10) { Faction = "orc", Reason = step.Id, Amount = step.Readiness };
        }

        // Step 3b, wave 3б.7 (A2-26): every step of the ladder of threats names the warning.
        foreach (RaidTierDef tier in Content.Raids.TierList)
        {
            yield return new Moment(MomentKind.RaidWarning, 10) { Faction = "orc", Reason = "raid", AtTick = 50, Amount = tier.MinFighters, Habit = "direct", Tier = tier.Id };
        }
    }

    // Step 3b, wave 3б.7 (A2-26): a raid on the ladder is named by its step and told its one lesson; a step that goes for what it would take
    // (thieves, a foray) is not said to storm the gate; a retaliation keeps its own letter whatever the step.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheWarningNamesTheStepOfTheLadderAndItsLesson()
    {
        MomentCard Warn(string tier, string reason = "raid") =>
            MomentText.For(new Moment(MomentKind.RaidWarning, 0) { Faction = "orc", Reason = reason, AtTick = 250, Amount = 4, Habit = "direct", Tier = tier }, "village", 100, Content);

        MomentCard foray = Warn("foray");
        Assert.Equal(("letter.raid_tier.foray.title", "letter.raid_warning.body_tier_target"), (foray.LetterTitle!.Key, foray.LetterBody!.Key));
        Assert.Equal("cinema.raid_tier.foray.hint", foray.LetterBody.Args[8].Value);
        Assert.DoesNotContain("{5}", _strings.Value["letter.raid_warning.body_tier_target"].Ru, StringComparison.Ordinal);
        Assert.Equal("letter.raid_tier.theft.title", Warn("theft").LetterTitle!.Key);

        MomentCard assault = Warn("assault");
        Assert.Equal(("letter.raid_tier.assault.title", "letter.raid_warning.body_tier"), (assault.LetterTitle!.Key, assault.LetterBody!.Key));
        Assert.Equal("cinema.habit.direct", assault.LetterBody.Args[5].Value);
        Assert.Contains("{5}", _strings.Value["letter.raid_warning.body_tier"].Ru, StringComparison.Ordinal);

        Assert.Equal(("letter.retaliation.title", "letter.raid_warning.body"), (Warn("foray", "retaliation").LetterTitle!.Key, Warn("foray", "retaliation").LetterBody!.Key));
        Assert.Equal(("letter.raid_warning.title", "letter.raid_warning.body"), (Warn(string.Empty).LetterTitle!.Key, Warn(string.Empty).LetterBody!.Key));

        // The raid block's head and the intent line of the steps that go for what they would take, in both languages.
        foreach (RaidTierDef tier in Content.Raids.TierList)
        {
            AssertTranslated(Game.Ui.EnemyIntent.TierHeadKey(tier.Id));
        }

        AssertTranslated(Game.Ui.EnemyIntent.TargetKey(RaidObjective.Edge));
        AssertTranslated(Game.Ui.EnemyIntent.TargetKey(RaidObjective.Storage));
    }

    // Concept rework step 1 (A2-15, A2-37, Р5): the warning says «горстка», «отряд» or «их много» by the force counted and names the clan; a
    // raid broken with fugitives is a victory with a good seal; every step of the track is a letter, the found camp with a place to show.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheRaidsSizeClanVictoryAndTrackAreToldInLetters()
    {
        Assert.Equal("cinema.raid_size.handful", MomentText.SizeKey(3));
        Assert.Equal("cinema.raid_size.band", MomentText.SizeKey(5));
        Assert.Equal("cinema.raid_size.many", MomentText.SizeKey(10));
        MomentCard warning = MomentText.For(new Moment(MomentKind.RaidWarning, 0) { Faction = "orc", AtTick = 250, Amount = 4, Clan = "Blackford", Chief = "Ghash" }, "camp", 100, Content);
        Assert.Equal("cinema.raid_size.handful", warning.LetterBody!.Args[6].Value);
        Assert.Equal(TextArgKind.Clause, warning.LetterBody.Args[7].Kind);
        Assert.Equal("cinema.clan.line|clan.blackford.name|clan.chief.ghash", warning.LetterBody.Args[7].Value);
        MomentCard nameless = MomentText.For(new Moment(MomentKind.RaidWarning, 0) { Faction = "orc", AtTick = 250, Amount = 4 }, "camp", 100, Content);
        Assert.Equal((TextArgKind.Plain, string.Empty), (nameless.LetterBody!.Args[7].Kind, nameless.LetterBody.Args[7].Value));

        MomentCard broken = MomentText.For(new Moment(MomentKind.RaidDefeated, 0) { Faction = "orc", Reason = MomentText.BrokenReason, Numbers = [3, 2] }, "camp", 100, Content);
        Assert.Equal((SealKind.Good, "letter.broken.title", "letter.broken.body_none"), (broken.Seal, broken.LetterTitle!.Key, broken.LetterBody!.Key));
        Assert.Equal(("3", "2"), (broken.LetterBody.Args[2].Value, broken.LetterBody.Args[3].Value));

        foreach (string step in new[] { Scouting.TrackSetOut, Scouting.TrackLostTrail, Scouting.TrackFound, Scouting.TrackScoutLost, Scouting.TrackWounded,
            Scouting.TrackCooling, Scouting.TrackHunters })
        {
            var moment = new Moment(MomentKind.CampaignReport, 0, 3, 4) { Faction = "orc", Reason = MomentText.TrackPrefix + step, Name = "Bram", Amount = 1, AtTick = 1200 };
            MomentCard card = MomentText.For(moment, "camp", 100, Content);
            Assert.True(MomentText.IsTrack(moment));
            Assert.True(card.HasLetter, step);
            Assert.Equal(step is Scouting.TrackScoutLost or Scouting.TrackLostTrail or Scouting.TrackWounded or Scouting.TrackCooling, MomentText.OffersTrack(moment));
        }

        // Step 3b: a lost trail names the side where it broke off and when he is back; a wounded scout's letter says when he is back.
        MomentCard lostTrail = MomentText.For(new Moment(MomentKind.CampaignReport, 0) { Faction = "orc", Reason = MomentText.TrackPrefix + Scouting.TrackLostTrail,
            Name = "Bram", Amount = 1, AtTick = 1200, Direction = CompassDirection.East }, "camp", 100, Content);
        Assert.Equal(("letter.track.lost_trail", "cinema.road.east", "12"), (lostTrail.LetterBody!.Key, lostTrail.LetterBody.Args[1].Value, lostTrail.LetterBody.Args[2].Value));
        MomentCard wounded = MomentText.For(new Moment(MomentKind.CampaignReport, 0) { Faction = "orc", Reason = MomentText.TrackPrefix + Scouting.TrackWounded,
            Name = "Bram", Amount = 1, AtTick = 1200 }, "camp", 100, Content);
        Assert.Equal(("letter.track.wounded", "Bram", "12", SealKind.Threat), (wounded.LetterBody!.Key, wounded.LetterBody.Args[1].Value, wounded.LetterBody.Args[2].Value, wounded.Seal));

        MomentCard setOut = MomentText.For(new Moment(MomentKind.CampaignReport, 0) { Faction = "orc", Reason = MomentText.TrackPrefix + Scouting.TrackSetOut, Name = "Ann", AtTick = 1200 },
            "camp", 100, Content);
        Assert.Equal(("letter.track.set_out_alone", "12"), (setOut.LetterBody!.Key, setOut.LetterBody.Args[2].Value)); // a resident on his own, back in 12 h
        Assert.Equal("letter.track.sign_alone", setOut.Signature!.Key);
    }

    // A2-15: every clan and chief of the data has its words in both languages.
    [Fact]
    public void EveryClanAndChiefOfTheDataIsTranslated()
    {
        foreach (RaceDef race in Content.Races)
        {
            Assert.Equal(race.ClanList.Count, race.ChiefList.Count);
            foreach (string clan in race.ClanList)
            {
                AssertTranslated(MomentText.ClanKey(clan));
            }

            foreach (string chief in race.ChiefList)
            {
                AssertTranslated(MomentText.ChiefKey(chief));
            }
        }

        Assert.NotEmpty(Content.Races.Single(r => r.Id == "orc").ClanList);
    }

    // Step 3b, wave 3б.13 (A2-18, A2-24): «след тяжёлый» only for a raid gone with loads; the watch's word is a threat letter with the force and when
    // it comes; the loads back are a good letter; an ambushed watch offers no «Пойти по следу»; every refusal of «Оставить наблюдать» and the card's
    // lines have words in both languages.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheWatchAndTheLoadsAreToldInLetters()
    {
        MomentCard heavy = MomentText.For(new Moment(MomentKind.RaidRetreated, 0) { Faction = "orc", Amount = 3, Numbers = [3] }, "camp", 100, Content);
        MomentCard light = MomentText.For(new Moment(MomentKind.RaidRetreated, 0) { Faction = "orc", Amount = 3, Numbers = [0] }, "camp", 100, Content);
        Assert.Equal((TextArgKind.Clause, "letter.retreated.heavy"), (heavy.LetterBody!.Args[4].Kind, heavy.LetterBody.Args[4].Value));
        Assert.Equal((TextArgKind.Plain, string.Empty), (light.LetterBody!.Args[4].Kind, light.LetterBody.Args[4].Value));

        MomentCard watched = MomentText.For(new Moment(MomentKind.RaidWatched, 0) { Faction = "orc", AtTick = 1200, Amount = 6, Direction = CompassDirection.East,
            Force = ["6*unit.orc_warrior.name"] }, "camp", 100, Content);
        Assert.Equal((SealKind.Threat, "letter.raid_watched.body"), (watched.Seal, watched.LetterBody!.Key));
        Assert.Equal(("cinema.from.east", "12", "6*unit.orc_warrior.name"), (watched.LetterBody.Args[2].Value, watched.LetterBody.Args[3].Value, watched.LetterBody.Args[4].Value));

        MomentCard foreseen = MomentText.For(new Moment(MomentKind.RaidWatched, 0) { Faction = "orc", AtTick = 1200, Amount = 6, Reason = MomentText.ForeseenReason },
            "camp", 100, Content);
        Assert.Equal(("letter.raid_foreseen.title", "letter.raid_foreseen.body"), (foreseen.LetterTitle!.Key, foreseen.LetterBody!.Key));

        MomentCard back = MomentText.For(new Moment(MomentKind.LootRecovered, 0) { Faction = "orc", Amount = 3, Numbers = [3, 120] }, "camp", 100, Content);
        Assert.Equal((SealKind.Good, "3", "120"), (back.Seal, back.LetterBody!.Args[1].Value, back.LetterBody.Args[2].Value));

        var ambushed = new Moment(MomentKind.CampaignReport, 0) { Faction = "orc", Reason = MomentText.TrackPrefix + Core.Raids.CampWatch.WatchAmbushed, Name = "Bram", Amount = 1, AtTick = 1200 };
        Assert.Equal(("letter.watch.ambushed", SealKind.Threat), (MomentText.For(ambushed, "camp", 100, Content).LetterBody!.Key, MomentText.For(ambushed, "camp", 100, Content).Seal));
        Assert.False(MomentText.OffersTrack(ambushed));
        Assert.False(MomentText.For(new Moment(MomentKind.CampaignReport, 0) { Faction = "orc", Reason = MomentText.TrackPrefix + Core.Raids.CampWatch.WatchSetOut, Name = "Bram" },
            "camp", 100, Content).HasLetter); // the herald only

        foreach (string why in new[] { Scouting.NoScouting, Core.Raids.CampWatch.NotFound, Scouting.AlreadyOut, Scouting.NoTrip, Scouting.InAlarm, Scouting.NoScout })
        {
            AssertTranslated(Game.Ui.LadderText.WhyKey("watch", why));
        }

        foreach (string key in new[] { "ui.target.watch", "ui.target.watch.tip", "ui.target.watching", "ui.target.loot", "ui.track.mode.watching" })
        {
            AssertTranslated(key);
        }

        Assert.Equal("ui.track.mode.watching", "ui.track.mode." + Core.Raids.ScoutModeNames.Names[(int)Core.Raids.ScoutMode.Watching]);
    }

    [Fact]
    public void EveryLineOfEveryMomentIsTranslatedAndTakesItsArguments()
    {
        foreach (Moment m in Variants())
        {
            foreach (EraDef ruler in Content.Eras)
            {
                MomentCard card = MomentText.For(m, ruler.Id, 100, Content);
                foreach (TextLine line in Lines(card))
                {
                    AssertTranslated(line.Key);
                    (string ru, string en) = _strings.Value[line.Key];
                    Assert.True(MaxPlaceholder(ru) < line.Args.Count, $"{line.Key} (ru) wants more than {line.Args.Count} argument(s)");
                    Assert.True(MaxPlaceholder(en) < line.Args.Count, $"{line.Key} (en) wants more than {line.Args.Count} argument(s)");
                    foreach (TextArg arg in line.Args.Where(a => a.Kind != TextArgKind.Plain))
                    {
                        Assert.False(string.IsNullOrEmpty(arg.Value), $"{line.Key} gets an empty list"); // «можно строить: .»
                        // Step 4, wave 4.3: a list of clauses (ClauseList) splits further; a number is a clause's argument, not a key.
                        foreach (string entry in arg.Value.Split(['|', TextArg.ClauseSeparator], StringSplitOptions.RemoveEmptyEntries)
                            .Where(e => !long.TryParse(e, System.Globalization.CultureInfo.InvariantCulture, out _)))
                        {
                            // An entry of a list may be counted: «3*unit.orc_warrior.name» (the force of a raid).
                            AssertTranslated(entry[(entry.IndexOf('*', StringComparison.Ordinal) + 1)..]);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void LettersHaveASealTitleAndSignatureAndScenesATitle()
    {
        foreach (Moment m in Variants())
        {
            MomentCard card = MomentText.For(m, "camp", 100, Content);
            if (card.HasLetter)
            {
                Assert.NotNull(card.LetterTitle);
                Assert.NotNull(card.Signature);
            }
        }

        MomentCard warning = MomentText.For(new Moment(MomentKind.RaidWarning, 0) { Faction = "orc", Direction = CompassDirection.North, AtTick = 250 }, "camp", 100, Content);
        Assert.Equal(SealKind.Threat, warning.Seal);
        Assert.Equal("title.ruler.camp", warning.LetterBody!.Args[0].Value);
        Assert.Equal("cinema.from.north", warning.LetterBody.Args[1].Value);
        Assert.Equal("3", warning.LetterBody.Args[3].Value); // 250 ticks at 100 a game hour: the third hour
        Assert.Equal("letter.raid_warning.sign_anon", warning.Signature!.Key);
        Assert.True(MomentText.For(new Moment(MomentKind.RaidArrived, 0), "camp", 100, Content).HasTitle);
        Assert.True(MomentText.For(new Moment(MomentKind.FirstDawn, 0), "camp", 100, Content).HasTitle);
    }

    [Fact]
    public void AMilestoneLetterSaysWhatIsDoneAndWhatIsNextAndTheLastOneLeavesTheLetterToTheOutcomeScreen()
    {
        // Step 2 wave 2.5: the arc — the town (the founding) first, the stronghold (the war) last; the letter names the act.
        ArcActDef founding = Content.Chief.Arc[0];
        ArcActDef war = Content.Chief.Arc[^1];
        MilestoneDef[] arc = [.. Content.Chief.Arc.SelectMany(a => a.Milestones)];
        MomentCard first = MomentText.For(new Moment(MomentKind.MilestoneReached, 0) { Name = arc[0].Id, Reason = founding.Id, Amount = 1 }, "camp", 100, Content);
        MomentCard last = MomentText.For(new Moment(MomentKind.MilestoneReached, 0) { Name = arc[^1].Id, Reason = war.Id, Amount = arc.Length }, "camp", 100, Content);

        Assert.True(first.HasLetter);
        Assert.Equal(SealKind.Good, first.Seal);
        Assert.Equal("arc.act.founding.title", first.LetterBody!.Args[2].Value);
        Assert.Equal("goal." + arc[1].Id + ".title", first.LetterBody.Args[4].Value);
        Assert.Equal((arc.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), first.LetterBody.Args[3].Value);
        Assert.Equal("arc.act.founding.title", first.Chronicle!.Args[0].Value);
        Assert.False(last.HasLetter);
        Assert.Equal("arc.act.war.title", last.Chronicle!.Args[0].Value);
        Assert.Equal("goal." + arc[0].Id + ".done", first.LetterTitle!.Args[0].Value);

        // The victory speaks of the arc, whichever act ended it.
        MomentCard won = MomentText.For(new Moment(MomentKind.PartyWon, 0) { Name = founding.Id, Amount = 12 }, "camp", 100, Content);
        Assert.Equal("arc.title", won.Herald!.Args[0].Value);
        Assert.Equal("arc.title", won.Chronicle!.Args[0].Value);

        // Milestones reached together: the overtaken one keeps only its chronicle entry.
        MomentCard quiet = MomentText.For(new Moment(MomentKind.MilestoneReached, 0) { Name = arc[1].Id, Reason = Content.Chief.Arc[1].Id, Amount = 2, Quiet = true }, "camp", 100, Content);
        Assert.Null(quiet.Herald);
        Assert.False(quiet.HasLetter);
        Assert.NotNull(quiet.Chronicle);

        MomentCard setback = MomentText.For(new Moment(MomentKind.Setback, 0) { Name = "12", Reason = "30", Amount = 2 }, "village", 100, Content);
        Assert.Equal(SealKind.Threat, setback.Seal);
        Assert.Equal(Content.Chief.Defeat.RuinDays.ToString(System.Globalization.CultureInfo.InvariantCulture), setback.LetterBody!.Args[4].Value);
    }

    // Step 4, wave 4.3 (A2-28): the lesson's letter names what worked with its numbers and what to mend; its rumour names the side and the hour.
    [Fact]
    public void TheFirstRaidsLessonSaysWhatWorkedAndWhatToMend()
    {
        // 2 soldiers, 2 militia, the bell rang, the storage outside a palisade, 2 raiders fell, 1 load carried off.
        (IReadOnlyList<TextArg> worked, IReadOnlyList<TextArg> mend) = MomentText.LessonClauses(new Moment(MomentKind.FirstRaidLesson, 0) { Numbers = [2, 2, 1, 0, 2, 1] });
        Assert.Equal(["letter.first_raid.worked.bell|4", "letter.first_raid.worked.militia|2", "letter.first_raid.worked.fallen|2"], worked.Select(c => c.Value));
        Assert.Equal(["letter.first_raid.mend.walled", "letter.first_raid.mend.loads|1"], mend.Select(c => c.Value));

        // Nothing done: the bell, the defenders and the palisade to mend.
        (worked, mend) = MomentText.LessonClauses(new Moment(MomentKind.FirstRaidLesson, 0) { Numbers = [0, 0, 0, 0, 0, 0] });
        Assert.Empty(worked);
        Assert.Equal(["letter.first_raid.mend.bell", "letter.first_raid.mend.defenders", "letter.first_raid.mend.walled"], mend.Select(c => c.Value));
        MomentCard held = MomentText.For(new Moment(MomentKind.FirstRaidLesson, 0) { Faction = "orc", Reason = "held", Numbers = [2, 0, 1, 1, 3, 0] }, "camp", 100, Content);
        Assert.Equal(("letter.first_raid.body_held", SealKind.Good, TextArgKind.ClauseList), (held.LetterBody!.Key, held.Seal, held.LetterBody.Args[2].Kind));
        Assert.Equal("letter.first_raid.mend_none", held.LetterBody.Args[3].Value);

        MomentCard rumour = MomentText.For(new Moment(MomentKind.RaidRumour, 0) { Faction = "orc", AtTick = 2400, Reason = MomentWatcher.LessonReason,
            Direction = CompassDirection.West, Force = ["2*unit.orc_warrior.name"], Numbers = [2, 10] }, "camp", 100, Content);
        Assert.Equal("letter.raid_rumour.first_body", rumour.LetterBody!.Key);
        Assert.Equal(["cinema.from.west", "10:00"], rumour.Herald!.Args.Skip(1).Select(a => a.Value));
        Assert.Equal("24", rumour.LetterBody.Args[4].Value); // 2400 ticks at 100 a game hour
    }

    // Step 4, wave 4.4 (A3-01): the letters of the readiness for war — the rumour of the war camp, the ram hewn, the chief's envoy — threats
    // with their own signatures; an unknown step is told as the first.
    [Fact]
    public void TheStepsOfTheReadinessForWarHaveTheirOwnLetters()
    {
        foreach (string step in new[] { "warcamp", "ram", "envoy" })
        {
            MomentCard card = MomentText.For(new Moment(MomentKind.WarReadiness, 0) { Faction = "orc", Reason = step, Amount = 400 }, "town", 100, Content);
            Assert.Equal(("letter.readiness." + step + ".body", "letter.readiness." + step + ".sign", SealKind.Threat), (card.LetterBody!.Key, card.Signature!.Key, card.Seal));
            Assert.Equal("herald.readiness." + step, card.Herald!.Key);
            Assert.Equal("faction.orc.name", card.LetterBody.Args[1].Value);
        }

        Assert.Equal("letter.readiness.warcamp.title", MomentText.For(new Moment(MomentKind.WarReadiness, 0) { Faction = "orc", Reason = "parade" }, "town", 100, Content).LetterTitle!.Key);
    }

    [Fact]
    public void TheRulerIsAddressedByTheTitleOfEachEra()
    {
        string[] titles = [.. Content.Eras.OrderBy(e => e.Order).Select(e => _strings.Value[MomentText.RulerKey(e.Id)].Ru)];

        Assert.Equal(["Вождь", "Староста", "Господин", "Государь"], titles);
        foreach (CompassDirection direction in Enum.GetValues<CompassDirection>())
        {
            AssertTranslated(MomentText.FromKey(direction));
            AssertTranslated(MomentText.RoadKey(direction));
        }
    }

    [Fact]
    public void ANewEraListsWhatItOpens()
    {
        (IReadOnlyList<string> buildings, _) = MomentWatcher.Unlocks(Content, "village");
        MomentCard card = MomentText.For(new Moment(MomentKind.EraReached, 0) { EraId = "village" }, "village", 100, Content);

        Assert.NotEmpty(buildings);
        Assert.All(buildings, b => Assert.Contains(Content.Buildings.Single(d => d.Id == b).Levels[0].Requirements, r => r is { Kind: "era", Value: "village" }));
        TextArg list = card.LetterBody!.Args[1];
        Assert.Equal(TextArgKind.KeyList, list.Kind);
        Assert.Equal(buildings.Count, list.Value.Split('|').Length);
    }

    private static IEnumerable<TextLine> Lines(MomentCard card) =>
        new[] { card.Herald, card.LetterTitle, card.LetterBody, card.Signature, card.Title, card.Subtitle, card.Chronicle }.OfType<TextLine>();

    private static void AssertTranslated(string key)
    {
        Assert.True(_strings.Value.TryGetValue(key, out (string Ru, string En) text), $"'{key}' is not in locale/strings.csv");
        Assert.False(string.IsNullOrWhiteSpace(text.Ru), $"'{key}' has no Russian text");
        Assert.False(string.IsNullOrWhiteSpace(text.En), $"'{key}' has no English text");
    }

    private static int MaxPlaceholder(string text) =>
        Placeholder().Matches(text).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(-1).Max();

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Placeholder();

    // locale/strings.csv: keys,ru,en with quoted fields where needed.
    private static Dictionary<string, (string Ru, string En)> Read()
    {
        var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(TestPaths.Root, "locale", "strings.csv")).Skip(1))
        {
            List<string> fields = SplitCsv(line);
            if (fields.Count >= 3)
            {
                result[fields[0]] = (fields[1], fields[2]);
            }
        }

        return result;
    }

    private static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return fields;
    }
}
