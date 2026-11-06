using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// Razing a hut of a hostile camp (wave 5b-2, 07_critic_siege С13, С26: «разорить хижину» — an action at the building, no fire;
/// the order is <see cref="CommandOrders.Raze"/>). Everything follows from the saved orders and the camp's record.
/// </summary>
/// <remarks>
/// <para>A fighter under a <see cref="CombatOrderKind.Raze"/> order walks to its tile next to the hut (<see cref="CombatOrder.Tile"/>)
/// and fights only what comes within its reach, never chasing (<see cref="Stances"/>: a sortie meets it at the hut). The time it has stood next to the hut (Chebyshev 1 to
/// the footprint) runs from <see cref="CombatOrder.IssuedTick"/>, which is moved to the current tick while it stands elsewhere: after
/// <see cref="CampaignBalanceDef.RazeTicks"/> next to it the hut falls — it leaves the map (it stands again when the camp comes onto
/// the map anew) — and the camp's garrison regrows at <see cref="CampaignBalanceDef.RazeRegenPermille"/> for
/// <see cref="CampaignBalanceDef.RazeDays"/> (<see cref="SettlementRecord.RazedUntilTick"/>), unless it already does: razing again
/// neither adds up nor prolongs (С26). The camp's garrison sorties against the razers (<see cref="SortieRules"/>). The orders on a hut
/// that is gone end: a fighter of the campaign goes back to it, anyone else holds where it stands.</para>
/// <para>Runs in the raid system, before the fights; in entity order; nothing rolls.</para>
/// </remarks>
public static class RazeRules
{
    /// <summary>True when <paramref name="building"/> is a hut of a hostile camp that can be razed (<see cref="CampaignBalanceDef.RazeBuildings"/>; never a subjugated one, wave 6).</summary>
    public static bool IsRazable(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(building, out Building b) && b.Settlement != Building.PlayerSettlement
            && b.State != BuildingState.Constructing && StrategicSettlements.TryGet(world, b.Settlement, out SettlementRecord camp)
            && camp.State == SettlementState.Active && !camp.IsSubjugated && FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction)
            && (sim.Content.Campaign.RazeBuildings ?? []).Contains(Construction.DefOf(sim.Content, b).Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// The free tiles next to <paramref name="building"/>'s footprint where razers stand — passable for the player, outside the camp's
    /// wall ring while its gates are whole (a hut behind the palisade is razed after a breach) and, with <paramref name="fromTile"/>,
    /// reachable from it on the player's side; row by row; empty when none.
    /// </summary>
    public static List<int> StandTiles(Simulation sim, GameWorld world, EntityId building, int fromTile = -1)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        var tiles = new List<int>();
        if (!world.Buildings.TryGet(building, out Building b))
        {
            return tiles;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        Pathfinder pathfinder = world.PathfinderFor(PathSide.Player);
        PassabilityGrid grid = pathfinder.Grid;
        int size = world.Size;
        (int cx, int cy, int ring, bool breached) = Enclosure(sim, world, b.Settlement);
        for (int y = b.Y - 1; y <= b.Y + height; y++)
        {
            for (int x = b.X - 1; x <= b.X + width; x++)
            {
                bool around = x == b.X - 1 || x == b.X + width || y == b.Y - 1 || y == b.Y + height;
                bool outside = breached || Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) > ring;
                if (around && outside && grid.Contains(x, y) && grid.IsPassable(x, y)
                    && (fromTile < 0 || pathfinder.IsReachable(fromTile % size, fromTile / size, x, y)))
                {
                    tiles.Add((y * world.Size) + x);
                }
            }
        }

        return tiles;
    }

    // The camp's wall ring: the center of its hall, the farthest fortification tile from it (Chebyshev; -1 without walls), and whether a
    // gate of it is broken (then everything inside is open too). The path search lets the player's fighters through an enemy gate at a
    // breach cost, so «reachable» alone would send razers to stand at a whole gate.
    private static (int X, int Y, int Ring, bool Breached) Enclosure(Simulation sim, GameWorld world, int settlement)
    {
        int cx = -1;
        int cy = -1;
        if (StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp))
        {
            (cx, cy) = (camp.X, camp.Y);
        }

        EntityId hall = PlunderRules.HallOf(sim, world, settlement);
        if (hall != EntityId.None)
        {
            Building h = world.Buildings.Get(hall);
            (int hw, int hh) = Construction.FootprintOf(Construction.DefOf(sim.Content, h), h.Rotation);
            (cx, cy) = (h.X + (hw / 2), h.Y + (hh / 2));
        }

