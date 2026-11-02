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
        foreach (MomentKind kind in Enum.GetValues<MomentKind>().Where(k => k != MomentKind.Found))
        {
            yield return new Moment(kind, 10, 3, 4) { Faction = "orc", Name = "Bram", Profession = "lumberjack", EraId = "village", Watchman = "Ann", AtTick = 900, Amount = 3 };
        }

        yield return new Moment(MomentKind.RaidWarning, 10) { Faction = "orc", Reason = "retaliation", AtTick = 50 };
        yield return new Moment(MomentKind.RaidDefeated, 10) { Faction = "orc", Fallen = ["Ann", "Bram"] };
        yield return new Moment(MomentKind.RaidRetreated, 10) { Faction = "orc", Fallen = ["Ann"], Amount = 2 };
        yield return new Moment(MomentKind.Found, 10) { Name = "gold", Amount = 40 };
        foreach (string reason in new[] { "plundered", "destroyed", "beaten", "called_off", "gone" })
        {
            yield return new Moment(MomentKind.PlayerRaidEnded, 10) { Faction = "human", Reason = reason };
        }

        foreach (EraDef era in Content.Eras)
        {
            yield return new Moment(MomentKind.EraReached, 10, 5, 5) { EraId = era.Id };
        }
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
                        foreach (string key in arg.Value.Split('|', StringSplitOptions.RemoveEmptyEntries))
                        {
                            AssertTranslated(key);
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
