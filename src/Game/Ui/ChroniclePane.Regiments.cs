using System.Globalization;
using System.Text;
using Core.Combat;
using Game.Cinema;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The tab «Полки» of the chronicle (concept rework step 4, wave 4.18, A3-28): a page per regiment of the player — its name (the player's, else its
/// title's, else its number), its banner with the title's mark and stars, its fighters, battles and kills, its title and how it was earned, a lost
/// banner, the chronicle's lines about it and its fallen by name; a field renames it through <see cref="RegimentNames"/> (no command).
/// </summary>
public partial class ChroniclePane
{
    /// <summary>Tab «Полки» (step 4, wave 4.18).</summary>
    public const int RegimentsTab = 4;

    private VBoxContainer _regimentsPage = null!;
    private VBoxContainer _regiments = null!;
    private Label _noRegiments = null!;
    private string _regimentsShown = string.Empty;

    /// <summary>The names the player gave the regiments; set by the director.</summary>
    public RegimentNames? Names { get; set; }

    /// <summary>The regiments' pages shown (smoke tests and the screenshots).</summary>
    public int ShownRegiments { get; private set; }

    /// <summary>The words of the regiments' pages shown, one page per paragraph (smoke tests).</summary>
    public string RegimentsText
    {
        get
        {
            var text = new StringBuilder();
            foreach (Node page in _regiments.GetChildren())
            {
                foreach (Label label in page.FindChildren("*", nameof(Label), true, false).OfType<Label>())
                {
                    text.Append(label.Text).Append('\n');
                }

                text.Append('\n');
            }

            return text.ToString();
        }
    }

    private void BuildRegiments()
    {
        _regimentsPage = Page("RegimentsPage", out VBoxContainer regiments, paper: true);
        _noRegiments = UiTheme.Label("ui.regiment.none", UiTheme.Muted);
        _noRegiments.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        regiments.AddChild(_noRegiments);
        _regiments = new VBoxContainer { Name = "Regiments", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        regiments.AddChild(_regiments);
    }

    // The pages, rebuilt when a regiment, a name, the chronicle or the language changed.
    private void UpdateRegiments(SimulationHost host, bool language)
    {
        if (host.Simulation is not { World: { } world } sim)
        {
            return;
        }

        List<IGrouping<int, SquadRecord>> regiments = [.. world.Combat.Squads.Where(Regiments.IsRegiment).GroupBy(s => s.RegimentId).OrderBy(g => g.Key)];
        var signature = new StringBuilder();
        foreach (IGrouping<int, SquadRecord> regiment in regiments)
        {
            foreach (SquadRecord s in regiment)
            {
                signature.Append(s.Id).Append(':').Append(s.Members.Count).Append(':').Append(s.Stars).Append(':').Append(s.Battles).Append(':').Append(s.Kills)
                    .Append(':').Append(s.Title).Append(':').Append(s.BannerLost).Append(';');
            }

            signature.Append(Names?.NameOf(regiment.Key)).Append('|');
        }

        signature.Append(Book?.Entries.Count ?? 0);
        string now = signature.ToString();
        if (!language && string.Equals(now, _regimentsShown, StringComparison.Ordinal))
        {
            return;
        }

        _regimentsShown = now;
        Clear(_regiments);
        foreach (IGrouping<int, SquadRecord> regiment in regiments)
        {
            _regiments.AddChild(RegimentPage(sim, regiment.Key, [.. regiment]));
        }

        ShownRegiments = regiments.Count;
        _noRegiments.Visible = regiments.Count == 0;
    }

    /// <summary>
    /// The name a regiment is shown by: the player's, else its title's (each with its number «· №N»), else «Полк №N» by the banner's number
    /// <paramref name="number"/> (the hotkey strip's, when it has one).
    /// </summary>
    public string RegimentName(Core.Sim.Simulation sim, int regiment, string? title, int number = 0)
    {
        ArgumentNullException.ThrowIfNull(sim);
        string suffix = "  · №" + regiment.ToString(CultureInfo.InvariantCulture);
        return Names?.NameOf(regiment) is { } given ? given + suffix
            : title is not null ? Tr("ui.regiment.title." + title) + suffix
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.unnamed"), number > 0 ? number : regiment);
    }

    // One regiment's page (its squads: the regiment and its detachments).
    private Control RegimentPage(Core.Sim.Simulation sim, int id, SquadRecord[] squads)
    {
        SquadRecord main = squads.FirstOrDefault(s => s.Id == id) ?? squads[0];
        string? title = squads.Select(s => s.Title).FirstOrDefault(t => t is not null);
        bool lost = squads.Any(s => s.BannerLost);
        int fighters = squads.Sum(s => s.Members.Count);
        var panel = new KitPanel("Regiment", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        panel.AddChild(column);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        string icon = title is not null ? Regiments.TitleOf(sim, main with { Title = title })?.Icon ?? string.Empty : string.Empty;
        var banner = new SquadBanner(main.Number > 0 ? main.Number : 1, fighters, SquadPresence.None, 1f, main.StartCount, main.Stars, icon, lost)
        {
            Name = "RegimentBanner",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        head.AddChild(banner);
        column.AddChild(head);

        Label name = UiTheme.Label(RegimentName(sim, id, title, main.Number), UiTheme.Strong);
        name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(name);
        AddLine(column, string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.record"), fighters, main.Battles, squads.Sum(s => s.Kills),
            main.Stars > 0 ? SquadBanner.StarsText(main.Stars) : Tr("ui.regiment.no_stars")));
        int hunt = Regiments.Rules(sim)?.Hunt?.Count ?? 0;
        AddLine(column, title is not null
            ? string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.titled"), Tr("ui.regiment.title." + title),
                string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.title." + title + ".how"), hunt))
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.no_title"), hunt));
        if (lost)
        {
            AddLine(column, string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.banner_lost"), (Regiments.Rules(sim)?.LostBannerMoralePermille ?? 0) / 10), UiTheme.Muted);
        }

        // The chronicle about it: its title and lost banners by date, then its fallen by name.
        string number = id.ToString(CultureInfo.InvariantCulture);
        var fallen = new List<string>();
        foreach (ChronicleEntry entry in Book?.Entries ?? [])
        {
            if (entry.Line.Args.Count == 0 || entry.Line.Args[^1].Value != number)
            {
                continue;
            }

            if (entry.Line.Key == "chronicle.regiment_fallen")
            {
                fallen.Add(entry.Line.Args[0].Value);
            }
            else if (entry.Line.Key is "chronicle.regiment_titled" or "chronicle.regiment_banner_lost")
            {
                AddLine(column, LineText.Date(entry.Year, entry.Season, entry.DayOfSeason) + ". " + LineText.Of(entry.Line), UiTheme.Muted);
            }
        }

        AddLine(column, fallen.Count > 0 ? string.Format(CultureInfo.InvariantCulture, Tr("ui.regiment.fallen"), string.Join(", ", fallen)) : Tr("ui.regiment.fallen_none"));

        // The player's name for it: a field and «Назвать» (empty gives the title's name back).
        var rename = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        var field = new LineEdit
        {
            Name = "RegimentNameField",
            Text = Names?.NameOf(id) ?? string.Empty,
            PlaceholderText = Tr("ui.regiment.rename_hint"),
            MaxLength = RegimentNames.MaxLength,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        rename.AddChild(field);
        var give = new KitButton("RegimentRename", ButtonKind.Ghost, "ui.regiment.rename");
        give.Pressed += () => Names?.Rename(id, field.Text);
        field.TextSubmitted += text => Names?.Rename(id, text);
        rename.AddChild(give);
        column.AddChild(rename);
        return panel;
    }

    private static void AddLine(VBoxContainer column, string text, string? style = null)
    {
        Label line = style is null ? UiTheme.Label(text) : UiTheme.Label(text, style);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(line);
    }
}
