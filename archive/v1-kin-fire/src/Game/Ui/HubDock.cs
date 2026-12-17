using System.Globalization;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The left dock (UI v2 wave 3, FINAL-SPEC §5.2, mockup 01; step 2 wave 2.6b, UX-35: three windows instead of five hubs): a column 56
/// wide at x 8, y 48 on the HUD's surface with its frame, four buttons 48 × 40 — the build shelf «Стройка» B, then the windows «Город»
/// K, «Мир» M and «Летопись» C — with a hairline between the shelf and the windows. A button: the icon 32 three pixels from its left
/// edge (a little dimmed at rest, full and lifted by a pixel under the pointer), its key in a small cap in the bottom right corner; the
/// active one gets the accent's tint and ring, its cap filled and a stripe 2 × 24 with a glow on the dock's left edge. Badges: «17 ч»
/// while a caravan stands at the storage (on «Город»), «!» while a talent of the chief waits (on «Летопись»). The pointer on a button
/// shows its name and key in a tip beside the dock. A window's pages are its own tabs (<see cref="WindowPageBar"/>), not the dock's.
/// The dock only raises <see cref="HubPressed"/>; <see cref="HubRouter"/> opens and closes.
/// </summary>
public partial class HubDock : Control
{
    private static readonly Dictionary<Hub, (string Icon, string Name, string Key)> _hubs = new()
    {
        [Hub.Build] = ("win_build", "ui.hub.build", "B"),
        [Hub.City] = ("win_stocks", "ui.hub.city", "K"),
        [Hub.World] = ("win_map", "ui.hub.world", "M"),
        [Hub.Chronicle] = ("win_chronicle", "ui.hub.chronicle", "C"),
    };

    private readonly Dictionary<Hub, HubSlot> _slots = [];
    private Panel _frame = null!;
    private HubTip _tip = null!;
    private HubRouter? _router;
    private Hub? _active;
    private Hub? _hover;
    private string _chiefNote = string.Empty;
    private string _cityNote = string.Empty;

    /// <summary>A button was pressed (the owner's router opens or closes its window).</summary>
    public event Action<Hub>? HubPressed;

    /// <summary>The button of <paramref name="hub"/>.</summary>
    public Button ButtonOf(Hub hub) => _slots[hub].Button;

    /// <summary>Every button, top to bottom (the smoke test measures them).</summary>
    public IReadOnlyList<Button> All => [.. HubRouter.Hubs.Select(h => _slots[h].Button)];

    /// <summary>«Стройка».</summary>
    public Button BuildButton => ButtonOf(Hub.Build);

    /// <summary>«Город».</summary>
    public Button CityButton => ButtonOf(Hub.City);

    /// <summary>The button lit now, or null.</summary>
    public Hub? Active => _active;

    /// <summary>True while a talent of the chief waits (the «!» on «Летопись»).</summary>
    public bool TalentPending { get; private set; }

    /// <summary>True while a caravan stands at the storage or the hero at a market.</summary>
    public bool CaravanHere { get; private set; }

    /// <summary>The caravan's badge on «Город» («17 ч»), or empty.</summary>
    public string CaravanBadgeText => _slots[Hub.City].Badge.Shown;

    /// <summary>True while «Летопись» shows its «!».</summary>
    public bool ChiefBadgeShown => _slots[Hub.Chronicle].Badge.Shown.Length > 0;

    /// <summary>The tip beside the dock as shown («Город K»), or empty when hidden.</summary>
    public string TipText => _tip.Visible ? _tip.Text : string.Empty;

    public override void _Ready()
    {
        Name = "Dock";
        MouseFilter = MouseFilterEnum.Ignore;
        _frame = new Panel { Name = "Frame", ThemeTypeVariation = UiTheme.AlertPanel, MouseFilter = MouseFilterEnum.Stop };
        AddChild(_frame);
        foreach (Hub hub in HubRouter.Hubs)
        {
            var slot = new HubSlot(hub, _hubs[hub].Icon, _hubs[hub].Key);
            slot.Button.Pressed += () => HubPressed?.Invoke(hub);
            slot.Button.MouseEntered += () => SetHover(hub);
            slot.Button.MouseExited += () => SetHover(null);
            _slots[hub] = slot;
            AddChild(slot.Button);
        }

        _tip = new HubTip { Name = "Tip", Visible = false };
        AddChild(_tip);
        Place();
    }

    /// <summary>Connects the dock to the router whose active window it shows.</summary>
    public void Bind(HubRouter router)
    {
        _router = router;
        Refresh();
    }

    /// <summary>Shows the tip of <paramref name="hub"/> as if the pointer were on its button (review shots; null hides it).</summary>
    public void Hover(Hub? hub) => SetHover(hub);

    /// <summary>Presses <paramref name="hub"/>'s button (smoke tests).</summary>
    public void Press(Hub hub) => _slots[hub].Button.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Follows the router: the lit button (called a few times per second and after a press).</summary>
    public void Refresh()
    {
        Hub? active = _router?.Active;
        if (active != _active)
        {
            _active = active;
            foreach ((Hub hub, HubSlot slot) in _slots)
            {
                slot.SetActive(hub == active);
            }

            QueueRedraw();
        }

        ShowTip();
    }

    /// <summary>
    /// Wave 5a: the tip of «Летопись» names the chief's level, and while a talent waits its button carries a «!» badge.
    /// </summary>
    public void SetChief(int level, bool talentPending)
    {
        TalentPending = talentPending;
        _slots[Hub.Chronicle].Badge.Set(talentPending ? "!" : string.Empty, info: false);
        _chiefNote = talentPending ? Tr("ui.hub.chief_talent") : string.Format(CultureInfo.InvariantCulture, Tr("ui.hub.chief_level"), level);
        ShowTip();
    }

