using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// What the workshop's inspector block and the window «Производство» share (iteration 2, В5, 04_ui_design.md §B2): the four order
/// modes («Сделать N / Держать N / Бесконечно / Стоп») and the command of each, the <see cref="RecipeCard"/> of a workshop read
/// from Core, the time in game hours, the one reason a building with work makes nothing. Everything is read from Core; the card
/// only sends commands.
/// </summary>
public static class WorkshopUi
{
    /// <summary>«Сделать N»: an order of N cycles (<see cref="SetWorkshopOrderCommand"/>).</summary>
    public const int ModeMake = 0;

    /// <summary>«Держать N»: keep N in the main storages (<see cref="SetWorkshopKeepCommand"/>).</summary>
    public const int ModeKeep = 1;

    /// <summary>«Бесконечно»: an unlimited order, stopped only by the storages and their stock limit.</summary>
    public const int ModeUnlimited = 2;

    /// <summary>«Стоп»: no order.</summary>
    public const int ModeStop = 3;

    /// <summary>The number the stepper starts with (the last one the player chose stays).</summary>
    public const int DefaultAmount = 10;

    /// <summary>The largest number of the stepper.</summary>
    public const int MaxAmount = 999;

    /// <summary>The reason key of a workshop keeping its stock (not a problem: the filter «стоят» leaves it out).</summary>
    public const string KeepReached = "keep_reached";

    // Raw materials for fewer cycles than the two input sets a workshop's buffer holds are «мало».
    private const int LowSets = 2;

    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    /// <summary>The translation keys of the modes, in mode order.</summary>
    public static IReadOnlyList<string> ModeKeys { get; } =
        ["ui.production.mode.make", "ui.production.mode.keep", "ui.production.mode.unlimited", "ui.production.mode.stop"];

    /// <summary>The mode <paramref name="shop"/> is in: a keep, an unlimited order, an order (also a finished one), or none.</summary>
    public static int ModeOf(Workshop shop) =>
        shop.IsKeeping ? ModeKeep : shop.IsUnlimited ? ModeUnlimited : shop.Ordered > 0 ? ModeMake : ModeStop;

    /// <summary>The command that puts <paramref name="building"/> into <paramref name="mode"/> with the number <paramref name="amount"/>.</summary>
    public static ISimCommand CommandFor(EntityId building, int mode, long amount)
    {
        int count = (int)Math.Clamp(amount, 1, MaxAmount);
        return mode switch
        {
            ModeMake => new SetWorkshopOrderCommand(building, count),
            ModeKeep => new SetWorkshopKeepCommand(building, count),
            ModeUnlimited => new SetWorkshopOrderCommand(building, Workshop.Unlimited),
            _ => new SetWorkshopOrderCommand(building, 0),
        };
    }

    /// <summary>A recipe card with the four modes; <paramref name="compact"/> for the inspector.</summary>
    public static RecipeCard NewCard(string id, bool compact)
    {
        var card = new RecipeCard(id, ModeKeys, MaxAmount, 1, 1, compact);
        card.Amount.SetValueNoSignal(DefaultAmount);
        return card;
    }

    /// <summary>
    /// Connects the card to the game: a mode chosen sends its command with the stepper's number (2 clicks for «Сделать 10»:
    /// the building and the mode); a number changed in «Сделать N» or «Держать N» sends it again.
    /// </summary>
    public static void Wire(RecipeCard card, Func<SimulationHost?> host, Func<EntityId> building)
    {
        ArgumentNullException.ThrowIfNull(card);
        card.Modes.Chosen += mode => Send(host(), building(), mode, card.Amount.Value);
        card.Amount.ValueChanged += value =>
        {
            if (card.Modes.Selected is ModeMake or ModeKeep)
            {
                Send(host(), building(), card.Modes.Selected, value);
            }
        };
    }

