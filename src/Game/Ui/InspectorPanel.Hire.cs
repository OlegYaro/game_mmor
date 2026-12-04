using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The hire of a barracks' card (step 2 wave 2.4a, CUT-17, CUT-33: the one place where soldiers are hired): the roles of its garrison
/// with the weapons in the storages, how many («−» N «+»: at most the free places that have a candidate and a weapon, all of them at
/// first), who goes (the residents Core proposes, <see cref="SquadRecruit.Suggest"/>), «Нанять N», which sends one
/// <see cref="RecruitSoldierCommand"/> per resident, and the standing line «назад нельзя». Shut with the reason when the barracks is full, nobody may be hired,
/// there is no weapon or the alarm is on. Soldiers are never disbanded.
/// </summary>
public partial class InspectorPanel
{
    private readonly List<(KitButton Button, string Profession)> _hireRoles = [];
    private readonly List<EntityId> _hireProposal = [];
    private VBoxContainer _hireBox = null!;
    private HBoxContainer _hireRoleRow = null!;
    private KitButton _hireLess = null!;
    private KitButton _hireMore = null!;
    private Label _hireCount = null!;
    private KitButton _hire = null!;
    private Label _hireWho = null!;
    private Label _hireForever = null!;
    private EntityId _hireFor = EntityId.None;
    private string _hireRole = string.Empty;

    // How many the player asked for with «−»/«+»; -1: all that may be hired.
    private int _hireWanted = -1;
    private int _hireShown;

    // The barracks, role and tick the proposal was made for (made again when any changes).
    private (EntityId Barracks, string Role, long Tick) _hireKey;

    /// <summary>«Нанять N» of a barracks.</summary>
    public KitButton HireButton => _hire;

    /// <summary>The standing line «назад нельзя» under «Нанять N».</summary>
    public Label HireForeverLine => _hireForever;

    /// <summary>«−» of the hire's count.</summary>
    public KitButton HireLessButton => _hireLess;

    /// <summary>«+» of the hire's count.</summary>
    public KitButton HireMoreButton => _hireMore;

    /// <summary>True while the card shows the hire (a barracks of the player).</summary>
    public bool HireVisible => _work.Visible && _hireBox.Visible;

    /// <summary>The role buttons of the hire («Мечник», «Лучник»), in the data's order.</summary>
    public IReadOnlyList<KitButton> HireRoleButtons => [.. _hireRoles.Select(r => r.Button)];

    /// <summary>The chosen role of the hire (<c>guard</c>, <c>archer</c>); empty for a building that hires nobody.</summary>
    public string HireRole => _hireRole;

    /// <summary>How many «Нанять N» hires now (0 when it is shut).</summary>
    public int HireCount => _hireShown;

    /// <summary>The residents Core proposes for the hire now, in order (the first <see cref="HireCount"/> are hired).</summary>
    public IReadOnlyList<EntityId> HireProposal => _hireProposal;

    /// <summary>Chooses the role of <paramref name="profession"/> for the hire; false when the barracks has no such role.</summary>
    public bool ChooseHireRole(string profession)
    {
        if (!_hireRoles.Any(r => r.Profession == profession))
        {
            return false;
        }

        _hireRole = profession;
        _hireWanted = -1;
        _hireKey = default;
        Refresh();
        return true;
    }

    /// <summary>
    /// «Нанять N»: one <see cref="RecruitSoldierCommand"/> per proposed resident. No question: «назад нельзя» stands on the card under
    /// the button all the time (the click gauge keeps hiring at two clicks, the barracks and this button).
    /// </summary>
    public void PressHire()
    {
        if (_host is not { IsRunning: true } host || _hire.Disabled || _hireShown <= 0 || _hireRole.Length == 0)
        {
            return;
        }

        foreach (EntityId resident in _hireProposal.Take(_hireShown))
        {
            host.Send(new RecruitSoldierCommand(Selected, resident, _hireRole));
        }

        _hireWanted = -1;
        _hireKey = default;
    }

    // The roles, «−» N «+» with «Нанять N», the reason it is shut, who goes.
    private Control BuildHire()
    {
        _hireBox = new VBoxContainer { Name = "Hire", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        _hireRoleRow = new HBoxContainer { Name = "Roles", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _hireBox.AddChild(_hireRoleRow);
        var row = new HBoxContainer { Name = "Count", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _hireLess = SquareButton("HireLess", "−", () => ChangeHireCount(-1));
        _hireMore = SquareButton("HireMore", "+", () => ChangeHireCount(1));
        _hireCount = UiTheme.Label(string.Empty, UiTheme.AccentNumbers, HorizontalAlignment.Center);
        _hireCount.Name = "HireCount";
        _hireCount.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _hireCount.CustomMinimumSize = new Vector2(Tok.IconL, 0);
        _hireCount.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _hire = new KitButton("Hire", ButtonKind.Primary) { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "ui.card.hire.tip" };
        _hire.Pressed += PressHire;
        row.AddChild(_hireLess);
        row.AddChild(_hireCount);
        row.AddChild(_hireMore);
        row.AddChild(_hire);
        _hireBox.AddChild(row);
        _hireBox.AddChild(_hire.ReasonLine);
        _hireWho = UiTheme.Label(string.Empty, UiTheme.Muted);
        _hireWho.Name = "HireWho";
        _hireWho.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _hireWho.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hireBox.AddChild(_hireWho);
        _hireForever = UiTheme.Label("ui.card.hire.forever", UiTheme.Muted);
        _hireForever.Name = "HireForever";
        _hireForever.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hireBox.AddChild(_hireForever);
        _hireBox.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceS) });
        return _hireBox;
    }

