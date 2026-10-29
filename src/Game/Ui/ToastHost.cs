using Godot;

namespace Game.Ui;

/// <summary>
/// Shows short non-fatal messages as a stack of small panels at the top centre, under the HUD row (clear of the build menu, the
/// command panel and the minimap at the bottom). A message stays a few seconds and fades; at most <see cref="MaxShown"/> are
/// shown, the oldest goes first. Messages are translation keys (or ready text) and follow a language switch.
/// </summary>
public partial class ToastHost : Control
{
    /// <summary>Most messages shown at once.</summary>
    public const int MaxShown = 4;

    /// <summary>Distance of the stack from the top of the screen.</summary>
    public const int Top = 176;

    private const double SecondsVisible = 4.5;
    private const double FadeSeconds = 0.6;

    private readonly List<Entry> _entries = [];
    private VBoxContainer _stack = null!;

    /// <summary>The newest message as shown, or empty.</summary>
    public string LastText => _entries.Count > 0 ? _entries[^1].Label.Text : string.Empty;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme ??= UiTheme.Shared;
        _stack = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _stack.AddThemeConstantOverride("separation", 6);
        _stack.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        _stack.OffsetTop = Top;
        _stack.OffsetBottom = Top;
        _stack.GrowHorizontal = GrowDirection.Both;
        AddChild(_stack);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            foreach (Entry entry in _entries)
            {
                entry.Label.Text = TextOf(entry);
            }
        }
    }

    /// <summary>Shows the translation <paramref name="key"/>.</summary>
    public void Show(string key)
    {
        if (_stack is null)
        {
            return;
        }

        // The same message again refreshes its time and shows a repeat counter ("×2").
        foreach (Entry entry in _entries)
        {
            if (entry.Key == key)
            {
                entry.Left = SecondsVisible;
                entry.Count++;
                entry.Label.Text = TextOf(entry);
                entry.Panel.Modulate = Colors.White;
                return;
            }
        }

        if (_entries.Count >= MaxShown)
        {
            Remove(_entries[0]);
        }

        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.ToastPanel, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        var label = new Label
        {
            Text = Tr(key),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.Off,
        };
        panel.AddChild(label);
        _stack.AddChild(panel);
        _entries.Add(new Entry(key, panel, label) { Left = SecondsVisible });
    }

    public override void _Process(double delta)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            Entry entry = _entries[i];
            entry.Left -= delta;
            if (entry.Left <= 0)
            {
                Remove(entry);
            }
            else if (entry.Left < FadeSeconds)
            {
                entry.Panel.Modulate = new Color(1, 1, 1, (float)(entry.Left / FadeSeconds));
            }
        }
    }

    private string TextOf(Entry entry) =>
        entry.Count > 1 ? Tr(entry.Key) + " ×" + entry.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : Tr(entry.Key);

    private void Remove(Entry entry)
    {
        _entries.Remove(entry);
        entry.Panel.QueueFree();
    }

    private sealed class Entry(string key, PanelContainer panel, Label label)
    {
        internal string Key { get; } = key;

        internal PanelContainer Panel { get; } = panel;

        internal Label Label { get; } = label;

        internal double Left { get; set; }

        internal int Count { get; set; } = 1;
    }
}