    /// <summary>Shows workshop <paramref name="building"/> on <paramref name="card"/>.</summary>
    public static void Fill(Node owner, RecipeCard card, CoreSimulation sim, EntityId building, Building b, Workshop shop, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(card);
        ContentCatalog content = sim.Content;
        var inputs = new RecipePart[recipe.Inputs.Count];
        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i] = new RecipePart(ItemIcon(recipe.Inputs[i].Item), recipe.Inputs[i].Count);
        }

        int percent = Construction.LevelOf(content, b).Work?.CraftSpeedPercent ?? 100;
        long cycle = (long)recipe.CycleTicks * 100 / Math.Max(1, percent);
        (StatusKind rawKind, string rawText) = Raw(owner, sim, shop, recipe);
        long stocked = content.TryGetId(recipe.Output.Item, out DefId output) ? WorkshopKeepState.Stocked(sim, output) : 0;
        int mode = ModeOf(shop);
        long amount = mode switch
        {
            ModeMake => shop.Ordered,
            ModeKeep => shop.Keep,
            _ => card.Amount.Value,
        };
        string counter = mode switch
        {
            ModeMake => BuildingText.Format(owner, "ui.production.counter", shop.Ordered - shop.Remaining, shop.Ordered),
            ModeKeep => BuildingText.Format(owner, "ui.production.counter", Math.Min(stocked, shop.Keep), shop.Keep),
            ModeUnlimited => owner.Tr("ui.production.unlimited_note"),
            _ => string.Empty,
        };
        card.Set(new RecipeView(inputs, new RecipePart(ItemIcon(recipe.Output.Item), recipe.Output.Count), Duration(owner, sim, cycle), rawKind, rawText,
            mode, amount, BuildingText.Format(owner, "ui.production.stock", stocked), WorkshopProgress.Of(sim, building)?.Permille ?? 0, counter));
    }

    /// <summary>A span of ticks in game hours and minutes («4 ч 48 мин», «4 ч», «20 мин»; at least a minute).</summary>
    public static string Duration(Node owner, CoreSimulation sim, long ticks)
    {
        ArgumentNullException.ThrowIfNull(owner);
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = Math.Max(1, ((ticks * 60) + perHour - 1) / perHour);
        long hours = minutes / 60;
        minutes %= 60;
        return hours == 0 ? BuildingText.Format(owner, "ui.time.minutes", minutes)
            : minutes == 0 ? BuildingText.Format(owner, "ui.time.hours", hours)
            : BuildingText.Format(owner, "ui.time.hours_minutes", hours, minutes);
    }

    /// <summary>The icon of item <paramref name="itemId"/> from the icon atlas, or null.</summary>
    public static Texture2D? ItemIcon(string itemId) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.Items, itemId)) : null;

    /// <summary>The symbol of building type <paramref name="buildingId"/> from the icon atlas, or null.</summary>
    public static Texture2D? BuildingIcon(string buildingId) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.Buildings, buildingId)) : null;

    /// <summary>The icon of window <paramref name="window"/> from the icon atlas, or null.</summary>
    public static Texture2D? WindowIcon(string window) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.Windows, window)) : null;

    /// <summary>
    /// The key suffix (<c>ui.inspector.work.idle.*</c>) of the one reason a building with work makes nothing now, or null when
    /// someone works there or the reason is not known for sure (an input that the storages hold in too small amounts is not
    /// reported). A workshop that keeps its stock says <see cref="KeepReached"/>.
    /// </summary>
    public static string? IdleReason(CoreSimulation sim, EntityId entity, Building building, JobKind kind, int crew, RecipeDef? recipe, Workshop shop)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        if (IsWorkedNow(world, entity))
        {
            return null;
        }

        string? output;
        if (kind == JobKind.Craft)
        {
            if (recipe is null)
            {
                return null;
            }

            if (!shop.IsUnlimited && !shop.IsKeeping && shop.Remaining == 0)
            {
                return "no_order";
            }

            if (shop.IsKeeping && WorkshopKeepState.CyclesWanted(sim, shop, recipe) == 0)
            {
                return KeepReached;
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

        if (crew == 0)
        {
            return "no_workers";
        }

        if (output is not null && content.TryGetId(output, out DefId outputId)
            && Storages.FindNearest(sim, building.X, building.Y, outputId, EntityId.None, StorageScope.Main, out _) == EntityId.None)
        {
            return "storage_full";
        }

        return recipe is not null && LacksInput(sim, building, recipe, shop) ? "no_inputs" : null;
    }

    /// <summary>
    /// The phrase of <see cref="IdleReason"/> (a workshop names the input it waits for, a keep its number and stock), or null for
    /// no reason.
    /// </summary>
    public static string? IdleText(Node owner, CoreSimulation sim, EntityId entity, string? reason, Workshop shop, RecipeDef? recipe)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (reason is null)
        {
            return null;
        }

        if (reason == "no_inputs" && BuildingStatuses.Of(sim, entity) is { Kind: BuildingStatusKind.WaitsForInput } waits
            && sim.Content.TryGet(waits.Item, out ItemDef missing))
        {
            return BuildingText.Format(owner, "ui.inspector.work.idle.no_input_item", owner.Tr(missing.EffectiveNameKey));
        }

        if (reason == KeepReached && recipe is not null && sim.Content.TryGetId(recipe.Output.Item, out DefId output))
        {
            return BuildingText.Format(owner, "ui.inspector.work.idle.keep_reached", shop.Keep, WorkshopKeepState.Stocked(sim, output));
        }

        return owner.Tr("ui.inspector.work.idle." + reason);
    }

    /// <summary>«Имя, профессия · навык N» of the first worker of <paramref name="crew"/> (the recipe's skill), or «нет работника».</summary>
    public static string WorkerText(Node owner, CoreSimulation sim, IReadOnlyList<EntityId> crew, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (crew.Count == 0 || !sim.World!.Residents.TryGet(crew[0], out Resident resident))
        {
            return owner.Tr("ui.production.no_worker");
        }

        int skill = -1;
        for (int i = 0; i < SkillNames.All.Count; i++)
        {
            skill = string.Equals(SkillNames.All[i], recipe.Skill, StringComparison.Ordinal) ? i : skill;
        }

        string profession = owner.Tr("profession." + sim.Content.Get(resident.Profession).Id + ".name");
        return BuildingText.Format(owner, "ui.production.worker", NameOf(sim.Content, resident), profession, skill < 0 ? 0 : resident.Skills.Get(skill));
    }

    // The resident's name from the list residents draw it from (as in the residents window).
    private static string NameOf(ContentCatalog content, Resident resident)
    {
        foreach (NameListDef list in content.Names)
        {
            if (string.Equals(list.Id, "human_names", StringComparison.Ordinal) && (uint)resident.Name < (uint)list.Names.Count)
            {
                return list.Names[resident.Name];
            }
        }

        return "?";
    }

    // The raw materials of one cycle: missing (with the number), low (less than the buffer's two sets) or there.
    private static (StatusKind Kind, string Text) Raw(Node owner, CoreSimulation sim, Workshop shop, RecipeDef recipe)
    {
        ContentCatalog content = sim.Content;
        (StatusKind kind, string item, long have, long need) = (StatusKind.Good, string.Empty, 0, 0);
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (!content.TryGetId(input.Item, out DefId id))
            {
                continue;
            }

            long stock = WorkshopKeepState.Stocked(sim, id) + shop.Buffer.Count(id);
            StatusKind here = stock < input.Count ? StatusKind.Bad : stock < (long)input.Count * LowSets ? StatusKind.Warn : StatusKind.Good;
            if (item.Length == 0 || here > kind)
            {
                (kind, item, have, need) = (here, input.Item, stock, input.Count);
            }
        }

        string name = item.Length == 0 ? string.Empty : BuildingText.ItemName(owner, content, item);
        return kind switch
        {
            StatusKind.Bad => (kind, BuildingText.Format(owner, "ui.production.raw.none", name, have, need)),
            StatusKind.Warn => (kind, BuildingText.Format(owner, "ui.production.raw.low", name, have)),
            _ => (kind, BuildingText.Format(owner, "ui.production.raw.ok", name, have)),
        };
    }

    // True when a resident has a job at `building` (it fetches, makes or carries something for it).
    private static bool IsWorkedNow(GameWorld world, EntityId building)
    {
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < jobs.Length; i++)
        {
            if (jobs[i].Kind != JobKind.None && jobs[i].Building == building)
            {
                return true;
            }
        }

        return false;
    }

    // True when an input of one cycle is neither in the buffer nor in any storage.
    private static bool LacksInput(CoreSimulation sim, Building building, RecipeDef recipe, Workshop shop)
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

    private static void Send(SimulationHost? host, EntityId building, int mode, long amount)
    {
        if (host is { IsRunning: true } && building != EntityId.None)
        {
            host.Send(CommandFor(building, mode, amount));
        }
    }

    private static AtlasTexture? Icon(string? iconId)
    {
        if (iconId is null || IconAtlas.Texture is not { } atlas || !IconAtlasLayout.Has(iconId))
        {
            return null;
        }

        if (!_icons.TryGetValue(iconId, out AtlasTexture? icon))
        {
            icon = new AtlasTexture { Atlas = atlas, Region = IconAtlas.Region(iconId) };
            _icons[iconId] = icon;
        }

        return icon;
    }
}

