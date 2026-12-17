using Godot;

namespace Game.Ui.Kit;

/// <summary>One side of a recipe: an icon and a count.</summary>
/// <param name="Icon">The item's icon, or null.</param>
/// <param name="Count">How many.</param>
public sealed record RecipePart(Texture2D? Icon, long Count);

/// <summary>What a <see cref="RecipeCard"/> shows now.</summary>
/// <param name="Inputs">What one cycle takes.</param>
/// <param name="Output">What it makes.</param>
/// <param name="Time">The cycle in game hours and minutes («4 ч 48 мин», formatted by the panel).</param>
/// <param name="Raw">The state of the raw materials («есть 140», «! 0 из 2»).</param>
/// <param name="RawText">The phrase of the raw materials.</param>
/// <param name="Mode">The chosen order mode (index into the card's modes).</param>
/// <param name="Amount">The number of the mode («Сделать 10», «Держать 10»).</param>
/// <param name="Stock">«на складе 4», or empty.</param>
/// <param name="CyclePermille">How far the current cycle is, 0..1000.</param>
/// <param name="Counter">«4 из 10», or empty.</param>
public sealed record RecipeView(
    IReadOnlyList<RecipePart> Inputs,
    RecipePart Output,
    string Time,
    StatusKind Raw,
    string RawText,
    int Mode,
    long Amount,
    string Stock,
    int CyclePermille,
    string Counter);

/// <summary>
/// The card of one recipe of a workshop (iteration 2, В2, 04_ui_design.md §A6 and §B2): inputs → output as chips, the time, the
/// raw materials as a status line, the order mode (segments) and its number (stepper), the bar of the cycle and «4 из 10». The
/// modes and the stepper's range come from the panel (wave 2-D: «Сделать N / Держать N / Бесконечно / Стоп»); the card only shows
/// and reports.
/// </summary>
public partial class RecipeCard : PanelContainer
{
    private readonly HBoxContainer _inputs;
    private readonly ResourceChip _output;
    private readonly Label _time;
    private readonly StatusLine _raw;
    private readonly Label _stock;
    private readonly Bar _cycle;
    private readonly Label _counter;

    /// <summary>
    /// A recipe card with the id <paramref name="id"/>, the order modes <paramref name="modeKeys"/> (translation keys) and the
    /// stepper's range (from <paramref name="amountMin"/>). A <paramref name="compact"/> card (the inspector, 360 wide) puts the raw
    /// materials and the number on lines of their own under the recipe and the modes; the wide one (the window «Производство»)
    /// keeps each on the line of the recipe and of the modes.
    /// </summary>
    public RecipeCard(string id, IReadOnlyList<string> modeKeys, long amountMax, long amountStep, long amountMin = 0, bool compact = false)
    {
        KitIds.Set(this, id);
        ThemeTypeVariation = UiTheme.InsetPanel;
        MouseFilter = MouseFilterEnum.Pass;
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore };

        var recipe = new HBoxContainer { Name = "Recipe", MouseFilter = MouseFilterEnum.Ignore };
        _inputs = new HBoxContainer { Name = "Inputs", MouseFilter = MouseFilterEnum.Ignore };
        Label arrow = UiTheme.Label("→", UiTheme.Strong);
        arrow.Name = "Arrow";
        _output = new ResourceChip("Output");
        _time = UiTheme.Label(string.Empty, UiTheme.Muted);
        _time.Name = "Time";
        _raw = new StatusLine("Raw") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        recipe.AddChild(_inputs);
        recipe.AddChild(arrow);
        recipe.AddChild(_output);
        recipe.AddChild(_time);

        var order = new HBoxContainer { Name = "Order", MouseFilter = MouseFilterEnum.Ignore };
        Modes = new Segmented("Modes", modeKeys);
        Amount = new Stepper("Amount", amountMin, amountMax, amountStep);
        _stock = UiTheme.Label(string.Empty, UiTheme.Muted);
        _stock.Name = "Stock";
        _stock.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _stock.HorizontalAlignment = HorizontalAlignment.Right;
        order.AddChild(Modes);

        var progress = new HBoxContainer { Name = "Progress", MouseFilter = MouseFilterEnum.Ignore };
        _cycle = new Bar("Cycle") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _counter = UiTheme.Label(string.Empty, UiTheme.Strong);
        _counter.Name = "Counter";
        progress.AddChild(_cycle);
        progress.AddChild(_counter);

        column.AddChild(recipe);
        if (compact)
        {
            // Narrow: the stock at the end of the recipe line, the raw materials under it, the number in front of the bar.
            recipe.AddChild(_stock);
            column.AddChild(_raw);
            column.AddChild(order);
            progress.AddChild(Amount);
            progress.MoveChild(Amount, 0);
        }
        else
        {
            recipe.AddChild(_raw);
            order.AddChild(Amount);
            order.AddChild(_stock);
            column.AddChild(order);
        }

        column.AddChild(progress);
        AddChild(column);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public RecipeCard()
        : this("RecipeCard", [], 0, 1)
    {
    }

    /// <summary>The order modes (the panel listens to <see cref="Segmented.Chosen"/>).</summary>
    public Segmented Modes { get; }

    /// <summary>The number of the mode (the panel listens to <see cref="Stepper.ValueChanged"/>).</summary>
    public Stepper Amount { get; }

    /// <summary>The line of the raw materials as shown (smoke tests).</summary>
    public StatusLine Raw => _raw;

    /// <summary>The cycle time as shown («4 ч 48 мин»).</summary>
    public string TimeText => _time.Text;

    /// <summary>«на складе 4» as shown, or empty.</summary>
    public string StockText => _stock.Text;

    /// <summary>«4 из 10» as shown, or empty.</summary>
    public string CounterText => _counter.Text;

    /// <summary>Shows <paramref name="view"/>; reuses its chips.</summary>
    public void Set(RecipeView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        while (_inputs.GetChildCount() > view.Inputs.Count)
        {
            Node last = _inputs.GetChild(_inputs.GetChildCount() - 1);
            _inputs.RemoveChild(last);
            last.QueueFree();
        }

        for (int i = 0; i < view.Inputs.Count; i++)
        {
            if (i >= _inputs.GetChildCount())
            {
                _inputs.AddChild(new ResourceChip("Input" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }

            var chip = (ResourceChip)_inputs.GetChild(i);
            chip.SetIcon(view.Inputs[i].Icon);
            chip.SetStock(view.Inputs[i].Count);
        }

        _output.SetIcon(view.Output.Icon);
        _output.SetStock(view.Output.Count);
        _time.Text = view.Time;
        _raw.Set(view.Raw, view.RawText);
        Modes.Select(view.Mode);
        if (!Amount.IsEditing)
        {
            Amount.SetValueNoSignal(view.Amount);
        }

        _stock.Text = view.Stock;
        _cycle.Set(Math.Clamp(view.CyclePermille, 0, 1000), 1000);
        _counter.Text = view.Counter;
        _counter.Visible = view.Counter.Length > 0;
    }
}
