using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Sim;
using Game.Ui.Kit;
using Game.Ui.Scenes;
using Godot;

namespace Game.Ui;

/// <summary>
/// The hover card of a building on the build shelf and the build ring (UI v2 wave 6, CONTROLS §2 and §4.5, mockup 03_build): the one
/// skeleton of the cards — the name centred, a line under it («Еда · 2×2 клетки · стройка 10 с»), the looped scene of a building site
/// rising from the ground (the construct scene of <see cref="SceneView"/>, its progress running from 0 to 100 % and holding), what it
/// gives, what it needs (each price with what the stores hold, each requirement of its first level, met ones with a tick, missing ones
/// red), and a muted footer («Построено: 1 · Клик: поставить»). It ignores the mouse: it only shows. The owner fills it with
/// <see cref="Show"/> and places it.
/// </summary>
public partial class BuildTipCard : PanelContainer
{
    // The site rises in steps of 5 % every quarter of a second, then stands finished for a second (a loop of about 6 s).
    private const double StepSeconds = 0.25;
    private const int HoldSteps = 4;

    private Label _title = null!;
    private Label _subtitle = null!;
    private SceneView _scene = null!;
    private Label _description = null!;
    private Label _gives = null!;
    private VBoxContainer _needs = null!;
    private Label _footer = null!;
    private string _key = string.Empty;
    private double _time;

    /// <summary>The building shown, or null.</summary>
    public string? BuildingId { get; private set; }

    /// <summary>The description as shown (smoke tests read it).</summary>
    public string DescriptionText => _description.Text;

    /// <summary>The lines of «Нужно» as shown, each «✓ text» or «✗ text» (smoke tests read them).</summary>
    public IReadOnlyList<string> NeedLines { get; private set; } = [];

    /// <summary>The construction scene of the card.</summary>
    public SceneView Scene => _scene;

