using Core.Sim;
using Game.Sim;

namespace Game.Ui;

/// <summary>
/// The player's fast time (concept rework step 1, wave 3, UX-19, A1-35), without the screen: ×8 only while
/// <see cref="TimeWarp.WhyNotFast"/> says peace, «Ждать до…» with its goal, and the brake. Every frame (<see cref="Step"/>) it asks
/// Core's <see cref="TimeWarpWatch"/> and the game's own counters (a letter shown, an important message in the feed) and, at the
/// first reason, drops the speed to ×1 with the reason in a toast; when the reason is the goal of the wait, it also pauses. The time
/// itself runs as at ×1, only more ticks a frame, so nothing here touches the state: the replays and the saves do not change.
/// </summary>
public sealed class TimeWarpDriver
{
    private TimeWarpWatch? _watch;
    private Simulation? _sim;
    private int _letters;
    private int _news;
    private bool _travelling;

    /// <summary>Letters shown so far (the director's count); null: no letters are watched.</summary>
    public Func<int>? Letters { get; set; }

    /// <summary>Important messages of the feed so far (<see cref="ToastHost.ImportantShown"/>); null: no feed is watched.</summary>
    public Func<int>? News { get; set; }

    /// <summary>True while a fast run (plain ×8 or a wait) is on.</summary>
    public bool Active => _watch is not null;

    /// <summary>The goal of the wait on; <see cref="WaitGoal.None"/> for plain ×8 or nothing.</summary>
    public WaitGoal Goal => _watch?.Goal ?? WaitGoal.None;

    /// <summary>The goal chosen last (the menu marks it); the morning at first.</summary>
    public WaitGoal LastGoal { get; private set; } = WaitGoal.Morning;

    /// <summary>The translation key of the last stop's reason (smoke tests); empty before the first.</summary>
    public string LastStop { get; private set; } = string.Empty;

    /// <summary>
    /// The player picks ×8: refused with the block's toast while it is not peaceful (false); else the time runs at ×8 (a pause is
    /// lifted) and brakes by itself.
    /// </summary>
    public bool TryFast(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!host.IsRunning)
        {
            return false;
        }

        FastBlock block = BlockOf(host.Simulation);
        if (block != FastBlock.None)
        {
            host.ShowToast("ui.warp.block." + TimeWarp.NameOf(block));
            return false;
        }

