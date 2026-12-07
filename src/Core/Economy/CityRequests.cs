using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.Tiles;

namespace Core.Economy;

/// <summary>An open request of the townsfolk (<see cref="CityRequests"/>, <see cref="GameWorld.OpenRequests"/>).</summary>
/// <param name="Request">Its index in <see cref="CityRequestsBalanceDef.Requests"/>.</param>
/// <param name="OpenedTick">The tick it opened.</param>
public readonly record struct OpenRequest(int Request, long OpenedTick)
{
    /// <summary>Writes the request for the state hash.</summary>
    internal void WriteState(StateWriter writer)
    {
        writer.WriteInt32(Request);
        writer.WriteInt64(OpenedTick);
    }
}

/// <summary>An open request as it stands now (the advisor shows it).</summary>
/// <param name="Def">The request.</param>
/// <param name="OpenedTick">The tick it opened.</param>
/// <param name="Current">What the town has of the wish now (buildings, free places, days of food, prosperity; 1 or 0 for a road).</param>
/// <param name="Target">What the wish asks for.</param>
public readonly record struct RequestState(CityRequestDef Def, long OpenedTick, long Current, long Target)
{
    /// <summary>True when the wish came true (fulfilled at the next look).</summary>
    public bool Met => Current >= Target;
}

/// <summary>
/// Step 3a, wave 3а.3 (A1-10 «Три просьбы горожан»): up to <see cref="CityRequestsBalanceDef.Open"/> simple wishes of the townsfolk
/// at a time — a well, a road to the storage, a tavern, more room in the houses (<c>data/balance/city_requests.json</c>). A hint of what the
/// town needs next, with a small reward of gold and fame; no deadline, no penalty, no era's limit lifted (AX24).
/// </summary>
/// <remarks>
/// <para>Every <see cref="CityRequestsBalanceDef.EveryHours"/> game hours (from midnight on, while the settlement has a finished center): an
/// open request whose wish holds is fulfilled — its gold goes to the treasury, its fame to the chief — and leaves; one open for
/// <see cref="CityRequestsBalanceDef.ExpireDays"/> days without coming true is withdrawn quietly (a soft deadline: the hints stay fresh, no
/// penalty) and is no candidate in the same look; then, while fewer than
/// <see cref="CityRequestsBalanceDef.Open"/> are open, one request opens, drawn by weight from <see cref="RngStreamId.City"/> (its own
/// stream: the requests shift nothing else) among the candidates — not open, era reached, the building may be built now, and the wish
/// not true already.</para>
/// <para>State: the open requests in order of opening (<see cref="GameWorld.OpenRequests"/>), saved by id and hashed only when one is
/// open, so a game without requests hashes as before.</para>
/// </remarks>
public static class CityRequests
{
    /// <summary>Log category of the requests.</summary>
    public const string LogCategory = "requests";

    /// <summary>The open requests with what the town has of each wish now, in order of opening.</summary>
    public static IReadOnlyList<RequestState> Open(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.RequestList.Count == 0)
        {
            return [];
        }

        var states = new RequestState[world.RequestList.Count];
        for (int i = 0; i < states.Length; i++)
        {
            OpenRequest open = world.RequestList[i];
            CityRequestDef def = sim.Content.CityRequests.Requests[open.Request];
            (long current, long target) = Measure(sim, def);
            states[i] = new RequestState(def, open.OpenedTick, current, target);
        }

