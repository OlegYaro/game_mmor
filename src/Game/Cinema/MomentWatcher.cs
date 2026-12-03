using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Trade;

namespace Game.Cinema;

/// <summary>One thing that happened, as the director tells it (ADR 0019).</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="X">Tile column of the place, or -1.</param>
/// <param name="Y">Tile row of the place, or -1.</param>
public sealed record Moment(MomentKind Kind, long Tick, int X = -1, int Y = -1)
{
    /// <summary>A resident's name (arrival, death, departure), or an item id (a find).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>A newcomer's profession id.</summary>
    public string Profession { get; init; } = string.Empty;

    /// <summary>The faction id (name in <c>faction.&lt;id&gt;.name</c>), or empty.</summary>
    public string Faction { get; init; } = string.Empty;

    /// <summary>Where a raid comes from.</summary>
    public CompassDirection Direction { get; init; }

    /// <summary>Tick a raid or a caravan arrives, or 0.</summary>
    public long AtTick { get; init; }

    /// <summary>A count: stacks carried off, gold, newcomers so far.</summary>
    public int Amount { get; init; }

    /// <summary>Why: the end of the player's raid (<c>plundered</c>, <c>destroyed</c>, <c>beaten</c>…), a retaliation.</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>The era reached (<see cref="MomentKind.EraReached"/>), or empty.</summary>
    public string EraId { get; init; } = string.Empty;

    /// <summary>Residents killed since the raid was announced (victory, retreat).</summary>
    public IReadOnlyList<string> Fallen { get; init; } = [];

    /// <summary>A watchman to sign the raid letter (a guard or any resident), or empty.</summary>
    public string Watchman { get; init; } = string.Empty;

    /// <summary>
    /// The announced force of a raid (wave 2, 03_plan §C п. 3): <c>count*unit.&lt;id&gt;.name</c> per unit of the party's
    /// composition, in unit order (<see cref="LineText"/> shows «3 × Орк-воин»); empty for other moments.
    /// </summary>
    public IReadOnlyList<string> Force { get; init; } = [];

    /// <summary>
    /// Wave 5b: a moment overtaken by a later one of the same kind in the same tick (milestones reached together): only its chronicle
    /// entry is kept, the later one speaks.
    /// </summary>
    public bool Quiet { get; init; }

    /// <summary>The announced habit of a raid (<c>direct</c>, <c>weak_wall</c>, <c>none</c>; wave 2), or empty.</summary>
    public string Habit { get; init; } = string.Empty;

    /// <summary>Wave 5b-2: the numbers of a campaign's letter (the report, the strength at the camp), in the order its kind names; empty otherwise.</summary>
    public IReadOnlyList<long> Numbers { get; init; } = [];

    /// <summary>Concept rework step 1 (A2-15): the clan of the camp the moment is about (an id of the data's list), or empty.</summary>
    public string Clan { get; init; } = string.Empty;

    /// <summary>Concept rework step 1 (A2-15): the chief of that clan (an id of the data's list), or empty.</summary>
    public string Chief { get; init; } = string.Empty;

    /// <summary>True when the moment has a place on the map.</summary>
    public bool HasPlace => X >= 0 && Y >= 0;
}

/// <summary>
/// Reads what happened in the simulation for the director (ADR 0019), Godot-free so the tests run it on real simulations. The
/// Core journals (faction, combat, resident, economy, trade events) are read by <c>Sequence</c> like <c>ResidentMessages</c>;
/// what has no event is found by comparing snapshots: the era (<see cref="GameWorld.ReachedEra"/>) and the first finished
/// settlement centre. The first look at a simulation is silent (a loaded game does not replay its past), except a new game at
/// tick 0, which gets its first dawn. The names of the residents killed since a raid was announced are kept for its end.
/// Never changes the simulation.
/// </summary>
public sealed class MomentWatcher
{
    // Id of the name list residents draw from (data/names, the same id Core uses).
    private const string NameListId = "human_names";

    private readonly List<string> _fallen = [];
    private Simulation? _seen;
    private long _lastFaction;
    private long _lastCombat;
    private long _lastOilTick = long.MinValue / 2;

    /// <summary>Wave 5b-1: ticks between two heralded pours of boiling oil (two game hours at the default calendar).</summary>
    public const long OilMomentGapTicks = 750;
    private long _lastResident;
    private long _lastEconomy;
    private long _lastTrade;
    private long _lastChief;
    private long _lastLair;
    private long _lastCampaign;
    private DefId _era;
    private bool _fireLit;
    private int _arrivals;
    private long _rumourCycle = long.MinValue;
    private long _rumourHour = -1;

    // Concept rework step 1 (A2-37): the last raid broken (its tick, its camp, its fallen), so its end the same tick is told as a victory.
    private (long Tick, int Settlement, int Fallen) _repelled = (-1, 0, 0);

    /// <summary>
    /// How far ahead the rumour of a raid comes, in ticks (wave 1a, critic K1: the strategic warning days before the messenger;
    /// <c>raidRumourHours</c> of <c>data/ui/cinema.json</c>); 0 turns the rumour off.
    /// </summary>
    public long RumourTicks { get; set; }

