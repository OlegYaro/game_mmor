using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Raids;
using Core.Residents;
using Core.Sim;

namespace Core.Trade;

/// <summary>
/// The caravans (M5 slice C2, FR-ECO-07, FR-EXP-06; <c>data/balance/trade.json</c>). Every tick of the <c>factions</c> system:
/// <list type="bullet">
/// <item>At <see cref="NextDepartureTick"/> a caravan sets out when it can (<see cref="WhyNoCaravan"/>: a built center, no
/// alarm and no raid gathering, marching or on the map (a retaliation only planned for later does not stop it), no other caravan, and a source: the settlement of a trading race, not plundered or destroyed,
/// nearest to the center, whose faction is not hostile and whose relation with the player is at least
/// <see cref="TradeBalanceDef.MinRelation"/>). It rolls from the <c>events</c> stream, in this order: the number of specialists
/// (0 to the level's most), each one's profession, then the days until the next caravan (uniform in ticks from
/// <see cref="TradeBalanceDef.IntervalMinDays"/> to <see cref="TradeBalanceDef.IntervalMaxDays"/>). When it cannot, nothing is
/// rolled and the next try is <see cref="TradeBalanceDef.RetryTicks"/> later.</item>
/// <item>It travels <c>straight distance × travelTicksPerTile</c> (at least one tick) on the strategic layer.</item>
/// <item>On arrival it turns back when there is no center, an alarm or a raid under way, or no tile to stand on; otherwise it
/// stands next to the storage nearest to the center (or at the center without a storage) for <see cref="TradeBalanceDef.StandTicks"/>.</item>
/// <item>A standing caravan leaves at its leave tick, at once when the alarm is on or a raid is on the map, and when the center
/// is gone.</item>
/// </list>
/// The caravan is a record of the factions' table, not an entity: it blocks no tile and cannot be attacked (P-101).
/// </summary>
public static class CaravanRules
{
    /// <summary>Log category.</summary>
    public const string LogCategory = "trade";

    /// <summary><see cref="TradeEvent.Reason"/> of a caravan that left because its time was up.</summary>
    public const string LeftOnTime = "time";

    /// <summary><see cref="TradeEvent.Reason"/> of a caravan that left or turned back because of the alarm or a raid.</summary>
    public const string LeftForAlarm = "alarm";

    /// <summary><see cref="TradeEvent.Reason"/> of a caravan that left or turned back because the center is gone.</summary>
    public const string LeftNoCenter = "no_center";

    /// <summary><see cref="TradeEvent.Reason"/> of a caravan that turned back because it found no tile to stand on.</summary>
    public const string LeftNoPlace = "no_place";

    /// <summary>Why no caravan sets out now: nothing when it can (<see cref="WhyNoCaravan"/>).</summary>
    public const string CanSetOut = "";

