using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// A row of joined choices of the Kit (iteration 2, В2): one is chosen (the order modes «Сделать N / Держать N / Бесконечно /
/// Стоп», the raid's mode, the battle speed). <see cref="Chosen"/> fires when the player picks another one.
/// </summary>
public partial class Segmented : HBoxContainer
{
    private readonly ButtonGroup _group = new() { AllowUnpress = false };
    private readonly List<Button> _options = [];

    /// <summary>A segmented choice with the id <paramref name="id"/> and one option per translation key.</summary>
    public Segmented(string id, IReadOnlyList<string> optionKeys)
    {
        ArgumentNullException.ThrowIfNull(optionKeys);
        KitIds.Set(this, id);
        ThemeTypeVariation = UiTheme.TightRow;
        MouseFilter = MouseFilterEnum.Ignore;
        for (int i = 0; i < optionKeys.Count; i++)
        {
            int index = i;
            var option = new Button
            {
                Name = "Option" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Text = optionKeys[i],
                ToggleMode = true,
                ButtonGroup = _group,
                FocusMode = FocusModeEnum.None,
                ThemeTypeVariation = UiTheme.TabButton,
                CustomMinimumSize = new Vector2(0, Tok.ButtonCompactHeight),
            };
            option.Pressed += () => Chosen?.Invoke(index);
            _options.Add(option);
            AddChild(option);
        }

        Select(0);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public Segmented()
        : this("Segmented", [])
    {
    }

    /// <summary>Raised with the index the player chose.</summary>
    public event Action<int>? Chosen;

    /// <summary>The chosen index, or -1.</summary>
    public int Selected => _options.FindIndex(o => o.ButtonPressed);

    /// <summary>The number of options.</summary>
    public int Count => _options.Count;

    /// <summary>Chooses <paramref name="index"/> without raising <see cref="Chosen"/>.</summary>
    public void Select(int index)
    {
        if (index >= 0 && index < _options.Count)
        {
            // Without its signal a button does not release the others of its group: release them here.
            for (int i = 0; i < _options.Count; i++)
            {
                _options[i].SetPressedNoSignal(i == index);
            }
        }
    }

    /// <summary>Picks <paramref name="index"/> as the player would (smoke tests).</summary>
    public void Press(int index)
    {
        if (index >= 0 && index < _options.Count && !_options[index].Disabled)
        {
            Select(index);
            Chosen?.Invoke(index);
        }
    }

    /// <summary>Disables one option with its reason in the tooltip (required, as for every disabled button).</summary>
    public void SetDisabled(int index, string? reason)
    {
        Button option = _options[index];
        option.Disabled = reason is not null;
        option.TooltipText = reason ?? string.Empty;
    }
}