    /// <summary>Newcomers seen since the watcher started on this simulation.</summary>
    public int Arrivals => _arrivals;

    /// <summary>Appends the moments that happened since the last call (or the first dawn of a new game).</summary>
    public void Collect(Simulation sim, List<Moment> moments)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(moments);
        if (sim.World is not { } world)
        {
            return;
        }

        if (!ReferenceEquals(sim, _seen))
        {
            Reset(sim, world);
            if (sim.Tick == 0)
            {
                (int x, int y) = world.Map.Start is { } start ? (start.X, start.Y) : (-1, -1);
                moments.Add(new Moment(MomentKind.FirstDawn, 0, x, y));
            }

            return;
        }

        ReadRaids(sim, world, moments);
        ReadResidents(world, moments);
        ReadEconomy(world, moments);
        ReadTrade(sim, world, moments);
        ReadLairs(world, moments);
        ReadChief(world, moments);
        ReadCampaign(sim, world, moments);
        if (world.ReachedEra != _era)
        {
            _era = world.ReachedEra;
            Territory? territory = Construction.GetTerritory(sim);
            moments.Add(new Moment(MomentKind.EraReached, sim.Tick, territory?.CenterX ?? -1, territory?.CenterY ?? -1)
            {
                EraId = sim.Content.Get<EraDef>(world.ReachedEra).Id,
            });
        }

        if (!_fireLit && FirstCentre(sim, world) is { } centre)
        {
            _fireLit = true;
            moments.Add(new Moment(MomentKind.FireLit, sim.Tick, centre.X, centre.Y));
        }