        return states;
    }

    /// <summary>What the town has of <paramref name="request"/>'s wish now, and what it asks for.</summary>
    public static (long Current, long Target) Measure(Simulation sim, CityRequestDef request)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(request);
        if (sim.World is not { } world)
        {
            return (0, request.Count);
        }

        return request.Kind switch
        {
            "building" => (Construction.CountFinished(sim, request.Target!), request.Count),
            "road_to" => (HasRoadTo(sim, world, request.Target!) ? 1 : 0, 1),
            "free_places" => (Math.Max(0, Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world)), request.Count),
            "food_days" => (FoodSupply.DaysLeft(sim) is var days and >= 0 ? days : request.Count, request.Count),
            _ => (Prosperity.Of(sim), request.Count),
        };
    }

    /// <summary>The look of the requests in the first tick of every <see cref="CityRequestsBalanceDef.EveryHours"/>-th hour (economy system).</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        CityRequestsBalanceDef def = sim.Content.CityRequests;
        if (def.Requests.Count == 0 || sim.Now.Hour % def.EveryHours != 0 || sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) != sim.Tick)
        {
            return;
        }

        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None || world.Buildings.Get(center).State == BuildingState.Constructing)
        {
            return;
        }

        int withdrawn = Fulfil(sim, world, def);
        if (world.RequestList.Count < def.Open)
        {
            OpenOne(sim, world, def, withdrawn);
        }
    }

    // Every open request whose wish holds is paid and leaves, in order of opening; one open longer than ExpireDays is withdrawn without a
    // word (the townsfolk ask for something else). Returns the request withdrawn first (-1: none), which is no candidate in the same look.
    private static int Fulfil(Simulation sim, GameWorld world, CityRequestsBalanceDef def)
    {
        int withdrawn = -1;
        long expiry = (long)def.ExpireDays * sim.Calendar.TicksPerDay;
        for (int i = 0; i < world.RequestList.Count; i++)
        {
            OpenRequest open = world.RequestList[i];
            CityRequestDef request = def.Requests[open.Request];
            (long current, long target) = Measure(sim, request);
            if (current < target)
            {
                if (expiry > 0 && sim.Tick - open.OpenedTick >= expiry)
                {
                    world.RequestList.RemoveAt(i--);
                    withdrawn = withdrawn < 0 ? open.Request : withdrawn;
                    sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Request {request} withdrawn after {days} days", LogField.Of("request", request.Id),
                        LogField.Of("days", def.ExpireDays));
                }

                continue;
            }

            world.RequestList.RemoveAt(i--);
            int gold = request.Gold > 0 ? Treasury.Add(sim, request.Gold, LedgerFlow.Given) : 0;
            Heroes.ChiefRules.AddFame(sim, request.Fame, Heroes.ChiefDeeds.Request);
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.RequestFulfilled, request.Id, gold, request.Fame, 0);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Request {request} fulfilled: +{gold} gold, +{fame} fame",
                LogField.Of("request", request.Id), LogField.Of("gold", gold), LogField.Of("fame", request.Fame));
        }

        return withdrawn;
    }

    // One more request, drawn by weight among the candidates but `skip` (none: nothing is drawn).
    private static void OpenOne(Simulation sim, GameWorld world, CityRequestsBalanceDef def, int skip)
    {
        var candidates = new List<int>();
        long total = 0;
        for (int i = 0; i < def.Requests.Count; i++)
        {
            if (i != skip && IsCandidate(sim, world, def, i))
            {
                candidates.Add(i);
                total += def.Requests[i].Weight;
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        int roll = sim.Rng[RngStreamId.City].NextInt((int)Math.Min(int.MaxValue, total));
        int chosen = candidates[^1];
        foreach (int i in candidates)
        {
            roll -= def.Requests[i].Weight;
            if (roll < 0)
            {
                chosen = i;
                break;
            }
        }

        world.RequestList.Add(new OpenRequest(chosen, sim.Tick));
        world.AddEconomyEvent(sim.Tick, EconomyEventKind.RequestOpened, def.Requests[chosen].Id, def.Requests[chosen].Gold, def.Requests[chosen].Fame, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The townsfolk ask: {request}", LogField.Of("request", def.Requests[chosen].Id));
    }

    // Not open, its era reached, its building may be built now (requirements and the era's limit), and its wish not true already.
    private static bool IsCandidate(Simulation sim, GameWorld world, CityRequestsBalanceDef def, int index)
    {
        CityRequestDef request = def.Requests[index];
        foreach (OpenRequest open in world.RequestList)
        {
            if (open.Request == index)
            {
                return false;
            }
        }

        if (request.Era is { } era && (!sim.Content.TryGet(era, out EraDef needed) || Construction.CurrentEra(sim).Order < needed.Order))
        {
            return false;
        }

        if (request.Kind == "building" && (!sim.Content.TryGet(request.Target!, out BuildingDef building)
            || !Construction.MeetsRequirements(sim, building.Levels[0])
            || (Construction.EraLimitOf(sim, building) is >= 0 and var limit && Construction.CountOwned(sim, request.Target!) >= limit)))
        {
            return false;
        }

        if (request.Kind == "road_to" && (Construction.CountFinished(sim, request.Target!) == 0 || !AnyRoadBuildable(sim)))
        {
            return false;
        }

        (long current, long target) = Measure(sim, request);
        return current < target;
    }

    // A road the player may lay now (a class whose era is reached).
    private static bool AnyRoadBuildable(Simulation sim) =>
        BuiltRoads.IsAvailable(sim, RoadClass.Trail) || BuiltRoads.IsAvailable(sim, RoadClass.Road) || BuiltRoads.IsAvailable(sim, RoadClass.Paved);

    // A finished building of the type with a road the player built on the ring around it.
    private static bool HasRoadTo(Simulation sim, GameWorld world, string buildingId)
    {
        if (world.Tiles.BuiltRoadTiles == 0 || !sim.Content.TryGetId(buildingId, out DefId type))
        {
            return false;
        }

        foreach (Building building in world.Buildings.Values)
        {
            if (building.Def != type || building.Settlement != Building.PlayerSettlement || building.State == BuildingState.Constructing)
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(sim.Content.Get<BuildingDef>(type), building.Rotation);
            if (Amenities.BestAround(world, building.X, building.Y, width, height, built: true) != RoadClass.None)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Loads the saved requests: each a request of the catalogue, once, opened at or before the loaded tick, at most <see cref="CityRequestsBalanceDef.Open"/>.</summary>
    /// <exception cref="ArgumentException">An entry is inconsistent.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        IReadOnlyList<OpenRequest> saved = state.Requests ?? [];
        if (saved.Count > sim.Content.CityRequests.Open)
        {
            throw new ArgumentException($"{saved.Count} requests are open, the data allows {sim.Content.CityRequests.Open}.", nameof(state));
        }

        foreach (OpenRequest request in saved)
        {
            if ((uint)request.Request >= (uint)sim.Content.CityRequests.Requests.Count || request.OpenedTick < 0 || request.OpenedTick > sim.Tick
                || world.RequestList.Any(r => r.Request == request.Request))
            {
                throw new ArgumentException($"Request {request.Request} opened at {request.OpenedTick} is invalid.", nameof(state));
            }

            world.RequestList.Add(request);
        }
    }
}
