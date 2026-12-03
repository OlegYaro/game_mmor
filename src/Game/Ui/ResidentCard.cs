using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;
using Game.Ui.Scenes;
using Godot;

namespace Game.Ui;

/// <summary>
/// The mini-card of a resident (UI v2 wave 6, CONTROLS §2 «Жилец нутром» and §4.3, mockup 05_info): a click on a resident on the map (or on
/// its plate) opens it at the right under the top bar, where the building card stands (one of them at a time). The one skeleton of the
/// cards: the face in a ring, the name, «Фермер · навык 2 ◆◆◇◇◇», the close cross; the scene of its workplace with what it does now
/// over its foot; then «Сейчас» (what it does, or why it stands — in red when the player can help), «Дом», «Здоровье» (a bar and the
/// percent) and «Бой» (its fighting skill, a soldier or not); at the bottom «К месту работы» (the building card of its workplace) and
/// «Сменить J» («Назначения» on its workplace). It only reads Core and raises events: the game root does the rest.
/// </summary>
public partial class ResidentCard : PanelContainer
{
    private const int FramesPerRefresh = 10;
    private const int SkillMarks = 5;

    private SimulationHost? _host;
    private PortraitSlot _face = null!;
    private Label _name = null!;
    private Label _trade = null!;
    private SceneView _scene = null!;
    private StatusRibbon _ribbon = null!;
    private StatusLine _now = null!;
    private Label _home = null!;
    private Bar _health = null!;
    private Label _healthText = null!;
    private Label _fight = null!;
    private KitButton _workplace = null!;
    private KitButton _change = null!;
    private int _frame;

    /// <summary>The resident shown, or <see cref="EntityId.None"/>.</summary>
    public EntityId Resident { get; private set; } = EntityId.None;

    /// <summary>The workplace of the resident shown, or <see cref="EntityId.None"/>.</summary>
    public EntityId Workplace { get; private set; } = EntityId.None;

    /// <summary>«К месту работы»: show the building card of the workplace.</summary>
    public event Action<EntityId>? BuildingRequested;

    /// <summary>«Сменить»: open «Назначения» on the workplace (none: on every place).</summary>
    public event Action<EntityId>? AssignmentsRequested;

    /// <summary>The cross: the card closes (the owner drops the resident's selection).</summary>
    public event Action? CloseRequested;

    /// <summary>The name as shown.</summary>
    public string NameText => _name.Text;

    /// <summary>The trade line as shown («Фермер · навык 2 ◆◆◇◇◇»).</summary>
    public string TradeText => _trade.Text;

    /// <summary>The line «Сейчас» as shown.</summary>
    public string NowText => _now.Text;

    /// <summary>The kind of the line «Сейчас» (bad: it stands and the player can help).</summary>
    public StatusKind NowKind => _now.Kind;

    /// <summary>The health as shown («95 %»), empty for a resident without a combat record.</summary>
    public string HealthText => _healthText.Text;

    /// <summary>«К месту работы».</summary>
    public KitButton WorkplaceButton => _workplace;

    /// <summary>«Сменить».</summary>
    public KitButton ChangeButton => _change;

    public override void _Ready()
    {
        Name = "ResidentCard";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.WindowPanel;
        // Where the building card stands (FINAL-SPEC §5.3: right 16, y 48); it grows to the left from its right edge.
        AnchorLeft = 1;
        AnchorRight = 1;
        AnchorTop = 0;
        AnchorBottom = 0;
        GrowHorizontal = GrowDirection.Begin;
        OffsetRight = -Tok.SpaceL;
        OffsetLeft = -Tok.SpaceL;
        OffsetTop = Hud.SatelliteTop;
        OffsetBottom = Hud.SatelliteTop;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, CustomMinimumSize = new Vector2(BuildTipCard.BodyWidth, 0) };
        AddChild(column);

        // The head: the face, the name and the trade, the cross.
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _face = new PortraitSlot(Tok.IconXl, false) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _name = UiTheme.Label(string.Empty, UiTheme.Heading);
        _name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _trade = UiTheme.Label(string.Empty, UiTheme.Muted);
        _trade.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        titles.AddChild(_name);
        titles.AddChild(_trade);
        var close = new KitButton("ResidentCardClose", ButtonKind.Ghost, "×") { TooltipText = "ui.inspector.close", SizeFlagsVertical = SizeFlags.ShrinkBegin };
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(_face);
        head.AddChild(titles);
        head.AddChild(close);
        column.AddChild(head);

