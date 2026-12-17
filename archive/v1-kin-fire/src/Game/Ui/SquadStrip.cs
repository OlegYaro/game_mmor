using System.Globalization;
using System.Text;
using Core.Combat;
using Core.Entities;
using Game.Gameplay;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The squads' banners at the bottom centre (FR-UI-11, FR-WAR-02, 24.10.2026: «отряд — это клики, а не панель»; reworked 30.10.2026
/// without a command mode; UI v2 wave 3, FINAL-SPEC §5.3, mockup 01: «Знамёна отрядов — по центру, низ 12, высота 48»): one banner per
/// squad that still has fighters — a flag 22 × 32 in the squad's colour (the same as the badges over the fighters' heads) with its
/// number, «Отряд 1» and how many are in it, the squad's health as a bar of 4 and its key in a cap. A left click selects the squad
/// instead of the selection, a second one within <see cref="CommandMode.DoubleTapMs"/> (or a double click) moves the camera to it;
/// Ctrl, Cmd or Shift + click adds the squad to the selection or takes it out, without forming or changing any squad (on macOS
/// Ctrl+click arrives as a right click with Ctrl held, so that counts too). The right button asks first and disbands the squad only
/// when confirmed. The banner's ring says whether its squad is selected whole (the accent) or in part (a dot). While the selection's
/// line is shown under them the banners stand on it (<see cref="Lift"/>). Only shows what <see cref="CommandMode"/> holds and calls
/// its methods.
/// </summary>
public partial class SquadStrip : HBoxContainer
{
    private CommandMode? _mode;
    private ConfirmationDialog? _question;
    private string _signature = string.Empty;
    private float _lift;

    /// <summary>Number of squad banners shown.</summary>
    public int BadgeCount => Banners().Count();

    /// <summary>The squad the open disband question is about (0: no question open).</summary>
    public int DisbandAsked { get; private set; }

    /// <summary>The banner of squad <paramref name="number"/>, or null when it is not shown.</summary>
    public Button? BadgeOf(int number) => GetNodeOrNull<Button>("Squad" + number.ToString(CultureInfo.InvariantCulture));

    /// <summary>How far above the bottom margin the banners stand (the selection's line under them); the owner sets it.</summary>
    public float Lift
    {
        get => _lift;
        set
        {
            if (!Mathf.IsEqualApprox(_lift, value))
            {
                _lift = value;
                Place();
            }
        }
    }

    public override void _Ready()
    {
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        MouseFilter = MouseFilterEnum.Ignore;
        // Plates of the HUD (UI v2 wave 1): the HUD's theme gives them the bar's surface and light text in both styles.
        Theme = UiTheme.Hud;
        ThemeTypeVariation = UiTheme.TightRow;
        Place();
        Visible = false;
    }

    /// <summary>Connects the strip to the mode it shows.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    public override void _Process(double delta) => Refresh();

    /// <summary>Shows the banners while a squad exists and rebuilds them when the squads, their selection or health changed (smoke tests call it).</summary>
    public void Refresh()
    {
        if (_mode is not { Simulation: not null } mode || mode.WorldInputBlocked)
        {
            Visible = false;
            return;
        }

        var signature = new StringBuilder();
        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            Regiment regiment = RegimentOf(mode, n);
            signature.Append(mode.GroupSize(n)).Append(':').Append((int)mode.GroupPresence(n)).Append(':').Append(HealthPermille(mode, n))
                .Append(':').Append(regiment.Start).Append(':').Append(regiment.Stars).Append(':').Append(regiment.Icon).Append(':')
                .Append(regiment.BannerLost ? 1 : 0).Append(',');
        }

        signature.Append(TranslationServer.GetLocale());
        string now = signature.ToString();
        if (now != _signature)
        {
            _signature = now;
            Rebuild(mode);
        }

