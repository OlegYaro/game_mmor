namespace Game.Ui;

/// <summary>A page of the guide «Как это устроено» (UX-15).</summary>
public enum HelpTopic
{
    /// <summary>How the wanderers come: the morning roll, the terms of the chance, the gates.</summary>
    Arrivals = 0,

    /// <summary>How the storages fill: stacks, levels, the residents waiting with their loads, food days.</summary>
    Storage = 1,

    /// <summary>How the raids come: the orcs' anger, the rumour, the messenger, the bell, after the fight.</summary>
    Raids = 2,
}

/// <summary>
/// The guide «Как это устроено» (UX-15): short pages of the rules the player otherwise meets only in a refusal — the chance of a
/// wanderer, the storages, the raids. A page is a title and a few paragraphs of <c>locale/strings.csv</c>
/// (<c>ui.fx.help.&lt;id&gt;.title</c>, <c>.p1</c> … <c>.pN</c>); the chronicle shows it on its tab «Справка» under the live numbers
/// of this game. A «?» next to a reason asks for its page (<see cref="Open"/>); the chronicle listens. Plain C# (tested).
/// </summary>
public static class HelpTopics
{
    /// <summary>The prefix of the guide's words.</summary>
    public const string Prefix = "ui.fx.help.";

    /// <summary>The pages, in the order of the tab.</summary>
    public static IReadOnlyList<HelpTopic> All { get; } = [HelpTopic.Arrivals, HelpTopic.Storage, HelpTopic.Raids];

    /// <summary>Asked to show a page (a «?» was pressed).</summary>
    public static event Action<HelpTopic>? Requested;

    /// <summary>The id of a page in its keys: <c>arrivals</c>, <c>storage</c>, <c>raids</c>.</summary>
    public static string Id(HelpTopic topic) => topic switch
    {
        HelpTopic.Arrivals => "arrivals",
        HelpTopic.Storage => "storage",
        HelpTopic.Raids => "raids",
        _ => throw new ArgumentOutOfRangeException(nameof(topic), topic, null),
    };

    /// <summary>How many paragraphs a page has.</summary>
    public static int Paragraphs(HelpTopic topic) => topic switch
    {
        HelpTopic.Arrivals => 4,
        HelpTopic.Storage => 3,
        HelpTopic.Raids => 4,
        _ => 0,
    };

    /// <summary>The key of a page's title (also its name on the tab's switch).</summary>
    public static string TitleKey(HelpTopic topic) => Prefix + Id(topic) + ".title";

    /// <summary>The keys of a page's paragraphs, in order.</summary>
    public static IReadOnlyList<string> ParagraphKeys(HelpTopic topic)
    {
        string id = Id(topic);
        var keys = new string[Paragraphs(topic)];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Prefix}{id}.p{i + 1}");
        }

        return keys;
    }

    /// <summary>Every key the guide uses: the titles, the paragraphs and the words of the tab.</summary>
    public static IEnumerable<string> AllKeys()
    {
        yield return Prefix + "tab";
        yield return Prefix + "open";
        yield return Prefix + "now";
        foreach (HelpTopic topic in All)
        {
            yield return TitleKey(topic);
            foreach (string key in ParagraphKeys(topic))
            {
                yield return key;
            }
        }
    }

    /// <summary>Asks the chronicle to show <paramref name="topic"/>; false when nothing listens (no game).</summary>
    public static bool Open(HelpTopic topic)
    {
        if (Requested is not { } requested)
        {
            return false;
        }

        requested(topic);
        return true;
    }
}