        // The scene of its workplace with what it does over its foot.
        var sceneBox = new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(BuildTipCard.BodyWidth, SceneArt.Height * 3), ClipContents = true };
        _scene = new SceneView { Name = "Scene" };
        sceneBox.AddChild(_scene);
        _scene.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _ribbon = new StatusRibbon { Name = "Ribbon" };
        sceneBox.AddChild(_ribbon);
        _ribbon.SetAnchorsPreset(LayoutPreset.BottomWide);
        _ribbon.GrowVertical = GrowDirection.Begin;
        column.AddChild(sceneBox);

        // The lines: now, home, health, fight.
        var grid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        grid.AddChild(Key("ui.resident_card.now", "clock"));
        _now = new StatusLine("ResidentNow", wrap: true) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddChild(_now);
        grid.AddChild(Key("ui.resident_card.home", "home"));
        _home = UiTheme.Label(string.Empty);
        _home.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        grid.AddChild(_home);
        grid.AddChild(Key("ui.resident_card.health", "health"));
        var health = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _health = new Bar("ResidentHealth") { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _healthText = UiTheme.Label(string.Empty, UiTheme.Strong);
        _healthText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        health.AddChild(_health);
        health.AddChild(_healthText);
        grid.AddChild(health);
        grid.AddChild(Key("ui.resident_card.fight", "sword"));
        _fight = UiTheme.Label(string.Empty);
        _fight.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        grid.AddChild(_fight);
        column.AddChild(grid);

        // The actions: the workplace (the main one) and «Сменить J».
        _workplace = new KitButton("ResidentToWork", ButtonKind.Primary, "ui.resident_card.to_work");
        _workplace.Pressed += () =>
        {
            if (Workplace != EntityId.None)
            {
                BuildingRequested?.Invoke(Workplace);
            }
        };
        _change = new KitButton("ResidentChange", ButtonKind.Secondary, "ui.card.change") { TooltipText = "ui.resident_card.change_tip" };
        _change.SetKey("J");
        _change.Pressed += () => AssignmentsRequested?.Invoke(Workplace);
        column.AddChild(_workplace);
        column.AddChild(_change);
    }

    /// <summary>Connects the card to the game.</summary>
    public void Bind(SimulationHost host) => _host = host;

    /// <summary>Shows <paramref name="resident"/> (none hides the card).</summary>
    public void ShowResident(EntityId resident)
    {
        Resident = resident;
        if (resident == EntityId.None || _host is not { IsRunning: true } host || host.Simulation.World is not { } world || !world.Residents.Has(resident))
        {
            Resident = EntityId.None;
            Visible = false;
            return;
        }

        Visible = true;
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (Visible && ++_frame % FramesPerRefresh == 0)
        {
            Refresh();
        }
    }

    /// <summary>Reads the resident again (smoke tests call it instead of waiting).</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world || !world.Residents.TryGet(Resident, out Resident r))
        {
            Visible = false;
            return;
        }

        Simulation sim = host.Simulation;
        ContentCatalog content = sim.Content;
        Workplace = WorkCrews.WorkplaceOf(world, Resident);
        string profession = content.Get(r.Profession).Id;
        _face.Show(ResidentFaces.PortraitOf(sim, Resident), string.Empty, -1);
        SetText(_name, ResidentFaces.NameOf(sim, Resident));
        int skill = ResidentFaces.SkillAt(sim, Resident, Workplace);
        SetText(_trade, BuildingText.Format(this, "ui.card.worker.skill", Tr("profession." + profession + ".name"), skill) + " " + Marks(skill));

        (StatusKind kind, string now) = NowOf(sim, world, r);
        if (_now.Text != now || _now.Kind != kind)
        {
            _now.Set(kind, now);
        }

        ShowScene(sim, world, r, kind, now);
        ShowHome(sim, world, r);
        ShowHealth(sim, world);
        bool soldier = ResidentFaces.IsSoldier(sim, r);
        SetText(_fight, BuildingText.Format(this, soldier ? "ui.resident_card.fight.soldier" : "ui.resident_card.fight.villager", ResidentFaces.FightOf(r)));
        _workplace.Visible = Workplace != EntityId.None;
        if (Workplace != EntityId.None && world.Buildings.TryGet(Workplace, out Building place))
        {
            _workplace.Text = BuildingText.Format(this, "ui.resident_card.to_work_named", Tr(BuildingText.NameKey(Construction.DefOf(content, place).Id)));
        }
    }

    // What it does, or why it stands: the same words as the residents' hub (the load no storage takes, the trade without a place…).
    private (StatusKind Kind, string Text) NowOf(Simulation sim, GameWorld world, Resident r)
    {
        StorageRefusal load = JobBoard.LoadRefusal(sim, Resident);
        if (load != StorageRefusal.None)
        {
            return (StatusKind.Bad, Tr(ResidentsWindow.Row.IdleRefusalKey(load)));
        }

        StorageRefusal idle = JobBoard.IdleRefusal(sim, Resident);
        if (idle != StorageRefusal.None)
        {
            return (StatusKind.Bad, Tr(ResidentsWindow.Row.IdleRefusalKey(idle)));
        }

        ResidentJob job = world.Jobs.Get(Resident);
        if (job.Kind != JobKind.None && r.State is ResidentState.Walking or ResidentState.Working)
        {
            return (StatusKind.Good, Tr("ui.residents.work." + JobKinds.Names[(int)job.Kind]));
        }

        IdleReason why = JobBoard.IdleReasonOf(sim, Resident);
        if (why.Cause != IdleCause.None)
        {
            return (why.Cause is IdleCause.LimitReached or IdleCause.NoHandsWork ? StatusKind.Muted : StatusKind.Bad, Tr(ResidentsWindow.Row.IdleReasonKey(why)));
        }

        return (StatusKind.Muted, Tr("ui.residents.state." + r.State.ToString().ToLowerInvariant()));
    }

    // The scene of the workplace (a field, a workshop, a mill…; the town hall without one) with what it does over its foot.
    private void ShowScene(Simulation sim, GameWorld world, Resident r, StatusKind kind, string now)
    {
        string scene = "hall";
        string state = "idle";
        string place = Tr("ui.resident_card.no_workplace");
        if (Workplace != EntityId.None && world.Buildings.TryGet(Workplace, out Building b))
        {
            BuildingDef def = Construction.DefOf(sim.Content, b);
            place = Tr(BuildingText.NameKey(def.Id));
            bool works = kind == StatusKind.Good;
            scene = def.Id switch
            {
                "mill" => "mill",
                "bakery" => "bakery",
                _ => def.Category switch
                {
                    "crafting" => "forge",
                    "food" => "field",
                    "extraction" => "sawmill",
                    "military" or "defense" => "barracks",
                    _ => "hall",
                },
            };
            state = scene switch
            {
                "forge" => works ? "sword" : "sleep",
                "barracks" => works ? "drill" : "idle",
                "hall" => "idle",
                _ => works ? "work" : "idle",
            };
        }
        else if (r.Home != EntityId.None)
        {
            scene = "house";
            state = sim.Calendar.At(sim.Tick).Hour is >= 6 and < 21 ? "day" : "night";
        }

        _scene.Show(scene, state);
        _ribbon.Set(kind, WorkshopUi.BuildingIcon(Workplace != EntityId.None && world.Buildings.TryGet(Workplace, out Building at) ? Construction.DefOf(sim.Content, at).Id : "house"),
            now, string.Empty, place, -1, false);
    }

    private void ShowHome(Simulation sim, GameWorld world, Resident r)
    {
        if (r.Home == EntityId.None || !world.Buildings.TryGet(r.Home, out Building home))
        {
            SetText(_home, Tr("ui.residents.home.no"));
            _home.ThemeTypeVariation = UiTheme.BadText;
            return;
        }

        int dwellers = 0;
        foreach (Resident other in world.Residents.Values)
        {
            dwellers += other.Home == r.Home ? 1 : 0;
        }

        SetText(_home, BuildingText.Format(this, "ui.resident_card.home_line", Tr(BuildingText.NameKey(Construction.DefOf(sim.Content, home).Id)), dwellers));
        _home.ThemeTypeVariation = string.Empty;
    }

    private void ShowHealth(Simulation sim, GameWorld world)
    {
        bool fights = world.Combatants.TryGet(Resident, out Core.Combat.Combatant fighter);
        int max = fights ? Core.Combat.Combatants.MaxHp(sim, Resident) : 0;
        int hp = fights ? Math.Max(0, fighter.Hp) : 0;
        int percent = max > 0 ? hp * 100 / max : 100;
        _health.Set(percent, 100);
        _health.Kind = percent < 35 ? BarKind.Bad : percent < 70 ? BarKind.Warn : BarKind.Good;
        SetText(_healthText, percent.ToString(CultureInfo.InvariantCulture) + " %");
    }

    // A key of the lines: an icon and the word.
    private static HBoxContainer Key(string word, string icon)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        row.AddChild(new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Texture = BuildIcons.State(icon),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        row.AddChild(UiTheme.Label(word, UiTheme.Muted));
        row.CustomMinimumSize = new Vector2(Tok.CardWidth - Tok.SpaceXl, 0);
        return row;
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }

    // ◆◆◇◇◇ for a skill.
    private static string Marks(int skill) => new string('◆', Math.Clamp(skill, 0, SkillMarks)) + new string('◇', SkillMarks - Math.Clamp(skill, 0, SkillMarks));
}
