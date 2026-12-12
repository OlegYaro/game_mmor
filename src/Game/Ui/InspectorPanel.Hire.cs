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
/// <see cref="RecruitSoldierCommand"/> per resident, and the standing line about disbanding. Shut with the reason when the barracks is full,
/// nobody may be hired, there is no weapon or the alarm is on.
/// </summary>
/// <remarks>
/// Step 4, wave 4.5 (A3-22): the levy of the countryside. A line «Набор: 7 из 18 · +6 в неделю» over the roles, the levy's spearman as a third
/// role, and while the pool has recruits the button trains them («Обучить N», one <see cref="RecruitSoldierCommand"/> without a resident each):
/// the barracks and the button, two clicks. With the pool empty a swordsman or an archer is hired out of the residents as before, under a warning
/// that the town loses its workers.
/// </remarks>
public partial class InspectorPanel
{
    private readonly List<(KitButton Button, string Profession)> _hireRoles = [];
    private readonly List<EntityId> _hireProposal = [];
    private VBoxContainer _hireBox = null!;
    private Label _levyLine = null!;
    private Label _levyWarning = null!;

    // Step 4, wave 4.5: true while the button trains recruits of the levy's pool (not residents).
    private bool _hireLevy;
    private HFlowContainer _hireRoleRow = null!;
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

    /// <summary>The standing line about disbanding under «Нанять N».</summary>
    public Label HireForeverLine => _hireForever;

    /// <summary>Step 4, wave 4.5: the levy's line «Набор: …» over the roles (hidden without a levy in the data).</summary>
    public Label LevyLine => _levyLine;

    /// <summary>Step 4, wave 4.5: true while the button trains recruits of the levy's pool («Обучить N»).</summary>
    public bool HireFromLevy => _hireLevy;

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

        if (_hireLevy)
        {
            // Step 4, wave 4.5: N recruits of the pool start their training in this barracks.
            for (int i = 0; i < _hireShown; i++)
            {
                host.Send(new RecruitSoldierCommand(Selected, EntityId.None, _hireRole));
            }

            _hireWanted = -1;
            _hireKey = default;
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
        _levyLine = UiTheme.Label(string.Empty, UiTheme.Muted);
        _levyLine.Name = "LevyLine";
        _levyLine.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _levyLine.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _levyLine.Visible = false;
        _hireBox.AddChild(_levyLine);
        // Step 4, wave 4.5: three roles with their counts do not fit one line of the card — they wrap instead of being cut.
        _hireRoleRow = new HFlowContainer { Name = "Roles", MouseFilter = MouseFilterEnum.Ignore };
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
        _levyWarning = UiTheme.Label("ui.card.levy.residents", UiTheme.Muted);
        _levyWarning.Name = "LevyWarning";
        _levyWarning.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _levyWarning.Visible = false;
        _hireBox.AddChild(_levyWarning);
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

        // Step 4, wave 4.5: the levy's spearman is a third role while the data has a levy.
        LevyDef? levy = sim.Content.Combat.Levy;
        List<string> roles = [.. JobBoard.RolesOf(sim, Selected).Select(r => r.Profession)];
        if (levy is not null && Core.Army.LevyRules.Check(sim, Selected, levy.Profession) != BuildResult.NotAWorkplace)
        {
            roles.Add(levy.Profession);
        }

        if (_hireFor != Selected || _hireRoles.Count != roles.Count)
        {
            RebuildHireRoles(roles, levy is not null && Core.Army.LevyRules.Pool(sim) > 0 && roles.Contains(levy.Profession) ? levy.Profession : null);
        }

        int pool = Core.Army.LevyRules.Pool(sim);
        foreach ((KitButton button, string role) in _hireRoles)
        {
            bool spearman = levy is not null && role == levy.Profession;
            SetText(button, spearman ? BuildingText.Format(this, "ui.recruit.role.levy", pool) : BuildingText.Format(this, "ui.recruit.role." + role, WeaponCount(sim, world, role)));
            button.SetPressedNoSignal(role == _hireRole);
            BuildResult check = spearman ? Core.Army.LevyRules.Check(sim, Selected, role) : JobBoard.RecruitCheck(sim, Selected, EntityId.None, role);
            button.TooltipText = check == BuildResult.Ok ? Tr("ui.recruit.role_tip." + role) : Tr(BuildingText.ResultKey(check));
        }

        ShowLevyLine(sim, levy);
        _hireLevy = levy is not null && (_hireRole == levy.Profession || pool > 0);
        (EntityId, string, long) key = (Selected, _hireRole, sim.Tick);
        if (key != _hireKey)
        {
            _hireKey = key;
            ProposeHire(sim, world);
        }

        int most = _hireLevy ? LevyMost(sim, world) : _hireProposal.Count;
        _hireShown = most == 0 ? 0 : _hireWanted < 0 ? most : Math.Clamp(_hireWanted, 1, most);
        SetText(_hireCount, _hireShown.ToString(CultureInfo.InvariantCulture));
        _hireLess.Disabled = _hireShown <= 1;
        _hireMore.Disabled = _hireShown >= most;

        // With a levy in the data and the pool empty, a resident hire takes the town's workers: the card says so.
        _levyWarning.Visible = levy is not null && !_hireLevy && most > 0;
        if (most == 0)
        {
            SetText(_hire, Tr(_hireLevy ? "ui.card.levy.train_none" : "ui.card.hire_none"));
            _hire.Disable(_hireLevy ? LevyRefusal(sim) : HireRefusal(sim));
            _hireWho.Visible = false;
            return;
        }

        _hire.Enable();
        _hireWho.Visible = true;
        if (_hireLevy)
        {
            SetText(_hire, BuildingText.Format(this, "ui.card.levy.train", _hireShown));
            _hire.TooltipText = "ui.card.levy.train.tip";
            SetText(_hireWho, BuildingText.Format(this, "ui.card.levy.who", _hireShown, levy!.TrainDays));
            return;
        }

        SetText(_hire, BuildingText.Format(this, "ui.card.hire", _hireShown));
        _hire.TooltipText = "ui.card.hire.tip";
        SetText(_hireWho, BuildingText.Format(this, "ui.card.hire.who", string.Join(", ", _hireProposal.Take(_hireShown).Select(r => ResidentFaces.NameOf(sim, r)))));
    }