        Visible = BadgeCount > 0;
    }

    // The banners among the children: the open disband question is a child too (a window), and outlives a rebuild.
    private IEnumerable<Button> Banners() => GetChildren().OfType<Button>();

    // Centred, 12 over the bottom edge plus the lift.
    private void Place()
    {
        OffsetBottom = -Tok.SpaceM - _lift;
        OffsetTop = OffsetBottom;
        OffsetLeft = 0;
        OffsetRight = 0;
    }

    private void Rebuild(CommandMode mode)
    {
        // Only the banners go: the signature holds the squads' health, so in a fight it changes every few ticks, and the disband
        // question asked a moment ago must stay open meanwhile.
        foreach (Button banner in Banners().ToArray())
        {
            RemoveChild(banner);
            banner.QueueFree();
        }

        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            int size = mode.GroupSize(n);
            if (size > 0)
            {
                AddChild(Banner(n, size, mode.GroupPresence(n), HealthPermille(mode, n), RegimentOf(mode, n)));
            }
        }

        Place();
    }

    // Step 4 wave 4.6: the regiment of hotkey `number` in Core — the fighters it had at the start and its stars; (0, 0) without one.
    // Wave 4.18 (A3-28): its title's mark (empty without) and whether it lost its banner.
    private static Regiment RegimentOf(CommandMode mode, int number)
    {
        if (mode.Simulation is not { World: { } world } sim)
        {
            return default;
        }

        foreach (SquadRecord squad in world.Combat.Squads)
        {
            if (squad.Number == number && squad.Faction == Core.Factions.FactionIds.Player)
            {
                return new Regiment(squad.StartCount, squad.Stars, Regiments.TitleOf(sim, squad)?.Icon ?? string.Empty, squad.BannerLost);
            }
        }

        return default;
    }

    private readonly record struct Regiment(int Start, int Stars, string Icon, bool BannerLost)
    {
        public string Icon { get; init; } = Icon ?? string.Empty;
    }

    // The squad's health in thousandths: the sum of its fighters' points over the sum of their maximums.
    private static int HealthPermille(CommandMode mode, int number)
    {
        if (mode.Simulation is not { World: { } world } sim)
        {
            return 0;
        }

        long hp = 0;
        long max = 0;
        foreach (EntityId fighter in mode.GroupMembers(number))
        {
            if (world.Combatants.TryGet(fighter, out Combatant c) && c.Hp > 0)
            {
                hp += c.Hp;
                max += Combatants.MaxHp(sim, fighter);
            }
        }

        return max <= 0 ? 0 : (int)Math.Clamp(hp * 1000 / max, 0, 1000);
    }

    /// <summary>
    /// A click on the banner of squad <paramref name="number"/>: with <paramref name="add"/> (Ctrl, Cmd, Shift) the squad joins
    /// the selection or leaves it; without, it becomes the selection (twice in a row: the camera goes there).
    /// </summary>
    public void ClickBadge(int number, bool add)
    {
        if (add)
        {
            _mode?.ToggleGroup(number);
        }
        else
        {
            _mode?.PressGroup(number);
        }
    }

    /// <summary>The right button on a banner: asks whether to disband squad <paramref name="number"/> (nothing is sent yet).</summary>
    public void AskDisband(int number)
    {
        if (_mode is null || _mode.GroupSize(number) == 0)
        {
            return;
        }

        CloseQuestion();
        DisbandAsked = number;
        string question = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.disband_question"), number, _mode.GroupSize(number));
        _question = UiKit.AskText(this, question, ConfirmDisband);
        _question.Canceled += () => DisbandAsked = 0;
    }

    private void CloseQuestion()
    {
        if (_question is not null && IsInstanceValid(_question) && !_question.IsQueuedForDeletion())
        {
            _question.Hide();
            _question.QueueFree();
        }

        _question = null;
    }

    /// <summary>"Disband" in the question: the squad asked about is disbanded (its fighters stay where they are, with their orders).</summary>
    public void ConfirmDisband()
    {
        int number = DisbandAsked;
        DisbandAsked = 0;
        CloseQuestion();
        if (number > 0)
        {
            _mode?.DisbandGroup(number);
        }
    }

    // One squad's banner: a flat button (the clicks) carrying the drawn banner.
    private Button Banner(int number, int size, SquadPresence presence, int health, Regiment regiment)
    {
        var button = new Button
        {
            Name = "Squad" + number.ToString(CultureInfo.InvariantCulture),
            FocusMode = FocusModeEnum.None,
            ThemeTypeVariation = UiTheme.GhostButton,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_badge_tip"), number, size),
        };
        var art = new SquadBanner(number, size, presence, health / 1000f, regiment.Start, regiment.Stars, regiment.Icon, regiment.BannerLost) { Name = "Banner" };
        button.AddChild(art);
        button.CustomMinimumSize = art.GetCombinedMinimumSize();
        art.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        button.Pressed += () => ClickBadge(number, add: false);
        button.GuiInput += e => OnBadgeInput(button, number, e);
        return button;
    }

    // Ctrl, Cmd or Shift + left click (or the right click with Ctrl or Cmd that macOS makes of Ctrl+click) toggles the squad
    // in the selection; the plain right click asks to disband. A plain left click goes on to the button (Pressed).
    private void OnBadgeInput(Button button, int number, InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } click)
        {
            return;
        }

        bool modifier = click.CtrlPressed || click.MetaPressed || click.ShiftPressed;
        if (click.ButtonIndex == MouseButton.Left && modifier)
        {
            ClickBadge(number, add: true);
            button.AcceptEvent();
        }
        else if (click.ButtonIndex == MouseButton.Right && (click.CtrlPressed || click.MetaPressed))
        {
            ClickBadge(number, add: true);
            button.AcceptEvent();
        }
        else if (click.ButtonIndex == MouseButton.Right)
        {
            AskDisband(number);
            button.AcceptEvent();
        }
    }
}