        ReadRumour(sim, world, moments);
    }

    // Wave 1a (critic K1): once a game hour the raid forecast is looked at; the first time in a raid cycle the next raid is at most
    // RumourTicks away (or a party is already gathering, before the messenger), the rumour comes. The cycle is the last raid's end,
    // so each raid gets one rumour. A forecast already inside the window at the first look is not news (a load).
    private void ReadRumour(Simulation sim, GameWorld world, List<Moment> moments)
    {
        long hour = sim.Tick / Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (RumourTicks <= 0 || hour == _rumourHour)
        {
            return;
        }

        bool first = _rumourHour < 0;
        _rumourHour = hour;
        long cycle = LastRaidEnd(world);
        if (cycle == _rumourCycle || RumourDue(sim, world) is not { } forecast)
        {
            return;
        }

        _rumourCycle = cycle;
        if (!first)
        {
            Territory? home = Construction.GetTerritory(sim);
            moments.Add(new Moment(MomentKind.RaidRumour, sim.Tick, home?.CenterX ?? -1, home?.CenterY ?? -1)
            {
                Faction = FactionIds.NameOf(sim.Content, forecast.Faction),
                AtTick = forecast.ArrivalTick,
            });
        }
    }

    // The forecast when a rumour is due: the raid at most RumourTicks away, or a party decided but not announced yet; else null.
    private RaidForecast? RumourDue(Simulation sim, GameWorld world)
    {
        RaidForecast forecast = RaidForecast.Of(sim);
        bool near = forecast.Outlook is RaidOutlook.Brewing or RaidOutlook.Grace && forecast.ArrivalTick >= 0 && forecast.ArrivalTick - sim.Tick <= RumourTicks;
        bool decided = forecast.Outlook == RaidOutlook.Coming && !Announced(sim, world);
        return near || decided ? forecast : null;
    }

    // A party on its way to the player whose warning came already.
    private static bool Announced(Simulation sim, GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State != PartyState.Returning && sim.Tick >= party.WarnTick && party.WarnTick != FactionTable.Never)
            {
                return true;
            }
        }

        return false;
    }

    private static long LastRaidEnd(GameWorld world)
    {
        long last = FactionTable.Never;
        foreach (FactionState state in world.Factions.States)
        {
            last = Math.Max(last, state.LastRaidEndTick);
        }

        return last;
    }

    /// <summary>The ids of the buildings whose first level, and the (building, level) upgrades, the era <paramref name="eraId"/> opens.</summary>
    public static (IReadOnlyList<string> Buildings, IReadOnlyList<(string Building, int Level)> Upgrades) Unlocks(ContentCatalog content, string eraId)
    {
        ArgumentNullException.ThrowIfNull(content);
        var buildings = new List<string>();
        var upgrades = new List<(string, int)>();
        foreach (BuildingDef def in content.Buildings)
        {
            for (int level = 0; level < def.Levels.Count; level++)
            {
                if (def.Levels[level].Requirements.Any(r => r.Kind == "era" && r.Value == eraId))
                {
                    if (level == 0)
                    {
                        buildings.Add(def.Id);
                    }
                    else
                    {
                        upgrades.Add((def.Id, level + 1));
                    }
                }
            }
        }

        return (buildings, upgrades);
    }

    private void Reset(Simulation sim, GameWorld world)
    {
        _seen = sim;
        _lastFaction = world.LastFactionEventSequence;
        _lastCombat = world.LastCombatEventSequence;
        _lastResident = world.LastResidentEventSequence;
        _lastEconomy = world.LastEconomyEventSequence;
        _lastTrade = world.LastTradeEventSequence;
        _lastLair = world.LastLairEventSequence;
        _lastChief = world.LastChiefEventSequence;
        _lastCampaign = world.LastCampaignEventSequence;
        _era = world.ReachedEra;
        _fireLit = FirstCentre(sim, world) is not null;
        _arrivals = 0;
        _fallen.Clear();
        _rumourCycle = long.MinValue;
        _rumourHour = -1;
        _repelled = (-1, 0, 0);
    }

    // The faction and combat journals in the order things happened: within a tick a warning comes before the fights and the end
    // of a raid after them (a kill in the tick of the victory is one of its fallen).
    private void ReadRaids(Simulation sim, GameWorld world, List<Moment> moments)
    {
        IReadOnlyList<FactionEvent> factions = world.FactionEvents;
        IReadOnlyList<CombatEvent> combat = world.CombatEvents;
        int f = 0;
        int c = 0;
        while (f < factions.Count || c < combat.Count)
        {
            if (f < factions.Count && factions[f].Sequence <= _lastFaction)
            {
                f++;
            }
            else if (c < combat.Count && combat[c].Sequence <= _lastCombat)
            {
                c++;
            }
            else if (c < combat.Count && (f >= factions.Count || combat[c].Tick < factions[f].Tick
                || (combat[c].Tick == factions[f].Tick && factions[f].Kind is not (FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning))))
            {
                ReadCombat(combat[c++], moments);
            }
            else
            {
                ReadFaction(sim, world, factions[f++], moments);
            }
        }

        _lastFaction = world.LastFactionEventSequence;
        _lastCombat = world.LastCombatEventSequence;
    }

    private void ReadFaction(Simulation sim, GameWorld world, FactionEvent e, List<Moment> moments)
    {
        string faction = FactionIds.NameOf(sim.Content, e.Faction);
        switch (e.Kind)
        {
            case FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning:
                _fallen.Clear();
                (int wx, int wy) = EntryOf(world, e.AtTick);
                PartyRecord? party = world.Factions.Parties.FirstOrDefault(p => p.Id == e.Shift);
                moments.Add(Named(sim, e.Settlement, new Moment(MomentKind.RaidWarning, e.Tick, wx, wy)
                {
                    Faction = faction,
                    Direction = e.Direction,
                    AtTick = e.AtTick,
                    Reason = e.Kind == FactionEventKind.RetaliationWarning ? "retaliation" : "raid",
                    Watchman = Watchman(sim, world),
                    Force = party is null ? [] : [.. party.Composition.Select(c => $"{c.Count}*unit.{sim.Content.Get(c.Unit).Id}.name")],
                    Habit = e.Reason.Length == 0 ? "none" : e.Reason,
                    Amount = e.Total, // concept rework step 1 (A2-15): the count of the force, so «их много» is said only of many
                }));
                break;
            case FactionEventKind.RaidArrived:
                (int ax, int ay) = EntryOf(world, e.Tick);
                PartyRecord? arrived = world.Factions.Parties.FirstOrDefault(p => p.Id == e.Shift);
                moments.Add(new Moment(MomentKind.RaidArrived, e.Tick, ax, ay)
                {
                    Faction = faction,
                    Direction = ax >= 0 ? RaidParty.DirectionFromCenter(sim, world, (ay * world.Size) + ax) : e.Direction,

                    // Wave 2b: the horde out of the mist names what it is (the composition, as the messenger counted it).
                    Force = arrived is null ? [] : [.. arrived.Composition.Select(c => $"{c.Count}*unit.{sim.Content.Get(c.Unit).Id}.name")],
                    Habit = e.Reason.Length == 0 ? "none" : e.Reason,
                });
                break;
            case FactionEventKind.RaidRepelled:
                // Concept rework step 1 (A2-37): a broken raid; when some of it fled, its end (RaidRetreated, the same tick) is told as a victory.
                _repelled = (e.Tick, e.Settlement, e.Shift);
                break;
            case FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated:
                Territory? home = Construction.GetTerritory(sim);
                bool broken = e.Kind == FactionEventKind.RaidRetreated && _repelled.Tick == e.Tick && _repelled.Settlement == e.Settlement;
                PartyRecord? fled = broken ? world.Factions.Parties.FirstOrDefault(p => p.Id == e.Shift) : null;
                moments.Add(Named(sim, e.Settlement, new Moment(e.Kind == FactionEventKind.RaidDefeated || broken ? MomentKind.RaidDefeated : MomentKind.RaidRetreated, e.Tick,
                    home?.CenterX ?? -1, home?.CenterY ?? -1)
                {
                    Faction = faction,
                    Amount = e.Total,
                    Fallen = [.. _fallen],
                    Reason = broken ? MomentText.BrokenReason : string.Empty,
                    Direction = e.Direction,
                    Numbers = broken ? [_repelled.Fallen, fled is null ? world.Factions.LastRaid?.Fled ?? 0 : RaidParty.CountOf(fled.Composition)] : [],
                }));
                _fallen.Clear();
                break;
            case FactionEventKind.RaidTrack:
                moments.Add(Track(sim, world, e, faction));
                break;
            case FactionEventKind.PlayerRaidStarted:
                moments.Add(new Moment(MomentKind.PlayerRaidStarted, e.Tick) { Faction = faction, Reason = e.Reason, Amount = e.Total });
                break;
            case FactionEventKind.PlayerRaidEnded when !world.CampaignEvents.Any(c => c.Tick == e.Tick && c.Settlement == e.Settlement
                && c.Kind is CampaignEventKind.Report or CampaignEventKind.Withdraw):
                // Wave 5b-2: a campaign tells its own end (the report, or the muster called off).
                moments.Add(new Moment(MomentKind.PlayerRaidEnded, e.Tick) { Faction = faction, Reason = e.Reason });
                break;
            case FactionEventKind.SettlementGrew:
                moments.Add(new Moment(MomentKind.SettlementGrew, e.Tick) { Faction = faction, Amount = e.Total });
                break;
            default:
                ReadPacification(sim, world, e, faction, moments);
                break;
        }
    }

    // Concept rework step 1 (A2-15): the moment with the clan and the chief of camp `settlement` when it has a name.
    private static Moment Named(Simulation sim, int settlement, Moment moment) =>
        CampNames.Of(sim, settlement) is { } name ? moment with { Clan = name.Clan, Chief = name.Chief } : moment;

    // Concept rework step 1 (Р5): a step on the last raid's track, told as a report (MomentText.TrackPrefix). The place is the camp once it is
    // found (the letter's «Показать»), else none.
    private static Moment Track(Simulation sim, GameWorld world, FactionEvent e, string faction)
    {
        bool found = e.Reason is Scouting.TrackFound or Scouting.TrackHunters;
        (int x, int y) = found && StrategicSettlements.TryGet(world, e.Settlement, out SettlementRecord camp) ? (camp.X, camp.Y) : (-1, -1);
        var moment = new Moment(MomentKind.CampaignReport, e.Tick, x, y)
        {
            Faction = faction,
            Reason = MomentText.TrackPrefix + e.Reason,
            Name = e.Total >= 0 ? NameOf(sim.Content, e.Total) : string.Empty,
            Amount = e.Shift,
            Direction = e.Direction,
            AtTick = e.AtTick,
        };
        return found ? Named(sim, e.Settlement, moment) : moment;
    }

    // Wave 6: the living world — subjugated camps and their tribute, captives, the neighbours' orders and the ally's guards. Every kind
    // wave 6 added to FactionEventKind has its moment here (a test lists them), except the kinds above and the ones other readers tell.
    private static void ReadPacification(Simulation sim, GameWorld world, FactionEvent e, string faction, List<Moment> moments)
    {
        (int x, int y) = StrategicSettlements.TryGet(world, e.Settlement, out SettlementRecord at) ? (at.X, at.Y) : (-1, -1);
        switch (e.Kind)
        {
            case FactionEventKind.SubjugationStarted:
                moments.Add(new Moment(MomentKind.SubjugationStarted, e.Tick, x, y) { Faction = faction, AtTick = e.AtTick });
                break;
            case FactionEventKind.CampSubjugated:
                moments.Add(new Moment(MomentKind.CampSubjugated, e.Tick, x, y) { Faction = faction, Amount = e.Total, Numbers = [e.Total, e.Shift], Reason = e.Reason });
                break;
            case FactionEventKind.TributePaid:
                moments.Add(new Moment(MomentKind.TributePaid, e.Tick, x, y) { Faction = faction, Amount = e.Shift, Numbers = [e.Shift, e.Total] });
                break;
            case FactionEventKind.CampReleased:
                moments.Add(new Moment(MomentKind.CampReleased, e.Tick, x, y) { Faction = faction, Amount = e.Total });
                break;
            case FactionEventKind.CaptivesTaken:
                moments.Add(new Moment(MomentKind.CaptivesTaken, e.Tick, x, y) { Faction = faction, Amount = e.Shift, Numbers = [e.Shift, e.Total] });
                break;
            case FactionEventKind.CaptiveReleased:
                moments.Add(new Moment(MomentKind.CaptiveReleased, e.Tick) { Faction = faction, Amount = e.Shift, Reason = e.Reason });
                break;
            case FactionEventKind.CaptiveRansomed:
                moments.Add(new Moment(MomentKind.CaptiveRansomed, e.Tick, x, y) { Faction = faction, Amount = e.Total, Numbers = [e.Total, e.Shift], Reason = e.Reason });
                break;
            case FactionEventKind.CaptiveLetGo:
                moments.Add(new Moment(MomentKind.CaptiveLetGo, e.Tick) { Faction = faction, Amount = e.Shift });
                break;
            case FactionEventKind.OrderGiven:
                moments.Add(OrderGiven(sim, world, e, faction, x, y));
                break;
            case FactionEventKind.OrderDone:
                moments.Add(new Moment(MomentKind.OrderDone, e.Tick, x, y) { Faction = faction, Amount = e.Total, Numbers = [e.Total, e.Shift], Reason = e.Reason });
                break;
            case FactionEventKind.OrderFailed:
                moments.Add(new Moment(MomentKind.OrderFailed, e.Tick, x, y) { Faction = faction, Amount = e.Shift, Reason = e.Reason });
                break;
            case FactionEventKind.AllyHelpSent:
                moments.Add(new Moment(MomentKind.AllyHelpSent, e.Tick, x, y) { Faction = faction, Amount = e.Shift, Direction = e.Direction, AtTick = e.AtTick });
                break;
            case FactionEventKind.AllyArrived:
                moments.Add(new Moment(MomentKind.AllyArrived, e.Tick, x, y) { Faction = faction, Amount = e.Shift, Direction = e.Direction });
                break;
            case FactionEventKind.AllyLeft:
                moments.Add(new Moment(MomentKind.AllyLeft, e.Tick, x, y) { Faction = faction, Amount = e.Shift, Reason = e.Reason, Numbers = [e.Shift, e.Total] });
                break;
        }
    }

    // A neighbour's order for the letter: what it asks, how many days it has, what it pays. Name is the good (goods) or the kind of the
    // lair (a lair order, with its place), Numbers are the amount, the days, the gold and the glory.
    private static Moment OrderGiven(Simulation sim, GameWorld world, FactionEvent e, string faction, int x, int y)
    {
        long ticksPerDay = Math.Max(1, sim.Calendar.TicksPerDay);
        long days = Math.Max(1, (e.AtTick - e.Tick + ticksPerDay - 1) / ticksPerDay);
        var moment = new Moment(MomentKind.OrderGiven, e.Tick, x, y) { Faction = faction, Reason = e.Reason, AtTick = e.AtTick, Amount = e.Shift };
        if (!OrderRules.TryGetOpen(sim, e.Faction, out NeighbourOrder order) || order.Number != e.Total)
        {
            return moment with { Numbers = [e.Shift, days, 0, 0] };
        }

        long gold = OrderRules.RewardGold(sim.Content, order);
        long glory = sim.Content.Orders.Rewards.Glory;
        if (order.Kind == NeighbourOrderKind.ClearLair && Core.Loot.LairSites.IsLair(sim, order.Point))
        {
            Core.WorldGen.PointOfInterest poi = world.Pois.Get(order.Point);
            return moment with { Name = Core.Loot.LairSites.KindOf(sim, order.Point).Id, X = poi.X, Y = poi.Y, Numbers = [0, days, gold, glory] };
        }

        return moment with { Name = sim.Content.Get(order.Item).Id, Numbers = [order.Amount, days, gold, glory] };
    }

    private void ReadCombat(CombatEvent e, List<Moment> moments)
    {
        switch (e.Kind)
        {
            case CombatEventKind.ResidentKilled:
                string name = string.IsNullOrEmpty(e.Name) ? "?" : e.Name;
                _fallen.Add(name);
                moments.Add(new Moment(MomentKind.ResidentKilled, e.Tick, e.X, e.Y) { Name = name });
                break;
            case CombatEventKind.HeroDowned:
                moments.Add(new Moment(MomentKind.HeroDowned, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.GateBroken:
                moments.Add(new Moment(e.Reason == "enemy" ? MomentKind.EnemyGateBroken : MomentKind.GateBroken, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.LadderPlaced:
                moments.Add(new Moment(e.Reason == "player" ? MomentKind.OwnLadder : MomentKind.LadderPlaced, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.OilPoured when e.Tick - _lastOilTick >= OilMomentGapTicks:
                // Wave 5b-1: a cauldron pours every few seconds of a storm; the herald tells the first pour of a while.
                _lastOilTick = e.Tick;
                moments.Add(new Moment(MomentKind.OilPoured, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.EngineBuilt:
                moments.Add(new Moment(MomentKind.EngineBuilt, e.Tick, e.X, e.Y) { Name = e.Name, Reason = e.Reason });
                break;
            case CombatEventKind.EngineDestroyed:
                moments.Add(new Moment(MomentKind.EngineDestroyed, e.Tick, e.X, e.Y) { Name = e.Name, Reason = e.Reason });
                break;
            case CombatEventKind.Sortie:
                moments.Add(new Moment(MomentKind.Sortie, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.CauldronFitted when e.Name == "ready":
                moments.Add(new Moment(MomentKind.CauldronReady, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.AlarmChanged when e.Name == "on":
                moments.Add(new Moment(MomentKind.AlarmOn, e.Tick) { Reason = e.Reason });
                break;
            case CombatEventKind.MilitiaChanged when e.Name == "on":
                moments.Add(new Moment(MomentKind.MilitiaCalled, e.Tick) { Amount = e.X, AtTick = e.Tick + Math.Max(0, e.Y) });
                break;
            case CombatEventKind.MilitiaChanged when e.Name == "off":
                // Amount: came back; Name: how many were called (as text, for the words).
                moments.Add(new Moment(MomentKind.MilitiaDismissed, e.Tick)
                {
                    Amount = e.X,
                    Name = e.Y.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Reason = e.Reason,
                });
                break;
        }
    }

    private void ReadResidents(GameWorld world, List<Moment> moments)
    {
        foreach (ResidentEvent e in world.ResidentEvents)
        {
            if (e.Sequence <= _lastResident)
            {
                continue;
            }

            if (e.Kind is ResidentEventKind.Arrived or ResidentEventKind.Spawned)
            {
                _arrivals++;
                moments.Add(new Moment(MomentKind.ResidentArrived, e.Tick, e.X, e.Y) { Name = e.Name, Profession = e.Profession, Amount = _arrivals });
            }
            else if (e.Kind == ResidentEventKind.LeftHungry)
            {
                moments.Add(new Moment(MomentKind.ResidentLeftHungry, e.Tick, e.X, e.Y) { Name = e.Name });
            }
        }

        _lastResident = world.LastResidentEventSequence;
    }

    private void ReadEconomy(GameWorld world, List<Moment> moments)
    {
        foreach (EconomyEvent e in world.EconomyEvents)
        {
            if (e.Sequence <= _lastEconomy)
            {
                continue;
            }

            if (e.Kind == EconomyEventKind.FoodShortage)
            {
                moments.Add(new Moment(MomentKind.FoodShortage, e.Tick));
            }
            else if (e.Kind == EconomyEventKind.SeasonBegan && e.Item == "winter")
            {
                moments.Add(new Moment(MomentKind.WinterCame, e.Tick) { Amount = e.DaysLeft });
            }
            else if (e.Kind == EconomyEventKind.SeasonBegan && e.Item == "spring" && e.Tick > 0)
            {
                moments.Add(new Moment(MomentKind.SpringCame, e.Tick));
            }
            else if (e.Kind == EconomyEventKind.Feast && e.Amount > 0)
            {
                moments.Add(new Moment(MomentKind.Feast, e.Tick) { Reason = e.Item, Amount = e.Amount }); // the building
            }
            else if (e.Kind == EconomyEventKind.Grumbling)
            {
                moments.Add(new Moment(MomentKind.Grumbling, e.Tick) { Amount = e.Amount });
            }
            else if (e.Kind == EconomyEventKind.Firewood && e.Lost > 0)
            {
                moments.Add(new Moment(MomentKind.ColdHouses, e.Tick) { Amount = e.Lost });
            }
            else if (e.Kind == EconomyEventKind.Found)
            {
                moments.Add(new Moment(MomentKind.Found, e.Tick) { Name = e.Item, Amount = e.Amount });
            }
        }

        _lastEconomy = world.LastEconomyEventSequence;
    }

    // Wave 4 (Q9): the places of power. Name: the kind of place (lair.kind.<id>); a captive's profession in Profession.
    private void ReadLairs(GameWorld world, List<Moment> moments)
    {
        string kind = string.Empty;
        foreach (Core.Loot.LairEvent e in world.LairEvents)
        {
            if (e.Sequence <= _lastLair)
            {
                continue;
            }

            if (e.Point >= 0)
            {
                kind = e.Kind is Core.Loot.LairEventKind.CaptiveFreed or Core.Loot.LairEventKind.CaptiveLeft ? kind : e.Name;
            }

            switch (e.Kind)
            {
                case Core.Loot.LairEventKind.Taken:
                    moments.Add(new Moment(MomentKind.LairTaken, e.Tick, e.X, e.Y) { Name = e.Name, Amount = e.Amount });
                    break;
                case Core.Loot.LairEventKind.CaptiveFreed or Core.Loot.LairEventKind.CaptiveLeft:
                    moments.Add(new Moment(MomentKind.LairCaptive, e.Tick, e.X, e.Y)
                    {
                        Name = kind,
                        Profession = e.Name,
                        Reason = e.Kind == Core.Loot.LairEventKind.CaptiveFreed ? "freed" : "left",
                    });
                    break;
                case Core.Loot.LairEventKind.AttackWarned or Core.Loot.LairEventKind.Attacked:
                    moments.Add(new Moment(MomentKind.LairThreat, e.Tick, e.X, e.Y)
                    {
                        Name = e.Name,
                        Amount = e.Amount,
                        AtTick = e.AtTick,
                        Reason = e.Kind == Core.Loot.LairEventKind.AttackWarned ? "warned" : "attacked",
                    });
                    break;
                case Core.Loot.LairEventKind.Defended:
                    moments.Add(new Moment(MomentKind.LairDefended, e.Tick, e.X, e.Y) { Name = e.Name });
                    break;
                case Core.Loot.LairEventKind.Plundered:
                    moments.Add(new Moment(MomentKind.LairPlundered, e.Tick, e.X, e.Y) { Name = e.Name, Amount = e.Amount });
                    break;
            }
        }

        _lastLair = world.LastLairEventSequence;
    }

    // Wave 5b-2: the campaign. Faction: the target's; the place: the field camp, the hut, the gathering point.
    private void ReadCampaign(Simulation sim, GameWorld world, List<Moment> moments)
    {
        foreach (CampaignEvent e in world.CampaignEvents)
        {
            if (e.Sequence <= _lastCampaign)
            {
                continue;
            }

            string faction = StrategicSettlementsFaction(sim, world, e.Settlement);
            (int x, int y) = e.Tile >= 0 ? (e.Tile % world.Size, e.Tile / world.Size) : (-1, -1);
            switch (e.Kind)
            {
                case CampaignEventKind.SetOut:
                    moments.Add(new Moment(MomentKind.CampaignSetOut, e.Tick) { Faction = faction, Amount = ParseCount(e.Reason) });
                    break;
                case CampaignEventKind.Camped when CampaignRules.TryGet(world, out PartyRecord party):
                    List<Core.Entities.EntityId> fighters = [.. RaidTactics.MembersOf(world, party.Id).Where(m => m != world.HeroEntity
                        && Core.Combat.CombatRules.IsAlive(sim, m))];
                    if (CampaignEstimate.Of(sim, e.Settlement, fighters) is { } estimate)
                    {
                        moments.Add(new Moment(MomentKind.CampaignCamped, e.Tick, x, y)
                        {
                            Faction = faction,
                            Reason = Game.Ui.CampaignText.BandName(estimate.Band),
                            Numbers = [estimate.GarrisonLow, estimate.GarrisonHigh, estimate.Seen ? 1 : 0],
                        });
                    }

                    break;
                case CampaignEventKind.Assault:
                    moments.Add(new Moment(MomentKind.CampaignAssault, e.Tick, x, y) { Faction = faction });
                    break;
                case CampaignEventKind.Withdraw:
                    moments.Add(new Moment(MomentKind.CampaignWithdraw, e.Tick) { Faction = faction, Reason = e.Reason });
                    break;
                case CampaignEventKind.Report when e.Report is { } r:
                    moments.Add(new Moment(MomentKind.CampaignReport, e.Tick, x, y)
                    {
                        Faction = faction,
                        Reason = r.Outcome,
                        Numbers = [r.Out, r.Lost, r.Slain, r.HutsRazed, r.Gold, r.Goods, r.FoodEaten,
                            r.Ticks / Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay)],
                    });
                    break;
                case CampaignEventKind.HomeThreat:
                    moments.Add(new Moment(MomentKind.CampaignHomeThreat, e.Tick) { Faction = e.Reason, AtTick = e.Ticks });
                    break;
                case CampaignEventKind.Hungry:
                    moments.Add(new Moment(MomentKind.CampaignHungry, e.Tick, x, y) { Faction = faction });
                    break;
                case CampaignEventKind.HutRazed:
                    moments.Add(new Moment(MomentKind.HutRazed, e.Tick, x, y) { Faction = faction, Reason = e.Reason });
                    break;
            }
        }

        _lastCampaign = world.LastCampaignEventSequence;
    }

    // The faction id of a settlement (empty when unknown).
    private static string StrategicSettlementsFaction(Simulation sim, GameWorld world, int settlement) =>
        StrategicSettlements.TryGet(world, settlement, out SettlementRecord record) ? FactionIds.NameOf(sim.Content, record.Faction) : string.Empty;

    private static int ParseCount(string text) =>
        int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0;

    // Wave 5a: the chief. Name: a talent or gear id; Amount: the level (a rise) or 1 when the piece was put on. Wave 5b: the decrees, the
    // party's goal and outcome, the setback and the empty settlement (the chief's events of the same names).
    private void ReadChief(GameWorld world, List<Moment> moments)
    {
        foreach (Core.Heroes.ChiefEvent e in world.ChiefEvents)
        {
            if (e.Sequence <= _lastChief)
            {
                continue;
            }

            switch (e.Kind)
            {
                case Core.Heroes.ChiefEventKind.LevelUp:
                    moments.Add(new Moment(MomentKind.ChiefRose, e.Tick) { Amount = e.Amount, Reason = e.Reason });
                    break;
                case Core.Heroes.ChiefEventKind.TalentChosen:
                    moments.Add(new Moment(MomentKind.TalentChosen, e.Tick) { Name = e.Name, Reason = e.Reason });
                    break;
                case Core.Heroes.ChiefEventKind.GearFound:
                    moments.Add(new Moment(MomentKind.GearFound, e.Tick) { Name = e.Name, Reason = e.Reason, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.BlueprintFound:
                    moments.Add(new Moment(MomentKind.BlueprintFound, e.Tick) { Name = e.Name, Reason = e.Reason, Amount = e.Amount });
                    break;

                // Wave 5b: the decrees, the goal, the outcome, the fall of the settlement.
                case Core.Heroes.ChiefEventKind.EdictIssued:
                    moments.Add(new Moment(MomentKind.EdictIssued, e.Tick) { Name = e.Name, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.EdictEnded:
                    moments.Add(new Moment(MomentKind.EdictEnded, e.Tick) { Name = e.Name });
                    break;
                case Core.Heroes.ChiefEventKind.GoalChosen:
                    moments.Add(new Moment(MomentKind.GoalChosen, e.Tick) { Name = e.Name });
                    break;
                case Core.Heroes.ChiefEventKind.MilestoneReached:
                    bool overtaken = world.ChiefEvents.Any(o => o.Sequence > e.Sequence && o.Tick == e.Tick
                        && o.Kind is Core.Heroes.ChiefEventKind.MilestoneReached or Core.Heroes.ChiefEventKind.Victory);
                    moments.Add(new Moment(MomentKind.MilestoneReached, e.Tick) { Name = e.Name, Reason = e.Reason, Amount = e.Amount, Quiet = overtaken });
                    break;
                case Core.Heroes.ChiefEventKind.Victory:
                    moments.Add(new Moment(MomentKind.PartyWon, e.Tick) { Name = e.Name, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.Defeat:
                    moments.Add(new Moment(MomentKind.PartyLost, e.Tick) { Reason = e.Reason, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.Setback:
                    moments.Add(new Moment(MomentKind.Setback, e.Tick) { Name = e.Name, Reason = e.Reason, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.Deserted:
                    moments.Add(new Moment(MomentKind.Deserted, e.Tick) { Amount = e.Amount });
                    break;

                // Wave 4b-4: the development ladder (charters, the tavern, the Great Horde).
                case Core.Heroes.ChiefEventKind.CharterChosen:
                    moments.Add(new Moment(MomentKind.CharterChosen, e.Tick) { Name = e.Name, Reason = e.Reason, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.CharterInForce:
                    moments.Add(new Moment(MomentKind.CharterInForce, e.Tick) { Name = e.Name });
                    break;
                case Core.Heroes.ChiefEventKind.RumourBought:
                    moments.Add(PlaceOf(new Moment(MomentKind.RumourBought, e.Tick) { Name = e.Name, Amount = e.Amount }, e.Reason));
                    break;
                case Core.Heroes.ChiefEventKind.VeteranHired:
                    moments.Add(new Moment(MomentKind.VeteranHired, e.Tick) { Profession = e.Name, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.HordeDeclared:
                    moments.Add(new Moment(MomentKind.HordeDeclared, e.Tick) { Faction = e.Name, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.HordeMarched:
                    moments.Add(new Moment(MomentKind.HordeMarched, e.Tick) { Faction = e.Name, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.HordeBeaten:
                    moments.Add(new Moment(MomentKind.HordeBeaten, e.Tick) { Faction = e.Name, Amount = e.Amount });
                    break;
                case Core.Heroes.ChiefEventKind.HordeNotBeaten:
                    moments.Add(new Moment(MomentKind.HordeNotBeaten, e.Tick) { Faction = e.Name });
                    break;
            }
        }

        _lastChief = world.LastChiefEventSequence;
    }

    // The place a rumour names (its event's reason is "x,y"); the moment as it is when the text is no place.
    private static Moment PlaceOf(Moment moment, string place)
    {
        string[] parts = place.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int x)
            && int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int y)
            ? moment with { X = x, Y = y }
            : moment;
    }

    private void ReadTrade(Simulation sim, GameWorld world, List<Moment> moments)
    {
        foreach (TradeEvent e in world.TradeEvents)
        {
            if (e.Sequence <= _lastTrade)
            {
                continue;
            }

            string faction = FactionIds.NameOf(sim.Content, e.Faction);
            if (e.Kind == TradeEventKind.CaravanSetOut)
            {
                moments.Add(new Moment(MomentKind.CaravanSetOut, e.Tick) { Faction = faction, AtTick = e.Tick + e.Gold });
            }
            else if (e.Kind == TradeEventKind.CaravanArrived)
            {
                (int x, int y) = e.Tile >= 0 ? (e.Tile % world.Size, e.Tile / world.Size) : (-1, -1);
                moments.Add(new Moment(MomentKind.CaravanArrived, e.Tick, x, y) { Faction = faction });
            }
        }

        _lastTrade = world.LastTradeEventSequence;
    }

    // The entry tile of the raid on the player that arrives at (or nearest after) `tick`, as (x, y); (-1, -1) when unknown.
    private static (int X, int Y) EntryOf(GameWorld world, long tick)
    {
        PartyRecord? best = null;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.EntryTile >= 0
                && (best is null || Math.Abs(party.ArriveTick - tick) < Math.Abs(best.ArriveTick - tick)))
            {
                best = party;
            }
        }

        return best is null ? (-1, -1) : (best.EntryTile % world.Size, best.EntryTile / world.Size);
    }

    // The middle tile of the first active settlement centre of the player, or null while none is finished.
    private static (int X, int Y)? FirstCentre(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement || building.State != BuildingState.Active)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, building);
            if (Construction.IsCenter(def))
            {
                (int width, int height) = Construction.FootprintOf(def, building.Rotation);
                return (building.X + (width / 2), building.Y + (height / 2));
            }
        }

        return null;
    }

    // A resident's name from the list Core draws them from (the same id the residents window uses).
    private static string NameOf(ContentCatalog content, int index)
    {
        foreach (NameListDef list in content.Names)
        {
            if (list.Id == NameListId && index >= 0 && index < list.Names.Count)
            {
                return list.Names[index];
            }
        }

        return string.Empty;
    }

    // A watchman to sign the raid letter: the first guard or archer, else the first resident, else nobody.
    private static string Watchman(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<Resident> residents = world.Residents.Values;
        string any = string.Empty;
        for (int i = 0; i < residents.Length; i++)
        {
            string name = NameOf(sim.Content, residents[i].Name);
            string profession = sim.Content.Get<ProfessionDef>(residents[i].Profession).Id;
            if (profession is "guard" or "archer")
            {
                return name;
            }

            if (any.Length == 0)
            {
                any = name;
            }
        }

        return any;
    }
}
