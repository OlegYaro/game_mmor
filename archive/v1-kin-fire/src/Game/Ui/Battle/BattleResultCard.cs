using System.Globalization;
using Core.Battle;
using Core.Content;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui.Battle;

/// <summary>
/// The card «Итог боя» (iteration 2, Б22 part 1, 04_ui_design §B13, 03_combat_design §17.4), the window class M of the Kit: the outcome
/// in large type, our fallen by name, the wounded, how many of the enemy fell and how many got away, what was carried off as chips, the
/// buildings damaged and destroyed, the fame. «В город» (Primary) ends the mode. After a defence, concept rework step 1 (Р5): «Пойти по
/// следу» while the raid's camp is still to be found (<see cref="LetterCard.TrackTarget"/>; disabled with Core's reason under it when nobody
/// can go), and «Ответный поход» once it is found (<see cref="LetterCard.RetaliationTarget"/>), which ends the mode too and opens the world map
/// on the camp's target card. The result is <see cref="BattleResult"/> of Core; the only command the card sends is the track's.
/// </summary>
public partial class BattleResultCard : Control
{
    /// <summary>Node name under the interface root.</summary>
    public const string NodeName = "BattleResultCard";

    private const int LootChips = 8;

    private Label _outcome = null!;
    private VBoxContainer _lines = null!;
    private HFlowContainer _loot = null!;
    private KitButton _retaliate = null!;
    private KitButton _track = null!;
    private ColorRect _stripe = null!;
    private HBoxContainer _tiles = null!;

    /// <summary>The three tiles as shown («2», «Наши павшие»…), for the smoke tests.</summary>
    public IReadOnlyList<string> TileTexts => [.. _tiles.GetChildren().OfType<VBoxContainer>().Select(t => string.Join(" ", t.GetChildren().OfType<Label>().Select(l => l.Text)))];

    /// <summary>The player asked to go back to the city (either button).</summary>
    public event Action? CityRequested;

    /// <summary>The outcome line as shown (smoke tests read it).</summary>
    public string OutcomeText => _outcome.Text;

    /// <summary>Every line of the card's body as shown, one per line.</summary>
    public string BodyText => string.Join("\n", _lines.GetChildren().OfType<Label>().Select(l => l.Text));

    /// <summary>The «В город» button (smoke tests press it).</summary>
    public KitButton CityButton { get; private set; } = null!;

    /// <summary>True while «Ответный поход» is offered (its camp is found already).</summary>
    public bool RetaliationOffered => _retaliate.Visible;

    /// <summary>True while «Пойти по следу» is offered (concept rework step 1, Р5).</summary>
    public bool TrackOffered => _track.Visible;

