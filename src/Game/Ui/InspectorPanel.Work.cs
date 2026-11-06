using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "Work" block of <see cref="InspectorPanel"/> (FR-NPC-06, FR-ECO-02, ADR 0009, ADR 0010): for a finished building where
/// residents work (farm, mine, workshop) the assigned workers with the buttons "+" and "-", for a workshop the recipe (with a
/// choice between the recipes of its type, P-76: the sawmill makes boards or bows) as a <see cref="RecipeCard"/> with the order
/// modes «Сделать N / Держать N / Бесконечно / Стоп» (iteration 2, В5, <see cref="WorkshopUi"/>), for the forge the chief's
/// blueprints and what the smith forges (iteration 2, И5 part 2: they belong to the forge), for a mine the vein, for a barracks
/// the garrison (soldiers with the same buttons), and one status line with the reason the building stands idle (and a second
/// one with the advice of a forge without its smith). Everything shown is read from Core; the buttons only send commands. A
/// garrison (25.10.2026, owner's decisions): "+" on a barracks or an outpost opens the recruit picker (<see cref="RecruitPicker"/>:
/// whom and as what), "+" on a tower takes up an archer of the barracks (<see cref="AssignWorkerCommand"/> +1), and there is no
/// "-": soldiers are never disbanded.
/// </summary>
public partial class InspectorPanel
{
    private const string NameListId = "human_names";

    private VBoxContainer _work = null!;
    private Label _workers = null!;
    private Label _speed = null!;
    private Label _resource = null!;
    private StatusLine _idle = null!;
    private StatusLine _note = null!;
    private IReadOnlyList<string> _names = [];
    private HFlowContainer _recipeChoice = null!;
    private readonly List<(KitButton Button, string Recipe)> _recipeButtons = [];
    private string _recipeChoiceFor = string.Empty;
    private VBoxContainer _forge = null!;
    private HFlowContainer _forgeList = null!;
    private Label _forgeStatus = null!;
    private readonly List<KitButton> _forgeButtons = [];

    /// <summary>The recipe buttons of a workshop with more than one recipe (24.10.2026, P-76: boards or bows), in <see cref="ContentCatalog.RecipesOf"/> order.</summary>
    public IReadOnlyList<Button> RecipeButtons => _recipeButtons.Select(b => (Button)b.Button).ToArray();

    /// <summary>The "+" button: assigns one more resident to the building (a barracks or an outpost: opens <see cref="Recruit"/>).</summary>
    public Button AddWorkerButton { get; private set; } = null!;

    /// <summary>The recruit picker "+" opens on a barracks or an outpost.</summary>
    public RecruitPicker Recruit { get; private set; } = null!;

    /// <summary>The "whom?" picker of "+" at a workplace without a free laborer (wave 1b, CTRL-026).</summary>
    public WorkerPicker Picker { get; private set; } = null!;

    /// <summary>The "-" button: frees the resident assigned last.</summary>
    public Button RemoveWorkerButton { get; private set; } = null!;

    /// <summary>The recipe card of a workshop (iteration 2, В5): the modes, the number, the raw materials, the cycle.</summary>
    public RecipeCard WorkRecipe { get; private set; } = null!;

    /// <summary>The blueprint buttons of the forge (iteration 2, И5 part 2), one per blueprint the chief knows, in order.</summary>
    public IReadOnlyList<KitButton> ForgeButtons => _forgeButtons.Where(b => b.Visible).ToArray();

    /// <summary>True while the forge's blueprints are shown.</summary>
    public bool ForgeVisible => _forge.Visible;

    /// <summary>What the forge's smith does for the chief («Кузнец свободен…», «Кузнец куёт…»), empty when hidden.</summary>
    public string ForgeStatusText => _forge.Visible ? _forgeStatus.Text : string.Empty;

    /// <summary>True while the "Work" block is shown.</summary>
    public bool WorkVisible => _work.Visible;

    /// <summary>True while the workshop's recipe card is shown.</summary>
    public bool RecipeVisible => WorkRecipe.Visible;

    /// <summary>The workers line: "Workers N/M" and the names.</summary>
    public string WorkersText => _workers.Text;

    /// <summary>The status line of the work block (why it stands; wave 4: the outpost's convoy rule, the forge without its smith), empty when hidden.</summary>
    public string WorkStatusText => _idle.Visible ? _idle.Text : string.Empty;

