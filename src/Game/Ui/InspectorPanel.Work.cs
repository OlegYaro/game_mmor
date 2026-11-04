using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "Work" block of <see cref="InspectorPanel"/> (FR-NPC-06, FR-ECO-02, ADR 0009, ADR 0010): for a finished building where
/// residents work (farm, mine, workshop) the assigned workers with the buttons "+" and "-", for a workshop the recipe (with a
/// choice between the recipes of its type, P-76: the sawmill makes boards or bows), the
/// order and the input buffer, for a mine the vein, for a barracks the garrison (soldiers with the same buttons), and one line with the reason the
/// building stands idle. Everything shown is read from Core; the buttons only send commands. A garrison (25.10.2026, owner's
/// decisions): "+" on a barracks or an outpost opens the recruit picker (<see cref="RecruitPicker"/>: whom and as what), "+"
/// on a tower takes up an archer of the barracks (<see cref="AssignWorkerCommand"/> +1), and there is no "-": soldiers are
/// never disbanded.
/// </summary>
public partial class InspectorPanel
{
    private const int DefaultOrder = 10;
    private const int MaxOrder = 999;
    private const int WorkRowHeight = 36;
    private const string NameListId = "human_names";

    private VBoxContainer _work = null!;
    private Label _workers = null!;
    private Label _recipe = null!;
    private Label _speed = null!;
    private Label _order = null!;
    private Label _buffer = null!;
    private Label _cycle = null!;
    private ProgressBar _cycleBar = null!;
    private Label _resource = null!;
    private Label _idle = null!;
    private HBoxContainer _orderRow = null!;
    private HBoxContainer _orderButtons = null!;
    private IReadOnlyList<string> _names = [];
    private HFlowContainer _recipeChoice = null!;
    private readonly List<(Button Button, string Recipe)> _recipeButtons = [];
    private string _recipeChoiceFor = string.Empty;

    /// <summary>The recipe buttons of a workshop with more than one recipe (24.10.2026, P-76: boards or bows), in <see cref="ContentCatalog.RecipesOf"/> order.</summary>
    public IReadOnlyList<Button> RecipeButtons => _recipeButtons.Select(b => b.Button).ToArray();

    /// <summary>The "+" button: assigns one more resident to the building (a barracks or an outpost: opens <see cref="Recruit"/>).</summary>
    public Button AddWorkerButton { get; private set; } = null!;

    /// <summary>The recruit picker "+" opens on a barracks or an outpost.</summary>
    public RecruitPicker Recruit { get; private set; } = null!;

    /// <summary>The "whom?" picker of "+" at a workplace without a free laborer (wave 1b, CTRL-026).</summary>
    public WorkerPicker Picker { get; private set; } = null!;

    /// <summary>The "-" button: frees the resident assigned last.</summary>
    public Button RemoveWorkerButton { get; private set; } = null!;

    /// <summary>The number of cycles for the "Order" button.</summary>
    public SpinBox OrderCount { get; private set; } = null!;

    /// <summary>The "Order" button: make <see cref="OrderCount"/> cycles.</summary>
    public Button OrderButton { get; private set; } = null!;

    /// <summary>The infinity button: make cycles for as long as there are inputs and room.</summary>
    public Button UnlimitedButton { get; private set; } = null!;

    /// <summary>The "Stop" button: removes the order.</summary>
    public Button StopButton { get; private set; } = null!;

    /// <summary>True while the "Work" block is shown.</summary>
    public bool WorkVisible => _work.Visible;

    /// <summary>The workers line: "Workers N/M" and the names.</summary>
    public string WorkersText => _workers.Text;

    /// <summary>The order status of a workshop.</summary>
    public string OrderText => _order.Text;

    /// <summary>The status line of the work block (why it stands; wave 4: the outpost's convoy rule, the forge without its smith), empty when hidden.</summary>
    public string WorkStatusText => _idle.Visible ? _idle.Text : string.Empty;

    /// <summary>The work speed of a workshop's level (25.10.2026: an upgrade makes it faster); empty for other buildings.</summary>
    public string SpeedText => _speed.Visible ? _speed.Text : string.Empty;

    /// <summary>The inputs waiting at a workshop.</summary>
    public string BufferText => _buffer.Text;

