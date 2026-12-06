using System.Text.Json;
using Game.Ui;
using Core.Tests.Content;

namespace Core.Tests.Ui;

/// <summary>The news feed of iteration 2 (В8, 04_ui_design.md §B9): the levels from <c>data/ui/news.json</c>, the «×N» merge, the cap and the fold.</summary>
public sealed class NewsFeedTests
{
    private static NewsFile File { get; } = NewsFile.Parse(System.IO.File.ReadAllText(Path.Combine(TestPaths.Data, NewsFile.Folder, NewsFile.FileName)));

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void TheDataFileIsValidAndItsIconsAndLevelsAreKnown()
    {
        string icons = System.IO.File.ReadAllText(Path.Combine(TestPaths.Data, IconsFile.Folder, IconsFile.FileName));
        IconsFile map = IconsFile.Parse(icons);
        foreach (NewsLevel level in Enum.GetValues<NewsLevel>())
        {
            Assert.True(File.Icons.TryGetValue(level.ToString().ToLowerInvariant(), out string? icon), $"no icon for {level}");
            Assert.True(map.States.ContainsKey(icon!), $"icon '{icon}' of {level} is not a state of icons.json");
        }

        Assert.True(File.Timing.NewsSeconds < File.Timing.ImportantSeconds && File.Timing.ImportantSeconds < File.Timing.CriticalSeconds);
        Assert.Equal(6, File.Timing.MaxShown);
        Assert.InRange(File.Timing.NewsShown, 1, File.Timing.MaxShown - 1);
        Assert.True(File.Rules.Select(r => r.Prefix).Distinct().Count() == File.Rules.Count, "a prefix is listed twice");
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void EveryRuleNamesTranslatedMessagesAndTheLongestPrefixWins()
    {
        string[] keys = System.IO.File.ReadLines(Path.Combine(TestPaths.Root, "locale", "strings.csv")).Select(l => l.Split(',')[0]).ToArray();
        foreach (NewsRule rule in File.Rules)
        {
            Assert.Contains(keys, k => k.StartsWith(rule.Prefix, StringComparison.Ordinal));
        }

        Assert.Equal(NewsLevel.Critical, File.LevelOf("event.combat.alarm_on"));
        Assert.Equal(NewsLevel.Critical, File.LevelOf("ui.toast.load_version"));
        Assert.Equal(NewsLevel.Important, File.LevelOf("ui.residents.toast.food_shortage"));
        Assert.Equal(NewsLevel.News, File.LevelOf("ui.residents.toast.arrived"));
        Assert.Equal(NewsLevel.News, File.LevelOf("Ready text that is no key"));
        var nested = File with { Rules = [new NewsRule("ui.", NewsLevel.Important), new NewsRule("ui.toast.", NewsLevel.Critical)] };
        Assert.Equal(NewsLevel.Critical, nested.LevelOf("ui.toast.saved"));
        Assert.Equal(NewsLevel.Important, nested.LevelOf("ui.other"));
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void OnlyGoodNewsCarriesTheCheckAndEveryRuleIconIsKnown()
    {
        IconsFile map = IconsFile.Parse(System.IO.File.ReadAllText(Path.Combine(TestPaths.Data, IconsFile.Folder, IconsFile.FileName)));
        Assert.All(File.Rules.Where(r => r.Icon is not null), r => Assert.True(map.States.ContainsKey(r.Icon!), $"icon '{r.Icon}' of {r.Prefix} is not a state"));

        // UX-16: plain news no longer wears the check; it belongs to good news only, and bad news is never plain.
        Assert.NotEqual("check", File.IconOf("Ready text that is no key", NewsLevel.News));
        Assert.NotEqual("check", File.IconOf("ui.residents.toast.autumn", NewsLevel.News));
        Assert.Equal("check", File.IconOf("event.faction.raid_defeated", File.LevelOf("event.faction.raid_defeated")));
        Assert.Equal("check", File.IconOf("ui.toast.saved", File.LevelOf("ui.toast.saved")));
        Assert.Equal("lock", File.IconOf("event.trade.refused.no_gold", File.LevelOf("event.trade.refused.no_gold")));
        Assert.All(File.Rules.Where(r => r.Icon == "check"), r => Assert.Equal(NewsLevel.News, r.Level));
        foreach (string bad in new[]
        {
            "event.faction.raid_warning", "event.faction.raid_arrived", "event.faction.player_raid_ended.beaten",
            "event.faction.player_raid_ended.losses", "event.travel.interrupted.raid", "ui.poi.toast.lost",
            "ui.res.storage.toast_full", "ui.residents.toast.food_low",
        })
        {
            Assert.NotEqual(NewsLevel.News, File.LevelOf(bad));
            Assert.NotEqual("check", File.IconOf(bad, File.LevelOf(bad)));
        }
    }

    [Fact]
    public void ASchemaViolationIsRefused()
    {
        string json = System.IO.File.ReadAllText(Path.Combine(TestPaths.Data, NewsFile.Folder, NewsFile.FileName)).Replace("\"maxShown\": 6", "\"maxShown\": 99", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => NewsFile.Parse(json));
        Assert.ThrowsAny<JsonException>(() => NewsFile.Parse("""{"timing": {}}"""));
    }

    [Fact]
    public void TheSameMessageIsMergedIntoOneWithACounterAndItsTimeStartsAgain()
    {
        var feed = new NewsFeed(File);
        NewsItem first = feed.Add("ui.residents.toast.arrived");
        feed.Advance(3);
        NewsItem again = feed.Add("ui.residents.toast.arrived");
        NewsItem third = feed.Add("ui.residents.toast.arrived");
        Assert.Same(first, again);
        Assert.Same(first, third);
        Assert.Single(feed.Items);
        Assert.Equal(3, first.Times);
        Assert.Equal(first.Total, first.Left);
        Assert.False(feed.Advance(first.Total - 0.5));
        Assert.True(feed.Advance(1));
        Assert.Empty(feed.Items);
    }

    [Fact]
    public void LevelsStayForTheirOwnTime()
    {
        var feed = new NewsFeed(File);
        feed.Add("ui.residents.toast.arrived");
        feed.Add("ui.residents.toast.food_shortage");
        feed.Add("event.combat.alarm_on");
        feed.Advance(File.Timing.NewsSeconds + 0.1);
        Assert.Equal([NewsLevel.Important, NewsLevel.Critical], feed.Items.Select(i => i.Level).ToArray());
        feed.Advance(File.Timing.ImportantSeconds - File.Timing.NewsSeconds);
        Assert.Equal([NewsLevel.Critical], feed.Items.Select(i => i.Level).ToArray());
        feed.Advance(File.Timing.CriticalSeconds);
        Assert.Empty(feed.Items);
    }

    [Fact]
    public void TooManyMessagesPushOutTheQuietestOldestAndNeverTheNewOne()
    {
        var feed = new NewsFeed(File with { Timing = File.Timing with { MaxShown = 3 } });
        feed.Add("event.combat.alarm_on");
        feed.Add("ui.toast.saved");
        feed.Add("ui.residents.toast.arrived");
        feed.Add("ui.residents.toast.food_shortage");
        Assert.Equal(3, feed.Items.Count);
        Assert.DoesNotContain(feed.Items, i => i.Key == "ui.toast.saved");
        Assert.Equal(1, feed.Pushed);
        feed.Add("ui.hint.something");
        Assert.Contains(feed.Items, i => i.Key == "ui.hint.something");
        Assert.Contains(feed.Items, i => i.Key == "event.combat.alarm_on");
    }

    // Step 2 wave 2.6c (UX-17): the column pins the critical on top, then the important, then the plain news; of the plain the newest
    // stand and the older fold into «Ещё сведений: N», which opens them all.
    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void TheColumnPinsTheDangerOnTopAndFoldsTheOlderSmallNews()
    {
        var feed = new NewsFeed(File with { Timing = File.Timing with { MaxShown = 6, NewsShown = 1 } });
        feed.Add("ui.toast.saved");
        feed.Add("ui.residents.toast.arrived");
        Assert.True(feed.CanFold);
        feed.Add("ui.residents.toast.food_shortage");
        feed.Add("event.trade.bought.x");
        feed.Add("event.combat.alarm_on");

        NewsColumn column = feed.Arrange(expanded: false);
        Assert.Equal(["event.combat.alarm_on"], column.Pinned.Select(i => i.Key));
        Assert.Equal(["ui.residents.toast.food_shortage"], column.Important.Select(i => i.Key));
        Assert.Equal(["event.trade.bought.x"], column.Plain.Select(i => i.Key));
        Assert.Equal(["ui.toast.saved", "ui.residents.toast.arrived"], column.Folded.Select(i => i.Key));

        NewsColumn open = feed.Arrange(expanded: true);
        Assert.Empty(open.Folded);
        Assert.Equal(["ui.toast.saved", "ui.residents.toast.arrived", "event.trade.bought.x"], open.Plain.Select(i => i.Key));

        // A repeat is news again: it moves to the newest place and stands, the one shown before folds.
        feed.Add("ui.toast.saved");
        Assert.Equal(["ui.toast.saved"], feed.Arrange(expanded: false).Plain.Select(i => i.Key));

        // Without more small news than stands there is nothing to fold.
        feed.Advance(File.Timing.NewsSeconds + 0.1);
        Assert.False(feed.CanFold);
        Assert.Empty(feed.Arrange(expanded: false).Folded);
        Assert.Equal(["event.combat.alarm_on"], feed.Arrange(expanded: false).Pinned.Select(i => i.Key));
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void TheMorningSummaryIsImportantAndItsWordsAreThere()
    {
        // MorningNews.Key (a Godot node, not compiled here).
        string morning = "ui.news.morning";
        Assert.Equal(NewsLevel.Important, File.LevelOf(morning));
        Assert.NotEqual("check", File.IconOf(morning, NewsLevel.Important));
        string[] keys = System.IO.File.ReadLines(Path.Combine(TestPaths.Root, "locale", "strings.csv")).Select(l => l.Split(',')[0]).ToArray();
        Assert.Contains(morning, keys);
        Assert.Contains(morning + ".short", keys);
    }

    [Fact]
    public void AFoldedFeedCountsWhatComesAndOpensClean()
    {
        var feed = new NewsFeed(File);
        Assert.True(feed.SetFolded(true));
        Assert.False(feed.SetFolded(true));
        feed.Add("ui.toast.saved");
        feed.Add("ui.toast.saved");
        Assert.Equal(2, feed.Missed);
        Assert.Single(feed.Items);
        Assert.True(feed.SetFolded(false));
        Assert.Equal(0, feed.Missed);
    }

    [Fact]
    public void TheFadeIsFullUntilTheLastMoment()
    {
        var feed = new NewsFeed(File);
        NewsItem item = feed.Add("ui.toast.saved");
        Assert.Equal(1, feed.Opacity(item));
        feed.Advance(item.Total - (File.Timing.FadeSeconds / 2));
        Assert.InRange(feed.Opacity(item), 0.45, 0.55);
    }
}
