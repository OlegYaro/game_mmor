using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The settlement's gathering toggles (24.10.2026, P-77): a title and one check box per resource item the residents gather
/// (<see cref="GatherToggles.Items"/>: wood, stone, ore, berries, wheat, vegetables). A checked box means "gather it";
/// unchecking sends <see cref="SetGatherEnabledCommand"/> and Core stops the work of that item. Shown in the storage's panel
/// and in the Storage window (K), in the style of the storage filter (an unchecked item has a muted label). The control
/// only shows Core state (<see cref="GameWorld.DisabledGather"/>) and sends commands; a toggle just sent is shown until Core
/// has it, at most a few seconds (e.g. on pause).
/// </summary>
public partial class GatherToggleList : VBoxContainer
{
    private const ulong PendingMsec = 3000;

    private static readonly Color _off = UiTheme.Mute.Darkened(0.15f);
    private static readonly Color _on = UiTheme.Ink;

    private readonly List<CheckBox> _boxes = [];
    private readonly List<string> _items = [];
    private readonly Dictionary<string, (bool Enabled, ulong Until)> _pending = new(StringComparer.Ordinal);
    private HFlowContainer _row = null!;
    private Func<SimulationHost?> _host = () => null;
    private ContentCatalog? _content;

    /// <summary>The check boxes in <see cref="GatherToggles.Items"/> order (for the smoke test).</summary>
    public IReadOnlyList<CheckBox> Boxes => _boxes;

    /// <summary>The item ids of <see cref="Boxes"/>, aligned with them.</summary>
    public IReadOnlyList<string> Items => _items;

    /// <summary>Creates the list; <paramref name="host"/> gives the host the toggles are sent through.</summary>
    public static GatherToggleList Create(Func<SimulationHost?> host, int boxWidth = 150)
    {
        var list = new GatherToggleList { MouseFilter = MouseFilterEnum.Ignore, BoxWidth = boxWidth };
        list._host = host;
        list.AddThemeConstantOverride("separation", 2);
        list.AddChild(UiTheme.Label("ui.storage.gather", UiTheme.Muted));
        list._row = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        list._row.AddThemeConstantOverride("h_separation", 8);
        list.AddChild(list._row);
        return list;
    }

    private int BoxWidth { get; init; } = 150;

    /// <summary>Shows the toggles of <paramref name="sim"/>; the boxes are made again when the content changes.</summary>
    public void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        if (!ReferenceEquals(_content, sim.Content))
        {
            Rebuild(sim.Content);
        }

        for (int i = 0; i < _boxes.Count; i++)
        {
            _boxes[i].SetPressedNoSignal(EffectiveEnabled(sim, world, _items[i]));
        }
    }

    private void Rebuild(ContentCatalog content)
    {
        foreach (CheckBox box in _boxes)
        {
            box.QueueFree();
        }

        _boxes.Clear();
        _items.Clear();
        _pending.Clear();
        _content = content;
        foreach (string item in GatherToggles.Items(content))
        {
            string nameKey = content.TryGet(item, out ItemDef def) ? def.EffectiveNameKey : item;
            var box = new CheckBox
            {
                Text = nameKey,
                CustomMinimumSize = new Vector2(BoxWidth, 36),
                FocusMode = FocusModeEnum.None,
                TooltipText = "ui.storage.gather.tooltip",
            };
            box.AddThemeColorOverride("font_color", _off);
            box.AddThemeColorOverride("font_hover_color", _off);
            box.AddThemeColorOverride("font_pressed_color", _on);
            box.AddThemeColorOverride("font_hover_pressed_color", _on);
            box.Pressed += () => OnPressed(item);
            _boxes.Add(box);
            _items.Add(item);
            _row.AddChild(box);
        }
    }

    // Core's toggle, or the one just sent until Core shows it (or the time is up).
    private bool EffectiveEnabled(Simulation sim, GameWorld world, string item)
    {
        bool enabled = !sim.Content.TryGetId(item, out DefId id) || GatherToggles.IsEnabled(world, id);
        if (_pending.TryGetValue(item, out (bool Enabled, ulong Until) pending))
        {
            if (pending.Enabled == enabled || Time.GetTicksMsec() >= pending.Until)
            {
                _pending.Remove(item);
            }
            else
            {
                enabled = pending.Enabled;
            }
        }

        return enabled;
    }

    private void OnPressed(string item)
    {
        if (_host() is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        bool enabled = !EffectiveEnabled(host.Simulation, world, item);
        host.Send(new SetGatherEnabledCommand(item, enabled));
        _pending[item] = (enabled, Time.GetTicksMsec() + PendingMsec);
        Update(host.Simulation);
    }
}