    /// <summary>
    /// The tick the next caravan sets out: the saved tick, or before the first caravan the first caravan day
    /// (<see cref="TradeBalanceDef.FirstCaravanDay"/>).
    /// </summary>
    public static long NextDepartureTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long saved = sim.World?.Factions.NextCaravanTick ?? FactionTable.Never;
        return saved != FactionTable.Never ? saved : (long)sim.Content.Trade.FirstCaravanDay * sim.Calendar.TicksPerDay;
    }

    /// <summary>The caravan standing at the storage now, or null.</summary>
    public static CaravanRecord? Standing(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (CaravanRecord caravan in world.Factions.Caravans)
        {
            if (caravan.State == CaravanState.Standing)
            {
                return caravan;
            }
        }

        return null;
    }

    /// <summary>
    /// Why no caravan could set out now (<c>no_world</c>, <c>no_center</c>, <c>alarm</c>, <c>raid</c>, <c>busy</c>,
    /// <c>no_source</c>), or <see cref="CanSetOut"/>. <paramref name="source"/> is the settlement it would come from.
    /// </summary>
    public static string WhyNoCaravan(Simulation sim, out SettlementRecord source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        source = default;
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return "no_world";
        }

        if (!HasCenter(sim, world))
        {
            return LeftNoCenter;
        }

        if (AlarmRules.IsOn(sim))
        {
            return LeftForAlarm;
        }

        if (RaidComing(world))
        {
            return "raid";
        }

        if (world.Factions.Caravans.Count > 0)
        {
            return "busy";
        }

        return TryFindSource(sim, world, out source) ? CanSetOut : "no_source";
    }

    /// <summary>
    /// The settlement a caravan would come from: of a trading race (<see cref="TradeBalanceDef.Races"/>) whose faction is not
    /// hostile and whose relation with the player is at least <see cref="TradeBalanceDef.MinRelation"/>, strategic or materialized
    /// (not plundered, not destroyed), nearest to the center by squared distance (ties: the lower number). False without one.
    /// </summary>
    public static bool TryFindSource(Simulation sim, GameWorld world, out SettlementRecord source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        source = default;
        (int X, int Y)? center = Construction.CenterTile(sim);
        if (center is not { } c)
        {
            return false;
        }

        TradeBalanceDef trade = sim.Content.Trade;
        long best = long.MaxValue;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.State is not (SettlementState.Strategic or SettlementState.Active) || s.IsSubjugated || !Trades(sim, s.Faction))
            {
                continue;
            }

            long dx = s.X - c.X;
            long dy = s.Y - c.Y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < best)
            {
                best = distance;
                source = s;
            }
        }

        return best != long.MaxValue;

        bool Trades(Simulation simulation, byte faction) =>
            FactionIds.IsAi(simulation.Content, faction) && trade.Races.Contains(FactionIds.RaceOf(simulation.Content, faction).Id, StringComparer.Ordinal)
            && !FactionRules.IsHostile(simulation, FactionIds.Player, faction)
            && RelationRules.Get(simulation, FactionIds.Player, faction) >= trade.MinRelation;
    }

    /// <summary>The <c>factions</c> system's part (<see cref="FactionRules.Update"/>): departure, arrival and leaving.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<CaravanRecord> caravans = world.Factions.CaravansList;
        for (int i = caravans.Count - 1; i >= 0; i--)
        {
            CaravanRecord caravan = caravans[i];
            if (caravan.State == CaravanState.Coming && sim.Tick >= caravan.ArriveTick)
            {
                Arrive(sim, world, i, caravan);
            }
            else if (caravan.State == CaravanState.Standing)
            {
                CheckLeave(sim, world, i, caravan);
            }
        }

        if (sim.Tick >= NextDepartureTick(sim))
        {
            TrySetOut(sim, world);
        }
    }

    /// <summary>
    /// Executes <see cref="DevCaravanCommand"/> (console <c>caravan now</c>): a caravan stands at the storage at once, from the
    /// source the rules would pick or, without one, from the first trading race at the first level with no source (a
    /// developer's caravan). The schedule is not touched; nothing happens without a center, during an alarm or with a caravan
    /// already there (logged).
    /// </summary>
    internal static void DevArrive(Simulation sim)
    {
        if (sim.World is not { } world || !world.Factions.IsSetUp || !HasCenter(sim, world) || AlarmRules.IsOn(sim) || world.Factions.Caravans.Count > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: no world, no center, an alarm or a caravan already there",
                LogField.Of("kind", DevCaravanCommand.KindName));
            return;
        }

        if (!TryFindSource(sim, world, out SettlementRecord source))
        {
            if (sim.Content.Trade.Races.Count == 0 || !FactionIds.TryOfRace(sim.Content, sim.Content.Trade.Races[0], out byte faction))
            {
                return;
            }

            source = new SettlementRecord(0, faction, 0, 0, 0, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        }

        CaravanRecord caravan = Compose(sim, world, source, sim.Tick) with { ArriveTick = sim.Tick };
        world.Factions.CaravansList.Add(caravan);
        Arrive(sim, world, world.Factions.CaravansList.Count - 1, caravan);
    }

    // At the departure tick: a caravan sets out (rolling its specialists and the next interval), or the next try is later.
    private static void TrySetOut(Simulation sim, GameWorld world)
    {
        TradeBalanceDef trade = sim.Content.Trade;
        FactionTable table = world.Factions;
        string why = WhyNoCaravan(sim, out SettlementRecord source);
        if (why.Length > 0)
        {
            table.NextCaravanTick = sim.Tick + trade.RetryTicks;
            sim.Log.Write(sim.Tick, LogLevel.Debug, LogCategory, "No caravan sets out ({why}); next try at tick {tick}",
                LogField.Of("why", why), LogField.Of("tick", table.NextCaravanTick));
            return;
        }

        (int X, int Y) center = Construction.CenterTile(sim)!.Value;
        long dx = source.X - center.X;
        long dy = source.Y - center.Y;
        long travel = Math.Max(1, RaidParty.ISqrt((dx * dx) + (dy * dy)) * trade.TravelTicksPerTile);
        CaravanRecord caravan = Compose(sim, world, source, sim.Tick + travel);
        table.CaravansList.Add(caravan);

        long ticksPerDay = sim.Calendar.TicksPerDay;
        long min = trade.IntervalMinDays * ticksPerDay;
        long span = ((trade.IntervalMaxDays - trade.IntervalMinDays) * ticksPerDay) + 1;
        table.NextCaravanTick = sim.Tick + min + (long)(sim.Rng[RngStreamId.Events].NextUInt64() % (ulong)span);
        world.AddTradeEvent(sim.Tick, TradeEventKind.CaravanSetOut, caravan.Faction, caravan.Source, string.Empty, 0, (int)Math.Min(int.MaxValue, travel),
            string.Empty, -1);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Caravan {id} of {faction} sets out from settlement {source}, arrives at tick {arrive}; next at tick {next}",
            LogField.Of("id", caravan.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, caravan.Faction)), LogField.Of("source", caravan.Source),
            LogField.Of("arrive", caravan.ArriveTick), LogField.Of("next", table.NextCaravanTick));
    }

    // A new coming caravan from `source`: the goods of its level, its purse, and its specialists (rolled, events stream).
    private static CaravanRecord Compose(Simulation sim, GameWorld world, SettlementRecord source, long arriveTick)
    {
        TradeBalanceDef trade = sim.Content.Trade;
        TradeLevelDef level = trade.LevelAt(source.Level);

        // Wave 3 (К11): it carries what its town's market has now (a developer's caravan without a town: the normal stock).
        (int purse, IReadOnlyList<CaravanGoods> goods) = MarketMemory.Normal(sim, source.Level);
        if (source.Id > 0)
        {
            MarketRecord market = TownMarkets.Today(sim, world, source);
            (purse, goods) = (market.Purse, market.Goods);
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Events];
        int count = level.MaxSpecialists == 0 ? 0 : rng.NextInt(level.MaxSpecialists + 1);
        var specialists = new DefId[count];
        for (int i = 0; i < count; i++)
        {
            sim.Content.TryGetId(trade.Specialists[rng.NextInt(trade.Specialists.Count)].Profession, out specialists[i]);
        }

        FactionTable table = world.Factions;
        int id = table.NextCaravanId;
        table.NextCaravanId = id + 1;
        return new CaravanRecord(id, source.Faction, source.Id, source.Level, CaravanState.Coming, sim.Tick, arriveTick, FactionTable.Never, -1, purse,
            goods, specialists);
    }

    // The caravan reaches the center: it stands next to the storage, or turns back.
    private static void Arrive(Simulation sim, GameWorld world, int index, CaravanRecord caravan)
    {
        string why = !HasCenter(sim, world) ? LeftNoCenter
            : AlarmRules.IsOn(sim) || RaidComing(world) ? LeftForAlarm
            : string.Empty;
        int tile = why.Length == 0 ? StandTile(sim, world) : -1;
        if (why.Length == 0 && tile < 0)
        {
            why = LeftNoPlace;
        }

        if (why.Length > 0)
        {
            world.Factions.CaravansList.RemoveAt(index);
            world.AddTradeEvent(sim.Tick, TradeEventKind.CaravanTurnedBack, caravan.Faction, caravan.Source, string.Empty, 0, 0, why, -1);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Caravan {id} turns back ({why})", LogField.Of("id", caravan.Id), LogField.Of("why", why));
            return;
        }

        CaravanRecord standing = caravan with
        {
            State = CaravanState.Standing,
            ArriveTick = sim.Tick,
            LeaveTick = sim.Tick + sim.Content.Trade.StandTicks,
            Tile = tile,
        };
        world.Factions.CaravansList[index] = standing;
        world.AddTradeEvent(sim.Tick, TradeEventKind.CaravanArrived, standing.Faction, standing.Source, string.Empty, standing.Specialists.Count,
            standing.Purse, string.Empty, tile);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Caravan {id} of {faction} stands at tile {tile} until tick {leave}",
            LogField.Of("id", standing.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, standing.Faction)), LogField.Of("tile", tile),
            LogField.Of("leave", standing.LeaveTick));
    }

    // A standing caravan leaves when its time is up, for the alarm or a raid on the map, or when the center is gone.
    private static void CheckLeave(Simulation sim, GameWorld world, int index, CaravanRecord caravan)
    {
        string why = sim.Tick >= caravan.LeaveTick ? LeftOnTime
            : AlarmRules.IsOn(sim) || !RaidDecision.RaidFreeFor(sim, 0) ? LeftForAlarm
            : !HasCenter(sim, world) ? LeftNoCenter
            : string.Empty;
        if (why.Length == 0)
        {
            return;
        }

        world.Factions.CaravansList.RemoveAt(index);
        world.AddTradeEvent(sim.Tick, TradeEventKind.CaravanLeft, caravan.Faction, caravan.Source, string.Empty, 0, 0, why, caravan.Tile);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Caravan {id} leaves ({why})", LogField.Of("id", caravan.Id), LogField.Of("why", why));
    }

    // A party against the player is gathering, marching or on the map (a retaliation only planned for later does not count).
    private static bool RaidComing(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State is PartyState.Gathering or PartyState.Marching or PartyState.Engaged or PartyState.Retreating)
            {
                return true;
            }
        }

        return false;
    }

    // A built center (not still under construction).
    private static bool HasCenter(Simulation sim, GameWorld world)
    {
        EntityId center = Construction.FindCenter(sim);
        return center != EntityId.None && world.Buildings.Get(center).State != BuildingState.Constructing;
    }

    /// <summary>
    /// Where an arriving caravan stands: the passable tile on the ring around the available storage of the
    /// player nearest to the center (squared distance to its footprint, ties: the lower entity index; outposts left out), the one facing the camera (largest x + y), or the
    /// first meeting tile of the center without one; -1 when there is none.
    /// </summary>
    public static int StandTile(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        (int X, int Y)? center = Construction.CenterTile(sim);
        if (center is not { } c)
        {
            return -1;
        }

        EntityId best = EntityId.None;
        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!Construction.IsAvailableStorage(world, owners[i], buildings[i]) || !Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i]))
                || Outposts.IsOutpost(Construction.DefOf(sim.Content, buildings[i])))
            {
                continue;
            }

            long distance = Economy.Storages.DistanceSquared(sim.Content, buildings[i], c.X, c.Y);
            if (distance < bestDistance)
            {
                best = owners[i];
                bestDistance = distance;
            }
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        if (best != EntityId.None)
        {
            Building storage = world.Buildings.Get(best);
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, storage), storage.Rotation);
            // The front of the building is the side nearest to the camera (the larger x + y on the isometric screen), so the wagon
            // is not hidden behind the walls: the passable ring tile with the largest x + y, then the largest y, then the least x.
            int bestSum = int.MinValue;
            int bestRow = int.MinValue;
            int found = -1;
            for (int y = storage.Y - 1; y <= storage.Y + height; y++)
            {
                for (int x = storage.X - 1; x <= storage.X + width; x++)
                {
                    bool ring = x == storage.X - 1 || x == storage.X + width || y == storage.Y - 1 || y == storage.Y + height;
                    if (!ring || !grid.IsPassable(x, y))
                    {
                        continue;
                    }

                    int sum = x + y;
                    if (sum > bestSum || (sum == bestSum && y > bestRow))
                    {
                        bestSum = sum;
                        bestRow = y;
                        found = grid.Index(x, y);
                    }
                }
            }

            if (found >= 0)
            {
                return found;
            }
        }

        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        return meeting.Count > 0 ? meeting[0] : -1;
    }
}
