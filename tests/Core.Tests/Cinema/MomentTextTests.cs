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
        // Wave 5a: the chief's moments name a talent or a piece of gear (their own variants below); wave 5b: a decree, a goal, a
        // milestone of a goal or the numbers of a setback.
        MomentKind[] chief =
        [
            MomentKind.TalentChosen, MomentKind.GearFound, MomentKind.BlueprintFound, MomentKind.EdictIssued, MomentKind.EdictEnded, MomentKind.GoalChosen,
            MomentKind.MilestoneReached, MomentKind.PartyWon, MomentKind.Setback, MomentKind.EngineBuilt, MomentKind.EngineDestroyed, MomentKind.OrderGiven,
            MomentKind.CharterChosen, MomentKind.CharterInForce,
        ];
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
            yield return new Moment(MomentKind.EdictIssued, 10) { Name = edict.Id, Amount = edict.Hours };
            yield return new Moment(MomentKind.EdictEnded, 10) { Name = edict.Id };
        }

        foreach (PartyGoalDef goal in Content.Chief.Goals)
        {
            yield return new Moment(MomentKind.GoalChosen, 10) { Name = goal.Id };
            yield return new Moment(MomentKind.PartyWon, 10) { Name = goal.Id, Amount = 40 };
            for (int i = 0; i < goal.Milestones.Count; i++)
            {
                yield return new Moment(MomentKind.MilestoneReached, 10) { Name = goal.Milestones[i].Id, Reason = goal.Id, Amount = i + 1 };
            }
        }

        yield return new Moment(MomentKind.Setback, 10) { Name = "120", Reason = "340", Amount = 5 };

        // Wave 4b-4: a charter of the town hall, taken at once, taken after a change, and in force after its delay.
        foreach (CharterDef charter in Content.Charters.Charters)
        {
            yield return new Moment(MomentKind.CharterChosen, 10) { Name = charter.Id, Reason = "now", Amount = 0 };
            yield return new Moment(MomentKind.CharterChosen, 10) { Name = charter.Id, Reason = "later", Amount = Content.Charters.SwitchGold };
            yield return new Moment(MomentKind.CharterInForce, 10) { Name = charter.Id };
        }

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
        // every outcome; the razed hut that slowed the camp.
        foreach (Core.Raids.StrengthBand band in Enum.GetValues<Core.Raids.StrengthBand>())
        {
            string name = Game.Ui.CampaignText.BandName(band);
            yield return new Moment(MomentKind.CampaignCamped, 10, 3, 4) { Faction = "orc", Reason = name, Numbers = [6, 10, 0] };
            yield return new Moment(MomentKind.CampaignCamped, 10, 3, 4) { Faction = "orc", Reason = name, Numbers = [8, 8, 1] };
        }

        foreach (string outcome in Core.Factions.FactionNames.CampaignOutcomes.Skip(1))
        {
            yield return new Moment(MomentKind.CampaignWithdraw, 10) { Faction = "orc", Reason = outcome };
            yield return new Moment(MomentKind.CampaignReport, 10, 3, 4) { Faction = "orc", Reason = outcome, Numbers = [10, 2, 7, 1, 120, 30, 48, 30] };
            yield return new Moment(MomentKind.PlayerRaidEnded, 10) { Faction = "orc", Reason = outcome };
        }

        yield return new Moment(MomentKind.HutRazed, 10, 3, 4) { Faction = "orc", Reason = Core.Raids.CampaignRules.Slowed };

        // Wave 6: a neighbour's order names a good or a lair; the ally's guards go home or turn back; a camp is subjugated with its numbers.
        foreach (OrderGoodDef good in Content.Orders.Goods)
        {
            yield return new Moment(MomentKind.OrderGiven, 10, 3, 4) { Faction = "human", Reason = "goods", Name = good.Item, Amount = good.Min, Numbers = [good.Min, 4, 90, 10] };
        }

        foreach (LairKindDef kind in Content.Loot.Lairs!.Kinds)
        {
            yield return new Moment(MomentKind.OrderGiven, 10, 3, 4) { Faction = "human", Reason = "clear_lair", Name = kind.Id, Numbers = [0, 4, 80, 10] };
        }

        yield return new Moment(MomentKind.AllyLeft, 10, 3, 4) { Faction = "human", Reason = Core.Raids.AllyHelpRules.WentHome, Numbers = [3, 1] };
        yield return new Moment(MomentKind.AllyLeft, 10, 3, 4) { Faction = "human", Reason = Core.Raids.AllyHelpRules.TurnedBack, Numbers = [4, 0] };
        yield return new Moment(MomentKind.CampSubjugated, 10, 3, 4) { Faction = "orc", Amount = 30, Numbers = [30, -20] };
        yield return new Moment(MomentKind.TributePaid, 10, 3, 4) { Faction = "orc", Amount = 45, Numbers = [45, 2] };
        yield return new Moment(MomentKind.CaptiveRansomed, 10, 3, 4) { Faction = "orc", Amount = 20, Numbers = [20, 3] };

        // Concept rework step 1: every step of the raid's track (Р5), by a lodge's scout, a resident on his own and nobody; a raid broken with
        // fugitives (A2-37) with and without our fallen; the warning of a raid of every size naming its clan (A2-15).
        RaceDef orcs = Content.Races.Single(r => r.Id == "orc");
        foreach (string step in new[] { Scouting.TrackSetOut, Scouting.TrackLostTrail, Scouting.TrackFound, Scouting.TrackScoutLost, Scouting.TrackNothing,
            Scouting.TrackCooling, Scouting.TrackHunters })
        {
            foreach ((string name, int lodge) in new[] { ("Bram", 1), ("Ann", 0), (string.Empty, 0) })
            {
                yield return new Moment(MomentKind.CampaignReport, 10, 3, 4)
                {
                    Faction = "orc", Reason = MomentText.TrackPrefix + step, Name = name, Amount = lodge, AtTick = 9000, Clan = orcs.ClanList[0], Chief = orcs.ChiefList[0],
                };
            }
        }

        yield return new Moment(MomentKind.RaidDefeated, 10) { Faction = "orc", Reason = MomentText.BrokenReason, Numbers = [3, 2], Fallen = ["Ann"], Clan = orcs.ClanList[1], Chief = orcs.ChiefList[1] };
        yield return new Moment(MomentKind.RaidDefeated, 10) { Faction = "orc", Reason = MomentText.BrokenReason, Numbers = [3, 1] };
        foreach (int count in new[] { 0, 2, 6, 14 })
        {
            yield return new Moment(MomentKind.RaidWarning, 10) { Faction = "orc", Reason = "raid", AtTick = 50, Amount = count, Clan = orcs.ClanList[^1], Chief = orcs.ChiefList[^1] };
        }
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

        foreach (string step in new[] { Scouting.TrackSetOut, Scouting.TrackLostTrail, Scouting.TrackFound, Scouting.TrackScoutLost, Scouting.TrackCooling, Scouting.TrackHunters })
        {
            var moment = new Moment(MomentKind.CampaignReport, 0, 3, 4) { Faction = "orc", Reason = MomentText.TrackPrefix + step, Name = "Bram", Amount = 1, AtTick = 1200 };
            MomentCard card = MomentText.For(moment, "camp", 100, Content);
            Assert.True(MomentText.IsTrack(moment));
            Assert.True(card.HasLetter, step);
            Assert.Equal(step is Scouting.TrackScoutLost or Scouting.TrackCooling, MomentText.OffersTrack(moment));
        }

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
                        foreach (string entry in arg.Value.Split('|', StringSplitOptions.RemoveEmptyEntries))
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
        PartyGoalDef goal = Content.Chief.GoalOf(null)!;
        MomentCard first = MomentText.For(new Moment(MomentKind.MilestoneReached, 0) { Name = goal.Milestones[0].Id, Reason = goal.Id, Amount = 1 }, "camp", 100, Content);
        MomentCard last = MomentText.For(new Moment(MomentKind.MilestoneReached, 0) { Name = goal.Milestones[^1].Id, Reason = goal.Id, Amount = goal.Milestones.Count },
            "camp", 100, Content);

        Assert.True(first.HasLetter);
        Assert.Equal(SealKind.Good, first.Seal);
        Assert.Equal("goal." + goal.Milestones[1].Id + ".title", first.LetterBody!.Args[4].Value);
        Assert.Equal((goal.Milestones.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), first.LetterBody.Args[3].Value);
        Assert.False(last.HasLetter);
        Assert.NotNull(last.Chronicle);
        Assert.Equal("goal." + goal.Milestones[0].Id + ".done", first.LetterTitle!.Args[0].Value);

        // Milestones reached together: the overtaken one keeps only its chronicle entry.
        MomentCard quiet = MomentText.For(new Moment(MomentKind.MilestoneReached, 0) { Name = goal.Milestones[1].Id, Reason = goal.Id, Amount = 2, Quiet = true }, "camp", 100, Content);
        Assert.Null(quiet.Herald);
        Assert.False(quiet.HasLetter);
        Assert.NotNull(quiet.Chronicle);

        MomentCard setback = MomentText.For(new Moment(MomentKind.Setback, 0) { Name = "12", Reason = "30", Amount = 2 }, "village", 100, Content);
        Assert.Equal(SealKind.Threat, setback.Seal);
        Assert.Equal(Content.Chief.Defeat.RuinDays.ToString(System.Globalization.CultureInfo.InvariantCulture), setback.LetterBody!.Args[4].Value);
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