    /// <summary>The width of the card's body (the scene is three art pixels per pixel of it).</summary>
    public static int BodyWidth => SceneArt.Width * 3;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.WindowPanel;
        Visible = false;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, CustomMinimumSize = new Vector2(BodyWidth, 0) };
        AddChild(column);
        _title = UiTheme.Label(string.Empty, UiTheme.Heading, HorizontalAlignment.Center);
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _subtitle = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        _subtitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _scene = new SceneView { Name = "Scene", CustomMinimumSize = new Vector2(BodyWidth, SceneArt.Height * 3) };
        _description = UiTheme.Label(string.Empty, UiTheme.Muted);
        _description.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _description.MaxLinesVisible = 2;
        _description.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _description.CustomMinimumSize = new Vector2(BodyWidth, 0);
        var givesRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label givesCaps = UiTheme.Label("ui.build.tip.gives", UiTheme.CapsLabel);
        givesCaps.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _gives = UiTheme.Label(string.Empty);
        _gives.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _gives.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _gives.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _gives.CustomMinimumSize = new Vector2(BodyWidth - Tok.IconXl - Tok.SpaceS, 0);
        givesRow.AddChild(givesCaps);
        givesRow.AddChild(_gives);
        _needs = new VBoxContainer { Name = "Needs", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _footer = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        _footer.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(_title);
        column.AddChild(_subtitle);
        column.AddChild(_scene);
        column.AddChild(_description);
        column.AddChild(givesRow);
        column.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        column.AddChild(UiTheme.Label("ui.build.tip.needs", UiTheme.CapsLabel));
        column.AddChild(_needs);
        column.AddChild(_footer);
    }

    /// <summary>
    /// Shows building <paramref name="def"/> of tab <paramref name="tabKey"/> (a translation key): <paramref name="reason"/> is why it
    /// cannot be placed now (empty when it can), <paramref name="rotation"/> the quarter turns asked for (the footprint's size follows).
    /// </summary>
    public void Show(Simulation sim, BuildingDef def, string tabKey, string reason, int rotation = 0)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        BuildingLevelDef first = def.Levels[0];
        int owned = Construction.CountOwned(sim, def.Id);
        long[] have = [.. first.Cost.Select(c => sim.Content.TryGetId(c.Item, out DefId item) ? (long)Construction.CountAvailable(sim, item) : 0)];
        string key = string.Join('|', def.Id, tabKey, reason, rotation, owned, string.Join(',', have), TranslationServer.GetLocale(), UiTheme.Style);
        bool changed = key != _key || BuildingId != def.Id;
        if (BuildingId != def.Id)
        {
            _time = 0;
            _scene.Show("construct", "progress", 0);
        }

        BuildingId = def.Id;
        Visible = true;
        if (!changed)
        {
            return;
        }

        _key = key;
        (int w, int h) = rotation % 2 == 1 ? (def.Footprint.Height, def.Footprint.Width) : (def.Footprint.Width, def.Footprint.Height);
        _title.Text = Tr(BuildingText.NameKey(def.Id));
        _subtitle.Text = BuildingText.Format(this, "ui.build.tip.subtitle", Tr(tabKey), BuildingText.SizeText(w, h),
            BuildingText.Seconds(sim.Content, first.BuildTicks));
        string descKey = BuildingText.DescKey(def.Id);
        string desc = Tr(descKey);
        _description.Text = desc == descKey ? string.Empty : desc;
        _description.Visible = _description.Text.Length > 0;
        string gives = BuildingText.Gives(this, sim.Content, def);
        _gives.Text = gives == "-" ? Tr("ui.build.details.none") : gives;
        ShowNeeds(sim, first, have, reason);
        _footer.Text = reason.Length > 0
            ? BuildingText.Format(this, "ui.build.tip.footer_locked", owned)
            : BuildingText.Format(this, "ui.build.tip.footer", owned);
        ResetSize();
    }

    /// <summary>Hides the card.</summary>
    public void HideCard()
    {
        Visible = false;
        BuildingId = null;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _time += delta;
        int steps = (100 / 5) + 1 + HoldSteps;
        int step = (int)(_time / StepSeconds) % steps;
        _scene.Show("construct", "progress", Math.Min(100, step * 5));
    }

    // The prices with what the stores hold, the requirements of the first level, and the reason that holds it back beyond them.
    private void ShowNeeds(Simulation sim, BuildingLevelDef level, long[] have, string reason)
    {
        foreach (Node child in _needs.GetChildren())
        {
            _needs.RemoveChild(child);
            child.QueueFree();
        }

        var lines = new List<string>();
        for (int i = 0; i < level.Cost.Count; i++)
        {
            ItemAmountDef cost = level.Cost[i];
            bool met = have[i] >= cost.Count;
            string text = BuildingText.ItemName(this, sim.Content, cost.Item) + " " + cost.Count.ToString(CultureInfo.InvariantCulture);
            AddLine(met, text, BuildingText.Format(this, "ui.build.tip.have", have[i]), BuildIcons.Item(sim.Content, cost.Item));
            lines.Add((met ? "✓ " : "✗ ") + text);
        }

        bool anyRequirement = false;
        foreach (RequirementDef requirement in level.Requirements)
        {
            bool met = Construction.FirstUnmetRequirement(sim, level with { Requirements = [requirement] }) is null;
            string text = BuildingText.RequirementName(this, sim.Content, requirement);
            AddLine(met, text, string.Empty, null);
            lines.Add((met ? "✓ " : "✗ ") + text);
            anyRequirement |= !met;
        }

        // A reason none of the lines above names (the center first, the era's limit): one red line of its own.
        bool named = anyRequirement || level.Cost.Select((c, i) => have[i] < c.Count).Any(s => s);
        if (reason.Length > 0 && !named)
        {
            AddLine(false, reason, string.Empty, null);
            lines.Add("✗ " + reason);
        }

        if (lines.Count == 0)
        {
            _needs.AddChild(UiTheme.Label("ui.build.details.free", UiTheme.Muted));
        }

        NeedLines = lines;
    }

    private void AddLine(bool met, string text, string right, Texture2D? icon)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var mark = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Texture = BuildIcons.State(met ? "check" : "alert"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        row.AddChild(mark);
        if (icon is not null)
        {
            row.AddChild(new TextureRect
            {
                MouseFilter = MouseFilterEnum.Ignore,
                Texture = icon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            });
        }

        Label label = UiTheme.Label(text, met ? null : UiTheme.BadText);
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(label);
        if (right.Length > 0)
        {
            Label note = UiTheme.Label(right, met ? UiTheme.Muted : UiTheme.BadText);
            note.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            row.AddChild(note);
        }

        _needs.AddChild(row);
    }
}
