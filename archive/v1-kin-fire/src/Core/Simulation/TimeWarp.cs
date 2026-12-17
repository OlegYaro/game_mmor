using Core.Buildings;
using Core.Combat;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;

namespace Core.Sim;

/// <summary>
/// What «Ждать до…» waits for (concept rework step 1, wave 3, UX-19, A1-35). Append only: the game keeps the last one chosen.
/// </summary>
public enum WaitGoal : byte
{
    /// <summary>No goal: ×8 only brakes on the important events.</summary>
    None = 0,

    /// <summary>The next morning: the first tick of the next <see cref="Content.TimeBalanceDef.MorningHour"/> (06:00).</summary>
    Morning = 1,

    /// <summary>The next newcomer walks in.</summary>
    Resident = 2,

    /// <summary>The next message of the news feed of level «important» or above (the game sees the feed; Core never stops for it).</summary>
    News = 3,

    /// <summary>A construction, upgrade or move of the player's buildings ends.</summary>
    Construction = 4,

    /// <summary>The next raid: its messenger's warning, when there is still time to get ready.</summary>
    Raid = 5,
}

/// <summary>Why the fast time stopped (<see cref="TimeWarpWatch.Check"/>). Append only.</summary>
public enum TimeStop : byte
{
    /// <summary>Nothing: the time runs on.</summary>
    None = 0,

    /// <summary>The dawn came (the goal <see cref="WaitGoal.Morning"/>).</summary>
    Morning = 1,

    /// <summary>A newcomer walked in (the goal <see cref="WaitGoal.Resident"/>).</summary>
    ResidentArrived = 2,

    /// <summary>A construction, upgrade or move ended (the goal <see cref="WaitGoal.Construction"/>, or the brake the player chose).</summary>
    ConstructionDone = 3,

    /// <summary>The messenger warned of a raid or a retaliation.</summary>
    RaidWarning = 4,

    /// <summary>A raid entered the map.</summary>
    RaidArrived = 5,

    /// <summary>The alarm went on.</summary>
    Alarm = 6,

    /// <summary>A resident was killed.</summary>
    ResidentKilled = 7,

    /// <summary>The hero is down.</summary>
    HeroDowned = 8,

    /// <summary>The winter came.</summary>
    Winter = 9,

    /// <summary>The time is no longer peaceful (<see cref="TimeWarp.WhyNotFast"/>) for another reason: no ×8 now.</summary>
    Danger = 10,
}

/// <summary>Why ×8 is not available now (<see cref="TimeWarp.WhyNotFast"/>). Append only.</summary>
public enum FastBlock : byte
{
    /// <summary>Peaceful: ×8 may run.</summary>
    None = 0,

    /// <summary>The alarm is on.</summary>
    Alarm = 1,

    /// <summary>A warned raid or retaliation is on its way to the settlement.</summary>
    RaidComing = 2,

    /// <summary>A raid is on the map.</summary>
    RaidOnMap = 3,

    /// <summary>The player's party travels (the travel runs its own time).</summary>
    Travel = 4,

    /// <summary>The player's campaign storms a camp.</summary>
    Assault = 5,
}

/// <summary>Why a «Ждать до…» goal cannot start now (<see cref="TimeWarp.WhyNotWait"/>). Append only.</summary>
public enum WaitRefusal : byte
{
    /// <summary>It can start.</summary>
    None = 0,

    /// <summary>The time is not peaceful (<see cref="TimeWarp.WhyNotFast"/>).</summary>
    NotPeaceful = 1,

    /// <summary>Nothing of the player is being built, upgraded or moved.</summary>
    NothingBuilt = 2,

    /// <summary>No raid is expected: the difficulty is peaceful or no raiding faction is angry.</summary>
    NoRaids = 3,

    /// <summary>No goal was given.</summary>
    NoGoal = 4,
}

/// <summary>
/// The fast time of the player (concept rework step 1, wave 3, UX-19, A1-35): ×8 only while peaceful, and the stop rules of the
/// fast time and of «Ждать до…». Pure reads of the state: the time runs exactly as at ×1 (only more ticks per frame), so the
/// replays and the saves do not change; the game asks these rules every frame and brakes to ×1 when one says so.
/// </summary>
public static class TimeWarp
{
    /// <summary>The fast speed of the player.</summary>
    public const GameSpeed FastSpeed = GameSpeed.X8;

    /// <summary>
    /// Why ×8 is not available now, or <see cref="FastBlock.None"/> in peace: no alarm, no raid warned and on its way or on the map,
    /// no travel and no storm of the player's campaign.
    /// </summary>
    public static FastBlock WhyNotFast(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return FastBlock.None;
        }

        if (world.Factions.Travel is not null)
        {
            return FastBlock.Travel;
        }

