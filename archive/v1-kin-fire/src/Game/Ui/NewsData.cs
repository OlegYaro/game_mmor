using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Ui;

// The levels of the news feed (iteration 2, В8, 04_ui_design.md §B9): data/ui/news.json, schema data/schema/ui_news.schema.json
// (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the schema and the tests read the data
// through it. Presentation, not content, so the file is not in the content hash (like data/ui/cinema.json, ADR 0019).

/// <summary>How loud a piece of news is; the numbers are those of <c>Game.Ui.Kit.NoticeLevel</c>.</summary>
public enum NewsLevel
{
    /// <summary>A newcomer, a squad formed, the storage nearly full: the feed on the right, gone in seconds.</summary>
    News = 0,

    /// <summary>A caravan, a captive, a workshop standing long: stays longer, a frame of its own.</summary>
    Important = 1,

    /// <summary>A raid, a lost save, the hero down: stays until it is read.</summary>
    Critical = 2,
}

/// <summary>The file <c>data/ui/news.json</c>: how long each level stays, how many fit, which key is which level.</summary>
/// <param name="Timing">Seconds and counts of the feed.</param>
/// <param name="Icons">The icon of each level: an id of the <c>states</c> section of <c>data/ui/icons.json</c>, by level name.</param>
/// <param name="Rules">The level of a message by the start of its translation key; the longest matching prefix wins, a key without a rule is plain news.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record NewsFile(
    NewsTiming Timing,
    IReadOnlyDictionary<string, string> Icons,
    IReadOnlyList<NewsRule> Rules,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "news.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_news.schema.json";

    /// <summary>Reads the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static NewsFile Parse(string json) => AudioJson.Read<NewsFile>(json, FileName);

    /// <summary>The level of message <paramref name="key"/>: that of the longest rule prefix it starts with, else <see cref="NewsLevel.News"/>.</summary>
    public NewsLevel LevelOf(string key) => RuleOf(key)?.Level ?? NewsLevel.News;

    /// <summary>
    /// The icon of message <paramref name="key"/> shown at <paramref name="level"/> (UX-16): the icon of its rule when the rule names one
    /// (the check only for good news), else that of the level. Empty when neither has one.
    /// </summary>
    public string IconOf(string key, NewsLevel level) =>
        RuleOf(key)?.Icon ?? Icons.GetValueOrDefault(level.ToString().ToLowerInvariant()) ?? string.Empty;

    // The rule with the longest prefix that key starts with, or null.
    private NewsRule? RuleOf(string key)
    {
        NewsRule? best = null;
        foreach (NewsRule rule in Rules)
        {
            if (key.StartsWith(rule.Prefix, StringComparison.Ordinal) && (best is null || rule.Prefix.Length > best.Prefix.Length))
            {
                best = rule;
            }
        }

        return best;
    }

    /// <summary>The seconds a message of <paramref name="level"/> stays.</summary>
    public double SecondsOf(NewsLevel level) => level switch
    {
        NewsLevel.Critical => Timing.CriticalSeconds,
        NewsLevel.Important => Timing.ImportantSeconds,
        _ => Timing.NewsSeconds,
    };
}

/// <summary>Seconds and counts of the news feed.</summary>
/// <param name="NewsSeconds">How long plain news stays.</param>
/// <param name="ImportantSeconds">How long important news stays.</param>
/// <param name="CriticalSeconds">How long critical news stays.</param>
/// <param name="FadeSeconds">The fade at the end of a message.</param>
/// <param name="MaxShown">Most messages in the feed at once (the oldest plain news goes first).</param>
/// <param name="NewsShown">
/// Plain news the column shows unfolded (step 2 wave 2.6c, UX-17): the newest of them; the older fold into one line «Ещё сведений: N».
/// </param>
public sealed record NewsTiming(
    [property: Range(1, 60)] int NewsSeconds,
    [property: Range(1, 60)] int ImportantSeconds,
    [property: Range(1, 120)] int CriticalSeconds,
    [property: Range(0.1, 3.0)] double FadeSeconds,
    [property: Range(1, 8)] int MaxShown,
    [property: Range(1, 8)] int NewsShown);

/// <summary>One rule of <see cref="NewsFile.Rules"/>.</summary>
/// <param name="Prefix">The start of a translation key (<c>event.combat.alarm_on</c>, <c>ui.toast.</c>).</param>
/// <param name="Level">The level of the messages it matches.</param>
/// <param name="Icon">Optional icon of the messages it matches (an id of the <c>states</c> section of <c>data/ui/icons.json</c>), in place of the level's: the check for good news (UX-16).</param>
public sealed record NewsRule(
    [property: RegularExpression("^[a-z][a-z0-9_.]*$")] string Prefix,
    NewsLevel Level,
    [property: RegularExpression("^[a-z][a-z0-9_]*$")] string? Icon = null);
