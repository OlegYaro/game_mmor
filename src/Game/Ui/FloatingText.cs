using System.Globalization;
using System.Text;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// "+N item" popups over the hero's head (FR-UI-01): whenever the hero's backpack holds more of an item than at the previous
/// Core tick, the gain rises from the anchor and fades out in <see cref="LifeSeconds"/>. Gains closer together than
/// <see cref="MinGapSeconds"/> are merged into one popup ("+3 Wood, +1 Stone"). Reads Core state only; item names are the
/// localised <c>item.{id}.name</c> keys. A world-space node: it belongs under the world view (above the fog, see
/// <see cref="ZLayer"/>), and the anchor is a point in the same coordinates.
/// </summary>
public partial class FloatingText : Node2D
{
    /// <summary>Seconds a popup lives.</summary>
    public const double LifeSeconds = 1.0;

    /// <summary>Least time between two popups; gains in between wait and are merged.</summary>
    public const double MinGapSeconds = 0.4;

    /// <summary>Z index of the popups: above the fog and night tint pass (z 100) so the text stays readable.</summary>
    public const int ZLayer = 110;

    private const int PoolSize = 4;
    private const float RisePixels = 14f;
    private const float HeadPixels = 26f;

    // The font is drawn at twice the size and scaled down, so the text stays sharp at the default 2x zoom.
    private const int FontSize = 14;
    private const float TextScale = 0.5f;

    private readonly StringBuilder _text = new();
    private readonly Popup[] _popups = new Popup[PoolSize];
    private Simulation? _sim;
    private Func<Vector2>? _anchor;
    private DefId[] _items = [];
    private string[] _nameKeys = [];
    private int[] _last = [];
    private int[] _now = [];
    private int[] _pending = [];
    private bool _hasLast;
    private long _sampledTick = -1;
    private double _sinceShown = double.MaxValue;
    private int _next;

    /// <summary>Text of the newest popup, or empty before the first.</summary>
    public string LastText { get; private set; } = string.Empty;

    /// <summary>Number of popups shown since binding (smoke test).</summary>
    public int ShownCount { get; private set; }

    /// <summary>Number of popups on screen now.</summary>
    public int VisibleCount => _popups.Count(p => p is not null && p.Label.Visible);

    public override void _Ready()
    {
        ZIndex = ZLayer;
        ZAsRelative = false;
        for (int i = 0; i < PoolSize; i++)
        {
            var label = new Label
            {
                Visible = false,
                Scale = new Vector2(TextScale, TextScale),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", FontSize);
            label.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.6f));
            label.AddThemeColorOverride("font_outline_color", new Color(0.1f, 0.08f, 0.05f));
            label.AddThemeConstantOverride("outline_size", 4);
            AddChild(label);
            _popups[i] = new Popup(label);
        }
    }

    /// <summary>Starts watching the hero of <paramref name="simulation"/>; popups rise from <paramref name="anchor"/> (the hero's feet).</summary>
    public void Bind(Simulation simulation, Func<Vector2> anchor)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(anchor);
        Unbind();
        _sim = simulation;
        _anchor = anchor;
        ContentCatalog content = simulation.Content;
        var items = new List<DefId>();
        var keys = new List<string>();
        foreach (ItemDef item in content.Items)
        {
            if (content.TryGetId(item.Id, out DefId id))
            {
                items.Add(id);
                keys.Add(item.EffectiveNameKey);
            }
        }

        _items = [.. items];
        _nameKeys = [.. keys];
        _last = new int[_items.Length];
        _now = new int[_items.Length];
        _pending = new int[_items.Length];
    }

    /// <summary>Forgets the simulation and hides every popup.</summary>
    public void Unbind()
    {
        _sim = null;
        _anchor = null;
        _hasLast = false;
        _sampledTick = -1;
        _sinceShown = double.MaxValue;
        ShownCount = 0;
        LastText = string.Empty;
        foreach (Popup? popup in _popups)
        {
            if (popup is not null)
            {
                popup.Label.Visible = false;
            }
        }
    }

    public override void _Process(double delta) => Poll(delta);

    /// <summary>Compares the backpack with the previous tick, shows a due popup and moves the popups on; public for tests.</summary>
    public void Poll(double delta)
    {
        _sinceShown += delta;
        if (_sim?.World is { } world && _sim.Tick != _sampledTick)
        {
            _sampledTick = _sim.Tick;
            Observe(world);
        }

        if (_sinceShown >= MinGapSeconds && Array.Exists(_pending, n => n > 0))
        {
            ShowPending();
        }

        Vector2 anchor = _anchor?.Invoke() ?? Vector2.Zero;
        foreach (Popup popup in _popups)
        {
            if (!popup.Label.Visible)
            {
                continue;
            }

            popup.Age += delta;
            if (popup.Age >= LifeSeconds)
            {
                popup.Label.Visible = false;
                continue;
            }

            float t = (float)(popup.Age / LifeSeconds);
            Vector2 size = popup.Label.Size * TextScale;
            popup.Label.Position = anchor + new Vector2(-size.X / 2, -HeadPixels - size.Y - (RisePixels * t));
            popup.Label.Modulate = new Color(1f, 1f, 1f, 1f - (t * t));
        }
    }

    // Adds what the backpack gained since the last tick to the pending gains.
    private void Observe(Core.Sim.GameWorld world)
    {
        EntityId hero = world.HeroEntity;
        Array.Clear(_now);
        if (hero == EntityId.None || !world.Inventories.TryGet(hero, out Inventory inventory))
        {
            _hasLast = false;
            return;
        }

        IReadOnlyList<ItemSlot> backpack = inventory.Backpack;
        for (int s = 0; s < backpack.Count; s++)
        {
            ItemSlot slot = backpack[s];
            if (slot.IsEmpty)
            {
                continue;
            }

            int index = Array.IndexOf(_items, slot.Item);
            if (index >= 0)
            {
                _now[index] += slot.Count;
            }
        }

        if (_hasLast)
        {
            for (int i = 0; i < _now.Length; i++)
            {
                if (_now[i] > _last[i])
                {
                    _pending[i] += _now[i] - _last[i];
                }
            }
        }

        (_last, _now) = (_now, _last);
        _hasLast = true;
    }

    private void ShowPending()
    {
        _text.Clear();
        for (int i = 0; i < _pending.Length; i++)
        {
            if (_pending[i] <= 0)
            {
                continue;
            }

            if (_text.Length > 0)
            {
                _text.Append(", ");
            }

            _text.Append('+').Append(_pending[i].ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Tr(_nameKeys[i]));
            _pending[i] = 0;
        }

        Popup popup = _popups[_next];
        _next = (_next + 1) % PoolSize;
        LastText = _text.ToString();
        popup.Label.Text = LastText;
        popup.Label.Size = Vector2.Zero;
        popup.Label.Modulate = Colors.White;
        popup.Label.Visible = true;
        popup.Age = 0;
        _sinceShown = 0;
        ShownCount++;
    }

    private sealed class Popup(Label label)
    {
        public Label Label { get; } = label;

        public double Age { get; set; }
    }
}