    /// <summary>
    /// While a caravan stands at the storage «Город» carries a badge with how long it stays («17 ч», with <paramref name="hoursLeft"/> of
    /// at least 0) and its tip says so.
    /// </summary>
    public void SetCaravanHere(bool here, int hoursLeft = -1)
    {
        CaravanHere = here;
        bool timer = here && hoursLeft >= 0;
        _slots[Hub.City].Badge.Set(timer ? string.Format(CultureInfo.InvariantCulture, Tr("ui.window.trade_here_badge"), hoursLeft) : string.Empty, info: true);
        _cityNote = timer ? string.Format(CultureInfo.InvariantCulture, Tr("ui.hub.caravan_here"), hoursLeft) : string.Empty;
        ShowTip();
    }

    public override void _Draw()
    {
        if (_active is not { } hub)
        {
            return;
        }

        // The active button's stripe on the dock's left edge, with a soft glow.
        Button button = _slots[hub].Button;
        var stripe = new Rect2(0, button.Position.Y + Tok.SpaceS, 2, button.Size.Y - (2 * Tok.SpaceS));
        Color accent = HudDraw.Hud.Accent;
        for (int i = 3; i >= 1; i--)
        {
            HudDraw.Round(this, stripe.Grow(i * 1.5f), accent with { A = 0.09f }, 2 + (i * 1.5f));
        }

        HudDraw.Round(this, stripe, accent, 1);
    }

    // The column: a margin of 4, the buttons 4 apart, a hairline (2 above, 2 under) between the build shelf and the windows.
    private void Place()
    {
        float y = Tok.SpaceXs;
        float height = Tok.ButtonHeight;
        foreach (Hub hub in HubRouter.Hubs)
        {
            Button button = _slots[hub].Button;
            button.Position = new Vector2(Tok.SpaceXs, y);
            button.Size = new Vector2(Tok.DockButtonWidth, height);
            y += height + Tok.SpaceXs;
            if (hub is Hub.Build)
            {
                var line = new HudSeparator(vertical: false) { Name = "After" + hub };
                AddChild(line);
                line.Position = new Vector2(Tok.SpaceXs, y - 2);
                line.Size = new Vector2(Tok.DockButtonWidth, 1 + Tok.SpaceXs);
                y += 1 + Tok.SpaceXs;
            }
        }

        CustomMinimumSize = new Vector2(Tok.DockWidth, y);
        Size = CustomMinimumSize;
        _frame.Position = Vector2.Zero;
        _frame.Size = Size;
    }

    private void SetHover(Hub? hub)
    {
        _hover = hub;
        ShowTip();
    }

    // The tip beside the hovered button: the name, its note (the chief's level, the caravan), its key.
    private void ShowTip()
    {
        if (_tip is null)
        {
            return;
        }

        if (_hover is not { } hub)
        {
            _tip.Visible = false;
            return;
        }

        string note = hub == Hub.Chronicle ? _chiefNote : hub == Hub.City ? _cityNote : string.Empty;
        string text = Tr(_hubs[hub].Name) + (note.Length > 0 ? " · " + note : string.Empty);
        _tip.Present(text, _hubs[hub].Key);
        Button button = _slots[hub].Button;
        _tip.Position = new Vector2(Size.X + Tok.SpaceXs + 2, button.Position.Y + ((button.Size.Y - _tip.Size.Y) / 2));
        _tip.Visible = true;
    }

    // One button with its icon, key cap and badge.
    private sealed class HubSlot
    {
        private readonly TextureRect _icon;
        private bool _active;
        private bool _hover;

        internal HubSlot(Hub hub, string icon, string key)
        {
            Button = new Button
            {
                Name = "Hub" + hub,
                ThemeTypeVariation = UiTheme.DockButton,
                FocusMode = FocusModeEnum.None,
                ToggleMode = true,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            Button.Toggled += _ => Button.SetPressedNoSignal(_active);
            _icon = new TextureRect
            {
                Name = "Icon",
                Texture = IconTextures.Of(icon),
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
                Size = new Vector2(Tok.IconM, Tok.IconM),
            };
            Button.AddChild(_icon);
            Cap = new KeyCap("Key", key, compact: true);
            Button.AddChild(Cap);
            Badge = new HubBadge { Name = "Badge" };
            Button.AddChild(Badge);
            Button.MouseEntered += () => SetHover(true);
            Button.MouseExited += () => SetHover(false);
            Button.Resized += Lay;
            Cap.Resized += Lay;
            Badge.Resized += Lay;
            Lay();
        }

        internal Button Button { get; }

        internal KeyCap Cap { get; }

        internal HubBadge Badge { get; }

        internal void SetActive(bool active)
        {
            _active = active;
            Button.SetPressedNoSignal(active);
            Cap.Lit = active;
            Lay();
        }

        private void SetHover(bool hover)
        {
            _hover = hover;
            Lay();
        }

        // Icon 3 from the left (a pixel higher under the pointer), cap 2 and 3 from the bottom right, badge over the top right corner.
        private void Lay()
        {
            Vector2 size = Button.Size;
            bool lit = _active || _hover;
            _icon.Position = new Vector2(3, ((size.Y - Tok.IconM) / 2) - (_hover ? 1 : 0));
            _icon.Modulate = lit ? Colors.White : Colors.White with { A = 0.82f };
            Vector2 cap = Cap.GetCombinedMinimumSize();
            Cap.Size = cap;
            Cap.Position = new Vector2(size.X - cap.X - 2, size.Y - cap.Y - 3);
            Vector2 badge = Badge.GetCombinedMinimumSize();
            Badge.Size = badge;
            Badge.Position = new Vector2(size.X + Tok.SpaceM - badge.X, 2);
        }
    }
}
