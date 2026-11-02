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
    private long _lastResident;
    private long _lastEconomy;
    private long _lastTrade;
    private DefId _era;
    private bool _fireLit;
    private int _arrivals;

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
        _era = world.ReachedEra;
        _fireLit = FirstCentre(sim, world) is not null;
        _arrivals = 0;
        _fallen.Clear();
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
                moments.Add(new Moment(MomentKind.RaidWarning, e.Tick, wx, wy)
                {
                    Faction = faction,
                    Direction = e.Direction,
                    AtTick = e.AtTick,
                    Reason = e.Kind == FactionEventKind.RetaliationWarning ? "retaliation" : "raid",
                    Watchman = Watchman(sim, world),
                });
                break;
            case FactionEventKind.RaidArrived:
                (int ax, int ay) = EntryOf(world, e.Tick);
                moments.Add(new Moment(MomentKind.RaidArrived, e.Tick, ax, ay)
                {
                    Faction = faction,
                    Direction = ax >= 0 ? RaidParty.DirectionFromCenter(sim, world, (ay * world.Size) + ax) : e.Direction,
                });
                break;
            case FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated:
                Territory? home = Construction.GetTerritory(sim);
                moments.Add(new Moment(e.Kind == FactionEventKind.RaidDefeated ? MomentKind.RaidDefeated : MomentKind.RaidRetreated, e.Tick,
                    home?.CenterX ?? -1, home?.CenterY ?? -1)
                {
                    Faction = faction,
                    Amount = e.Total,
                    Fallen = [.. _fallen],
                });
                _fallen.Clear();
                break;
            case FactionEventKind.PlayerRaidStarted:
                moments.Add(new Moment(MomentKind.PlayerRaidStarted, e.Tick) { Faction = faction, Reason = e.Reason, Amount = e.Total });
                break;
            case FactionEventKind.PlayerRaidEnded:
                moments.Add(new Moment(MomentKind.PlayerRaidEnded, e.Tick) { Faction = faction, Reason = e.Reason });
                break;
            case FactionEventKind.SettlementGrew:
                moments.Add(new Moment(MomentKind.SettlementGrew, e.Tick) { Faction = faction, Amount = e.Total });
                break;
        }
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
                moments.Add(new Moment(MomentKind.GateBroken, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.LadderPlaced:
                moments.Add(new Moment(MomentKind.LadderPlaced, e.Tick, e.X, e.Y));
                break;
            case CombatEventKind.AlarmChanged when e.Name == "on":
                moments.Add(new Moment(MomentKind.AlarmOn, e.Tick) { Reason = e.Reason });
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
            else if (e.Kind == EconomyEventKind.Found)
            {
                moments.Add(new Moment(MomentKind.Found, e.Tick) { Name = e.Item, Amount = e.Amount });
            }
        }

        _lastEconomy = world.LastEconomyEventSequence;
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