    // Step 4, wave 4.5: «Набор: 7 из 18 · +6 в неделю · обучаются 2» (hidden without a levy).
    private void ShowLevyLine(Simulation sim, LevyDef? levy)
    {
        _levyLine.Visible = levy is not null;
        if (levy is null)
        {
            return;
        }

        int training = Core.Army.LevyRules.TrainingAt(sim, Selected);
        string line = BuildingText.Format(this, "ui.card.levy.line", Core.Army.LevyRules.Pool(sim), Core.Army.LevyRules.PoolMax(sim), Core.Army.LevyRules.WeeklyGain(sim).Total);
        SetText(_levyLine, training > 0 ? line + BuildingText.Format(this, "ui.card.levy.training", training) : line);
    }

    // The recruits of the pool «Обучить N» takes now: the pool, the free places and (a swordsman, an archer) the weapons at most; 0 when refused.
    private int LevyMost(Simulation sim, GameWorld world)
    {
        if (Core.Army.LevyRules.Check(sim, Selected, _hireRole) != BuildResult.Ok)
        {
            return 0;
        }

        int places = SquadRecruit.FreePlaces(sim, Selected);
        int most = Math.Min(Core.Army.LevyRules.Pool(sim), places);
        return sim.Content.Combat.SoldierRules.WeaponFor(_hireRole) is null ? most : Math.Min(most, WeaponCount(sim, world, _hireRole));
    }

    // Why no recruit of the pool may train now: the barracks is full, the pool is empty, the alarm, no weapon.
    private string LevyRefusal(Simulation sim)
    {
        BuildResult check = Core.Army.LevyRules.Check(sim, Selected, _hireRole);
        return check == BuildResult.SlotsFull ? Tr("ui.card.hire_full") : Tr(BuildingText.ResultKey(check));
    }

    private void RebuildHireRoles(IReadOnlyList<string> roles, string? first)
    {
        foreach ((KitButton button, _) in _hireRoles)
        {
            button.QueueFree();
        }

        _hireRoles.Clear();
        foreach (string recruit in roles)
        {
            string profession = recruit;
            var button = new KitButton("HireRole_" + profession, ButtonKind.Secondary)
            {
                ToggleMode = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ThemeTypeVariation = UiTheme.CompactButton,
            };
            button.Pressed += () => ChooseHireRole(profession);
            _hireRoles.Add((button, profession));
            _hireRoleRow.AddChild(button);
        }

        _hireFor = Selected;
        _hireRole = first ?? (_hireRoles.Count > 0 ? _hireRoles[0].Profession : string.Empty);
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