    /// <summary>The work speed of a workshop's level (25.10.2026: an upgrade makes it faster); empty for other buildings.</summary>
    public string SpeedText => _speed.Visible ? _speed.Text : string.Empty;

    /// <summary>The vein of a mine; empty when the block has no such line.</summary>
    public string ResourceText => _resource.Visible ? _resource.Text : string.Empty;

    /// <summary>The reason the building stands idle; empty when there is none.</summary>
    public string IdleText => _idle.Visible ? _idle.Text : string.Empty;

    private VBoxContainer BuildWork()
    {
        _work = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _work.AddChild(new HSeparator());
        // «Работа» and, for a workshop, its level's speed on the same line (the narrow panel saves a line).
        var title = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label work = UiTheme.Label("ui.inspector.work", UiTheme.Muted);
        work.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _speed = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Right);
        title.AddChild(work);
        title.AddChild(_speed);
        _work.AddChild(title);

        _workers = Wrapped();
        RemoveWorkerButton = SquareButton("WorkRemove", "ui.inspector.work.remove", () => SendAssign(-1));
        AddWorkerButton = SquareButton("WorkAdd", "ui.inspector.work.add", () => SendAssign(1));
        var workersRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        int workersWidth = PanelWidth - (2 * Tok.ButtonHeight) - Tok.SpaceXl;
        _workers.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _workers.CustomMinimumSize = new Vector2(workersWidth, 0);
        workersRow.AddChild(_workers);
        workersRow.AddChild(RemoveWorkerButton);
        workersRow.AddChild(AddWorkerButton);
        _work.AddChild(workersRow);
        Recruit = new RecruitPicker();
        AddChild(Recruit);
        Picker = new WorkerPicker();
        AddChild(Picker);