        // The raid on the map first (it says most), then the alarm, then a warned raid on its way or the player's storm.
        FastBlock block = world.Combat.Alarm.On ? FastBlock.Alarm : FastBlock.None;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind == PartyKind.Player)
            {
                block = party.Phase == CampaignPhase.Assault && block == FastBlock.None ? FastBlock.Assault : block;
                continue;
            }

            if (party.Target != Building.PlayerSettlement || party.State == PartyState.Returning)
            {
                continue;
            }

            if (party.State is PartyState.Engaged or PartyState.Retreating)
            {
                return FastBlock.RaidOnMap;
            }

            if (party.WarnTick != FactionTable.Never && sim.Tick >= party.WarnTick && block is FastBlock.None or FastBlock.Assault)
            {
                block = FastBlock.RaidComing;
            }
        }

        return block;
    }

    /// <summary>Why <paramref name="goal"/> cannot start now, or <see cref="WaitRefusal.None"/>.</summary>
    public static WaitRefusal WhyNotWait(Simulation sim, WaitGoal goal)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (goal == WaitGoal.None)
        {
            return WaitRefusal.NoGoal;
        }

        if (WhyNotFast(sim) != FastBlock.None)
        {
            return WaitRefusal.NotPeaceful;
        }

        return goal switch
        {
            WaitGoal.Construction when CountSites(sim) == 0 => WaitRefusal.NothingBuilt,
            WaitGoal.Raid when RaidForecast.Of(sim).Outlook == RaidOutlook.Calm => WaitRefusal.NoRaids,
            _ => WaitRefusal.None,
        };
    }

    /// <summary>The translation key of a stop reason: <c>ui.warp.stop.&lt;name&gt;</c>.</summary>
    public static string KeyOf(TimeStop stop) => "ui.warp.stop." + stop switch
    {
        TimeStop.Morning => "morning",
        TimeStop.ResidentArrived => "resident",
        TimeStop.ConstructionDone => "construction",
        TimeStop.RaidWarning => "raid_warning",
        TimeStop.RaidArrived => "raid_arrived",
        TimeStop.Alarm => "alarm",
        TimeStop.ResidentKilled => "killed",
        TimeStop.HeroDowned => "hero_downed",
        TimeStop.Winter => "winter",
        TimeStop.Danger => "danger",
        _ => "none",
    };

    /// <summary>The save and translation name of a goal (<c>morning</c>, <c>resident</c>, …; <c>none</c>).</summary>
    public static string NameOf(WaitGoal goal) => goal switch
    {
        WaitGoal.Morning => "morning",
        WaitGoal.Resident => "resident",
        WaitGoal.News => "news",
        WaitGoal.Construction => "construction",
        WaitGoal.Raid => "raid",
        _ => "none",
    };

    /// <summary>The goal of <paramref name="name"/> (<see cref="NameOf"/>); <see cref="WaitGoal.None"/> for an unknown one.</summary>
    public static WaitGoal GoalOf(string? name) => name switch
    {
        "morning" => WaitGoal.Morning,
        "resident" => WaitGoal.Resident,
        "news" => WaitGoal.News,
        "construction" => WaitGoal.Construction,
        "raid" => WaitGoal.Raid,
        _ => WaitGoal.None,
    };

    /// <summary>The name of a refusal (<c>ui.warp.refused.&lt;name&gt;</c>).</summary>
    public static string NameOf(WaitRefusal refusal) => refusal switch
    {
        WaitRefusal.NotPeaceful => "not_peaceful",
        WaitRefusal.NothingBuilt => "nothing_built",
        WaitRefusal.NoRaids => "no_raids",
        WaitRefusal.NoGoal => "no_goal",
        _ => "none",
    };

    /// <summary>The name of a block (<c>ui.warp.block.&lt;name&gt;</c>).</summary>
    public static string NameOf(FastBlock block) => block switch
    {
        FastBlock.Alarm => "alarm",
        FastBlock.RaidComing => "raid_coming",
        FastBlock.RaidOnMap => "raid_on_map",
        FastBlock.Travel => "travel",
        FastBlock.Assault => "assault",
        _ => "none",
    };

    // The player's buildings being built, upgraded or moved.
    internal static int CountSites(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return 0;
        }

        int sites = 0;
        foreach (Building b in world.Buildings.Values)
        {
            sites += b.Settlement == Building.PlayerSettlement && b.State != BuildingState.Active ? 1 : 0;
        }

        return sites;
    }
}

/// <summary>
/// One run of the fast time (concept rework step 1, wave 3, UX-19): made when the player picks ×8 or «Ждать до…», asked every frame
/// with <see cref="Check"/>. It remembers where the event journals stood, so only what happened since counts; the first reason found
/// stops the run. Brakes always: the raid warning and arrival, the alarm, a resident killed, the hero down, the winter, and the end of
/// peace; the end of a construction when <see cref="BrakeOnConstruction"/> or the goal asks for it; and the goal itself.
/// </summary>
public sealed class TimeWarpWatch
{
    private readonly HashSet<EntityId> _sites = [];
    private long _faction;
    private long _combat;
    private long _resident;
    private readonly long _morningTick;
    private bool _winter;

