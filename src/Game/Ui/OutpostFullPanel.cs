using System.Globalization;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "outpost full" window (27.10.2026, ADR 0014 «Аванпост: вывоз»): when Core reports that an outpost's stock is full
/// (<see cref="EconomyEventKind.OutpostFull"/>, once per filling), a dialog says so and offers «Отправить N стражников»: a
/// <see cref="SpinBox"/> for N (2 by default, at most the soldiers the barracks can spare, <see cref="JobBoard.HaulerCandidateCount"/>)
/// and the button that sends <see cref="SendHaulersCommand"/>; «Позже» closes it. Events are read by <c>Sequence</c> like
/// <see cref="ResidentMessages"/>, so a loaded game does not repeat old ones. Everything shown is read from Core.
/// </summary>
public partial class OutpostFullPanel : Node
{
    /// <summary>Key of the dialog's title.</summary>
    public const string TitleKey = "ui.outpost.full.title";

    /// <summary>Key of "the outpost's stock is full ({0} stacks)…".</summary>
    public const string TextKey = "ui.outpost.full.text";

    /// <summary>Key of "send {0} guards".</summary>
    public const string SendKey = "ui.outpost.full.send";

    /// <summary>Key of "no free guards in the barracks".</summary>
    public const string NoneKey = "ui.outpost.full.none";

    /// <summary>Guards offered when the barracks can spare them.</summary>
    public const int DefaultCount = 2;

    private SimulationHost? _host;
    private Simulation? _seen;
    private long _lastEconomy;
    private ConfirmationDialog? _dialog;
    private SpinBox? _count;
    private Label? _none;
    private EntityId _outpost;

    /// <summary>The outpost the open dialog is about; <see cref="EntityId.None"/> while none is open.</summary>
    public EntityId Outpost => _dialog is { Visible: true } ? _outpost : EntityId.None;

    /// <summary>The open dialog (smoke tests press its buttons), or null.</summary>
    public ConfirmationDialog? Dialog => _dialog is { Visible: true } ? _dialog : null;

    /// <summary>The guards the dialog would send now (0 without a dialog).</summary>
    public int Count => _dialog is { Visible: true } && _count is not null ? (int)_count.Value : 0;

    /// <summary>Connects the node to the host.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Poll();

    /// <summary>Opens the dialog for every new "outpost full" event (called every frame; smoke tests call it directly).</summary>
    public void Poll()
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world)
        {
            return;
        }

        Simulation sim = _host.Simulation;
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastEconomy = world.LastEconomyEventSequence;
            return;
        }

        if (world.LastEconomyEventSequence == _lastEconomy)
        {
            return;
        }

        foreach (EconomyEvent entry in world.EconomyEvents)
        {
            if (entry.Sequence > _lastEconomy && entry.Kind == EconomyEventKind.OutpostFull)
            {
                Open(sim, entry.Building, entry.Amount);
            }
        }

        _lastEconomy = world.LastEconomyEventSequence;
    }

    /// <summary>Opens the dialog for <paramref name="outpost"/> whose stock holds <paramref name="stacks"/> stacks (smoke tests call it directly).</summary>
    public void Open(Simulation sim, EntityId outpost, int stacks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        _outpost = outpost;
        if (_dialog is null)
        {
            Build();
        }

        int available = JobBoard.HaulerCandidateCount(sim, outpost);
        _dialog!.Title = Tr(TitleKey);
        _dialog.DialogText = string.Format(CultureInfo.InvariantCulture, Tr(TextKey), stacks);
        _dialog.CancelButtonText = Tr("ui.outpost.full.later");
        _count!.MaxValue = Math.Max(1, available);
        _count.Value = Math.Clamp(DefaultCount, 1, Math.Max(1, available));
        _count.Editable = available > 0;
        _none!.Visible = available == 0;
        _none.Text = Tr(NoneKey);
        UpdateOk();
        _host?.ShowToast("ui.outpost.full.toast");
        _dialog.PopupCentered(new Vector2I(560, 0));
    }

    /// <summary>Presses the send button (smoke tests).</summary>
    public void PressSend()
    {
        if (_dialog is { Visible: true })
        {
            Send();
            _dialog.Hide();
        }
    }

    private void Build()
    {
        _dialog = new ConfirmationDialog { Exclusive = false, DialogAutowrap = true, Title = Tr(TitleKey) };
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        row.AddChild(UiTheme.Label("ui.outpost.full.count", UiTheme.Muted));
        _count = new SpinBox { MinValue = 1, MaxValue = DefaultCount, Value = DefaultCount, Rounded = true, CustomMinimumSize = new Vector2(96, 36) };
        _count.ValueChanged += _ => UpdateOk();
        row.AddChild(_count);
        box.AddChild(row);
        _none = UiTheme.Label(NoneKey, UiTheme.WarnText);
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _none.CustomMinimumSize = new Vector2(520, 0);
        box.AddChild(_none);
        _dialog.AddChild(box);
        _dialog.Confirmed += Send;
        AddChild(_dialog);
    }

    private void UpdateOk()
    {
        if (_dialog is null || _count is null)
        {
            return;
        }

        _dialog.OkButtonText = string.Format(CultureInfo.InvariantCulture, Tr(SendKey), (int)_count.Value);
        _dialog.GetOkButton().Disabled = !_count.Editable;
    }

    private void Send()
    {
        if (_host is { IsRunning: true } host && _count is { Editable: true } && _outpost != EntityId.None)
        {
            host.Send(new SendHaulersCommand(_outpost, (int)_count.Value));
        }
    }
}