/// <summary>
/// The window «Производство» (iteration 2, В5, 04_ui_design.md §B2; key P): every workshop of the settlement at once, each with its
/// building, its worker and the recipe's skill, its speed, the one reason it stands, and its <see cref="RecipeCard"/> with the
/// order modes. Filters (tabs): all, standing (with their number; chosen by itself on opening when there are any), working. A
/// workshop that keeps its stock is not standing: it waits for the stock to fall.
/// </summary>
public partial class ProductionWindow : KitWindow
{
    /// <summary>Tab «все».</summary>
    public const int FilterAll = 0;

    /// <summary>Tab «стоят».</summary>
    public const int FilterIdle = 1;

    /// <summary>Tab «работают».</summary>
    public const int FilterWorking = 2;

    private readonly List<ProductionRow> _rows = [];
    private Label _empty = null!;
    private int _filter = FilterAll;

    /// <summary>The rows shown now (smoke tests), in entity order.</summary>
    public IEnumerable<ProductionRow> ShownRows => _rows.Where(r => r.Visible);

    /// <summary>The chosen filter.</summary>
    public int Filter => _filter;

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.L;

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.P;

    /// <inheritdoc/>
    protected override string TitleKey => "ui.production.title";

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => WorkshopUi.WindowIcon("production");