        int ring = -1;
        bool breached = false;
        foreach (EntityId entity in SettlementMaterializer.BuildingsOf(world, settlement))
        {
            Building f = world.Buildings.Get(entity);
            string? kind = Siege.SiegeHooks.WorkingLevel(sim.Content, f)?.Defense?.Kind;
            if (kind is not ("wall" or "gate" or "tower"))
            {
                continue;
            }

            breached |= kind == "gate" && !world.Walls.IsWhole(entity);
            (int fw, int fh) = Construction.FootprintOf(Construction.DefOf(sim.Content, f), f.Rotation);
            for (int y = f.Y; y < f.Y + fh; y++)
            {
                for (int x = f.X; x < f.X + fw; x++)
                {
                    ring = Math.Max(ring, Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)));
                }
            }
        }

        return (cx, cy, ring, breached);
    }

    /// <summary>True while a fighter carries out a raze order (the raid system's work).</summary>
    internal static bool HasWork(GameWorld world)
    {
        ReadOnlySpan<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < orders.Length; i++)
        {
            if (orders[i].Kind == CombatOrderKind.Raze)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="fighter"/> stands next to the hut its raze order names and works there.</summary>
    public static bool IsRazing(Simulation sim, EntityId fighter)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.CombatOrders.TryGet(fighter, out CombatOrder order) && order.Kind == CombatOrderKind.Raze
            && NextTo(sim, world, fighter, order.Target);
    }

    /// <summary>The razers work, the huts fall, the orders on fallen huts end (see the class remarks).</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<(EntityId Fighter, CombatOrder Order)>? work = null;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (orders[i].Kind == CombatOrderKind.Raze)
            {
                (work ??= []).Add((owners[i], orders[i]));
            }
        }

        foreach ((EntityId fighter, CombatOrder order) in work ?? [])
        {
            if (!CombatRules.IsAlive(sim, fighter) || !sim.Positions.TryGet(fighter, out Position p))
            {
                continue;
            }

            if (!IsRazable(sim, order.Target))
            {
                Finish(sim, world, fighter, (p.TileY * world.Size) + p.TileX);
                continue;
            }

            if (!NextTo(sim, world, fighter, order.Target))
            {
                if (order.IssuedTick != sim.Tick)
                {
                    world.CombatOrders.Get(fighter) = order with { IssuedTick = sim.Tick };
                }

                continue;
            }

            if (sim.Tick - order.IssuedTick >= sim.Content.Campaign.RazeTicks)
            {
                Raze(sim, world, order.Target);
            }
        }
    }

    // The hut falls (see the class remarks).
    private static void Raze(Simulation sim, GameWorld world, EntityId hut)
    {
        Building b = world.Buildings.Get(hut);
        int settlement = b.Settlement;
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int tile = ((b.Y + (height / 2)) * world.Size) + b.X + (width / 2);
        Battle.BattleRules.OnRazed(sim, hut, settlement); // iteration 2 (Б21): the assault's ledger counts the hut among the damage
        SettlementMaterializer.RemoveBuilding(sim, world, hut);

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int s = settlements.FindIndex(r => r.Id == settlement);
        bool slowed = false;
        if (s >= 0)
        {
            SettlementRecord camp = settlements[s];
            if (camp.RazedUntilTick == FactionTable.Never || sim.Tick >= camp.RazedUntilTick)
            {
                settlements[s] = camp with { RazedUntilTick = sim.Tick + ((long)sim.Content.Campaign.RazeDays * sim.Calendar.TicksPerDay) };
                slowed = true;
            }
        }

        CampaignRules.OnHutRazed(world, settlement);
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.HutRazed, settlement, slowed ? CampaignRules.Slowed : string.Empty, tile, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "A hut of settlement {settlement} is razed at {x},{y}{slowed}",
            LogField.Of("settlement", settlement), LogField.Of("x", tile % world.Size), LogField.Of("y", tile / world.Size),
            LogField.Of("slowed", slowed ? ": its garrison regrows slower" : string.Empty));
    }

    // True when the fighter stands next to the building's footprint (Chebyshev 1).
    private static bool NextTo(Simulation sim, GameWorld world, EntityId fighter, EntityId building)
    {
        if (!world.Buildings.TryGet(building, out Building b) || !sim.Positions.TryGet(fighter, out Position p))
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int dx = Math.Max(Math.Max(b.X - p.TileX, 0), p.TileX - (b.X + width - 1));
        int dy = Math.Max(Math.Max(b.Y - p.TileY, 0), p.TileY - (b.Y + height - 1));
        return Math.Max(dx, dy) <= 1;
    }

    // The order is done: a fighter of the campaign goes back to it, anyone else holds where it stands.
    private static void Finish(Simulation sim, GameWorld world, EntityId fighter, int own)
    {
        if (world.PartyMembers.TryGet(fighter, out PartyMember member) && PlayerRaidRules.TryGetParty(world, out PartyRecord party) && member.Party == party.Id)
        {
            CombatRules.ClearOrder(sim, fighter);
            return;
        }

        CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, own, EntityId.None, CombatStance.Aggressive, sim.Tick, ByPlayer: true));
    }
}
