using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// A row of <see cref="KitTab"/>s (iteration 2, В2): one chosen at a time, keys 1–9 choose by number while the bar is visible and
/// <see cref="NumberKeys"/> is on (read by physical key code, so they work on every layout).
/// </summary>
public partial class KitTabBar : HBoxContainer
{
    private readonly ButtonGroup _group = new() { AllowUnpress = false };
    private readonly List<KitTab> _tabs = [];

    /// <summary>A tab bar with the id <paramref name="id"/>.</summary>
    public KitTabBar(string id)
    {
        KitIds.Set(this, id);
        ThemeTypeVariation = UiTheme.TightRow;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public KitTabBar()
        : this("KitTabBar")
    {
    }

    /// <summary>Raised with the index of the tab chosen (a click or a key).</summary>
    public event Action<int>? TabChosen;

    /// <summary>True when keys 1–9 choose the tabs.</summary>
    public bool NumberKeys { get; set; }

    /// <summary>The index of the chosen tab, or -1.</summary>
    public int Selected => _tabs.FindIndex(t => t.ButtonPressed);

    /// <summary>The tabs.</summary>
    public IReadOnlyList<KitTab> Tabs => _tabs;

    /// <summary>Adds a tab and returns it.</summary>
    public KitTab Add(string id, string text, Texture2D? icon = null)
    {
        var tab = new KitTab(id, text, icon) { ButtonGroup = _group };
        int index = _tabs.Count;
        tab.Pressed += () => TabChosen?.Invoke(index);
        _tabs.Add(tab);
        AddChild(tab);
        if (index == 0)
        {
            tab.SetPressedNoSignal(true);
        }

        return tab;
    }

    /// <summary>Chooses a tab without raising <see cref="TabChosen"/>.</summary>
    public void Select(int index)
    {
        if (index >= 0 && index < _tabs.Count)
        {
            // Without its signal a button does not release the others of its group: release them here.
            for (int i = 0; i < _tabs.Count; i++)
            {
                _tabs[i].SetPressedNoSignal(i == index);
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!NumberKeys || !IsVisibleInTree()
            || @event is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, AltPressed: false, MetaPressed: false, ShiftPressed: false, PhysicalKeycode: var code }
            || code < Key.Key1 || code > Key.Key9)
        {
            return;
        }

        int index = (int)(code - Key.Key1);
        if (index < _tabs.Count && !_tabs[index].Disabled)
        {
            Select(index);
            TabChosen?.Invoke(index);
            GetViewport().SetInputAsHandled();
        }
    }
}