    /// <inheritdoc/>
    protected override IReadOnlyList<string> TabKeys => ["ui.production.filter.all", "ui.production.filter.idle", "ui.production.filter.working"];

    /// <inheritdoc/>
    protected override string? HelpKey => "ui.production.help";

    /// <summary>The row of <paramref name="building"/>, or null.</summary>
    public ProductionRow? RowOf(EntityId building) => _rows.FirstOrDefault(r => r.Visible && r.Building == building);

    /// <summary>Chooses a filter as the tabs do.</summary>
    public void ShowFilter(int filter)
    {
        _filter = Math.Clamp(filter, FilterAll, FilterWorking);
        Tabs?.Select(_filter);
        Refresh();
    }

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.ThemeTypeVariation = UiTheme.LooseColumn;
        _empty = UiTheme.Label("ui.production.empty", UiTheme.Muted);
        _empty.Name = "Empty";
        body.AddChild(_empty);
        TabChosen += index =>
        {
            _filter = index;
            Refresh();
        };
        Opened += OnOpened;
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        int index = 0;
        int idle = 0;
        int working = 0;
        ReadOnlySpan<EntityId> shops = world.Workshops.Entities;
        for (int i = 0; i < shops.Length; i++)
        {
            EntityId entity = shops[i];
            if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
                || building.State == BuildingState.Constructing)
            {
                continue;
            }

            if (index == _rows.Count)
            {
                var row = new ProductionRow(() => Host, index);
                _rows.Add(row);
                Body.AddChild(row);
            }

            ProductionRow shown = _rows[index++];
            bool stands = shown.Show(sim, entity, building);
            idle += stands ? 1 : 0;
            working += shown.IsWorking ? 1 : 0;
            shown.Visible = _filter switch
            {
                FilterIdle => stands,
                FilterWorking => shown.IsWorking,
                _ => true,
            };
        }

        for (int i = index; i < _rows.Count; i++)
        {
            _rows[i].Visible = false;
            _rows[i].Forget();
        }

        if (Tabs is { } tabs)
        {
            tabs.Tabs[FilterIdle].SetCount(idle);
            tabs.Tabs[FilterWorking].SetCount(working);
        }

        _empty.Visible = !_rows.Any(r => r.Visible);
    }

    // On opening: the filter «стоят» when some workshop stands (the second click of «найти, почему стоит» is saved).
    private void OnOpened()
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        bool any = false;
        foreach (EntityId entity in world.Workshops.Entities)
        {
            if (world.Buildings.TryGet(entity, out Building building) && building.Settlement == Building.PlayerSettlement
                && building.State == BuildingState.Active && Stands(host.Simulation, entity, building))
            {
                any = true;
                break;
            }
        }

        _filter = any ? FilterIdle : FilterAll;
        Tabs?.Select(_filter);
    }

    // True when the workshop stands for a reason the player can act on (a keep that is reached is not one).
    private static bool Stands(CoreSimulation sim, EntityId entity, Building building)
    {
        Workshop shop = sim.World!.Workshops.Get(entity);
        RecipeDef recipe = sim.Content.Get<RecipeDef>(shop.Recipe);
        string? reason = WorkshopUi.IdleReason(sim, entity, building, JobKind.Craft, WorkCrews.Of(sim.World, entity).Count, recipe, shop);
        return reason is not null && reason != WorkshopUi.KeepReached;
    }
}