    /// <summary>The running cycle of a workshop ("one unit: N s left"); empty while nobody makes anything.</summary>
    public string CycleText => _cycle.Visible ? _cycle.Text : string.Empty;

    /// <summary>Progress of the running cycle in thousandths; 0 while the bar is hidden.</summary>
    public int CyclePermille => _cycleBar.Visible ? (int)_cycleBar.Value : 0;

    /// <summary>The vein of a mine; empty when the block has no such line.</summary>
    public string ResourceText => _resource.Visible ? _resource.Text : string.Empty;

    /// <summary>The reason the building stands idle; empty when there is none.</summary>
    public string IdleText => _idle.Visible ? _idle.Text : string.Empty;

    private VBoxContainer BuildWork()
    {
        _work = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _work.AddThemeConstantOverride("separation", 4);
        _work.AddChild(new HSeparator());
        _work.AddChild(UiTheme.Label("ui.inspector.work", UiTheme.Muted));

        _workers = Wrapped();
        RemoveWorkerButton = WorkButton("ui.inspector.work.remove", () => SendAssign(-1), 44);
        AddWorkerButton = WorkButton("ui.inspector.work.add", () => SendAssign(1), 44);
        var workersRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _workers.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _workers.CustomMinimumSize = new Vector2(PanelWidth - 140, 0);
        workersRow.AddChild(_workers);
        workersRow.AddChild(RemoveWorkerButton);
        workersRow.AddChild(AddWorkerButton);
        _work.AddChild(workersRow);
        Recruit = new RecruitPicker();
        AddChild(Recruit);
        Picker = new WorkerPicker();
        AddChild(Picker);

        _recipe = Wrapped();
        _work.AddChild(_recipe);
        _speed = Wrapped(small: true);
        _work.AddChild(_speed);
        _recipeChoice = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, TooltipText = "ui.inspector.work.recipe.tooltip" };
        _recipeChoice.AddThemeConstantOverride("h_separation", 6);
        _work.AddChild(_recipeChoice);

        OrderCount = new SpinBox { MinValue = 1, MaxValue = MaxOrder, Value = DefaultOrder, Rounded = true, CustomMinimumSize = new Vector2(96, WorkRowHeight) };
        OrderButton = WorkButton("ui.inspector.work.order", OnOrder, 0);
        OrderButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _orderRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _orderRow.AddChild(OrderCount);
        _orderRow.AddChild(OrderButton);
        _work.AddChild(_orderRow);

        UnlimitedButton = WorkButton("ui.inspector.work.unlimited", () => SendOrder(Workshop.Unlimited), 0);
        StopButton = WorkButton("ui.inspector.work.stop", () => SendOrder(0), 0);
        UnlimitedButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        StopButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _orderButtons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _orderButtons.AddChild(UnlimitedButton);
        _orderButtons.AddChild(StopButton);
        _work.AddChild(_orderButtons);

