using System.Globalization;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "outpost full" notice (27.10.2026, ADR 0014 «Аванпост: вывоз»; a plain notice since 28.10.2026, format v17): when
/// Core reports that an outpost's stock is full (<see cref="EconomyEventKind.OutpostFull"/>, once per filling), an
/// <see cref="AcceptDialog"/> says so: the garrison and the outpost's miners carry the ore away in a convoy. It offers no
/// action. Events are read by <c>Sequence</c> like <see cref="ResidentMessages"/>, so a loaded game does not repeat old
/// ones. Everything shown is read from Core.
/// </summary>
public partial class OutpostFullPanel : Node
{
    /// <summary>Key of the dialog's title.</summary>
    public const string TitleKey = "ui.outpost.full.title";

    /// <summary>Key of "the outpost's stock is full ({0} of {1})…" (step 2 wave 2.3г: items of its capacity in units).</summary>
    public const string TextKey = "ui.outpost.full.text";

    /// <summary>Key of the toast shown with the notice.</summary>
    public const string ToastKey = "ui.outpost.full.toast";

    private SimulationHost? _host;
    private Simulation? _seen;
    private long _lastEconomy;
    private AcceptDialog? _dialog;
    private EntityId _outpost;

    /// <summary>The outpost the open notice is about; <see cref="EntityId.None"/> while none is open.</summary>
    public EntityId Outpost => _dialog is { Visible: true } ? _outpost : EntityId.None;

    /// <summary>The open notice (smoke tests read it), or null.</summary>
    public AcceptDialog? Dialog => _dialog is { Visible: true } ? _dialog : null;

    /// <summary>Connects the node to the host.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Poll();

    /// <summary>Opens the notice for every new "outpost full" event (called every frame; smoke tests call it directly).</summary>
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
                Open(entry.Building, entry.Amount, entry.Lost);
            }
        }

        _lastEconomy = world.LastEconomyEventSequence;
    }

    /// <summary>
    /// Opens the notice for <paramref name="outpost"/> whose stock holds <paramref name="stored"/> of the <paramref name="capacity"/>
    /// items it stores (smoke tests call it directly).
    /// </summary>
    public void Open(EntityId outpost, int stored, int capacity)
    {
        _outpost = outpost;
        _dialog ??= Build();
        _dialog.Title = Tr(TitleKey);
        _dialog.DialogText = string.Format(CultureInfo.InvariantCulture, Tr(TextKey), stored, capacity);
        _host?.ShowToast(ToastKey);
        _dialog.PopupCentered(new Vector2I(560, 0));
    }

    /// <summary>Closes the notice (smoke tests).</summary>
    public void Close() => _dialog?.Hide();

    private AcceptDialog Build()
    {
        var dialog = new AcceptDialog { Exclusive = false, DialogAutowrap = true, Title = Tr(TitleKey) };
        AddChild(dialog);
        return dialog;
    }
}