    /// <summary>Starts a run on <paramref name="sim"/> as it is now.</summary>
    public TimeWarpWatch(Simulation sim, WaitGoal goal, bool brakeOnConstruction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Goal = goal;
        BrakeOnConstruction = brakeOnConstruction;
        GameWorld? world = sim.World;
        _faction = world?.LastFactionEventSequence ?? 0;
        _combat = world?.LastCombatEventSequence ?? 0;
        _resident = world?.LastResidentEventSequence ?? 0;
        _winter = world is not null && Seasons.IsWinter(sim);
        _morningTick = NextMorning(sim);
        NoteSites(sim);
    }

    /// <summary>The first tick of the next morning hour (<see cref="Content.TimeBalanceDef.MorningHour"/>) after the current tick.</summary>
    public static long NextMorning(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int hour = sim.Calendar.Balance.MorningHour;
        long today = sim.Calendar.FirstTickOf(sim.Now.Day, hour);
        return today > sim.Tick ? today : sim.Calendar.FirstTickOf(sim.Now.Day + 1, hour);
    }

    /// <summary>What the run waits for (<see cref="WaitGoal.None"/>: plain ×8).</summary>
    public WaitGoal Goal { get; }

    /// <summary>True: the end of a construction brakes even without the goal (the player's choice).</summary>
    public bool BrakeOnConstruction { get; }

    /// <summary>The tick of the next morning when the run started (the goal <see cref="WaitGoal.Morning"/>).</summary>
    public long MorningTick => _morningTick;

    /// <summary>
    /// The first reason to stop since the last call (or the start), or <see cref="TimeStop.None"/>: the dangers first (raid,
    /// alarm, deaths, the end of peace), then the winter, then the goal and the construction brake.
    /// </summary>
    public TimeStop Check(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return TimeStop.None;
        }

        TimeStop stop = ReadFactions(world);
        stop = Pick(stop, ReadCombat(world));
        (TimeStop killed, bool arrived) = ReadResidents(world);
        stop = Pick(stop, killed);
        if (stop == TimeStop.None && TimeWarp.WhyNotFast(sim) != FastBlock.None)
        {
            stop = TimeStop.Danger;
        }

        bool winter = Seasons.IsWinter(sim);
        if (stop == TimeStop.None && winter && !_winter)
        {
            stop = TimeStop.Winter;
        }

        _winter = winter;
        bool built = ReadSites(sim, world);
        if (stop != TimeStop.None)
        {
            return stop;
        }

        return Goal switch
        {
            WaitGoal.Morning when sim.Tick >= _morningTick => TimeStop.Morning,
            WaitGoal.Resident when arrived => TimeStop.ResidentArrived,
            WaitGoal.Construction when built => TimeStop.ConstructionDone,
            _ when built && BrakeOnConstruction => TimeStop.ConstructionDone,
            _ => TimeStop.None,
        };
    }

    // The earlier found reason wins.
    private static TimeStop Pick(TimeStop first, TimeStop next) => first != TimeStop.None ? first : next;

    private TimeStop ReadFactions(GameWorld world)
    {
        TimeStop stop = TimeStop.None;
        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence <= _faction)
            {
                continue;
            }

            stop = Pick(stop, e.Kind switch
            {
                FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning => TimeStop.RaidWarning,
                FactionEventKind.RaidArrived => TimeStop.RaidArrived,
                _ => TimeStop.None,
            });
        }

        _faction = world.LastFactionEventSequence;
        return stop;
    }

    private TimeStop ReadCombat(GameWorld world)
    {
        TimeStop stop = TimeStop.None;
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence <= _combat)
            {
                continue;
            }

            stop = Pick(stop, e.Kind switch
            {
                CombatEventKind.AlarmChanged when e.Name == "on" => TimeStop.Alarm,
                CombatEventKind.HeroDowned => TimeStop.HeroDowned,
                _ => TimeStop.None,
            });
        }

        _combat = world.LastCombatEventSequence;
        return stop;
    }

    private (TimeStop Killed, bool Arrived) ReadResidents(GameWorld world)
    {
        bool killed = false;
        bool arrived = false;
        foreach (ResidentEvent e in world.ResidentEvents)
        {
            if (e.Sequence <= _resident)
            {
                continue;
            }

            killed |= e.Kind == ResidentEventKind.Killed;
            arrived |= e.Kind == ResidentEventKind.Arrived;
        }

        _resident = world.LastResidentEventSequence;
        return (killed ? TimeStop.ResidentKilled : TimeStop.None, arrived);
    }

    // True when a site seen being built, upgraded or moved is done (active again, or gone); new sites join the watch.
    private bool ReadSites(Simulation sim, GameWorld world)
    {
        bool done = false;
        foreach (EntityId site in _sites)
        {
            done |= !world.Buildings.Has(site) || world.Buildings.Get(site).State == BuildingState.Active;
        }

        if (done)
        {
            _sites.RemoveWhere(s => !world.Buildings.Has(s) || world.Buildings.Get(s).State == BuildingState.Active);
        }

        NoteSites(sim);
        return done;
    }

    private void NoteSites(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && buildings[i].State != BuildingState.Active)
            {
                _sites.Add(owners[i]);
            }
        }
    }
}
