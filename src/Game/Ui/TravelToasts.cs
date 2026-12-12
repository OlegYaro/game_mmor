using Core.Travel;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The toasts of the travel's events (step 4, wave 4.9, A3-17, UX-28; they were part of the screen «В пути», which is gone): set out, arrived,
/// stopped by the alarm or a raid, cancelled, refused. Read by sequence, as the trade window does. The travel itself is the banner on the
/// world map and the fast time (<see cref="TimeWarpDriver"/>); this node draws nothing.
/// </summary>
public partial class TravelToasts : Node
{
    private CoreSimulation? _seen;
    private long _lastEvent;

    /// <summary>The host whose simulation the node follows.</summary>
    public SimulationHost? Host { get; set; }

    public override void _Process(double delta) => Sync();

    /// <summary>Toasts the travel events that came since the last call (the first call after a new simulation only notes where the journal stands).</summary>
    public void Sync()
    {
        CoreSimulation? sim = Host is { IsRunning: true } host ? host.Simulation : null;
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastEvent = sim?.World?.LastTravelEventSequence ?? 0;
        }

        if (sim?.World is not { } world || world.LastTravelEventSequence == _lastEvent)
        {
            return;
        }

        foreach (TravelEvent e in world.TravelEvents)
        {
            if (e.Sequence > _lastEvent && Host is { } owner)
            {
                owner.ShowToast(Describe(sim, e));
            }
        }

        _lastEvent = world.LastTravelEventSequence;
    }

    /// <summary>The toast text of a travel event.</summary>
    public string Describe(CoreSimulation sim, TravelEvent e)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(e);
        (long hours, long minutes) = TravelPanel.GameTime(sim, e.Ticks);
        return e.Kind switch
        {
            TravelEventKind.Started => BuildingText.Format(this, "event.travel.started", hours, minutes),
            TravelEventKind.Arrived => Tr("event.travel.arrived"),
            TravelEventKind.Interrupted => Tr("event.travel.interrupted." + e.Reason),
            TravelEventKind.Cancelled => Tr("event.travel.cancelled"),
            _ => Tr("event.travel.refused." + e.Reason),
        };
    }
}