    /// <summary>«Пойти по следу» (smoke tests read its reason and press it).</summary>
    public KitButton TrackButton => _track;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { Name = "Center", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        // Step 4 wave 4.7 (UX-23): the card of v2 — parchment, a stripe in the colour of the outcome, the outcome in large type, three tiles
        // (our fallen, the enemy that fell, the fame), then the lines; the base of the album card of VIS-33.
        var panel = new KitPanel("BattleResult", PanelKind.Parchment)
        {
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.M), 0),
        };
        center.AddChild(panel);
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        panel.AddChild(column);
        Label title = UiTheme.Label("ui.battle.result.title", UiTheme.WindowTitle);
        title.Name = "Title";
        column.AddChild(title);
        _stripe = new ColorRect { Name = "Stripe", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceXs) };
        column.AddChild(_stripe);
        _outcome = UiTheme.Label(string.Empty, UiTheme.Title, HorizontalAlignment.Center);
        _outcome.Name = "Outcome";
        _outcome.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(_outcome);
        _tiles = new HBoxContainer { Name = "Tiles", MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center, ThemeTypeVariation = UiTheme.LooseRow };
        column.AddChild(_tiles);
        _lines = new VBoxContainer { Name = "Lines", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.AddChild(_lines);
        _loot = new HFlowContainer { Name = "Loot", MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_loot);
        var footer = new HBoxContainer { Name = "Footer", MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End, ThemeTypeVariation = UiTheme.TightRow };
        column.AddChild(footer);
        _track = new KitButton("BattleTrack", ButtonKind.Secondary, "ui.battle.result.track");
        _track.Pressed += PressTrack;
        footer.AddChild(_track);
        _retaliate = new KitButton("BattleRetaliate", ButtonKind.Secondary, "ui.battle.result.retaliate");
        _retaliate.Pressed += PressRetaliate;
        footer.AddChild(_retaliate);
        CityButton = new KitButton("BattleToCity", ButtonKind.Primary, "ui.battle.result.to_city");
        CityButton.Pressed += () => CityRequested?.Invoke();
        footer.AddChild(CityButton);
        column.AddChild(_track.ReasonLine);
    }

    /// <summary>Shows <paramref name="result"/> of <paramref name="theatre"/>.</summary>
    public void Open(CoreSimulation sim, BattleTheatre theatre, BattleResult result)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        ArgumentNullException.ThrowIfNull(result);
        BattleSide ours = theatre.Setup.AttackerFaction == 0 ? BattleSide.Attacker : BattleSide.Defender;
        // The outcome in large type, with the sign of the Kit's status lines («+» won, «!» lost).
        bool won = result.AttackersWon == (ours == BattleSide.Attacker);
        _outcome.Text = StatusLine.SignOf(won ? StatusKind.Good : StatusKind.Bad) + " " + Tr("ui.battle.outcome." + BattleNames.Outcomes[(int)result.Outcome]);
        foreach (Node child in _lines.GetChildren().Concat(_loot.GetChildren()).Concat(_tiles.GetChildren()))
        {
            child.QueueFree();
            child.GetParent().RemoveChild(child);
        }

        _stripe.Color = won ? Tok.StateGood : Tok.StateBad;
        List<string> fallen = [.. result.Fallen.Where(c => c.Side == ours).Select(c => c.Name.Length > 0 ? c.Name : UnitName(sim, c.Unit))];
        AddTile(fallen.Count.ToString(CultureInfo.InvariantCulture), "ui.battle.result.tile.fallen", fallen.Count == 0 ? UiTheme.GoodText : UiTheme.BadText);
        AddTile(result.Fallen.Count(c => c.Side != ours).ToString(CultureInfo.InvariantCulture), "ui.battle.result.tile.enemy", UiTheme.Strong);
        AddTile(result.Fame.ToString(CultureInfo.InvariantCulture), "ui.battle.result.tile.fame", UiTheme.Strong);
        AddLine(Tr("ui.battle.result.fallen") + ": " + (fallen.Count == 0 ? Tr("ui.battle.result.none") : string.Join(", ", fallen)), fallen.Count == 0 ? UiTheme.GoodText : UiTheme.BadText);
        // Step 4, wave 4.17 (A3-29): «Пали 12 · Ранены 8» — the wounded carried off rise again in a few days; the lightly wounded heal on their feet.
        int carried = result.Carried.Count(c => c.Side == ours);
        AddLine(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.result.losses"), fallen.Count, carried), carried > 0 ? UiTheme.WarnText : UiTheme.Muted);
        AddLine(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.result.wounded"), result.Wounded.Count), UiTheme.Muted);
        int enemyFell = result.Fallen.Count(c => c.Side != ours);
        AddLine(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.result.enemy"), enemyFell, theatre.Party.Survivors), null);

        // Concept rework step 1 (A2-15): which camp it was — the clan and its chief (the raid's camp, or the camp stormed).
        int camp = theatre.Kind == BattleKind.Defense ? theatre.Party.Source : theatre.Setup.Settlement;
        if (Core.Factions.CampNames.Of(sim, camp) is { } name)
        {
            AddLine(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.result.clan"), Tr(Cinema.MomentText.ClanKey(name.Clan)),
                Tr(Cinema.MomentText.ChiefKey(name.Chief))), UiTheme.Muted);
        }

        int destroyed = result.Damage.Count(d => d.Destroyed);
        if (result.Damage.Count > 0)
        {
            AddLine(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.result.damage"), result.Damage.Count - destroyed, destroyed), destroyed > 0 ? UiTheme.BadText : UiTheme.WarnText);
        }

        AddLine(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.result.fame"), result.Fame), null);
        foreach (IGrouping<DefId, StackMove> item in result.Loot.GroupBy(s => s.Item).Take(LootChips))
        {
            var chip = new Badge("Loot", BadgeKind.Count, string.Create(CultureInfo.InvariantCulture, $"{ItemName(sim, item.Key)} ×{item.Sum(s => s.Count)}"));
            _loot.AddChild(chip);
        }

        _loot.Visible = _loot.GetChildCount() > 0;
        _retaliate.Visible = theatre.Kind == BattleKind.Defense && LetterCard.RetaliationTarget?.Invoke() is int target and not 0;
        RefreshTrack(theatre.Kind == BattleKind.Defense);
        Visible = true;
    }

    /// <summary>
    /// «Пойти по следу» (concept rework step 1, Р5): somebody goes on the raid's track (the card stays: the player still reads it, and
    /// «В город» ends the mode). Refused presses do nothing: the button is disabled with Core's reason then.
    /// </summary>
    public void PressTrack()
    {
        if ((LetterCard.TrackTarget?.Invoke() ?? 0) != 0 && LetterCard.TrackRefusal?.Invoke() is null && LetterCard.Track is { } track)
        {
            track();
            _track.Disable(Tr("ui.track.sent")); // the order goes with the next tick; until then the card says it is given
            return;
        }

        RefreshTrack(true);
    }

    // Shown after a defence while the raid's camp is still to be found; enabled with who would go, or disabled with the reason.
    private void RefreshTrack(bool defence)
    {
        _track.Visible = defence && LetterCard.Track is not null && (LetterCard.TrackTarget?.Invoke() ?? 0) != 0;
        if (!_track.Visible)
        {
            _track.ReasonLine.Visible = false;
            return;
        }

        if (LetterCard.TrackRefusal?.Invoke() is { } why)
        {
            _track.Disable(why);
        }
        else
        {
            _track.Enable();
            _track.TooltipText = LetterCard.TrackNote?.Invoke() ?? string.Empty;
        }
    }

    /// <summary>«Ответный поход»: the mode ends, then the world map opens on the card of the raid's camp (wave 3b: the target card, not a HUD panel).</summary>
    public void PressRetaliate()
    {
        int target = LetterCard.RetaliationTarget?.Invoke() ?? 0;
        CityRequested?.Invoke();
        if (target != 0)
        {
            LetterCard.Retaliate?.Invoke(target);
        }
    }

    // A tile: the number in large type over its caption, on an inset block.
    private void AddTile(string number, string captionKey, string numberVariation)
    {
        var tile = new VBoxContainer { Name = "Tile", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.CardWidth / 2, 0) };
        Label big = UiTheme.Label(number, UiTheme.Title, HorizontalAlignment.Center);
        big.ThemeTypeVariation = numberVariation == UiTheme.Strong ? UiTheme.Title : numberVariation;
        big.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        tile.AddChild(big);
        tile.AddChild(UiTheme.Label(captionKey, UiTheme.Muted, HorizontalAlignment.Center));
        _tiles.AddChild(tile);
    }

    private void AddLine(string text, string? variation)
    {
        Label line = UiTheme.Label(text, variation);
        line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lines.AddChild(line);
    }

    private string UnitName(CoreSimulation sim, DefId unit) => Tr("unit." + sim.Content.Get(unit).Id + ".name");

    private string ItemName(CoreSimulation sim, DefId item) => Tr("item." + sim.Content.Get(item).Id + ".name");
}
