namespace Game.Ui;

/// <summary>One message of the <see cref="NewsFeed"/>.</summary>
public sealed class NewsItem
{
    internal NewsItem(string key, NewsLevel level, double seconds, long order)
    {
        Key = key;
        Level = level;
        Total = seconds;
        Left = seconds;
        Order = order;
    }

    /// <summary>The translation key (or the ready text) of the message.</summary>
    public string Key { get; }

    /// <summary>How loud it is.</summary>
    public NewsLevel Level { get; }

    /// <summary>How many times it came («×N» from 2).</summary>
    public int Times { get; internal set; } = 1;

    /// <summary>Seconds it still stays.</summary>
    public double Left { get; internal set; }

    /// <summary>Seconds it stays in all (a repeat starts them again).</summary>
    public double Total { get; }

    /// <summary>Counter of arrival: a smaller one came earlier.</summary>
    public long Order { get; internal set; }
}

/// <summary>
/// The news feed without the screen (iteration 2, В8, 04_ui_design.md §B9): what is shown, for how long, how repeats merge and what
/// goes when there are too many. A message of the same key that comes again soon is merged into the one shown («×N», its time starts
/// again); more than <see cref="NewsTiming.MaxShown"/> drops the oldest of the quietest level, so a critical message is never
/// pushed out by plain news. While the feed is folded (a window covers it) messages still arrive and age, and the feed counts how
/// many came, for the counter that stands in for it.
/// </summary>
public sealed class NewsFeed(NewsFile file)
{
    private readonly List<NewsItem> _items = [];
    private long _order;

    /// <summary>The messages, oldest first.</summary>
    public IReadOnlyList<NewsItem> Items => _items;

    /// <summary>True while a window covers the feed: the screen shows <see cref="Missed"/> instead of the messages.</summary>
    public bool Folded { get; private set; }

    /// <summary>Messages that came while the feed was folded (repeats count too); zero once it is open again.</summary>
    public int Missed { get; private set; }

    /// <summary>Messages dropped for want of room since the start (tests).</summary>
    public int Pushed { get; private set; }

    /// <summary>The data the feed follows.</summary>
    public NewsFile File { get; } = file;

    /// <summary>
    /// Adds the message <paramref name="key"/> (the level comes from the data unless <paramref name="level"/> is given). Returns the
    /// item shown for it: a new one, or the earlier one with its counter raised.
    /// </summary>
    public NewsItem Add(string key, NewsLevel? level = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (Folded)
        {
            Missed++;
        }

        NewsLevel kind = level ?? File.LevelOf(key);
        foreach (NewsItem item in _items)
        {
            // An equal message that is still on the screen counts again instead of standing twice.
            if (item.Key == key && item.Level == kind)
            {
                item.Times++;
                item.Left = item.Total;
                item.Order = ++_order;
                _items.Sort(static (a, b) => a.Order.CompareTo(b.Order));
                return item;
            }
        }

        var added = new NewsItem(key, kind, File.SecondsOf(kind), ++_order);
        _items.Add(added);
        while (_items.Count > File.Timing.MaxShown)
        {
            NewsItem quietest = _items.Where(i => !ReferenceEquals(i, added)).OrderBy(i => (int)i.Level).ThenBy(i => i.Order).First();
            _items.Remove(quietest);
            Pushed++;
        }

        return added;
    }

    /// <summary>Lets <paramref name="seconds"/> pass; returns true when a message left the feed.</summary>
    public bool Advance(double seconds)
    {
        bool left = false;
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            _items[i].Left -= seconds;
            if (_items[i].Left <= 0)
            {
                _items.RemoveAt(i);
                left = true;
            }
        }

        return left;
    }

    /// <summary>Folds or opens the feed; opening clears <see cref="Missed"/>. Returns true when the state changed.</summary>
    public bool SetFolded(bool folded)
    {
        if (folded == Folded)
        {
            return false;
        }

        Folded = folded;
        if (!folded)
        {
            Missed = 0;
        }

        return true;
    }

    /// <summary>The share (0 to 1) of its last <see cref="NewsTiming.FadeSeconds"/> that <paramref name="item"/> has left: 1 while it is fully there.</summary>
    public double Opacity(NewsItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Math.Clamp(item.Left / File.Timing.FadeSeconds, 0, 1);
    }

    /// <summary>Drops every message.</summary>
    public void Clear()
    {
        _items.Clear();
        Missed = 0;
    }

    /// <summary>
    /// The order of the column (step 2 wave 2.6c, UX-17): the critical messages pinned on top, then the important, then the plain news,
    /// each oldest first. Of the plain news the newest <see cref="NewsTiming.NewsShown"/> stand, the older fold into one line
    /// (<see cref="NewsColumn.Folded"/>) unless <paramref name="expanded"/> opens them.
    /// </summary>
    public NewsColumn Arrange(bool expanded)
    {
        NewsItem[] plain = [.. _items.Where(i => i.Level == NewsLevel.News).OrderBy(i => i.Order)];
        int folded = expanded ? 0 : Math.Max(0, plain.Length - File.Timing.NewsShown);
        return new NewsColumn(
            [.. _items.Where(i => i.Level == NewsLevel.Critical).OrderBy(i => i.Order)],
            [.. _items.Where(i => i.Level == NewsLevel.Important).OrderBy(i => i.Order)],
            plain[folded..],
            plain[..folded]);
    }

    /// <summary>True when the plain news is more than the column shows unfolded (its line «Ещё сведений» is there).</summary>
    public bool CanFold => _items.Count(i => i.Level == NewsLevel.News) > File.Timing.NewsShown;
}

/// <summary>The messages of the news column in their places (<see cref="NewsFeed.Arrange"/>).</summary>
/// <param name="Pinned">The critical messages, pinned on top.</param>
/// <param name="Important">The important messages under them.</param>
/// <param name="Plain">The plain news that stands.</param>
/// <param name="Folded">The older plain news folded into the line «Ещё сведений: N».</param>
public sealed record NewsColumn(IReadOnlyList<NewsItem> Pinned, IReadOnlyList<NewsItem> Important, IReadOnlyList<NewsItem> Plain, IReadOnlyList<NewsItem> Folded);