        Start(host, WaitGoal.None);
        return true;
    }

    /// <summary>
    /// <see cref="TimeWarp.WhyNotFast"/> for the player's ×8, except that the hero's travel does not block it (step 4 wave 4.9, A3-17,
    /// UX-28: the travel runs at the player's speed, ×8 by default, and every message stops it).
    /// </summary>
    public static FastBlock BlockOf(Simulation sim)
    {
        FastBlock block = TimeWarp.WhyNotFast(sim);
        return block == FastBlock.Travel ? FastBlock.None : block;
    }

    /// <summary>
    /// «Ждать до…» <paramref name="goal"/>: refused with its toast (the reason is returned), or the time runs at ×8 until the goal or
    /// a brake.
    /// </summary>
    public WaitRefusal TryWait(SimulationHost host, WaitGoal goal)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!host.IsRunning)
        {
            return WaitRefusal.NoGoal;
        }

        WaitRefusal refusal = TimeWarp.WhyNotWait(host.Simulation, goal);
        if (refusal != WaitRefusal.None)
        {
            host.ShowToast("ui.warp.refused." + TimeWarp.NameOf(refusal));
            return refusal;
        }

        LastGoal = goal;
        Start(host, goal);
        return WaitRefusal.None;
    }

    /// <summary>The player calls the wait off: back to ×1, the time runs on.</summary>
    public void Cancel(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _watch = null;
        if (host.Scheduler.Speed == TimeWarp.FastSpeed)
        {
            host.Scheduler.TrySetSpeed(GameSpeed.X1);
        }
    }

    /// <summary>
    /// One frame: a speed the player changed ends the run quietly; in the battle mode (<paramref name="inBattle"/>) ×8 never runs;
    /// a letter, the goal's message or a reason of Core brakes to ×1, and the goal's own reason pauses too.
    /// </summary>
    public void Step(SimulationHost host, bool inBattle)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!host.IsRunning)
        {
            _watch = null;
            _travelling = false;
            return;
        }

        // Step 4 wave 4.9 (A3-17): a travel that sets out takes the speed of camera.json («travelSpeed», ×8) and lifts the pause; when it
        // ends the time goes back to ×1 (the arrival is a toast of its own).
        bool travelling = host.IsTravelling;
        if (travelling && !_travelling)
        {
            GameSpeed speed = (GameSpeed)Game.World.WorldCamera.Settings.TravelSpeed;
            if (host.Scheduler.Speed < speed || host.Scheduler.IsPaused)
            {
                host.Scheduler.IsPaused = false;
                host.Scheduler.TrySetSpeed(speed);
            }

            _watch = null;
        }
        else if (!travelling && _travelling && host.Scheduler.Speed >= GameSpeed.X4)
        {
            _watch = null;
            host.Scheduler.TrySetSpeed(GameSpeed.X1);
        }

        _travelling = travelling;
        bool fast = host.Scheduler.Speed == TimeWarp.FastSpeed;
        if (!fast)
        {
            _watch = null;
            return;
        }

        if (_watch is null || !ReferenceEquals(_sim, host.Simulation))
        {
            // ×8 set by other means (the console), or another simulation under it (the console's load keeps the scheduler): the
            // brake rules apply all the same, from now on.
            Watch(host, _watch is null ? WaitGoal.None : Goal);
        }

        if (inBattle)
        {
            // Step 4, wave 4.11 (A3-05): a siege day runs at ×8 in the battle mode; its own stops are the battle HUD's (SiegeDayRun).
            if (!Game.Battle.SiegeDayRun.Running(host.Simulation))
            {
                Brake(host, "ui.warp.stop.battle", pause: false);
            }

            return;
        }

        // A message on a travel pauses the time (step 4 wave 4.9, «автопауза на вести»): the player reads it, then goes on.
        if (Letters is { } letters && letters() > _letters)
        {
            Brake(host, "ui.warp.stop.letter", pause: Goal == WaitGoal.News || travelling);
            return;
        }

        if ((Goal == WaitGoal.News || travelling) && News is { } news && news() > _news)
        {
            Brake(host, "ui.warp.stop.news", pause: true);
            return;
        }

        TimeStop stop = _watch!.Check(host.Simulation);

        // The travel itself is no «end of peace» for its own fast time.
        if (stop == TimeStop.Danger && travelling && BlockOf(host.Simulation) == FastBlock.None)
        {
            stop = TimeStop.None;
        }

        if (stop != TimeStop.None)
        {
            Brake(host, TimeWarp.KeyOf(stop), pause: IsGoal(Goal, stop) || travelling);
        }
    }

    /// <summary>True when <paramref name="stop"/> is what <paramref name="goal"/> waited for.</summary>
    public static bool IsGoal(WaitGoal goal, TimeStop stop) => (goal, stop) switch
    {
        (WaitGoal.Morning, TimeStop.Morning) => true,
        (WaitGoal.Resident, TimeStop.ResidentArrived) => true,
        (WaitGoal.Construction, TimeStop.ConstructionDone) => true,
        (WaitGoal.Raid, TimeStop.RaidWarning) => true,
        _ => false,
    };

    private void Start(SimulationHost host, WaitGoal goal)
    {
        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(TimeWarp.FastSpeed);
        Watch(host, goal);
    }

    private void Watch(SimulationHost host, WaitGoal goal)
    {
        _sim = host.Simulation;
        _watch = new TimeWarpWatch(host.Simulation, goal, UserSettings.WarpBrakeOnConstruction);
        _letters = Letters?.Invoke() ?? 0;
        _news = News?.Invoke() ?? 0;
    }

    private void Brake(SimulationHost host, string reason, bool pause)
    {
        _watch = null;
        LastStop = reason;
        host.Scheduler.TrySetSpeed(GameSpeed.X1);
        if (pause)
        {
            host.Scheduler.IsPaused = true;
        }

        host.ShowToast(reason);
    }
}
