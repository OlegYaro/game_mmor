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
/// residents work (farm, mine, workshop) the assigned workers with the buttons "+" and "-", for a workshop the recipe, the
/// order and the input buffer, for a mine the vein, for a pasture the hides waiting, and one line with the reason the
/// building stands idle. Everything shown is read from Core; the buttons only send commands.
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
    private Label _order = null!;
    private Label _buffer = null!;
    private Label _resource = null!;
    private Label _idle = null!;
    private HBoxContainer _orderRow = null!;
    private HBoxContainer _orderButtons = null!;
    private IReadOnlyList<string> _names = [];

    /// <summary>The "+" button: assigns one more resident to the building.</summary>
    public Button AddWorkerButton { get; private set; } = null!;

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

    /// <summary>The inputs waiting at a workshop.</summary>
    public string BufferText => _buffer.Text;

    /// <summary>The vein of a mine or the hides waiting at a pasture; empty when the block has no such line.</summary>
    public string ResourceText => _resource.Visible ? _resource.Text : string.Empty;

    /// <summary>The reason the building stands idle; empty when there is none.</summary>
    public string IdleText => _idle.Visible ? _idle.Text : string.Empty;

    private VBoxContainer BuildWork()
    {
        _work = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _work.AddThemeConstantOverride("separation", 4);
        _work.AddChild(UiKit.Label("ui.inspector.work", 16));

        _workers = Wrapped();
        RemoveWorkerButton = WorkButton("ui.inspector.work.remove", () => SendAssign(-1), 44);
        AddWorkerButton = WorkButton("ui.inspector.work.add", () => SendAssign(1), 44);
        var workersRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _workers.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _workers.CustomMinimumSize = new Vector2(PanelWidth - 120, 0);
        workersRow.AddChild(_workers);
        workersRow.AddChild(RemoveWorkerButton);
        workersRow.AddChild(AddWorkerButton);
        _work.AddChild(workersRow);

        _recipe = Wrapped();
        _work.AddChild(_recipe);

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
        _work.Visible = building.State == BuildingState.Active && WorkCrews.TryGetWork(content, building, out kind, out slots);
        if (!_work.Visible)
        {
            return;
        }

        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, Selected);
        AddWorkerButton.Disabled = crew.Count >= slots;
        RemoveWorkerButton.Disabled = crew.Count == 0;
        ShowWorkers(world, content, crew, slots);

        bool craft = kind == JobKind.Craft && world.Workshops.TryGet(Selected, out _);
        _recipe.Visible = craft;
        _orderRow.Visible = craft;
        _orderButtons.Visible = craft;
        _order.Visible = craft;
        _buffer.Visible = craft;
        Workshop shop = default;
        RecipeDef? recipe = craft ? content.RecipeOf(def.Id) : null;
        if (craft && recipe is not null)
        {
            shop = world.Workshops.Get(Selected);
            ShowWorkshop(content, recipe, shop);
        }

        ShowResource(world, content, building, kind);
        string? reason = IdleReason(sim, world, building, kind, crew, recipe, shop);
        _idle.Visible = reason is not null;
        if (reason is not null)
        {
            SetText(_idle, Tr("ui.inspector.work.idle." + reason));
        }
    }

    private void ShowWorkers(GameWorld world, ContentCatalog content, IReadOnlyList<EntityId> crew, int slots)
    {
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.inspector.work.workers", crew.Count, slots));
        if (_names.Count == 0)
        {
            LoadNames(content);
        }

        for (int i = 0; i < crew.Count; i++)
        {
            _text.Append(i == 0 ? "\n" : ", ");
            _text.Append(world.Residents.TryGet(crew[i], out Resident resident) && (uint)resident.Name < (uint)_names.Count ? _names[resident.Name] : "?");
        }

        SetText(_workers, _text.ToString());
    }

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

    // A mine's vein (kind and stock under the footprint) or a pasture's waiting bonus; hidden for the other work.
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
        else if (kind == JobKind.Farm && Construction.LevelOf(content, building).Work?.Bonus is { } bonus && world.WorkBonuses.TryGet(Selected, out WorkBonus waiting))
        {
            _resource.Visible = true;
            SetText(_resource, BuildingText.Format(this, "ui.inspector.work.bonus", BuildingText.ItemName(this, content, bonus.Item), waiting.Waiting));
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

        if (crew.Count == 0)
        {
            return "no_workers";
        }

        if (output is not null && content.TryGetId(output, out DefId outputId) && Storages.FindNearest(sim, building.X, building.Y, outputId, EntityId.None, out _) == EntityId.None)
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
                && Storages.FindNearestHolding(sim, building.X, building.Y, id, EntityId.None, out _) == EntityId.None)
            {
                return true;
            }
        }

        return false;
    }

    private void SendAssign(int delta)
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new AssignWorkerCommand(Selected, delta));
        }
    }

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
