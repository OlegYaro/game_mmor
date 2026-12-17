using Core.Tests.Content;
using Game.Ui;

namespace Core.Tests.Ui;

/// <summary>
/// The guide «Как это устроено» (UX-15): three pages (the wanderers, the storages, the raids), each a title and a few paragraphs
/// that exist in both languages of <c>locale/strings.csv</c>, and a «?» reaches the chronicle only when one listens.
/// </summary>
public sealed class HelpTopicsTests
{
    [Fact]
    [Trait("Req", "FR-UI")]
    public void EveryPageHasItsTitleAndParagraphsInBothLanguages()
    {
        Dictionary<string, (string Ru, string En)> strings = ReadStrings();
        Assert.Equal(3, HelpTopics.All.Count);
        Assert.Equal(HelpTopics.All.Count, HelpTopics.All.Select(HelpTopics.Id).Distinct().Count());
        foreach (string key in HelpTopics.AllKeys())
        {
            Assert.True(key.StartsWith(HelpTopics.Prefix, StringComparison.Ordinal), key);
            Assert.True(strings.TryGetValue(key, out (string Ru, string En) text), "missing " + key);
            Assert.False(string.IsNullOrWhiteSpace(text.Ru), key);
            Assert.False(string.IsNullOrWhiteSpace(text.En), key);
            Assert.NotEqual(text.Ru, text.En);
        }

        // A page is short: a few paragraphs, none of them a wall of text.
        foreach (HelpTopic topic in HelpTopics.All)
        {
            Assert.InRange(HelpTopics.Paragraphs(topic), 2, 5);
            Assert.All(HelpTopics.ParagraphKeys(topic), key => Assert.InRange(strings[key].Ru.Length, 40, 400));
        }

        Assert.Equal("ui.fx.help.storage.p2", HelpTopics.ParagraphKeys(HelpTopic.Storage)[1]);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void AQuestionMarkReachesTheChronicleOnlyWhenOneListens()
    {
        Assert.False(HelpTopics.Open(HelpTopic.Raids));
        List<HelpTopic> asked = [];
        void Listen(HelpTopic topic) => asked.Add(topic);
        HelpTopics.Requested += Listen;
        try
        {
            Assert.True(HelpTopics.Open(HelpTopic.Raids));
            Assert.True(HelpTopics.Open(HelpTopic.Storage));
        }
        finally
        {
            HelpTopics.Requested -= Listen;
        }

        Assert.Equal([HelpTopic.Raids, HelpTopic.Storage], asked);
        Assert.False(HelpTopics.Open(HelpTopic.Arrivals));
    }

    // key,ru,en with the CSV quoting of the file (a field in quotes may hold commas; "" is a quote).
    private static Dictionary<string, (string Ru, string En)> ReadStrings()
    {
        var strings = new Dictionary<string, (string Ru, string En)>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(Path.Combine(TestPaths.Locale, "strings.csv")))
        {
            if (!line.StartsWith(HelpTopics.Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            List<string> fields = Fields(line);
            if (fields.Count >= 3)
            {
                strings[fields[0]] = (fields[1], fields[2]);
            }
        }

        return strings;
    }

    private static List<string> Fields(string line)
    {
        List<string> fields = [];
        var field = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted && c == '"' && i + 1 < line.Length && line[i + 1] == '"')
            {
                field.Append('"');
                i++;
            }
            else if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ',' && !quoted)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        fields.Add(field.ToString());
        return fields;
    }
}