        _order = Wrapped();
        _buffer = Wrapped(small: true);
        _resource = Wrapped();
        _idle = Wrapped(small: true);
        _idle.ThemeTypeVariation = UiTheme.WarnText;
        _cycle = Wrapped(small: true);
        _cycleBar = new ProgressBar { CustomMinimumSize = new Vector2(0, 10), ShowPercentage = false, MaxValue = PermilleOfWhole, MouseFilter = MouseFilterEnum.Ignore };
        _cycleBar.AddThemeStyleboxOverride("fill", UiTheme.Box(UiTheme.AccentLight, UiTheme.AccentLight, 0, 4, 0, 0));
        _work.AddChild(_cycleBar);
        _work.AddChild(_cycle);
        _work.AddChild(_order);
        _work.AddChild(_buffer);
        _work.AddChild(_resource);
        _work.AddChild(_idle);
        return _work;
    }

    private static Button WorkButton(string key, Action onPressed, int minWidth)
    {
        Button button = UiKit.Button(key, onPressed);
        button.CustomMinimumSize = new Vector2(minWidth, WorkRowHeight);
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
        _recipe.Visible = craft;
        _speed.Visible = craft && Construction.LevelOf(content, building).Work?.CraftSpeedPercent is not null;
        if (_speed.Visible)
        {
            SetText(_speed, BuildingText.Format(this, "ui.inspector.work.speed", Construction.LevelOf(content, building).Work!.CraftSpeedPercent!.Value));
        }

        _orderRow.Visible = craft;
        _orderButtons.Visible = craft;
        _order.Visible = craft;
        _buffer.Visible = craft;
        CycleProgress? cycle = craft ? WorkshopProgress.Of(sim, Selected) : null;
        _cycleBar.Visible = cycle is not null;
        _cycle.Visible = cycle is not null;
        if (cycle is { } running)
        {
            _cycleBar.Value = running.Permille;
            SetText(_cycle, BuildingText.Format(this, "ui.inspector.work.cycle", BuildingText.Seconds(content, running.TicksLeft)));
        }

        Workshop shop = craft ? world.Workshops.Get(Selected) : default;
        RecipeDef? recipe = craft ? content.Get<RecipeDef>(shop.Recipe) : null;
        ShowRecipeChoice(content, def, craft ? recipe : null);
        if (craft && recipe is not null)
        {
            ShowWorkshop(content, recipe, shop);
        }

        ShowResource(world, content, building, kind);
        string? reason = garrison ? null : IdleReason(sim, world, building, kind, crew, recipe, shop);

        // Wave 4: the outpost's convoy rule (SIM-009) and the forge without its smith (ECO-039) are said on the building.
        string? status = BuildingStatuses.Of(sim, Selected) switch
        {
            { Kind: BuildingStatusKind.OutpostNoEscort } => Tr("ui.inspector.status.outpost_no_escort"),
            { Kind: BuildingStatusKind.OutpostBarracksEscort } => Tr("ui.inspector.status.outpost_barracks_escort"),
            { Kind: BuildingStatusKind.NoSmith } smith => BuildingText.Format(this, "ui.inspector.status.no_smith", Tr("profession." + smith.Item + ".name"), smith.Count),
            _ => null,
        };
        if (reason is null && status is not null)
        {
            _idle.Visible = true;
            SetText(_idle, status);
            return;
        }

        _idle.Visible = reason is not null;
        if (reason is not null)
        {
            // Wave 1b: a workshop names the input it waits for ("Waits: no stone").
            string text = reason == "no_inputs" && BuildingStatuses.Of(sim, Selected) is { Kind: BuildingStatusKind.WaitsForInput } waits
                && content.TryGet(waits.Item, out ItemDef missing)
                ? BuildingText.Format(this, "ui.inspector.work.idle.no_input_item", Tr(missing.EffectiveNameKey))
                : Tr("ui.inspector.work.idle." + reason);

            // Wave 4: a forge without its smith says so under any other reason (the status line names only the first).
            if (SmithNote(sim, content, building, def) is { } smithNote)
            {
                text += "\n" + smithNote;
            }

            SetText(_idle, text);
        }
    }

    // Wave 4 (ECO-039): the note of a forge above the base tier without the smith at it, or null.
    private string? SmithNote(Simulation sim, ContentCatalog content, Building building, BuildingDef def) =>
        content.Combat.Specialists is { } work && string.Equals(def.Id, content.Combat.ForgeBuilding, StringComparison.Ordinal) && building.Level > work.BaseTier
        && !Core.Combat.WeaponTiers.HasSmith(sim, sim.World!, Selected, work)
            ? BuildingText.Format(this, "ui.inspector.status.no_smith", Tr("profession." + work.Smith + ".name"), work.BaseTier)
            : null;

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
            foreach ((Button button, _) in _recipeButtons)
            {
                button.QueueFree();
            }

            _recipeButtons.Clear();
            _recipeChoiceFor = def.Id;
            foreach (RecipeDef recipe in recipes)
            {
                string id = recipe.Id;
                Button button = WorkButton(string.Empty, () => SendRecipe(id), 0);
                button.ToggleMode = true;
                button.TooltipText = "ui.inspector.work.recipe.tooltip";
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

    private void ShowWorkshop(ContentCatalog content, RecipeDef recipe, Workshop shop)
    {
        _text.Clear();
        _text.Append(Tr("ui.inspector.work.recipe")).Append(": ");
        BuildingText.AppendItems(_text, this, content, recipe.Inputs);
        _text.Append(" -> ");
        BuildingText.AppendItems(_text, this, content, recipe.Outputs);
        SetText(_recipe, _text.ToString());

        if (shop.IsUnlimited)
        {
            SetText(_order, Tr("ui.inspector.work.order_unlimited"));
        }
        else if (shop.Ordered == 0)
        {
            SetText(_order, Tr("ui.inspector.work.order_none"));
        }
        else
        {
            SetText(_order, BuildingText.Format(this, "ui.inspector.work.order_left", shop.Remaining, shop.Ordered));
        }

        _text.Clear();
        _text.Append(Tr("ui.inspector.work.buffer")).Append(": ");
        bool any = false;
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (content.TryGetId(input.Item, out DefId id) && shop.Buffer.Count(id) is int count and > 0)
            {
                _text.Append(any ? ", " : string.Empty).Append(BuildingText.ItemName(this, content, input.Item)).Append(' ')
                    .Append(count.ToString(CultureInfo.InvariantCulture));
                any = true;
            }
        }

        _text.Append(any ? string.Empty : Tr("ui.inspector.stock_empty"));
        SetText(_buffer, _text.ToString());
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

    // The key suffix of the one reason the building makes nothing now, or null when someone works here or the reason is
    // not known for sure (an input that the storages hold in too small amounts is not reported).
    private string? IdleReason(Simulation sim, GameWorld world, Building building, JobKind kind, IReadOnlyList<EntityId> crew,
        RecipeDef? recipe, Workshop shop)
    {
        ContentCatalog content = sim.Content;
        if (IsWorkedNow(world))
        {
            return null;
        }

        string? output = null;
        if (kind == JobKind.Craft)
        {
            if (recipe is null)
            {
                return null;
            }

            if (shop.Ordered == 0 || (!shop.IsUnlimited && shop.Remaining == 0))
            {
                return "no_order";
            }

            output = recipe.Output.Item;

            // Wave 1b (CTRL-022): the product reached its "hold N".
            if (content.TryGetId(output, out DefId product) && !StockLimits.IsWanted(sim, product))
            {
                return "limit_reached";
            }
        }
        else if (kind == JobKind.Mine)
        {
            (ResourceKind vein, _) = Mines.VeinUnder(content, world, building);
            if (vein == ResourceKind.None)
            {
                return "vein_empty";
            }

            output = WorldNames.VeinName(vein);
        }
        else
        {
            output = Construction.LevelOf(content, building).Work?.Item;
        }

        // A field or a mine whose item reached its stock limit (wave 1b): its people rest or do hands work.
        if (kind != JobKind.Craft && output is not null && content.TryGetId(output, out DefId gathered) && !StockLimits.IsWanted(sim, gathered))
        {
            return "limit_reached";
        }

        if (crew.Count == 0)
        {
            return "no_workers";
        }

        if (output is not null && content.TryGetId(output, out DefId outputId) && Storages.FindNearest(sim, building.X, building.Y, outputId, EntityId.None, StorageScope.Main, out _) == EntityId.None)
        {
            return "storage_full";
        }

        return recipe is not null && LacksInput(sim, building, recipe, shop) ? "no_inputs" : null;
    }

    // True when a resident has a job at the selected building (it fetches, makes or carries something for it).
    private bool IsWorkedNow(GameWorld world)
    {
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (jobs[i].Kind != JobKind.None && jobs[i].Building == Selected)
            {
                return true;
            }
        }

        return false;
    }

    // True when an input of one cycle is neither in the buffer nor in any storage.
    private static bool LacksInput(Simulation sim, Building building, RecipeDef recipe, Workshop shop)
    {
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (sim.Content.TryGetId(input.Item, out DefId id) && shop.Buffer.Count(id) < input.Count
                && Storages.FindNearestHolding(sim, building.X, building.Y, id, EntityId.None, StorageScope.Main, out _) == EntityId.None)
            {
                return true;
            }
        }

        return false;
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

    private void OnOrder()
    {
        OrderCount.Apply();
        SendOrder((int)OrderCount.Value);
    }

    private void SendOrder(int count)
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new SetWorkshopOrderCommand(Selected, count));
        }
    }
}