/// <summary>One workshop of <see cref="ProductionWindow"/>: its head line (building, worker, speed, state) and its recipe card.</summary>
public partial class ProductionRow : VBoxContainer
{
    private readonly TextureRect _icon;
    private readonly Label _name;
    private readonly Label _worker;
    private readonly Label _speed;

    /// <summary>A row with the index <paramref name="index"/> in its ids; its card sends through the host <paramref name="host"/> gives.</summary>
    public ProductionRow(Func<SimulationHost?> host, int index)
    {
        string n = index.ToString(CultureInfo.InvariantCulture);
        KitIds.Set(this, "ProductionRow" + n);
        ThemeTypeVariation = UiTheme.TightColumn;
        MouseFilter = MouseFilterEnum.Ignore;
        var head = new HBoxContainer { Name = "Head", MouseFilter = MouseFilterEnum.Ignore };
        _icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _name = UiTheme.Label(string.Empty, UiTheme.Strong);
        _name.Name = "Name";
        _worker = UiTheme.Label(string.Empty, UiTheme.Muted);
        _worker.Name = "Worker";
        _speed = UiTheme.Label(string.Empty, UiTheme.Muted);
        _speed.Name = "Speed";
        Status = new StatusLine("ProductionStatus" + n) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        head.AddChild(_icon);
        head.AddChild(_name);
        head.AddChild(_worker);
        head.AddChild(_speed);
        head.AddChild(Status);
        AddChild(head);
        Card = WorkshopUi.NewCard("ProductionCard" + n, compact: false);
        WorkshopUi.Wire(Card, host, () => Building);
        AddChild(Card);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public ProductionRow()
        : this(() => null, 0)
    {
    }

    /// <summary>The workshop shown, or <see cref="EntityId.None"/>.</summary>
    public EntityId Building { get; private set; }

    /// <summary>True while someone works there.</summary>
    public bool IsWorking { get; private set; }

    /// <summary>The recipe card.</summary>
    public RecipeCard Card { get; }

    /// <summary>The line «работает» or the reason it stands.</summary>
    public StatusLine Status { get; }

    /// <summary>The building's name as shown.</summary>
    public string NameText => _name.Text;

    /// <summary>The worker as shown («Имя, профессия · навык N»).</summary>
    public string WorkerText => _worker.Text;

    /// <summary>Shows workshop <paramref name="entity"/>; returns true when it stands for a reason the player can act on.</summary>
    public bool Show(CoreSimulation sim, EntityId entity, Building building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Building = entity;
        ContentCatalog content = sim.Content;
        BuildingDef def = Construction.DefOf(content, building);
        Workshop shop = sim.World!.Workshops.Get(entity);
        RecipeDef recipe = content.Get<RecipeDef>(shop.Recipe);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(sim.World, entity);
        _icon.Texture = WorkshopUi.BuildingIcon(def.Id);
        Put(_name, BuildingText.Format(this, "ui.production.building", Tr(BuildingText.NameKey(def.Id)), building.Level));
        Put(_worker, WorkshopUi.WorkerText(this, sim, crew, recipe));
        Put(_speed, BuildingText.Format(this, "ui.production.speed", Construction.LevelOf(content, building).Work?.CraftSpeedPercent ?? 100));
        bool active = building.State == BuildingState.Active;
        string? reason = active ? WorkshopUi.IdleReason(sim, entity, building, JobKind.Craft, crew.Count, recipe, shop) : null;
        IsWorking = active && reason is null;
        if (!active)
        {
            Status.Set(StatusKind.Muted, Tr(BuildingText.StateKey(building.State)));
        }
        else if (reason is null)
        {
            Status.Set(StatusKind.Good, Tr("ui.production.working"));
        }
        else
        {
            Status.Set(reason == WorkshopUi.KeepReached ? StatusKind.Info : StatusKind.Bad, WorkshopUi.IdleText(this, sim, entity, reason, shop, recipe)!);
        }

        WorkshopUi.Fill(this, Card, sim, entity, building, shop, recipe);
        return reason is not null && reason != WorkshopUi.KeepReached;
    }

    /// <summary>Forgets the workshop of a hidden row.</summary>
    public void Forget() => Building = EntityId.None;

    private static void Put(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }
}