    // The hire of a barracks (hidden for any other building).
    private void ShowHire(Simulation sim, GameWorld world, bool barracks)
    {
        _hireBox.Visible = barracks;
        if (!barracks)
        {
            _hireFor = EntityId.None;
            _hireShown = 0;
            return;
        }

        IReadOnlyList<RecruitDef> roles = JobBoard.RolesOf(sim, Selected);
        if (_hireFor != Selected || _hireRoles.Count != roles.Count)
        {
            RebuildHireRoles(roles);
        }

        foreach ((KitButton button, string role) in _hireRoles)
        {
            SetText(button, BuildingText.Format(this, "ui.recruit.role." + role, WeaponCount(sim, world, role)));
            button.SetPressedNoSignal(role == _hireRole);
            BuildResult check = JobBoard.RecruitCheck(sim, Selected, EntityId.None, role);
            button.TooltipText = check == BuildResult.Ok ? Tr("ui.recruit.role_tip." + role) : Tr(BuildingText.ResultKey(check));
        }

        (EntityId, string, long) key = (Selected, _hireRole, sim.Tick);
        if (key != _hireKey)
        {
            _hireKey = key;
            ProposeHire(sim, world);
        }

        int most = _hireProposal.Count;
        _hireShown = most == 0 ? 0 : _hireWanted < 0 ? most : Math.Clamp(_hireWanted, 1, most);
        SetText(_hireCount, _hireShown.ToString(CultureInfo.InvariantCulture));
        _hireLess.Disabled = _hireShown <= 1;
        _hireMore.Disabled = _hireShown >= most;
        if (most == 0)
        {
            SetText(_hire, Tr("ui.card.hire_none"));
            _hire.Disable(HireRefusal(sim));
            _hireWho.Visible = false;
            return;
        }

        SetText(_hire, BuildingText.Format(this, "ui.card.hire", _hireShown));
        _hire.Enable();
        _hire.TooltipText = "ui.card.hire.tip";
        _hireWho.Visible = true;
        SetText(_hireWho, BuildingText.Format(this, "ui.card.hire.who", string.Join(", ", _hireProposal.Take(_hireShown).Select(r => ResidentFaces.NameOf(sim, r)))));
    }

    private void RebuildHireRoles(IReadOnlyList<RecruitDef> roles)
    {
        foreach ((KitButton button, _) in _hireRoles)
        {
            button.QueueFree();
        }

        _hireRoles.Clear();
        foreach (RecruitDef recruit in roles)
        {
            string profession = recruit.Profession;
            var button = new KitButton("HireRole_" + profession, ButtonKind.Secondary)
            {
                ToggleMode = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ThemeTypeVariation = UiTheme.CompactButton,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            button.Pressed += () => ChooseHireRole(profession);
            _hireRoles.Add((button, profession));
            _hireRoleRow.AddChild(button);
        }

        _hireFor = Selected;
        _hireRole = _hireRoles.Count > 0 ? _hireRoles[0].Profession : string.Empty;
        _hireWanted = -1;
        _hireKey = default;
    }

    // Core's residents for the role, the free places at most; the unarmed ones only while the storages have a weapon for each.
    private void ProposeHire(Simulation sim, GameWorld world)
    {
        _hireProposal.Clear();
        if (_hireRole.Length == 0)
        {
            return;
        }

        int weapons = WeaponCount(sim, world, _hireRole);
        foreach (EntityId resident in SquadRecruit.Suggest(sim, Selected, _hireRole, int.MaxValue))
        {
            bool armed = world.Residents.TryGet(resident, out Resident r) && ResidentFaces.IsSoldier(sim, r);
            if (!armed)
            {
                if (weapons <= 0)
                {
                    continue;
                }

                weapons--;
            }

            _hireProposal.Add(resident);
        }
    }

    // Why nobody may be hired: the barracks is full, the alarm, no weapon, or nobody fits.
    private string HireRefusal(Simulation sim)
    {
        BuildResult check = _hireRole.Length > 0 ? JobBoard.RecruitCheck(sim, Selected, EntityId.None, _hireRole) : BuildResult.NotAWorkplace;
        return check switch
        {
            BuildResult.SlotsFull => Tr("ui.card.hire_full"),
            BuildResult.Ok => Tr("ui.recruit.empty"),
            _ => Tr(BuildingText.ResultKey(check)),
        };
    }

    private void ChangeHireCount(int delta)
    {
        _hireWanted = Math.Clamp(_hireShown + delta, 1, Math.Max(1, _hireProposal.Count));
        Refresh();
    }

    // The weapons a recruit as `profession` is given, in the player's storages (the role buttons name them).
    private static int WeaponCount(Simulation sim, GameWorld world, string profession)
    {
        if (sim.Content.Combat.SoldierRules.WeaponFor(profession) is not { } weapon || !sim.Content.TryGetId(weapon, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (EntityId storage in world.Buildings.Entities)
        {
            if (Core.Economy.Storages.IsAvailableStorage(sim, storage) && world.Buildings.Get(storage).Settlement == Building.PlayerSettlement)
            {
                count += Core.Economy.Storages.AvailableFrom(sim, storage, id);
            }
        }

        return count;
    }
}