        _recipeChoice = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, TooltipText = "ui.inspector.work.recipe.tooltip" };
        _work.AddChild(_recipeChoice);
        WorkRecipe = WorkshopUi.NewCard("WorkRecipe", compact: true);
        WorkshopUi.Wire(WorkRecipe, () => _host, () => Selected);
        _work.AddChild(WorkRecipe);

        _resource = Wrapped();
        _idle = new StatusLine("WorkStatus", wrap: true);
        _note = new StatusLine("WorkNote", wrap: true);
        _work.AddChild(_resource);
        _work.AddChild(_idle);
        _work.AddChild(_note);
        _work.AddChild(BuildForge());
        return _work;
    }

    // The forge's part (iteration 2, И5 part 2; it was the hero window's): what the smith forges and a button per blueprint.
    private VBoxContainer BuildForge()
    {
        _forge = new VBoxContainer { Name = "Forge", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Label heading = UiTheme.Label("ui.hero.forge", UiTheme.Strong);
        heading.Name = "ForgeHeading";
        _forge.AddChild(heading);
        _forgeStatus = Wrapped(small: true);
        _forge.AddChild(_forgeStatus);
        _forgeList = new HFlowContainer { Name = "Blueprints", MouseFilter = MouseFilterEnum.Ignore };
        _forge.AddChild(_forgeList);
        return _forge;
    }

    // A button of a row height (the siege block's action uses it too).
    private static Button WorkButton(string key, Action onPressed, int minWidth)
    {
        Button button = UiKit.Button(key, onPressed);
        button.CustomMinimumSize = new Vector2(minWidth, Tok.RowHeight);
        return button;
    }

    private static KitButton SquareButton(string id, string key, Action onPressed)
    {
        var button = new KitButton(id, ButtonKind.Secondary, key) { CustomMinimumSize = new Vector2(Tok.ButtonHeight, Tok.ButtonHeight) };
        button.Pressed += onPressed;
        return button;
    }

    private void ShowWork(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        ContentCatalog content = sim.Content;
        JobKind kind = JobKind.None;
        int slots = 0;
        bool garrison = false;
        _work.Visible = building.State == BuildingState.Active
            && (WorkCrews.TryGetWork(content, building, out kind, out slots) || (garrison = WorkCrews.TryGetGarrison(content, building, out _, out slots)));
        if (!_work.Visible)
        {
            return;
        }

        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, Selected);
        // A barracks counts its soldiers away on a post against its places (27.10.2026); a post (a tower, an outpost) has a
        // "−" that sends the last soldier home. A barracks has none: soldiers are never disbanded (25.10.2026).
        bool post = garrison && JobBoard.IsPostGarrison(sim, Selected);
        int count = garrison ? JobBoard.GarrisonCount(sim, Selected) : crew.Count;
        AddWorkerButton.Disabled = count >= slots;
        RemoveWorkerButton.Disabled = crew.Count == 0;
        RemoveWorkerButton.Visible = !garrison || post;
        RemoveWorkerButton.TooltipText = post ? "ui.inspector.garrison.remove_post" : string.Empty;
        AddWorkerButton.TooltipText = count >= slots ? "ui.inspector.work.slots_full" // wave 1a: a shut "+" says why
            : garrison ? (IsTower(content, building) ? "ui.inspector.garrison.add_tower" : post ? "ui.inspector.garrison.add_post" : "ui.inspector.garrison.add") : string.Empty;
        ShowWorkers(world, content, crew, slots, garrison ? "ui.inspector.garrison.soldiers" : "ui.inspector.work.workers",
            garrison && !post ? JobBoard.SoldiersAway(sim, Selected) : []);

        bool craft = kind == JobKind.Craft && world.Workshops.TryGet(Selected, out _);
        _speed.Visible = craft && Construction.LevelOf(content, building).Work?.CraftSpeedPercent is not null;
        if (_speed.Visible)
        {
            SetText(_speed, BuildingText.Format(this, "ui.inspector.work.speed", Construction.LevelOf(content, building).Work!.CraftSpeedPercent!.Value));
        }

        Workshop shop = craft ? world.Workshops.Get(Selected) : default;
        RecipeDef? recipe = craft ? content.Get<RecipeDef>(shop.Recipe) : null;
        ShowRecipeChoice(content, def, recipe);
        WorkRecipe.Visible = recipe is not null;
        if (recipe is not null)
        {
            WorkshopUi.Fill(this, WorkRecipe, sim, Selected, building, shop, recipe);
        }

        ShowForge(sim, world, def);
        ShowResource(world, content, building, kind);
        string? reason = garrison ? null : WorkshopUi.IdleReason(sim, Selected, building, kind, crew.Count, recipe, shop);

        // Wave 4: the outpost's convoy rule (SIM-009) and the forge without its smith (ECO-039) are said on the building.
        string? status = BuildingStatuses.Of(sim, Selected) switch
        {
            { Kind: BuildingStatusKind.OutpostNoEscort } => Tr("ui.inspector.status.outpost_no_escort"),
            { Kind: BuildingStatusKind.OutpostBarracksEscort } => Tr("ui.inspector.status.outpost_barracks_escort"),
            { Kind: BuildingStatusKind.NoSmith } smith => BuildingText.Format(this, "ui.inspector.status.no_smith", Tr("profession." + smith.Item + ".name"), smith.Count),
            _ => null,
        };
        _note.Visible = false;
        if (reason is null && status is not null)
        {
            _idle.Visible = true;
            _idle.Set(StatusKind.Warn, status);
            return;
        }

        _idle.Visible = reason is not null;
        if (reason is not null)
        {
            // Wave 1b: a workshop names the input it waits for ("Waits: no stone"); iteration 2: a keep that is reached is no problem.
            _idle.Set(reason == WorkshopUi.KeepReached ? StatusKind.Info : StatusKind.Warn, WorkshopUi.IdleText(this, sim, Selected, reason, shop, recipe)!);

            // Wave 4: a forge without its smith says so under any other reason (the status line names only the first).
            if (SmithNote(sim, content, building, def) is { } smithNote)
            {
                _note.Visible = true;
                _note.Set(StatusKind.Info, smithNote);
            }
        }
    }

    // Wave 4 (ECO-039): the note of a forge above the base tier without the smith at it, or null.
    private string? SmithNote(Simulation sim, ContentCatalog content, Building building, BuildingDef def) =>
        content.Combat.Specialists is { } work && string.Equals(def.Id, content.Combat.ForgeBuilding, StringComparison.Ordinal) && building.Level > work.BaseTier
        && !Core.Combat.WeaponTiers.HasSmith(sim, sim.World!, Selected, work)
            ? BuildingText.Format(this, "ui.inspector.status.no_smith", Tr("profession." + work.Smith + ".name"), work.BaseTier)
            : null;

    // The forge (iteration 2, И5 part 2): the chief's blueprints, one button each («Выковать …»), disabled with Core's reason,
    // and what the smith forges now. Hidden for every other building.
    private void ShowForge(Simulation sim, GameWorld world, BuildingDef def)
    {
        _forge.Visible = string.Equals(def.Id, sim.Content.Combat.ForgeBuilding, StringComparison.Ordinal);
        if (!_forge.Visible)
        {
            return;
        }

        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        ChiefState chief = world.Chief;
        SetText(_forgeStatus, chief.ForgeOrders.Count > 0
            ? BuildingText.Format(this, "ui.hero.forge_working", Tr("gear." + sim.Content.Get(chief.ForgeOrders[0].Gear).Id + ".name"),
                Math.Max(1, (chief.ForgeOrders[0].ReadyTick - sim.Tick + ticksPerHour - 1) / ticksPerHour))
            : chief.Blueprints.Count == 0 ? Tr("ui.hero.forge_none") : Tr("ui.hero.forge_idle"));

        IReadOnlyList<DefId> blueprints = chief.Blueprints;
        while (_forgeButtons.Count < blueprints.Count)
        {
            int index = _forgeButtons.Count;
            var button = new KitButton("ForgeBlueprint" + index.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary)
            {
                ThemeTypeVariation = UiTheme.CompactButton,
                CustomMinimumSize = new Vector2(0, Tok.ButtonCompactHeight),
            };
            button.Pressed += () => OrderForge(index);
            _forgeButtons.Add(button);
            _forgeList.AddChild(button);
        }

        for (int i = 0; i < _forgeButtons.Count; i++)
        {
            KitButton button = _forgeButtons[i];
            button.Visible = i < blueprints.Count;
            if (!button.Visible)
            {
                continue;
            }

            // The button names the piece; its tooltip the whole order (the cost, the hours) and whether the smith takes it.
            GearDef gear = sim.Content.Get<GearDef>(blueprints[i]);
            SetButtonText(button, Tr("gear." + gear.Id + ".name"));
            button.Icon = UiTheme.Piece(UiAtlasLayout.GearIconId(gear.Id));
            string order = BuildingText.Format(this, "ui.hero.forge_order", Tr("gear." + gear.Id + ".name"), BuildingText.FormatItems(this, sim.Content, gear.Forge!.Cost), gear.Forge.Hours);
            ForgeRefusal refusal = GearRules.CheckForge(sim, gear.Id);
            if (refusal == ForgeRefusal.None)
            {
                button.Enable();
                button.TooltipText = order + "\n" + Tr("ui.hero.forge_ready");
            }
            else
            {
                button.Disable(order + "\n" + Tr("ui.hero.forge_refusal." + ForgeGearCommand.RefusalNames[(int)refusal]));
            }
        }
    }

    private void OrderForge(int index)
    {
        if (_host is { IsRunning: true } host && host.Simulation.World is { } world && index < world.Chief.Blueprints.Count)
        {
            host.Send(new ForgeGearCommand(host.Simulation.Content.Get(world.Chief.Blueprints[index]).Id));
        }
    }

    // "Garrison 3/6 (on a post: 1)" and the names: the crew, then the soldiers away on a post in brackets.
    private void ShowWorkers(GameWorld world, ContentCatalog content, IReadOnlyList<EntityId> crew, int slots, string key, IReadOnlyList<EntityId> away)
    {
        _text.Clear();
        _text.Append(BuildingText.Format(this, key, crew.Count + away.Count, slots));
        if (away.Count > 0)
        {
            _text.Append(" (").Append(BuildingText.Format(this, "ui.inspector.garrison.away", away.Count)).Append(')');
        }

        if (_names.Count == 0)
        {
            LoadNames(content);
        }

        for (int i = 0; i < crew.Count; i++)
        {
            _text.Append(i == 0 ? "\n" : ", ");
            _text.Append(NameOf(world, crew[i]));
        }

        for (int i = 0; i < away.Count; i++)
        {
            _text.Append(i == 0 ? (crew.Count == 0 ? "\n" : ", ") : ", ").Append('(').Append(NameOf(world, away[i])).Append(')');
        }

        SetText(_workers, _text.ToString());
    }

    private string NameOf(GameWorld world, EntityId resident) =>
        world.Residents.TryGet(resident, out Resident r) && (uint)r.Name < (uint)_names.Count ? _names[r.Name] : "?";

    // The list residents draw their names from (the same id Core uses, as in the residents window).
    private void LoadNames(ContentCatalog content)
    {
        foreach (NameListDef list in content.Names)
        {
            if (string.Equals(list.Id, NameListId, StringComparison.Ordinal))
            {
                _names = list.Names;
            }
        }
    }

    // A workshop with more than one recipe (P-76): one toggle button per recipe, named by its product; the pressed one is
    // the recipe Core runs. Pressing another sends SetWorkshopRecipeCommand (the order is cleared, the inputs go back).
    private void ShowRecipeChoice(ContentCatalog content, BuildingDef def, RecipeDef? current)
    {
        IReadOnlyList<RecipeDef> recipes = current is null ? [] : content.RecipesOf(def.Id);
        _recipeChoice.Visible = recipes.Count > 1;
        if (!_recipeChoice.Visible)
        {
            return;
        }

        if (!string.Equals(_recipeChoiceFor, def.Id, StringComparison.Ordinal))
        {
            foreach ((KitButton button, _) in _recipeButtons)
            {
                button.QueueFree();
            }

            _recipeButtons.Clear();
            _recipeChoiceFor = def.Id;
            foreach (RecipeDef recipe in recipes)
            {
                string id = recipe.Id;
                var button = new KitButton("Recipe_" + id, ButtonKind.Secondary)
                {
                    ToggleMode = true,
                    TooltipText = "ui.inspector.work.recipe.tooltip",
                    ThemeTypeVariation = UiTheme.CompactButton,
                    CustomMinimumSize = new Vector2(0, Tok.ButtonCompactHeight),
                };
                button.Pressed += () => SendRecipe(id);
                _recipeButtons.Add((button, id));
                _recipeChoice.AddChild(button);
            }
        }

        for (int i = 0; i < _recipeButtons.Count; i++)
        {
            RecipeDef recipe = recipes[i];
            SetButtonText(_recipeButtons[i].Button, BuildingText.ItemName(this, content, recipe.Output.Item));
            _recipeButtons[i].Button.SetPressedNoSignal(string.Equals(recipe.Id, current!.Id, StringComparison.Ordinal));
        }
    }

    private static void SetButtonText(Button button, string text)
    {
        if (button.Text != text)
        {
            button.Text = text;
        }
    }

    private void SendRecipe(string recipe)
    {
        if (_host is { IsRunning: true } host && Selected != EntityId.None)
        {
            host.Send(new SetWorkshopRecipeCommand(Selected, recipe));
        }
    }

    // A mine's vein (kind and stock under the footprint); hidden for the other work.
    private void ShowResource(GameWorld world, ContentCatalog content, Building building, JobKind kind)
    {
        _resource.Visible = false;
        if (kind == JobKind.Mine)
        {
            (ResourceKind vein, int stock) = Mines.VeinUnder(content, world, building);
            _resource.Visible = vein != ResourceKind.None;
            if (_resource.Visible)
            {
                SetText(_resource, BuildingText.Format(this, "ui.inspector.work.vein", BuildingText.ItemName(this, content, WorldNames.VeinName(vein)), stock));
            }
        }
    }

    private void SendAssign(int delta)
    {
        if (Selected == EntityId.None || _host is not { } host)
        {
            return;
        }

        // A barracks or an outpost: the player picks whom to recruit and as what (25.10.2026); a tower takes up an archer.
        if (delta > 0 && host.IsRunning && host.Simulation.World is { } world && world.Buildings.TryGet(Selected, out Building building)
            && Construction.LevelOf(host.Simulation.Content, building).Garrison is not null && !IsTower(host.Simulation.Content, building))
        {
            Recruit.Open(host, Selected);
            return;
        }

        // Wave 1b (CTRL-002): "+" takes a free laborer (or a free resident of the building's own trade); without one it asks
        // whom to take instead of taking anybody silently.
        if (delta > 0 && host.IsRunning && JobBoard.FreeWorkerFor(host.Simulation, Selected) == EntityId.None
            && JobBoard.Candidates(host.Simulation, Selected).Count > 0)
        {
            Picker.Open(host, Selected);
            return;
        }

        host.Send(new AssignWorkerCommand(Selected, delta));
    }

    // A garrison on a fortification (a tower): its soldiers stand on top, "+" takes them out of a barracks.
    private static bool IsTower(ContentCatalog content, Building building) => Construction.LevelOf(content, building).Defense is not null;
}
